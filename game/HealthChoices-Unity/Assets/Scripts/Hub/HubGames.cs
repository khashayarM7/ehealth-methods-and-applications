using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HealthChoices.Game;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Hub
{
    /// <summary>
    /// The deeper mini-games of the open world (hub_layer.json > games, phone > sourceCheck). Each has several stages,
    /// gets harder as the headache grows (shorter timers, a shaking screen, fingers that slip on the keypad), gives
    /// feedback on every answer and scores into the story counters (CLARITY, EVID, PRIV, HP).
    /// </summary>
    public class HubGames : MonoBehaviour
    {
        static bool Auto => HubUI.AutoPlay;
        static System.Random R => HubUI.Rng;

        GameController gc;
        HubLayer L;
        RectTransform parent, layer, card;
        public Func<float> Symptom = () => 0;   // 0..1, from the headache clock
        public float TimerScale = 1;            // < 1 when the headache is worse
        public bool IsOpen => layer != null;

        static Sprite white;
        public static Sprite White => white ? white : (white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f));

        public void Init(GameController g, HubLayer l, RectTransform overlay) { gc = g; L = l; parent = overlay; }

        // =====================================================================
        // Shared UI
        // =====================================================================

        RectTransform Open(string title, string sub, Color accent, float width = 980, float height = 880)
        {
            Close();
            layer = UIFactory.Panel("GameLayer", parent, new Color(0, 0, 0, 0.55f)).rectTransform.Fill();
            var c = UIFactory.RoundPanel("Card", layer, new Color(0.04f, 0.06f, 0.1f, 0.97f), 1.4f);
            UIFactory.Shadow(c, 10, 0.6f);
            card = c.rectTransform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f); card.sizeDelta = new Vector2(width, height); card.anchoredPosition = Vector2.zero;
            var bar = UIFactory.Panel("Accent", card, accent);
            bar.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -5), new Vector2(-40, 0));
            var t = UIFactory.Label("Title", card, title, 56, accent, TextAnchor.UpperLeft);
            t.font = UIFactory.TitleFont; t.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -82), new Vector2(-40, -18));
            var s = UIFactory.Label("Sub", card, sub ?? "", 22, P.Muted, TextAnchor.UpperLeft, FontStyle.Italic);
            s.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(42, -124), new Vector2(-40, -82));
            var body = UIFactory.Rect("Body", card).Place(Vector2.zero, Vector2.one, new Vector2(40, 30), new Vector2(-40, -134));
            var v = UIFactory.VLayout(body.gameObject, 12, 0); v.childForceExpandHeight = false;
            gc.SceneFx.Sfx("sfx_whoosh", 0.25f);
            return body;
        }

        public void Close()
        {
            if (layer) Destroy(layer.gameObject);
            layer = null; card = null;
        }

        /// <summary>The panel swims a little with the headache.</summary>
        void Jitter()
        {
            if (!card) return;
            var s = Symptom() * 9f;
            var t = Time.unscaledTime;
            card.anchoredPosition = new Vector2(Mathf.PerlinNoise(t * 0.9f, 0) - 0.5f, Mathf.PerlinNoise(0, t * 0.8f) - 0.5f) * s * 2f;
        }

        IEnumerator Wait(float s)
        {
            var until = Time.unscaledTime + (Auto ? Mathf.Min(s, 0.6f) : s);
            while (Time.unscaledTime < until) { Jitter(); yield return null; }
        }

        IEnumerator Continue(Transform body, string label = "Continue")
        {
            var go = false;
            UIFactory.Button("Continue", body, label, () => go = true, 28, P.Accent * 0.75f, TextAnchor.MiddleCenter, 70);
            var t0 = Time.unscaledTime;
            yield return null;
            while (!go)
            {
                if (Auto && Time.unscaledTime - t0 > 0.9f) go = true;
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) go = true;
                Jitter();
                yield return null;
            }
        }

        static Text Line(Transform p, string text, int size = 26, Color? c = null, FontStyle st = FontStyle.Normal, TextAnchor a = TextAnchor.UpperLeft) =>
            UIFactory.Label("T", p, text, size, c ?? P.Text, a, st);

        static Image TimerBar(Transform p)
        {
            var bg = UIFactory.Panel("Timer", p, new Color(1, 1, 1, 0.1f));
            UIFactory.Size(bg.gameObject, 12);
            var f = UIFactory.Panel("Fill", bg.transform, P.Danger);
            f.rectTransform.Fill(); f.sprite = White; f.type = Image.Type.Filled; f.fillMethod = Image.FillMethod.Horizontal; f.fillAmount = 1;
            return f;
        }

        static void SetButton(Button b, string text, Color bg)
        {
            b.GetComponent<Image>().color = bg;
            b.GetComponentInChildren<Text>().text = text;
        }

        static int KeyPick(int count)
        {
            for (int i = 0; i < Mathf.Min(9, count); i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) return i;
            return -1;
        }

        static void Add(Dictionary<string, int> into, Dictionary<string, int> e, int times = 1)
        {
            if (e == null) return;
            foreach (var kv in e) into[kv.Key] = (into.TryGetValue(kv.Key, out var x) ? x : 0) + kv.Value * times;
        }

        static readonly Color Ok = UIFactory.Hex("#24463A"), Bad = UIFactory.Hex("#4A2626"), Neutral = UIFactory.Hex("#2A3140");

        // =====================================================================
        // Call 118: dial with shaking hands, then answer the operator against the clock
        // =====================================================================

        public IEnumerator Call118(Action<int, int> done)
        {
            var g = L.games.call118;
            if (g == null || g.questions.Count == 0) { done(0, 0); yield break; }
            var body = Open("CALL 118", "Emergency number, free, 24 hours. Dial it, then answer the operator.", P.Danger, 900, 900);

            // --- stage 1: dial ---
            var display = Line(body, "_ _ _", 72, P.Text, FontStyle.Normal, TextAnchor.MiddleCenter); display.font = UIFactory.TitleFont;
            var info = Line(body, Symptom() > 0.3f ? "Your hands are shaking and the keys swim. Dial 1 1 8." : "Dial 1 1 8.", 24, P.Muted, FontStyle.Italic, TextAnchor.MiddleCenter);
            var grid = UIFactory.Rect("Keys", body);
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(220, 92); gl.spacing = new Vector2(14, 12); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 3; gl.childAlignment = TextAnchor.UpperCenter;
            UIFactory.Size(grid.gameObject, 4 * 92 + 3 * 12);
            var typed = ""; var calling = false; var slips = 0;
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "DEL", "0", "CALL" };
            void Press(string k)
            {
                if (k == "DEL") { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); }
                else if (k == "CALL") { if (typed == "118") calling = true; else info.text = typed.Length == 0 ? "Dial 1 1 8 first." : "That's not 118. Delete and try again."; }
                else if (typed.Length < 6)
                {
                    // fingers slip with the headache: the key next to it
                    if (R.NextDouble() < Symptom() * 0.35) { k = Neighbour(k); slips++; }
                    typed += k;
                }
                gc.SceneFx.Sfx("sfx_click", 0.35f);
                display.text = typed.Length == 0 ? "_ _ _" : string.Join(" ", typed.ToCharArray());
                display.color = "118".StartsWith(typed) ? P.Text : P.Danger;
            }
            foreach (var k in keys)
            {
                var key = k;
                var b = UIFactory.Button("K" + k, grid, k, () => Press(key), 40, k == "CALL" ? P.Good * 0.7f : P.Button, TextAnchor.MiddleCenter, 92);
                b.GetComponentInChildren<Text>().font = UIFactory.TitleFont;
            }
            gc.HubSnap("game_call118_dial");
            var nextAuto = Time.unscaledTime + 0.5f;
            while (!calling)
            {
                Jitter();
                for (int d = 0; d <= 9; d++) if (Input.GetKeyDown(KeyCode.Alpha0 + d) || Input.GetKeyDown(KeyCode.Keypad0 + d)) Press(d.ToString());
                if (Input.GetKeyDown(KeyCode.Backspace)) Press("DEL");
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Press("CALL");
                if (Auto && Time.unscaledTime > nextAuto)
                {
                    nextAuto = Time.unscaledTime + 0.3f;
                    if (typed == "118") Press("CALL");
                    else if ("118".StartsWith(typed)) Press("118"[typed.Length].ToString());
                    else Press("DEL");
                }
                yield return null;
            }
            info.text = "Ringing...";
            gc.SceneFx.Sfx("sfx_phone_ring", 0.45f);
            yield return Wait(1.3f);

            // --- stage 2: the operator's questions, each against the clock ---
            int correct = 0, partial = 0;
            var eff = new Dictionary<string, int>();
            var log = new List<string>();
            for (int qi = 0; qi < g.questions.Count; qi++)
            {
                var q = g.questions[qi];
                var res = 0; string why = null;
                yield return Question(body, q, qi, g.questions.Count, g.time, (r, w) => { res = r; why = w; });
                if (res == 2) { correct++; Add(eff, g.perCorrect); }
                else if (res == 1) { partial++; foreach (var kv in g.perCorrect ?? new Dictionary<string, int>()) eff[kv.Key] = (eff.TryGetValue(kv.Key, out var x) ? x : 0) + kv.Value / 2; }
                log.Add(q.id + ":" + res);
            }
            if (correct == g.questions.Count) Add(eff, g.reward);

            UIFactory.Clear(body);
            Line(body, correct == g.questions.Count ? "\"Perfect. Stay on the line if you can. They're on their way.\"" : "\"Thank you. The ambulance is on its way. Don't hang up if you feel worse.\"", 30, P.Text, FontStyle.Italic);
            Line(body, $"Answered well: <b>{correct}</b> of {g.questions.Count}" + (partial > 0 ? $"   (partly: {partial})" : "") + (slips > 0 ? $"\nYour fingers slipped {slips} time(s) on the keypad." : ""), 26, P.Muted);
            Line(body, "A good 118 call: <b>where</b> exactly, <b>what</b> is happening, <b>which medicines</b> (and which you stopped), then stay still and visible.", 24, P.Accent);
            gc.HubSnap("game_call118_result");
            yield return Continue(body);
            Close();
            gc.ApplyEffects(eff, null, "Call 118", "call118");
            gc.HubLog("call118", "minigame", string.Join(" ", log) + $" slips:{slips}");
            done(correct, g.questions.Count);
        }

        static string Neighbour(string k)
        {
            var map = new Dictionary<string, string> { { "1", "2" }, { "2", "3" }, { "3", "2" }, { "4", "1" }, { "5", "4" }, { "6", "5" }, { "7", "4" }, { "8", "9" }, { "9", "8" }, { "0", "8" } };
            return map.TryGetValue(k, out var n) ? (R.NextDouble() < 0.5 ? n : k) : k;
        }

        /// <summary>res: 2 correct, 1 partly, 0 wrong.</summary>
        IEnumerator Question(RectTransform body, CallQuestion q, int index, int total, float seconds, Action<int, string> done)
        {
            var remaining = Mathf.Max(6f, seconds * TimerScale);
            var full = remaining;
            var picked = -1; var multiDone = false; var rebuild = true;
            var chosen = new HashSet<int>();
            Image fill = null; Text clock = null;
            var buttons = new List<Button>();
            var t0 = Time.unscaledTime;
            while (true)
            {
                if (rebuild)
                {
                    rebuild = false;
                    UIFactory.Clear(body);
                    buttons.Clear();
                    Line(body, $"<color=#4C9A9A><b>OPERATOR</b></color>   ({index + 1}/{total})", 22);
                    Line(body, q.q, 34, P.Text, FontStyle.Bold);
                    clock = Line(body, "", 22, P.Danger, FontStyle.Bold, TextAnchor.UpperRight);
                    fill = TimerBar(body);
                    if (q.multi) Line(body, "Pick all that apply, then Done.", 22, P.Muted, FontStyle.Italic);
                    for (int i = 0; i < q.options.Count; i++)
                    {
                        var k = i; var o = q.options[i];
                        var locked = o.requires != null && !gc.State.Check(o.requires);
                        var label = locked ? $"<color=#7A8292>{i + 1}.  {o.text}</color>\n<size=20><color=#F2B544>{o.lockHint ?? "You don't know this yet"}</color></size>" : $"<b>{i + 1}.</b>  {o.text}";
                        var b = UIFactory.Button("O" + i, body, label, () =>
                        {
                            if (locked) { gc.HubToast(o.lockHint ?? "You don't know this yet"); return; }
                            if (o.action == "lookup")
                            {
                                remaining -= 4f;
                                gc.ApplyEffects(null, new[] { o.reveals }, "You look around: A1, exit 24", "call118");
                                rebuild = true; return;
                            }
                            if (q.multi) { if (!chosen.Remove(k)) chosen.Add(k); }
                            else picked = k;
                        }, 26, locked ? P.Locked : P.Button, TextAnchor.MiddleLeft, 62);
                        buttons.Add(b);
                    }
                    if (q.multi) UIFactory.Button("Done", body, "Done", () => multiDone = true, 26, P.Accent * 0.7f, TextAnchor.MiddleCenter, 60);
                    if (index == 0) gc.HubSnap("game_call118_q");
                }
                if (q.multi)
                    for (int i = 0; i < buttons.Count; i++)
                        buttons[i].GetComponent<Image>().color = chosen.Contains(i) ? UIFactory.Hex("#2D4E7A") : P.Button;

                var kp = KeyPick(q.options.Count);
                if (kp >= 0)
                {
                    var o = q.options[kp];
                    if (o.requires != null && !gc.State.Check(o.requires)) gc.HubToast(o.lockHint ?? "You don't know this yet");
                    else if (o.action == "lookup") { remaining -= 4f; gc.ApplyEffects(null, new[] { o.reveals }, "You look around: A1, exit 24", "call118"); rebuild = true; }
                    else if (q.multi) { if (!chosen.Remove(kp)) chosen.Add(kp); }
                    else picked = kp;
                }
                if (q.multi && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))) multiDone = true;

                if (Auto && Time.unscaledTime - t0 > 1.0f)
                {
                    t0 = Time.unscaledTime + 0.3f;
                    var open = Enumerable.Range(0, q.options.Count).Where(i => q.options[i].requires == null || gc.State.Check(q.options[i].requires)).ToList();
                    var look = open.FirstOrDefault(i => q.options[i].action == "lookup");
                    var lockedRight = q.options.Any(o => o.correct && o.requires != null && !gc.State.Check(o.requires));
                    if (q.multi)
                    {
                        foreach (var i in open) if (R.NextDouble() < (q.options[i].correct ? 0.8 : 0.25)) chosen.Add(i);
                        multiDone = true;
                    }
                    else if (lockedRight && open.Contains(look) && q.options[look].action == "lookup" && R.NextDouble() < 0.5) { remaining -= 4f; gc.ApplyEffects(null, new[] { q.options[look].reveals }, "You look around: A1, exit 24", "call118"); rebuild = true; }
                    else
                    {
                        var good = open.Where(i => q.options[i].correct && q.options[i].action == null).ToList();
                        var pool = good.Count > 0 && R.NextDouble() < 0.65 ? good : open.Where(i => q.options[i].action == null).ToList();
                        if (pool.Count > 0) picked = pool[R.Next(pool.Count)];
                    }
                }

                remaining -= Time.unscaledDeltaTime;
                fill.fillAmount = Mathf.Clamp01(remaining / full);
                clock.text = $"{Mathf.CeilToInt(Mathf.Max(0, remaining))}s";
                Jitter();
                if (picked >= 0 || multiDone || remaining <= 0) break;
                yield return null;
            }

            int res; string why;
            if (picked >= 0)
            {
                var o = q.options[picked];
                res = o.correct ? (o.partial ? 1 : 2) : 0;
                why = o.correct ? (o.partial ? "Good enough, but the exact name helps: check your glovebox next time." : null) : o.why;
                buttons[picked].GetComponent<Image>().color = res == 2 ? Ok : res == 1 ? Neutral : Bad;
            }
            else if (multiDone)
            {
                var right = q.options.Select((o, i) => (o, i)).Where(x => x.o.correct).Select(x => x.i).ToList();
                var wrong = chosen.Any(i => !q.options[i].correct);
                var hits = chosen.Count(i => q.options[i].correct);
                res = !wrong && hits == right.Count ? 2 : !wrong && hits >= 2 ? 1 : 0;
                why = wrong ? "No caffeine, no gummies: stay still, stay visible, don't drive." : res == 1 ? "Also: " + string.Join("; ", right.Where(i => !chosen.Contains(i)).Select(i => q.options[i].text.ToLowerInvariant())) : null;
                for (int i = 0; i < buttons.Count; i++)
                    if (chosen.Contains(i)) buttons[i].GetComponent<Image>().color = q.options[i].correct ? Ok : Bad;
            }
            else { res = 0; why = "\"Hello? Are you still there?\" Silence costs time: say where you are and what is happening."; }

            Line(body, res == 2 ? "Correct." : res == 1 ? "Partly." : "Not quite.", 30, res == 2 ? P.Good : res == 1 ? P.Accent : P.Danger, FontStyle.Bold);
            if (!string.IsNullOrEmpty(why)) Line(body, why, 24, P.Muted, FontStyle.Italic);
            gc.SceneFx.Sfx(res == 2 ? "sfx_clue" : "sfx_click", 0.45f);
            yield return Wait(res == 2 ? 1.1f : 2.0f);
            done(res, why);
        }

        // =====================================================================
        // HealthPal: permissions, dark-pattern consent, then spot the scam
        // =====================================================================

        public IEnumerator HealthPal(bool full, Action<bool, bool> done)
        {
            var g = L.games.healthpal;
            if (g == null) { done(false, false); yield break; }
            var eff = new Dictionary<string, int>();
            var perfect = 0; var dataShared = false; var paid = false;
            var stages = g.stages.Where(s => full || s.type != "spot").ToList();
            for (int si = 0; si < stages.Count; si++)
            {
                var st = stages[si];
                var body = Open((g.title ?? "HealthPal").ToUpperInvariant() + "   " + st.title, $"Step {si + 1} of {stages.Count}.  {st.intro}", UIFactory.Hex("#8A6BD1"), 900, 900);
                if (st.type == "toggles")
                {
                    var on = st.items.Select(_ => true).ToList();
                    var btns = new List<Button>();
                    for (int i = 0; i < st.items.Count; i++)
                    {
                        var k = i;
                        btns.Add(UIFactory.Button("T" + i, body, "", () => on[k] = !on[k], 28, P.Button, TextAnchor.MiddleLeft, 64));
                    }
                    var go = false;
                    UIFactory.Button("Next", body, "Continue", () => go = true, 26, P.Accent * 0.7f, TextAnchor.MiddleCenter, 60);
                    gc.HubSnap("game_healthpal_toggles");
                    var t0 = Time.unscaledTime;
                    while (!go)
                    {
                        for (int i = 0; i < btns.Count; i++)
                            SetButton(btns[i], $"{st.items[i].label}<color=#{(on[i] ? "4CC38A" : "9AA4B5")}>      {(on[i] ? "ON" : "OFF")}</color>", on[i] ? UIFactory.Hex("#1F3B33") : P.Button);
                        var kp = KeyPick(btns.Count); if (kp >= 0) on[kp] = !on[kp];
                        if (Auto && Time.unscaledTime - t0 > 1.2f) { for (int i = 0; i < on.Count; i++) on[i] = R.NextDouble() < 0.75 ? st.items[i].needed : !st.items[i].needed; go = true; }
                        Jitter();
                        yield return null;
                    }
                    var wrong = st.items.Where((it, i) => on[i] != it.needed).ToList();
                    if (wrong.Count == 0) { perfect++; eff["CLARITY"] = (eff.TryGetValue("CLARITY", out var c) ? c : 0) + 3; }
                    UIFactory.Clear(body);
                    Line(body, wrong.Count == 0 ? "Exactly what a video visit needs, nothing more." : "Not quite:", 30, wrong.Count == 0 ? P.Good : P.Danger, FontStyle.Bold);
                    foreach (var w in wrong) Line(body, w.needed ? $"<b>{w.label}</b>: the doctor needs this to see and hear you." : $"<b>{w.label}</b>: not needed for a video call. Why would they want it?", 24, P.Muted);
                    if (st.items.Where((it, i) => on[i] && !it.needed).Any()) dataShared = true;
                    yield return Continue(body);
                }
                else if (st.type == "consent")
                {
                    var ticked = st.items.Select(it => it.ticked).ToList();
                    var btns = new List<Button>();
                    for (int i = 0; i < st.items.Count; i++)
                    {
                        var k = i;
                        btns.Add(UIFactory.Button("C" + i, body, "", () => ticked[k] = !ticked[k], 22, P.Button, TextAnchor.MiddleLeft, 58));
                    }
                    var choice = 0;
                    var accept = UIFactory.Button("Accept", body, st.accept ?? "ACCEPT ALL", () => choice = 1, 40, UIFactory.Hex("#8A6BD1"), TextAnchor.MiddleCenter, 92);
                    accept.GetComponentInChildren<Text>().font = UIFactory.TitleFont;
                    UIFactory.Button("Save", body, $"<size=18><color=#9AA4B5>{st.save ?? "save my choices"}</color></size>", () => choice = 2, 18, new Color(0, 0, 0, 0), TextAnchor.MiddleCenter, 36);
                    gc.HubSnap("game_healthpal_consent");
                    var t0 = Time.unscaledTime;
                    while (choice == 0)
                    {
                        for (int i = 0; i < btns.Count; i++) SetButton(btns[i], $"<b>[{(ticked[i] ? "X" : "  ")}]</b>   {st.items[i].label}", ticked[i] ? UIFactory.Hex("#2A2340") : P.Button);
                        var kp = KeyPick(btns.Count); if (kp >= 0) ticked[kp] = !ticked[kp];
                        if (Auto && Time.unscaledTime - t0 > 1.4f)
                        {
                            if (R.NextDouble() < 0.3) choice = 1;
                            else { for (int i = 0; i < ticked.Count; i++) if (R.NextDouble() < 0.8) ticked[i] = st.items[i].keep; choice = 2; }
                        }
                        Jitter();
                        yield return null;
                    }
                    UIFactory.Clear(body);
                    if (choice == 1)
                    {
                        dataShared = true;
                        Line(body, "You tapped the big button.", 30, P.Danger, FontStyle.Bold);
                        Line(body, "\"Accept all\" is designed to be the easy tap. It shared your data with partners and with buyers of \"anonymised\" data.", 24, P.Muted);
                    }
                    else
                    {
                        var wrong = st.items.Where((it, i) => ticked[i] != it.keep).ToList();
                        if (wrong.Count == 0) { perfect++; eff["CLARITY"] = (eff.TryGetValue("CLARITY", out var c) ? c : 0) + 3; }
                        if (st.items.Where((it, i) => ticked[i] && !it.keep).Any()) dataShared = true;
                        Line(body, wrong.Count == 0 ? "You read the small print. Only the required box stays ticked." : "Some boxes are still wrong:", 30, wrong.Count == 0 ? P.Good : P.Danger, FontStyle.Bold);
                        foreach (var w in wrong) Line(body, $"<b>{w.label}</b>" + (w.why != null ? $"  {w.why}" : w.keep ? "  (required to use the app)" : "  (you can say no to this)"), 22, P.Muted);
                    }
                    Line(body, "Dark patterns: pre-ticked boxes, double negatives and a bright \"accept all\" next to a grey link.", 22, P.Accent);
                    yield return Continue(body);
                }
                else if (st.type == "spot")
                {
                    Line(body, "<b>Dr. Online</b>  -  video consultation in 5 minutes", 28);
                    var found = new HashSet<int>(); var misses = 0;
                    var btns = new List<Button>();
                    for (int i = 0; i < st.items.Count; i++)
                    {
                        var k = i;
                        btns.Add(UIFactory.Button("S" + i, body, st.items[i].label, () =>
                        {
                            if (found.Contains(k)) return;
                            found.Add(k);
                            var it = st.items[k];
                            if (!it.red) misses++;
                            SetButton(btns[k], it.label + $"\n<size=20><color=#{(it.red ? "8FE3B8" : "F2B544")}>{(it.red ? "Red flag." : "Not a red flag: " + it.why)}</color></size>", it.red ? Ok : Neutral);
                            gc.SceneFx.Sfx(it.red ? "sfx_clue" : "sfx_click", 0.4f);
                        }, 24, P.Button, TextAnchor.MiddleLeft, 58));
                    }
                    var timer = TimerBar(body);
                    var decide = 0;
                    var pay = UIFactory.Button("Pay", body, "PAY 80 EURO", () => decide = 1, 30, UIFactory.Hex("#8A6BD1"), TextAnchor.MiddleCenter, 70);
                    UIFactory.Button("Close", body, st.close ?? "Close the app", () => decide = 2, 24, P.Button, TextAnchor.MiddleCenter, 56);
                    gc.HubSnap("game_healthpal_spot");
                    var total = 16f * TimerScale; var rem = total; var t0 = Time.unscaledTime;
                    while (decide == 0)
                    {
                        rem -= Time.unscaledDeltaTime; timer.fillAmount = Mathf.Clamp01(rem / total);
                        if (rem <= 0 && rem > -0.1f) gc.HubToast("Offer ends... (it never really ends)");
                        if (Auto && Time.unscaledTime - t0 > 0.7f)
                        {
                            t0 = Time.unscaledTime;
                            var left = Enumerable.Range(0, st.items.Count).Where(i => !found.Contains(i)).ToList();
                            if (left.Count > 0 && R.NextDouble() < 0.7) btns[left[R.Next(left.Count)]].onClick.Invoke();
                            else decide = R.NextDouble() < 0.25 ? 1 : 2;
                        }
                        Jitter();
                        yield return null;
                    }
                    var reds = st.items.Count(it => it.red);
                    var hits = found.Count(i => st.items[i].red);
                    paid = decide == 1;
                    if (hits == reds && misses == 0) { perfect++; eff["CLARITY"] = (eff.TryGetValue("CLARITY", out var c) ? c : 0) + 3; }
                    UIFactory.Clear(body);
                    Line(body, paid ? "80 euro gone. The \"doctor\" never calls." : "You closed it. Good.", 30, paid ? P.Danger : P.Good, FontStyle.Bold);
                    Line(body, $"Red flags found: <b>{hits}</b> of {reds}" + (misses > 0 ? $"   (wrong taps: {misses})" : ""), 24, P.Muted);
                    Line(body, "No name, no registration number, a countdown and card-only payment. A padlock only means the connection is encrypted.", 22, P.Accent);
                    yield return Continue(body);
                }
            }
            if (perfect == stages.Count) Add(eff, g.reward);
            Close();
            gc.ApplyEffects(eff, null, "HealthPal", "healthpal");
            gc.HubLog("healthpal", "minigame", $"perfect:{perfect}/{stages.Count} shared:{dataShared} paid:{paid}");
            done(dataShared, paid);
        }

        // =====================================================================
        // Health record (FSE): share what helps the crew, nothing more
        // =====================================================================

        public IEnumerator Fse(Action<bool> done)
        {
            var g = L.games.fse;
            if (g == null) { done(false); yield break; }
            var body = Open((g.title ?? "Health record").ToUpperInvariant(), g.intro, UIFactory.Hex("#3E8ED0"), 900, 860);
            var on = g.items.Select(_ => false).ToList();
            var btns = new List<Button>();
            for (int i = 0; i < g.items.Count; i++) { var k = i; btns.Add(UIFactory.Button("F" + i, body, "", () => on[k] = !on[k], 26, P.Button, TextAnchor.MiddleLeft, 60)); }
            var go = false;
            UIFactory.Button("Share", body, "Share with the ambulance crew", () => go = true, 26, UIFactory.Hex("#3E8ED0") * 0.8f, TextAnchor.MiddleCenter, 64);
            gc.HubSnap("game_fse");
            var t0 = Time.unscaledTime;
            while (!go)
            {
                for (int i = 0; i < btns.Count; i++) SetButton(btns[i], $"<b>[{(on[i] ? "X" : "  ")}]</b>   {g.items[i].label}", on[i] ? UIFactory.Hex("#1F3346") : P.Button);
                var kp = KeyPick(btns.Count); if (kp >= 0) on[kp] = !on[kp];
                if (Auto && Time.unscaledTime - t0 > 1.2f) { for (int i = 0; i < on.Count; i++) on[i] = R.NextDouble() < 0.8 ? g.items[i].needed : !g.items[i].needed; go = true; }
                Jitter();
                yield return null;
            }
            var over = g.items.Where((it, i) => on[i] && !it.needed).ToList();
            var under = g.items.Where((it, i) => !on[i] && it.needed).ToList();
            var eff = new Dictionary<string, int>();
            UIFactory.Clear(body);
            Line(body, over.Count + under.Count == 0 ? "Shared exactly what the crew needs." : "Shared, but:", 30, over.Count + under.Count == 0 ? P.Good : P.Accent, FontStyle.Bold);
            foreach (var o in over) Line(body, $"<b>{o.label}</b>: the crew doesn't need it tonight. Share the minimum.", 22, P.Muted);
            foreach (var u in under) Line(body, $"<b>{u.label}</b>: without it the crew is guessing.", 22, P.Muted);
            Line(body, "The official record is the safe place for this, not an app that asked for your contacts.", 22, P.Accent);
            if (over.Count + under.Count == 0) { Add(eff, g.reward); eff["CLARITY"] = 3; }
            yield return Continue(body);
            Close();
            gc.ApplyEffects(eff, g.flags, "Health record", "fse");
            gc.HubLog("fse", "minigame", $"over:{over.Count} under:{under.Count}");
            done(over.Count + under.Count == 0);
        }

        // =====================================================================
        // Read the label (at the pharmacy): find, dose, warning
        // =====================================================================

        public IEnumerator Label(Action<int> done)
        {
            var g = L.games.label;
            if (g == null) { done(0); yield break; }
            var eff = new Dictionary<string, int>();
            var score = 0;
            for (int si = 0; si < g.stages.Count; si++)
            {
                var st = g.stages[si];
                var body = Open((g.title ?? "Read the label").ToUpperInvariant(), $"Step {si + 1} of {g.stages.Count}", P.Good, 900, 880);
                Line(body, st.intro, 28, P.Text);
                var timer = TimerBar(body);
                var total = Mathf.Max(6f, st.time * TimerScale); var rem = total;
                var t0 = Time.unscaledTime;
                if (st.type == "find")
                {
                    var box = UIFactory.RoundPanel("Box", body, UIFactory.Hex("#F1EEE6"), 0.6f);
                    UIFactory.VLayout(box.gameObject, 6, 18);
                    var found = new HashSet<string>(); var wrong = 0;
                    var btns = new List<Button>();
                    foreach (var line in st.box.OrderBy(_ => R.Next()))
                    {
                        var l = line;
                        Button b = null;
                        b = UIFactory.Button("L", box.transform, $"<color=#1A1D24>{l}</color>", () =>
                        {
                            if (found.Contains(l)) return;
                            found.Add(l);
                            var hit = st.targets.Contains(l);
                            if (!hit) wrong++;
                            SetButton(b, $"<color=#{(hit ? "1E6B45" : "8A3A2A")}>{l}</color>", hit ? UIFactory.Hex("#CDEBD9") : UIFactory.Hex("#F2D5CF"));
                            gc.SceneFx.Sfx(hit ? "sfx_clue" : "sfx_click", 0.4f);
                        }, 26, UIFactory.Hex("#F1EEE6"), TextAnchor.MiddleLeft, 48);
                        btns.Add(b);
                    }
                    gc.HubSnap("game_label_find");
                    while (rem > 0 && st.targets.Any(x => !found.Contains(x)))
                    {
                        rem -= Time.unscaledDeltaTime; timer.fillAmount = rem / total;
                        if (Auto && Time.unscaledTime - t0 > 0.8f)
                        {
                            t0 = Time.unscaledTime;
                            btns[R.Next(btns.Count)].onClick.Invoke();
                        }
                        Jitter();
                        yield return null;
                    }
                    var hits = st.targets.Count(found.Contains);
                    var ok = hits == st.targets.Count && wrong == 0;
                    if (ok) { score++; Add(eff, g.perCorrect); }
                    Line(body, ok ? "All found." : $"Found {hits} of {st.targets.Count}" + (wrong > 0 ? $", {wrong} wrong tap(s)" : "") + ". Name and strength, expiry, and the AIC code that proves it is authorised.", 24, ok ? P.Good : P.Accent, FontStyle.Bold);
                    yield return Continue(body);
                }
                else
                {
                    var picked = -1;
                    var btns = new List<Button>();
                    for (int i = 0; i < st.options.Count; i++) { var k = i; btns.Add(UIFactory.Button("O" + i, body, $"<b>{i + 1}.</b>  {st.options[i]}", () => picked = k, 26, P.Button, TextAnchor.MiddleLeft, 62)); }
                    gc.HubSnap("game_label_" + st.type);
                    while (picked < 0 && rem > 0)
                    {
                        rem -= Time.unscaledDeltaTime; timer.fillAmount = rem / total;
                        var kp = KeyPick(st.options.Count); if (kp >= 0) picked = kp;
                        if (Auto && Time.unscaledTime - t0 > 1f) picked = R.NextDouble() < 0.65 ? st.answer : R.Next(st.options.Count);
                        Jitter();
                        yield return null;
                    }
                    var ok = picked == st.answer;
                    if (ok) { score++; Add(eff, g.perCorrect); }
                    if (picked >= 0) btns[picked].GetComponent<Image>().color = ok ? Ok : Bad;
                    btns[st.answer].GetComponent<Image>().color = Ok;
                    Line(body, ok ? "Correct." : picked < 0 ? "Too slow. The words swim on the leaflet." : "Not quite.", 28, ok ? P.Good : P.Danger, FontStyle.Bold);
                    if (!string.IsNullOrEmpty(st.outro)) Line(body, st.outro, 24, P.Muted, FontStyle.Italic);
                    yield return Continue(body);
                }
            }
            if (score == g.stages.Count) Add(eff, g.reward);
            Close();
            gc.ApplyEffects(eff, null, "Read the label", "label");
            gc.HubLog("label", "minigame", $"score:{score}/{g.stages.Count}");
            done(score);
        }

        // =====================================================================
        // Source Check: one web page at a time, tap the red flags (or, on a good page, the trust signals)
        // =====================================================================

        public IEnumerator SourceCheck(PageDef page, int number, int of, Action<int, int> done)
        {
            var sc = L.phone.sourceCheck;
            var accent = page.reliable ? P.Good : P.Danger;
            var body = Open($"{sc?.title ?? "Source Check"}  {number}/{of}", page.task, accent, 980, 960);
            var urlRow = UIFactory.RoundPanel("Url", body, new Color(1, 1, 1, 0.08f), 0.6f);
            UIFactory.Size(urlRow.gameObject, 44);
            var url = Line(urlRow.transform, "   " + page.url, 20, P.Muted, FontStyle.Normal, TextAnchor.MiddleLeft); url.rectTransform.Fill(4);
            var clock = Line(body, "", 22, P.Danger, FontStyle.Bold, TextAnchor.UpperRight);
            var timer = TimerBar(body);
            var targets = page.blocks.Where(b => page.reliable ? b.flag == "green" : b.flag == "red").ToList();
            var tapped = new HashSet<PageBlock>(); int hits = 0, misses = 0;
            var btns = new Dictionary<PageBlock, Button>();
            foreach (var blk in page.blocks)
            {
                var b0 = blk;
                int size = blk.style == "h1" ? 30 : blk.style == "meta" ? 20 : 24;
                var text = blk.style == "h1" ? $"<b>{blk.text}</b>" : blk.style == "meta" ? $"<color=#9AA4B5>{blk.text}</color>" : blk.style == "image" ? $"<i><color=#8C96A8>{blk.text}</color></i>" : blk.style == "button" ? $"<b><color=#FFD27A>{blk.text}</color></b>" : blk.text;
                var bg = blk.style == "comment" ? new Color(1, 1, 1, 0.05f) : blk.style == "button" ? UIFactory.Hex("#3A2A10") : new Color(1, 1, 1, 0.025f);
                btns[blk] = UIFactory.Button("B", body, text, () =>
                {
                    if (tapped.Contains(b0)) return;
                    tapped.Add(b0);
                    var hit = targets.Contains(b0);
                    if (hit) { hits++; if (!string.IsNullOrEmpty(b0.sets)) gc.ApplyEffects(null, new[] { b0.sets }, null, page.id); }
                    else misses++;
                    var c = hit ? (page.reliable ? "8FE3B8" : "FF9C8F") : "F2B544";
                    SetButton(btns[b0], text + $"\n<size=19><color=#{c}>{(hit ? (page.reliable ? "Trust signal. " : "Red flag. ") : "Not this one. ")}{b0.why}</color></size>", hit ? (page.reliable ? Ok : Bad) : Neutral);
                    gc.SceneFx.Sfx(hit ? "sfx_clue" : "sfx_click", 0.4f);
                }, size, bg, TextAnchor.MiddleLeft, 44);
            }
            var finished = false;
            UIFactory.Button("Done", body, "Done", () => finished = true, 24, P.Accent * 0.7f, TextAnchor.MiddleCenter, 54);
            gc.HubSnap("game_source_" + page.id);
            var total = Mathf.Max(8f, (page.time > 0 ? page.time : 20) * TimerScale); var rem = total; var t0 = Time.unscaledTime;
            while (!finished && rem > 0 && hits < targets.Count)
            {
                rem -= Time.unscaledDeltaTime; timer.fillAmount = rem / total;
                clock.text = $"{Mathf.CeilToInt(rem)}s";
                if (Auto && Time.unscaledTime - t0 > 0.7f)
                {
                    t0 = Time.unscaledTime;
                    var left = page.blocks.Where(b => !tapped.Contains(b)).ToList();
                    var good = left.Where(targets.Contains).ToList();
                    var pool = good.Count > 0 && R.NextDouble() < 0.7 ? good : left;
                    if (pool.Count > 0) btns[pool[R.Next(pool.Count)]].onClick.Invoke();
                    if (R.NextDouble() < 0.06) finished = true;
                }
                Jitter();
                yield return null;
            }
            yield return Wait(0.6f);
            var eff = new Dictionary<string, int>();
            Add(eff, sc?.perHit, hits);
            Add(eff, sc?.perMiss, misses);
            UIFactory.Clear(body);
            Line(body, $"{(page.reliable ? "Trust signals" : "Red flags")} found: <b>{hits}</b> of {targets.Count}" + (misses > 0 ? $"    Wrong taps: <b>{misses}</b>" : ""), 30, hits == targets.Count && misses == 0 ? P.Good : P.Accent, FontStyle.Bold);
            foreach (var m in targets.Where(t => !tapped.Contains(t)).Take(4)) Line(body, $"Missed: <b>{Short(m.text)}</b>  {m.why}", 22, P.Muted);
            Line(body, page.reliable ? "A trustworthy page names who wrote it, when it was reviewed and its sources, and sells nothing." : "Who wrote it, who profits, what is the evidence, how old is it?", 22, P.Accent);
            yield return Continue(body);
            Close();
            gc.ApplyEffects(eff, null, "Source Check", page.id);
            gc.HubLog(page.id, "minigame", $"source hits:{hits}/{targets.Count} misses:{misses}");
            done(hits, misses);
        }

        static string Short(string s) => s == null ? "" : s.Length > 46 ? s.Substring(0, 44) + "..." : s;
    }
}
