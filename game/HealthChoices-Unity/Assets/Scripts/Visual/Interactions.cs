using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Visual
{
    /// <summary>Settings of one mini-game (Resources/visuals.json > interactions).</summary>
    public class InteractionDef
    {
        public string type;                 // hotspots | pills | permissions | steady | dial
        public string when = "before";      // before (the node's lines) | after (lines, before choices)
        public List<string> unless = new List<string>(); // dial118: choice labels containing these are skipped
        public string title, intro, outro;
        public List<Spot> spots = new List<Spot>();
        public List<Perm> items = new List<Perm>();
        public List<Question> questions = new List<Question>();
        public Dictionary<string, int> reward = new Dictionary<string, int>(); // given for a full / correct result
    }
    public class Spot { public float x, y; public string anchor, label, text; public Dictionary<string, int> effects = new Dictionary<string, int>(); }
    public class Perm { public string label; public bool needed; }
    public class Question { public string q; public List<string> options = new List<string>(); public int answer; }

    /// <summary>What a mini-game gives back to the story: counter changes and a log line.</summary>
    public class InteractionResult
    {
        public Dictionary<string, int> effects = new Dictionary<string, int>();
        public string summary = "";
        public bool skipped;
        public void Add(Dictionary<string, int> e) { if (e != null) foreach (var kv in e) Add(kv.Key, kv.Value); }
        public void Add(string k, int v) { effects[k] = (effects.TryGetValue(k, out var x) ? x : 0) + v; }
    }

    /// <summary>
    /// Playable moments layered on the story (never changing stories.json): look around a place and click things,
    /// inspect loose pills, set app permissions, hold still for a blood-pressure reading, dial 118 and answer the
    /// operator, then breathe slowly while you wait. Every game has a Skip button (Esc) and autoplay solves it.
    /// </summary>
    public class Interactions : MonoBehaviour
    {
        public static bool AutoPlay;
        public System.Random Rng = new System.Random();
        RectTransform root;
        SceneFX fx;
        bool skip;

        public void Build(Transform parent, SceneFX sceneFx)
        {
            fx = sceneFx;
            root = UIFactory.Rect("Interactions", parent).Fill();
            root.gameObject.SetActive(false);
        }

        public IEnumerator Play(InteractionDef d, Action<InteractionResult> done)
        {
            var r = new InteractionResult();
            skip = false;
            root.gameObject.SetActive(true);
            UIFactory.Clear(root);
            switch (d.type)
            {
                case "hotspots": yield return Hotspots(d, r); break;
                case "pills": yield return Pills(d, r); break;
                case "permissions": yield return Permissions(d, r); break;
                case "steady": yield return Steady(d, r); break;
                case "dial": yield return Dial(d, r); break;
            }
            r.skipped = skip;
            if (skip) r.summary = "skipped";
            UIFactory.Clear(root);
            UIFactory.Clear(fx.HotspotLayer);
            root.gameObject.SetActive(false);
            done(r);
        }

        // =====================================================================
        // Shared bits
        // =====================================================================

        bool Escape() => skip || Input.GetKeyDown(KeyCode.Escape);

        RectTransform Banner(string title, string text)
        {
            var b = UIFactory.RoundPanel("Banner", root, new Color(0.02f, 0.03f, 0.06f, 0.88f), 0.8f).rectTransform;
            b.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-540, -300), new Vector2(540, -140));
            var t = UIFactory.Label("Title", b, title.ToUpperInvariant(), 40, P.Accent, TextAnchor.UpperLeft);
            t.font = UIFactory.TitleFont; t.rectTransform.Fill(); t.rectTransform.offsetMin = new Vector2(24, 0); t.rectTransform.offsetMax = new Vector2(-150, -10);
            var s = UIFactory.Label("Text", b, text, 22, P.Text, TextAnchor.LowerLeft); s.horizontalOverflow = HorizontalWrapMode.Wrap; s.verticalOverflow = VerticalWrapMode.Overflow;
            s.rectTransform.Fill(); s.rectTransform.offsetMin = new Vector2(24, 14); s.rectTransform.offsetMax = new Vector2(-150, 0);
            SkipButton(b);
            return b;
        }

        void SkipButton(RectTransform parent)
        {
            var sb = UIFactory.Button("Skip", parent, "Skip  (Esc)", () => skip = true, 20, new Color(1, 1, 1, 0.12f), TextAnchor.MiddleCenter, 44);
            var rt = (RectTransform)sb.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(140, 44); rt.anchoredPosition = new Vector2(-12, -12);
        }

        RectTransform Card(string name, Vector2 size, Color bg)
        {
            var c = UIFactory.RoundPanel(name, root, bg, 1.4f).rectTransform;
            c.anchorMin = c.anchorMax = new Vector2(0.5f, 0.5f); c.sizeDelta = size; c.anchoredPosition = new Vector2(0, 40);
            UIFactory.Shadow(c.GetComponent<Image>(), 10, 0.6f);
            return c;
        }

        Text Label(Transform p, string s, int size, Color c, TextAnchor a = TextAnchor.UpperLeft, bool title = false)
        {
            var t = UIFactory.Label("T", p, s, size, c, a);
            if (title) t.font = UIFactory.TitleFont;
            return t;
        }

        IEnumerator Message(string text, Color color, float seconds = 2.6f)
        {
            var m = UIFactory.RoundPanel("Msg", root, new Color(0.02f, 0.03f, 0.06f, 0.92f), 0.8f).rectTransform;
            m.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-560, 300), new Vector2(560, 440));
            var t = Label(m, text, 26, color, TextAnchor.MiddleCenter); t.rectTransform.Fill(20);
            var until = Time.unscaledTime + (AutoPlay ? 0.6f : seconds);
            while (Time.unscaledTime < until && !Input.GetMouseButtonDown(0) && !Input.GetKeyDown(KeyCode.Space)) yield return null;
            Destroy(m.gameObject);
        }

        // =====================================================================
        // 1. Look around: clickable hotspots on the photo
        // =====================================================================

        IEnumerator Hotspots(InteractionDef d, InteractionResult r)
        {
            var banner = Banner(d.title ?? "Look around", d.intro ?? "Click what catches your eye. Press Done when you are ready.");
            var spotsIn = d.spots.Where(s => s.x > 0.03f && s.x < 0.97f && s.y > 0.06f && s.y < 0.94f).ToList();
            var found = 0;
            var count = Label(banner, "", 22, P.Muted, TextAnchor.UpperRight); count.rectTransform.Fill(); count.rectTransform.offsetMax = new Vector2(-170, -16);
            var finished = false;
            var doneBtn = UIFactory.Button("Done", root, "Done looking", () => finished = true, 28, P.Accent * 0.8f, TextAnchor.MiddleCenter, 64);
            var drt = (RectTransform)doneBtn.transform;
            drt.anchorMin = drt.anchorMax = new Vector2(0.5f, 0); drt.sizeDelta = new Vector2(320, 64); drt.anchoredPosition = new Vector2(0, 90);

            Text popup = null; RectTransform popupBox = null;
            var visited = new HashSet<Spot>();
            var rings = new List<(Spot spot, RectTransform rt, Image ring)>();
            foreach (var s in spotsIn)
            {
                var spot = s;
                var rt = UIFactory.Rect("Spot", fx.HotspotLayer);
                rt.anchorMin = rt.anchorMax = new Vector2(s.x, 1 - s.y); rt.sizeDelta = new Vector2(120, 120);
                var ring = UIFactory.Panel("Ring", rt, new Color(0.31f, 0.71f, 0.91f, 0.5f));
                ring.sprite = UIFactory.Radial(true, 0, 0.9f); ring.rectTransform.Fill();
                var dot = UIFactory.RoundPanel("Dot", rt, new Color(0.05f, 0.05f, 0.08f, 0.85f), 3f);
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); dot.rectTransform.sizeDelta = new Vector2(56, 56);
                var ic = UIFactory.IconImage("Icon", dot.transform, "eye", P.Accent, 30);
                ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); ic.rectTransform.anchoredPosition = Vector2.zero;
                var btn = dot.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(() => Visit(spot));
                var lbl = UIFactory.Shadow(Label(rt, s.label, 20, Color.white, TextAnchor.UpperCenter), 2, 1f);
                lbl.rectTransform.Place(new Vector2(-1, -0.4f), new Vector2(2, 0.1f));
                rings.Add((s, rt, ring));
            }

            void Visit(Spot s)
            {
                if (popupBox != null) Destroy(popupBox.gameObject);
                popupBox = UIFactory.RoundPanel("Popup", root, new Color(0.98f, 0.96f, 0.9f, 0.97f), 0.8f).rectTransform;
                popupBox.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-520, 180), new Vector2(520, 330));
                popup = Label(popupBox, $"<b>{s.label}</b>\n{s.text}", 24, UIFactory.Hex("#1A1D24"), TextAnchor.MiddleLeft);
                popup.rectTransform.Fill(22);
                fx.Sfx("sfx_clue", 0.4f);
                if (visited.Add(s)) { found++; r.Add(s.effects); }
            }

            var autoAt = Time.unscaledTime + 0.4f; var autoN = AutoPlay ? Rng.Next(1, spotsIn.Count + 1) : 0;
            while (!finished && !Escape())
            {
                count.text = $"Found {found} / {spotsIn.Count}";
                var t = Time.unscaledTime;
                foreach (var (s, rt, ring) in rings)
                {
                    var seen = visited.Contains(s);
                    ring.color = seen ? new Color(0.3f, 0.9f, 0.6f, 0.35f) : new Color(0.31f, 0.71f, 0.91f, 0.35f + 0.3f * Mathf.Sin(t * 3 + s.x * 9));
                    ring.rectTransform.localScale = Vector3.one * (seen ? 0.8f : 0.9f + 0.15f * Mathf.Sin(t * 3 + s.x * 9));
                }
                if (AutoPlay && t > autoAt)
                {
                    if (found < autoN) Visit(spotsIn.First(s => !visited.Contains(s)));
                    else finished = true;
                    autoAt = t + 0.5f;
                }
                yield return null;
            }
            if (Escape()) skip = true;
            r.summary = $"{found}/{spotsIn.Count} spots";
            if (found == spotsIn.Count && found > 0) r.Add(d.reward);
        }

        // =====================================================================
        // 2. Inspect the loose pills: tap what a safe medicine should show
        // =====================================================================

        IEnumerator Pills(InteractionDef d, InteractionResult r)
        {
            Banner(d.title ?? "Look closer", d.intro ?? "What should a safe medicine show? Tap each item to check the pills in Alex's hand.");
            var card = Card("Pills", new Vector2(1100, 520), new Color(0.04f, 0.06f, 0.1f, 0.94f));
            var hand = UIFactory.RoundPanel("Hand", card, UIFactory.Hex("#C68E6A"), 3f).rectTransform;
            hand.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(40, 60), new Vector2(460, -60));
            var shadow = UIFactory.RoundPanel("Palm", hand, UIFactory.Hex("#B07A58"), 3f).rectTransform; shadow.Fill(40);
            var pos = new[] { new Vector2(-70, 40), new Vector2(60, 70), new Vector2(10, -60) };
            for (int i = 0; i < 3; i++)
            {
                var pill = UIFactory.RoundPanel("Pill", hand, new Color(0.97f, 0.97f, 0.95f), 2.4f).rectTransform;
                pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0.5f); pill.sizeDelta = new Vector2(96, 54);
                pill.anchoredPosition = pos[i]; pill.localRotation = Quaternion.Euler(0, 0, 20 - i * 35);
                UIFactory.Shadow(pill.GetComponent<Image>(), 3, 0.4f);
            }
            var col = UIFactory.Rect("List", card).Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(500, 40), new Vector2(-40, -40));
            UIFactory.VLayout(col.gameObject, 10, 0);
            var items = d.items.Count > 0 ? d.items.Select(i => i.label).ToList() : new List<string> { "Name of the medicine", "Strength / dose", "Expiry date", "Box and leaflet", "Pharmacy or prescription" };
            var checkedN = 0;
            var buttons = new List<Button>();
            for (int i = 0; i < items.Count; i++)
            {
                var k = i; Button b = null;
                b = UIFactory.Button("Item" + i, col, $"<b>{i + 1}.</b>  {items[i]}", () =>
                {
                    if (!b.interactable) return;
                    b.interactable = false; checkedN++;
                    b.GetComponent<Image>().color = UIFactory.Hex("#4A1F22");
                    b.GetComponentInChildren<Text>().text = $"<b>{items[k]}</b>   <color=#FF8A80>missing</color>";
                    fx.Sfx("sfx_clue", 0.35f);
                }, 26, null, TextAnchor.MiddleLeft, 64);
                buttons.Add(b);
            }
            var autoAt = Time.unscaledTime + 0.3f;
            while (checkedN < items.Count && !Escape())
            {
                for (int i = 0; i < items.Count && i < 9; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i)) buttons[i].onClick.Invoke();
                if (AutoPlay && Time.unscaledTime > autoAt) { buttons.First(b => b.interactable).onClick.Invoke(); autoAt = Time.unscaledTime + 0.15f; }
                yield return null;
            }
            if (Escape() && checkedN < items.Count) { skip = true; yield break; }
            r.Add("CLARITY", 4 * checkedN);
            r.Add(d.reward);
            r.summary = $"{checkedN}/{items.Count} checked";
            yield return Message(d.outro ?? "Nothing on them: no name, no dose, no date, no leaflet. Unknown pills can be fake, too strong or simply the wrong medicine.", P.Accent, 3.5f);
        }

        // =====================================================================
        // 3. App permissions: switch off what the app does not need
        // =====================================================================

        IEnumerator Permissions(InteractionDef d, InteractionResult r)
        {
            Banner(d.title ?? "Permissions", d.intro ?? "The app turned everything on. Switch off what it does not need, then press Continue.");
            var panel = UIFactory.Rect("Phone", root);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); panel.sizeDelta = new Vector2(560, 760); panel.anchoredPosition = new Vector2(0, -70);
            var content = Overlays.PhoneFrame(panel, "healthpal.app / permissions");
            var ink = UIFactory.Hex("#1A1D24");
            var h = Label(content, "HealthPal wants access to:", 26, ink); h.fontStyle = FontStyle.Bold;
            var on = new bool[d.items.Count];
            for (int i = 0; i < d.items.Count; i++)
            {
                var k = i; on[k] = true;
                Button b = null;
                b = UIFactory.Button("Perm" + i, content, "", () =>
                {
                    on[k] = !on[k];
                    Paint(b, d.items[k].label, on[k]);
                    fx.Sfx("sfx_click", 0.3f);
                }, 22, null, TextAnchor.MiddleLeft, 50);
                Paint(b, d.items[k].label, true);
            }
            var go = false;
            var cont = UIFactory.Button("Continue", root, "Continue", () => go = true, 28, UIFactory.Hex("#2F6FEB"), TextAnchor.MiddleCenter, 64);
            cont.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
            var crt = (RectTransform)cont.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0); crt.sizeDelta = new Vector2(360, 64); crt.anchoredPosition = new Vector2(420, 120);
            var autoAt = Time.unscaledTime + 0.5f;
            while (!go && !Escape())
            {
                if (AutoPlay && Time.unscaledTime > autoAt)
                {
                    for (int i = 0; i < on.Length; i++) on[i] = d.items[i].needed || Rng.NextDouble() < 0.3;
                    go = true;
                }
                yield return null;
            }
            if (!go) { skip = true; yield break; }
            var extra = 0; var neededOff = 0;
            for (int i = 0; i < on.Length; i++)
            {
                if (!d.items[i].needed && !on[i]) r.Add("CLARITY", 4);
                if (!d.items[i].needed && on[i]) extra++;
                if (d.items[i].needed && !on[i]) neededOff++;
            }
            if (extra == 0) r.Add(d.reward);
            r.summary = $"extra={extra} neededOff={neededOff}";
            var msg = extra == 0 ? "Good: only what a video call needs. Your ID, contacts and full records stay with you."
                    : $"{extra} permission(s) the app does not need are still on. Data you share cannot be taken back.";
            if (neededOff > 0) msg += "\nWithout camera and microphone the doctor cannot see or hear you.";
            yield return Message(msg, extra == 0 ? P.Good : P.Warn, 3.5f);
        }

        static void Paint(Button b, string label, bool on)
        {
            b.GetComponent<Image>().color = on ? UIFactory.Hex("#DCE7FF") : UIFactory.Hex("#E6E9F0");
            b.GetComponentInChildren<Text>().text = $"<color=#1A1D24>{label}</color>\n<size=18><color={(on ? "#2F6FEB" : "#8A90A0")}>{(on ? "● ALLOWED" : "○ off")}</color></size>";
        }

        // =====================================================================
        // 4. Hold still while the cuff inflates
        // =====================================================================

        IEnumerator Steady(InteractionDef d, InteractionResult r)
        {
            Banner(d.title ?? "Hold still", d.intro ?? "Sit, arm at heart level, don't talk. Keep the pointer inside the circle while the cuff inflates (or hold Space).");
            var card = Card("Cuff", new Vector2(520, 520), new Color(0.04f, 0.06f, 0.1f, 0.9f));
            var zone = UIFactory.Panel("Zone", card, new Color(0.3f, 0.9f, 0.6f, 0.25f));
            zone.sprite = UIFactory.Radial(true, 0, 0.6f);
            zone.rectTransform.anchorMin = zone.rectTransform.anchorMax = new Vector2(0.5f, 0.55f); zone.rectTransform.sizeDelta = new Vector2(230, 230);
            var gauge = Label(card, "0", 80, Color.white, TextAnchor.MiddleCenter, true);
            gauge.rectTransform.Place(new Vector2(0, 0.4f), new Vector2(1, 0.7f));
            var barBg = UIFactory.RoundPanel("Bar", card, new Color(1, 1, 1, 0.12f), 0.4f).rectTransform;
            barBg.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 40), new Vector2(-40, 64));
            var fill = UIFactory.Panel("Fill", barBg, P.Good); fill.rectTransform.Fill(3);
            fill.sprite = UIFactory.Rounded; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 0;
            const float need = 4f, limit = 10f;
            float still = 0, t0 = Time.unscaledTime;
            while (still < need && Time.unscaledTime - t0 < limit && !Escape())
            {
                var inside = RectTransformUtility.RectangleContainsScreenPoint(zone.rectTransform, Input.mousePosition, null) || Input.GetKey(KeyCode.Space) || AutoPlay;
                if (inside) still += Time.unscaledDeltaTime;
                zone.color = inside ? new Color(0.3f, 0.9f, 0.6f, 0.4f) : new Color(1, 0.4f, 0.3f, 0.4f);
                fill.fillAmount = still / need;
                gauge.text = Mathf.RoundToInt(Mathf.Lerp(0, 220, still / need)).ToString();
                if (AutoPlay) still += Time.unscaledDeltaTime * 3;
                yield return null;
            }
            if (Escape() && still < need) { skip = true; yield break; }
            var ok = still >= need;
            if (ok) r.Add(d.reward);
            r.summary = ok ? "steady" : "moved";
            fx.Sfx("sfx_clue", 0.4f);
            yield return Message(ok ? (d.outro ?? "Beep. A clean reading.") : "You moved too much. The reading is rough, but it is still very high.", ok ? P.Good : P.Warn, 2.2f);
        }

        // =====================================================================
        // 5. Dial 118, answer the operator, breathe while you wait
        // =====================================================================

        IEnumerator Dial(InteractionDef d, InteractionResult r)
        {
            var banner = Banner(d.title ?? "Call 118", d.intro ?? "Dial 1 1 8 on the keypad (mouse or number keys).");
            var panel = UIFactory.Rect("Phone", root);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f); panel.sizeDelta = new Vector2(460, 680); panel.anchoredPosition = new Vector2(0, -40);
            var body = UIFactory.RoundPanel("Body", panel, UIFactory.Hex("#050507"), 2.2f); body.rectTransform.Fill();
            var screen = UIFactory.RoundPanel("Screen", body.transform, UIFactory.Hex("#101318"), 1.6f).rectTransform; screen.Fill(14);
            Overlays.StatusBar(screen, new Color(0.85f, 0.88f, 0.92f));
            var display = Label(screen, "", 64, Color.white, TextAnchor.MiddleCenter, true);
            display.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -150), new Vector2(-20, -50));
            var grid = UIFactory.Rect("Keys", screen).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 30), new Vector2(-40, 470));
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(104, 90); gl.spacing = new Vector2(16, 14); gl.childAlignment = TextAnchor.MiddleCenter;
            var typed = "";
            foreach (var k in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "", "0", "⌫" })
            {
                var key = k;
                if (k == "") { UIFactory.Rect("Gap", grid); continue; }
                var b = UIFactory.Button("Key" + k, grid, k, () =>
                {
                    if (key == "⌫") { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); }
                    else if (typed.Length < 6) typed += key;
                    fx.Sfx("sfx_click", 0.25f);
                }, 40, UIFactory.Hex("#262B35"), TextAnchor.MiddleCenter, 80);
                b.GetComponentInChildren<Text>().font = UIFactory.TitleFont;
            }
            var t0 = Time.unscaledTime;
            var autoAt = t0 + 0.3f;
            while (typed != "118" && !Escape())
            {
                for (int i = 0; i <= 9; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha0 + i) || Input.GetKeyDown(KeyCode.Keypad0 + i)) { if (typed.Length < 6) typed += i; fx.Sfx("sfx_click", 0.25f); }
                if (Input.GetKeyDown(KeyCode.Backspace) && typed.Length > 0) typed = typed.Substring(0, typed.Length - 1);
                if (typed.Length >= 3 && typed != "118") { typed = ""; fx.Shake(6, 0.2f); }
                if (AutoPlay && Time.unscaledTime > autoAt) { typed += "118"[typed.Length]; autoAt = Time.unscaledTime + 0.15f; }
                display.text = typed;
                yield return null;
            }
            if (typed != "118") { skip = true; yield break; }
            var dialSeconds = Time.unscaledTime - t0;
            display.text = "118";
            fx.Sfx("sfx_phone_ring", 0.5f);
            Destroy(grid.gameObject);
            var status = Label(screen, "Calling…", 30, new Color(0.6f, 0.9f, 0.8f), TextAnchor.MiddleCenter);
            status.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 0.7f));
            yield return new WaitForSecondsRealtime(AutoPlay ? 0.3f : 1.6f);
            status.text = "Connected  00:04";

            // Operator questions, against the clock
            var correct = 0;
            foreach (var q in d.questions)
            {
                banner.GetComponentsInChildren<Text>()[1].text = "The operator needs clear answers. You have a few seconds.";
                var box = UIFactory.RoundPanel("Q", root, new Color(0.02f, 0.03f, 0.06f, 0.94f), 0.8f).rectTransform;
                box.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-600, 40), new Vector2(600, 330));
                UIFactory.VLayout(box.gameObject, 10, 22);
                var qt = Label(box, "<b>Operator:</b> " + q.q, 28, P.Text);
                var timerBg = UIFactory.Panel("Timer", box, new Color(1, 1, 1, 0.12f)); UIFactory.Size(timerBg.gameObject, 10);
                var tf = UIFactory.Panel("Fill", timerBg.transform, P.Danger); tf.rectTransform.Fill();
                tf.sprite = UIFactory.Rounded; tf.type = Image.Type.Filled; tf.fillMethod = Image.FillMethod.Horizontal;
                var order = Enumerable.Range(0, q.options.Count).OrderBy(_ => Rng.Next()).ToList();
                var opts = order.Select(i => q.options[i]).ToList();
                var answer = order.IndexOf(q.answer);
                var pick = -1;
                for (int i = 0; i < opts.Count; i++) { var k = i; UIFactory.Button("A" + i, box, $"<b>{i + 1}.</b>  {opts[i]}", () => pick = k, 26, null, TextAnchor.MiddleLeft, 58); }
                float limit = 9f, start = Time.unscaledTime;
                while (pick < 0 && Time.unscaledTime - start < limit && !Escape())
                {
                    for (int i = 0; i < opts.Count && i < 9; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i)) pick = i;
                    if (AutoPlay && Time.unscaledTime - start > 0.3f) pick = Rng.NextDouble() < 0.75 ? answer : (answer + 1) % opts.Count;
                    tf.fillAmount = 1 - (Time.unscaledTime - start) / limit;
                    yield return null;
                }
                Destroy(box.gameObject);
                if (Escape()) { skip = true; yield break; }
                var right = pick == answer;
                if (right) correct++;
                yield return Message(right ? "Clear. The operator types fast." : pick < 0 ? "Silence. The operator has to ask again." : "Too vague. The operator asks again, precious seconds lost.", right ? P.Good : P.Warn, 1.6f);
            }

            // Breathe slowly while the ambulance comes
            banner.GetComponentsInChildren<Text>()[0].text = "WHILE YOU WAIT";
            banner.GetComponentsInChildren<Text>()[1].text = "Hold Space (or the mouse button) while the circle grows, let go while it shrinks. Slow breathing helps you think clearly; it does not treat the blood pressure.";
            Destroy(panel.gameObject);
            var circle = UIFactory.Panel("Breath", root, new Color(0.4f, 0.8f, 1f, 0.5f));
            circle.sprite = UIFactory.Radial(true, 0, 0.5f);
            circle.rectTransform.anchorMin = circle.rectTransform.anchorMax = new Vector2(0.5f, 0.55f);
            var word = Label(root, "", 40, Color.white, TextAnchor.MiddleCenter, true);
            word.rectTransform.anchorMin = word.rectTransform.anchorMax = new Vector2(0.5f, 0.55f); word.rectTransform.sizeDelta = new Vector2(400, 80);
            const float cycle = 8f, cycles = 2f;
            float inSync = 0, total = 0, b0 = Time.unscaledTime;
            while (Time.unscaledTime - b0 < cycle * cycles && !Escape())
            {
                var ph = ((Time.unscaledTime - b0) % cycle) / cycle;
                var growing = ph < 0.5f;
                var size = Mathf.Lerp(180, 460, growing ? Mathf.SmoothStep(0, 1, ph * 2) : Mathf.SmoothStep(1, 0, (ph - 0.5f) * 2));
                circle.rectTransform.sizeDelta = new Vector2(size, size);
                word.text = growing ? "BREATHE IN" : "BREATHE OUT";
                var holding = Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0) || (AutoPlay && growing);
                total += Time.unscaledDeltaTime;
                if (holding == growing) inSync += Time.unscaledDeltaTime;
                circle.color = holding == growing ? new Color(0.4f, 0.9f, 0.8f, 0.55f) : new Color(1f, 0.5f, 0.4f, 0.45f);
                if (AutoPlay && Time.unscaledTime - b0 > 1.5f) break;
                yield return null;
            }
            var calm = total > 0 ? inSync / total : 0;
            r.Add("CLARITY", 5 * correct);
            if (correct == d.questions.Count && dialSeconds < 12f) r.Add(d.reward);
            r.summary = $"dial={dialSeconds:0.0}s answers={correct}/{d.questions.Count} calm={calm:0.00}";
            yield return Message(correct == d.questions.Count ? "Help is on the way. You gave the operator exactly what they needed." : "Help is on the way. Next time: say where you are and what is wrong, in one breath.", P.Good, 2.6f);
        }
    }
}
