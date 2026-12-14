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
    /// Your phone (P): browser with searches and pages (Source Check), calls (118, 116117, Mum, the surgery),
    /// messages, the HealthPal app, the official health record and the map. Every app costs battery; at 0% it is
    /// dead until you borrow Marco's charger. The clock keeps running while you scroll.
    /// </summary>
    public class PhoneUI : MonoBehaviour
    {
        HubDirector D;
        GameController Gc => D.Gc;
        HubLayer L => D.L;
        static bool Auto => HubUI.AutoPlay;
        static System.Random R => HubUI.Rng;
        public string AutoIntent;

        RectTransform root, body;
        Text status, header;
        bool back, close;
        int autoSteps;
        readonly HashSet<string> checkedPages = new HashSet<string>();
        readonly Dictionary<string, int> threadPos = new Dictionary<string, int>();
        bool sourceRewarded, healthPalDone, fseDone;

        public void Init(HubDirector d) { D = d; }

        // =====================================================================

        void Build()
        {
            Kill();
            root = UIFactory.RoundPanel("Phone", D.Ui.Overlay, UIFactory.Hex("#05070B"), 2.2f).rectTransform;
            root.anchorMin = root.anchorMax = new Vector2(0.8f, 0.5f); root.sizeDelta = new Vector2(540, 1000); root.anchoredPosition = new Vector2(0, -10);
            UIFactory.Shadow(root.GetComponent<Image>(), 14, 0.7f);
            var scr = UIFactory.RoundPanel("Screen", root, UIFactory.Hex("#0E1522"), 1.6f).rectTransform.Fill(16);
            status = UIFactory.Label("Status", scr, "", 20, P.Muted, TextAnchor.UpperLeft, FontStyle.Bold);
            status.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(22, -40), new Vector2(-22, -10));
            header = UIFactory.Label("Header", scr, "", 38, P.Text, TextAnchor.UpperLeft);
            header.font = UIFactory.TitleFont;
            header.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(22, -92), new Vector2(-22, -40));
            var sv = UIFactory.Scroll("Scroll", scr, out _, 14, 10);
            ((RectTransform)sv.parent.parent).Place(Vector2.zero, Vector2.one, new Vector2(4, 84), new Vector2(-4, -96));
            body = sv;
            var bar = UIFactory.Rect("Bar", scr).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 12), new Vector2(-14, 76));
            UIFactory.HLayout(bar.gameObject, 10, 0);
            UIFactory.Button("Back", bar, "Back", () => back = true, 22, P.Button, TextAnchor.MiddleCenter, 60);
            UIFactory.Button("Close", bar, "Close  (P)", () => close = true, 22, P.Button, TextAnchor.MiddleCenter, 60);
        }

        void Kill() { if (root) Destroy(root.gameObject); root = null; }

        void Status()
        {
            if (!status) return;
            status.text = $"{D.TimeText(D.Clock)}        {Mathf.CeilToInt(D.Battery)}%{(D.Charging ? " charging" : "")}" + (D.Battery <= 5 ? "  <color=#E5534B>LOW</color>" : "");
        }

        void Screen(string title)
        {
            UIFactory.Clear(body);
            header.text = title;
            back = close = false;
        }

        Button Row(string label, string icon, Action onClick, Color? bg = null, int size = 24)
        {
            var b = UIFactory.Button("Row", body, (icon != null ? "      " : "") + label, () => onClick(), size, bg ?? UIFactory.Hex("#182234"), TextAnchor.MiddleLeft, 64);
            if (icon != null)
            {
                var ic = UIFactory.IconImage("Ic", b.transform, icon, P.Accent, 28);
                ic.GetComponent<LayoutElement>().ignoreLayout = true;
                ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0, 0.5f); ic.rectTransform.anchoredPosition = new Vector2(34, 0);
            }
            return b;
        }

        Text Para(string text, int size = 22, Color? c = null, FontStyle st = FontStyle.Normal) => UIFactory.Label("P", body, text, size, c ?? P.Text, TextAnchor.UpperLeft, st);

        /// <summary>Waits for one of the rows (index), Back (-1) or Close (-2).</summary>
        IEnumerator Pick(int count, Action<int> result, Func<int> auto = null)
        {
            var picked = int.MinValue;
            pickSink = i => picked = i;
            var t0 = Time.unscaledTime;
            yield return null;
            while (picked == int.MinValue)
            {
                Status();
                if (back) picked = -1;
                if (close || (!Auto && (Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.Escape)))) picked = -2;
                if (Auto && Time.unscaledTime - t0 > 0.9f) picked = auto != null ? auto() : (count > 0 && R.NextDouble() < 0.75 ? R.Next(count) : -1);
                if (D.EndNode != null) picked = -2;
                yield return null;
            }
            result(picked);
        }
        Action<int> pickSink;
        void Sink(int i) => pickSink?.Invoke(i);

        // =====================================================================

        public IEnumerator Open()
        {
            D.Player.Frozen = true; D.Player.Target = null;
            D.Ui.SetPrompt(null);
            Gc.SceneFx.Sfx("sfx_click", 0.4f);
            Build();
            autoSteps = 0;
            D.Gc.HubLog("phone", "open", $"{Mathf.CeilToInt(D.Battery)}%");
            if (D.Battery <= 0)
            {
                Screen("");
                Para("\n\n\nThe screen stays black.\n\nBattery empty.", 30, P.Muted);
                Para("Marco at the counter has a charger.", 22, P.Accent);
                yield return Pick(0, _ => { }, () => -2);
                Kill();
                yield break;
            }
            var app = "home";
            if (Auto && AutoIntent == "call118") { AutoIntent = null; app = "calls118"; }
            while (app != "close" && D.EndNode == null)
            {
                if (Auto && ++autoSteps > 5) break;
                string next = "home";
                switch (app)
                {
                    case "home": yield return Home(a => next = a); break;
                    case "browser": yield return Browser(a => next = a); break;
                    case "calls": yield return Calls(a => next = a, null); break;
                    case "calls118": yield return Calls(a => next = a, "118"); break;
                    case "messages": yield return Messages(a => next = a); break;
                    case "healthpal": yield return HealthPal(a => next = a); break;
                    case "record": yield return Record(a => next = a); break;
                    case "map": yield return Map(a => next = a); break;
                }
                if (!root) Build();
                if (D.Battery <= 0 && next != "close")
                {
                    Screen("");
                    Para("\n\n\nBattery empty. The screen goes black.", 30, P.Danger);
                    D.Gc.HubLog("phone", "dead", "");
                    yield return Pick(0, _ => { }, () => -2);
                    next = "close";
                }
                app = next;
            }
            Kill();
        }

        IEnumerator Home(Action<string> next)
        {
            Screen("PHONE");
            var apps = new[] { ("Browser", "globe", "browser"), ("Phone", "phone", "calls"), ("Messages", "message-circle", "messages"), ("HealthPal", "activity", "healthpal"), ("Health record (official)", "shield-check", "record"), ("Map", "car", "map") };
            for (int i = 0; i < apps.Length; i++) { var k = i; Row(apps[i].Item1, apps[i].Item2, () => Sink(k)); }
            D.SnapOnce("phone_home");
            var pick = 0;
            yield return Pick(apps.Length, i => pick = i);
            if (pick < 0) { next("close"); yield break; }
            if (!D.Drain("app")) { next("home"); yield break; }
            next(apps[pick].Item3);
        }

        // --- browser ---

        IEnumerator Browser(Action<string> next)
        {
            while (true)
            {
                Screen("BROWSER");
                Para("Search", 20, P.Muted);
                var qs = L.phone.searches;
                for (int i = 0; i < qs.Count; i++) { var k = i; Row(qs[i].q, "search", () => Sink(k)); }
                var done = L.phone.sourceCheck.pages.Count(checkedPages.Contains);
                Para($"Source Check: {done} of {L.phone.sourceCheck.pages.Count} pages checked", 20, done == L.phone.sourceCheck.pages.Count ? P.Good : P.Accent);
                var pick = 0;
                yield return Pick(qs.Count, i => pick = i);
                if (pick == -2) { next("close"); yield break; }
                if (pick < 0) { next("home"); yield break; }
                var search = qs[pick];
                // results
                Screen("RESULTS");
                Para($"\"{search.q}\"", 22, P.Muted, FontStyle.Italic);
                var pages = search.results.Select(id => L.phone.pages.FirstOrDefault(p => p.id == id)).Where(p => p != null).ToList();
                for (int i = 0; i < pages.Count; i++)
                {
                    var k = i; var pg = pages[i];
                    var tag = L.phone.sourceCheck.pages.Contains(pg.id) ? (checkedPages.Contains(pg.id) ? "  <color=#4CC38A>(checked)</color>" : "  <color=#4FB6E8>(Source Check)</color>") : "";
                    Row($"<b>{pg.title}</b>\n<size=17><color=#7FA7FF>{pg.url}</color></size>{tag}", null, () => Sink(k), null, 21);
                }
                var rp = 0;
                yield return Pick(pages.Count, i => rp = i);
                if (rp == -2) { next("close"); yield break; }
                if (rp < 0) continue;
                if (!D.Drain("page")) { next("home"); yield break; }
                yield return Page(pages[rp], a => { });
                if (D.EndNode != null) { next("close"); yield break; }
            }
        }

        IEnumerator Page(PageDef pg, Action<string> next)
        {
            Gc.ApplyEffects(null, pg.visitFlags, null, pg.id);
            Gc.HubLog(pg.id, "page", pg.url);
            var sc = L.phone.sourceCheck;
            if (sc.pages.Contains(pg.id) && !checkedPages.Contains(pg.id))
            {
                // the page opens as a Source Check; the phone steps aside
                Kill();
                checkedPages.Add(pg.id);
                D.ClockPaused = true;
                yield return D.Games.SourceCheck(pg, checkedPages.Count(sc.pages.Contains), sc.pages.Count, (h, m) => { });
                D.ClockPaused = false;
                if (!sourceRewarded && sc.pages.All(checkedPages.Contains))
                {
                    sourceRewarded = true;
                    Gc.ApplyEffects(sc.reward, null, "Source Check: all three pages", "source");
                }
                Build();
            }
            Screen(pg.kind == "official" ? "OFFICIAL SITE" : pg.kind == "video" ? "VIDEO" : "PAGE");
            Para(pg.url, 18, UIFactory.Hex("#7FA7FF"));
            foreach (var b in pg.blocks)
                Para(b.style == "h1" ? $"<b>{b.text}</b>" : b.style == "meta" ? $"<color=#9AA4B5>{b.text}</color>" : b.text, b.style == "h1" ? 26 : b.style == "meta" ? 18 : 22);
            D.SnapOnce("phone_page_" + pg.id);
            yield return Pick(0, _ => { }, () => -1);
        }

        // --- calls and messages ---

        IEnumerator Calls(Action<string> next, string autoDial)
        {
            Screen("PHONE");
            var cs = L.phone.contacts;
            for (int i = 0; i < cs.Count; i++) { var k = i; Row(cs[i].label, cs[i].action == "dial118" ? "siren" : cs[i].action == "chat" ? "message-circle" : "phone-call", () => Sink(k), cs[i].action == "dial118" ? UIFactory.Hex("#4A1E1E") : (Color?)null); }
            var pick = 0;
            var auto = autoDial != null ? cs.FindIndex(c => c.id == autoDial) : -9;
            yield return Pick(cs.Count, i => pick = i, auto >= 0 ? (Func<int>)(() => auto) : null);
            if (pick == -2) { next("close"); yield break; }
            if (pick < 0) { next("home"); yield break; }
            var c = cs[pick];
            switch (c.action)
            {
                case "dial118":
                    if (Gc.State.flags.Contains("HUB_DIALLED")) { Gc.HubToast("You already called 118. They're on their way."); next("calls"); yield break; }
                    Kill();
                    yield return D.Dial118();
                    next("close");
                    yield break;
                case "node":
                    if (D.Played(c.node)) { Gc.HubToast("You already called them."); next("calls"); yield break; }
                    if (!D.Drain("call")) { next("home"); yield break; }
                    Kill();
                    yield return D.PlayNode(c.node);
                    next("close");
                    yield break;
                case "chat":
                    yield return Thread(c.thread, c.label);
                    next("calls");
                    yield break;
            }
            next("home");
        }

        IEnumerator Messages(Action<string> next)
        {
            Screen("MESSAGES");
            var keys = L.phone.threads.Keys.ToList();
            for (int i = 0; i < keys.Count; i++) { var k = i; var first = L.phone.threads[keys[i]].FirstOrDefault(); Row($"<b>{first?.from ?? keys[i]}</b>\n<size=18><color=#9AA4B5>{first?.text}</color></size>", "message-circle", () => Sink(k), null, 22); }
            var pick = 0;
            yield return Pick(keys.Count, i => pick = i);
            if (pick == -2) { next("close"); yield break; }
            if (pick < 0) { next("home"); yield break; }
            yield return Thread(keys[pick], keys[pick]);
            next("messages");
        }

        /// <summary>A chat: their lines as bubbles, your replies as buttons.</summary>
        IEnumerator Thread(string id, string title)
        {
            if (!L.phone.threads.TryGetValue(id, out var lines)) yield break;
            if (!threadPos.TryGetValue(id, out var pos)) pos = 0;
            while (true)
            {
                Screen(title.ToUpperInvariant());
                for (int i = 0; i < Mathf.Min(pos + 1, lines.Count); i++)
                {
                    var l = lines[i];
                    if (l.options != null && l.options.Count > 0) { if (i < pos) Para($"<color=#7FA7FF>You:</color> {(chosen.TryGetValue(id + i, out var ch) ? ch : "...")}", 22); continue; }
                    var bub = UIFactory.RoundPanel("Bubble", body, l.from == "you" ? UIFactory.Hex("#24406A") : UIFactory.Hex("#222B3A"), 0.8f);
                    UIFactory.VLayout(bub.gameObject, 0, 14);
                    UIFactory.Label("T", bub.transform, $"<b>{l.from}</b>\n{l.text}", 22, P.Text);
                }
                var cur = pos < lines.Count ? lines[pos] : null;
                if (cur != null && cur.options != null && cur.options.Count > 0)
                {
                    for (int i = 0; i < cur.options.Count; i++) { var k = i; Row(cur.options[i], null, () => Sink(k), UIFactory.Hex("#24406A"), 22); }
                    var pick = 0;
                    yield return Pick(cur.options.Count, i => pick = i, () => R.Next(cur.options.Count));
                    if (pick < 0) { threadPos[id] = pos; yield break; }
                    chosen[id + pos] = cur.options[pick];
                    D.Gc.HubLog("phone", "chat:" + id, cur.options[pick]);
                    if (!D.Drain("app")) yield break;
                    pos++;
                    continue;
                }
                if (cur != null && pos < lines.Count - 1) { pos++; continue; }
                threadPos[id] = Mathf.Min(pos, lines.Count - 1);
                if (id == "mum" || id == "doctor") Gc.ApplyEffects(null, new[] { "HUB_KNOWS_118" }, null, "phone");
                D.SnapOnce("phone_chat_" + id);
                var b = 0;
                yield return Pick(0, i => b = i, () => -1);
                yield break;
            }
        }
        readonly Dictionary<string, string> chosen = new Dictionary<string, string>();

        /// <summary>An incoming call (Mum): answer, and she talks you through it, or decline.</summary>
        public IEnumerator Incoming(IncomingDef inc)
        {
            D.Player.Frozen = true; D.Player.Target = null;
            Gc.SceneFx.Sfx("sfx_phone_buzz", 0.4f);
            Gc.SceneFx.Sfx("sfx_phone_ring", 0.6f);
            Build();
            Screen("");
            Para($"\n\n<size=40><b>{inc.from}</b></size>\n{inc.text}", 26, P.Text);
            Row("Answer", "phone-call", () => Sink(0), UIFactory.Hex("#1F4A33"));
            Row("Decline", "circle-x", () => Sink(1), UIFactory.Hex("#4A1E1E"));
            D.SnapOnce("phone_incoming");
            var pick = 0;
            yield return Pick(2, i => pick = i, () => R.NextDouble() < 0.75 ? 0 : 1);
            Kill();
            D.Gc.HubLog("phone", "incoming:" + inc.from, pick == 0 ? "answered" : "declined");
            if (pick != 0) { Gc.HubToast($"{inc.from}: \"Call me back!\""); yield break; }
            if (!D.Drain("call")) yield break;
            if (!L.phone.threads.TryGetValue(inc.thread ?? "", out var lines)) yield break;
            D.Ui.ShowHud(false);
            var speaker = (inc.from ?? "MUM").ToUpperInvariant();
            foreach (var l in lines)
            {
                if (l.options != null && l.options.Count > 0)
                {
                    var p = -2;
                    yield return D.Ui.Menu("You", null, l.options.Select(o => new HubUI.Item { label = o }).ToList(), i => p = i, false);
                    if (p >= 0) { chosen[inc.thread + lines.IndexOf(l)] = l.options[p]; yield return Gc.Say("NARRATOR", null, $"You: \"{l.options[p]}\""); }
                    continue;
                }
                if (l.from == "you") continue;
                yield return Gc.Say(speaker, "worried", l.text, $"hub_call_{inc.thread}_{lines.IndexOf(l)}");
            }
            threadPos[inc.thread] = lines.Count - 1;
            Gc.ApplyEffects(null, new[] { "HUB_KNOWS_118", "HUB_MUM_CALLED" }, null, "phone");
            Gc.EndSay();
            D.Ui.ShowHud(true);
        }

        // --- apps ---

        IEnumerator HealthPal(Action<string> next)
        {
            Screen("HEALTHPAL");
            if (healthPalDone || Gc.State.flags.Contains("HUB_HEALTHPAL_DONE"))
            {
                Para("\"Your consultation is being prepared.\"\n\nNobody calls.", 24, P.Muted, FontStyle.Italic);
                var x = 0; yield return Pick(0, i => x = i, () => -1);
                next(x == -2 ? "close" : "home"); yield break;
            }
            Para("<b>See a doctor in 5 minutes.</b>\n4.9 stars  -  1M+ downloads  -  sponsored", 24);
            Para("Sofia swears by it.", 20, P.Muted, FontStyle.Italic);
            Row("Start a video visit", "activity", () => Sink(0), UIFactory.Hex("#3A2E5A"));
            var pick = 0;
            yield return Pick(1, i => pick = i);
            if (pick < 0) { next(pick == -2 ? "close" : "home"); yield break; }
            Kill();
            healthPalDone = true;
            D.ClockPaused = true;
            var shared = false; var paid = false;
            yield return D.Games.HealthPal(true, (s, p) => { shared = s; paid = p; });
            D.ClockPaused = false;
            var flags = new List<string> { "HUB_HEALTHPAL_DONE" };
            if (shared) flags.Add("DATA_SHARED");
            if (paid) flags.Add("PAID_SCAM");
            Gc.ApplyEffects(null, flags, null, "healthpal");
            D.Drain("game");
            next("home");
        }

        IEnumerator Record(Action<string> next)
        {
            Screen("HEALTH RECORD");
            Para("Regional electronic health record (FSE). Official app, login with your digital ID.", 22, P.Muted);
            if (fseDone) Para("Shared with the emergency services.", 24, P.Good);
            else Row("Share my record with the ambulance crew", "shield-check", () => Sink(0), UIFactory.Hex("#1F3346"));
            Row("Medication list", "pill", () => Sink(1));
            var pick = 0;
            yield return Pick(fseDone ? 0 : 2, i => pick = i, () => fseDone ? -1 : R.Next(2));
            if (pick < 0) { next(pick == -2 ? "close" : "home"); yield break; }
            if (pick == 1 || fseDone)
            {
                Screen("MEDICATIONS");
                Para("<b>Amlodipine 5 mg</b>, one tablet a day (Dr Bianchi, 2025).\nLast collected from the pharmacy: 9 weeks ago.", 24);
                Gc.ApplyEffects(null, new[] { "HUB_KNOWS_MED" }, null, "record");
                var y = 0; yield return Pick(0, i => y = i, () => -1);
                next(y == -2 ? "close" : "record"); yield break;
            }
            Kill();
            fseDone = true;
            D.ClockPaused = true;
            yield return D.Games.Fse(ok => { });
            D.ClockPaused = false;
            D.Drain("game");
            next("home");
        }

        IEnumerator Map(Action<string> next)
        {
            Screen("MAP");
            var knows = Gc.State.flags.Contains("HUB_KNOWS_LOCATION");
            Para(knows ? "<b>You are here:</b> Da Rosa service station, A1 motorway, exit 24." : "<b>You are here:</b> locating...", 24);
            Row(knows ? "Location shared" : "Find my location (GPS)", "signal", () => Sink(0));
            var dests = L.drive.destinations;
            for (int i = 0; i < dests.Count; i++)
            {
                var k = i; var d = dests[i];
                var extra = d.id == "pharmacy" ? (Gc.State.flags.Contains("HUB_KNOWS_PHARMACY") ? "  open all night" : "  on duty?") : "";
                Row($"{d.label}\n<size=18><color=#9AA4B5>{d.km} km{extra}</color></size>", "car", () => Sink(k + 1), null, 22);
            }
            Para("Driving with blurred vision is dangerous. The map can't tell you that.", 18, P.Muted, FontStyle.Italic);
            D.SnapOnce("phone_map");
            var pick = 0;
            yield return Pick(dests.Count + 1, i => pick = i);
            if (pick < 0) { next(pick == -2 ? "close" : "home"); yield break; }
            if (pick == 0)
            {
                if (D.Drain("app")) { Gc.ApplyEffects(new Dictionary<string, int> { { "CLARITY", knows ? 0 : 2 } }, new[] { "HUB_KNOWS_LOCATION" }, knows ? null : "Located: A1, exit 24", "map"); }
                next("map"); yield break;
            }
            var dest = dests[pick - 1];
            if (dest.id == "pharmacy") Gc.ApplyEffects(null, new[] { "HUB_KNOWS_PHARMACY" }, null, "map");
            D.Gc.HubToast($"Route to {dest.label} saved. Your car is by pump 2.");
            D.Gc.HubLog("map", "route", dest.id);
            PlannedDestination = dest.id;
            next("close");
        }

        public string PlannedDestination;
    }
}
