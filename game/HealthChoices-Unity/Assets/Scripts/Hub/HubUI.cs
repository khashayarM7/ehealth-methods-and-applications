using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Hub
{
    /// <summary>
    /// Screen-space UI of the open world: clock and symptom HUD, location, battery, interaction prompt, name tags and
    /// speech bubbles that follow people, the choice menu, and a short narration card.
    /// </summary>
    public class HubUI : MonoBehaviour
    {
        public static bool AutoPlay;
        public static System.Random Rng = new System.Random();
        public RectTransform Root { get; private set; }
        public RectTransform Overlay { get; private set; }   // for panels above the HUD (menus, phone, games)
        Canvas canvas, topCanvas;
        Text clockText, stageText, objectiveText, locationText, batteryText, promptText, hintText, etaText;
        RectTransform prompt, hud, menuRoot, battery;
        Image batteryFill, stageDot;
        readonly Dictionary<Transform, (RectTransform tag, Text name, RectTransform bubble, Text say)> tags = new Dictionary<Transform, (RectTransform, Text, RectTransform, Text)>();
        Camera cam;
        public Action PhoneClicked, PromptClicked;

        /// <summary>The live hub HUD (for the top bar's quest button).</summary>
        public static HubUI Current;
        public static bool Live => Current != null && Current.Root != null && Current.Root.gameObject.activeInHierarchy;

        public void Build(Camera c)
        {
            cam = c;
            Current = this;
            QuestRows = -1;
            canvas = UIFactory.CreateCanvas("HubCanvas", 1);
            canvas.transform.SetParent(transform, false);
            Root = (RectTransform)canvas.transform;
            topCanvas = UIFactory.CreateCanvas("HubTop", 6);
            topCanvas.transform.SetParent(transform, false);
            Overlay = UIFactory.Rect("Overlay", topCanvas.transform).Fill();

            // Clock + symptom (top centre)
            hud = UIFactory.RoundPanel("Clock", Root, new Color(0.02f, 0.03f, 0.06f, 0.74f)).rectTransform;
            hud.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-260, -136), new Vector2(260, -32));
            clockText = UIFactory.Label("Time", hud, "23:48", 52, P.Text, TextAnchor.UpperLeft);
            clockText.font = UIFactory.TitleFont; clockText.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(24, 8), new Vector2(170, -6));
            stageDot = UIFactory.Panel("Dot", hud, P.Accent); stageDot.sprite = UIFactory.Radial(true, 0, 0.6f);
            stageDot.rectTransform.anchorMin = stageDot.rectTransform.anchorMax = new Vector2(0, 1); stageDot.rectTransform.sizeDelta = new Vector2(22, 22); stageDot.rectTransform.anchoredPosition = new Vector2(186, -36);
            stageText = UIFactory.Label("Stage", hud, "", 24, P.Accent, TextAnchor.UpperLeft, FontStyle.Bold);
            stageText.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(204, 40), new Vector2(-16, -20));
            etaText = UIFactory.Label("Eta", hud, "", 20, P.Good, TextAnchor.LowerLeft, FontStyle.Bold);
            etaText.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(204, 12), new Vector2(-16, -60));
            objectiveText = UIFactory.Shadow(UIFactory.Label("Objective", Root, "", 22, new Color(1, 1, 1, 0.85f), TextAnchor.UpperCenter, FontStyle.Italic), 2, 0.9f);
            objectiveText.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-280, -214), new Vector2(280, -152)); // clear of the top bars at both sides

            // Location (bottom left) and controls
            locationText = UIFactory.Shadow(UIFactory.Label("Location", Root, "", 40, P.Text, TextAnchor.LowerLeft), 3, 0.9f);
            locationText.font = UIFactory.TitleFont;
            locationText.rectTransform.Place(new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(32, 72), new Vector2(0, 124));
            hintText = UIFactory.Shadow(UIFactory.Label("Hint", Root, "WASD / click: walk    E: interact    P: phone    J: quests    Right mouse / Q R: look    Esc: menu", 18, new Color(1, 1, 1, 0.65f), TextAnchor.LowerLeft), 2, 0.9f);
            hintText.rectTransform.Place(new Vector2(0, 0), new Vector2(0.7f, 0), new Vector2(32, 32), new Vector2(0, 62));

            // Phone button + battery (bottom right)
            battery = UIFactory.RoundPanel("Phone", Root, new Color(0.02f, 0.03f, 0.06f, 0.8f)).rectTransform;
            battery.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-302, 32), new Vector2(-32, 122));
            var btn = battery.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => PhoneClicked?.Invoke());
            var icon = UIFactory.IconImage("Icon", battery, "phone", P.Text, 44);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0, 0.5f); icon.rectTransform.anchoredPosition = new Vector2(46, 0);
            UIFactory.Label("Label", battery, "PHONE  (P)", 26, P.Text, TextAnchor.UpperLeft, FontStyle.Bold).rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(84, 10), new Vector2(-10, -14));
            var bb = UIFactory.RoundPanel("BatBg", battery, new Color(1, 1, 1, 0.15f), 0.3f).rectTransform;
            bb.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(84, 16), new Vector2(-70, 30));
            batteryFill = UIFactory.Panel("Fill", bb, P.Good); batteryFill.rectTransform.Fill(2);
            batteryFill.sprite = HubGames.White; batteryFill.type = Image.Type.Filled; batteryFill.fillMethod = Image.FillMethod.Horizontal;
            batteryText = UIFactory.Label("Pct", battery, "", 18, P.Muted, TextAnchor.LowerRight); batteryText.rectTransform.Fill(12);

            // Interaction prompt (centre, low)
            prompt = UIFactory.RoundPanel("Prompt", Root, new Color(0.02f, 0.03f, 0.06f, 0.86f)).rectTransform;
            prompt.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-330, 170), new Vector2(330, 236));
            var pb = prompt.gameObject.AddComponent<Button>(); pb.onClick.AddListener(() => PromptClicked?.Invoke());
            var key = UIFactory.RoundPanel("Key", prompt, P.Accent, 0.5f).rectTransform;
            key.anchorMin = key.anchorMax = new Vector2(0, 0.5f); key.sizeDelta = new Vector2(46, 46); key.anchoredPosition = new Vector2(40, 0);
            var kt = UIFactory.Label("E", key, "E", 30, Color.black, TextAnchor.MiddleCenter, FontStyle.Bold); kt.rectTransform.Fill();
            promptText = UIFactory.Label("Text", prompt, "", 28, P.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            promptText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(80, 0), new Vector2(-16, 0));
            prompt.gameObject.SetActive(false);

            // Quest log (left, under the top bar) and the on-screen markers
            questPanel = UIFactory.RoundPanel("Quests", Root, new Color(0.02f, 0.03f, 0.06f, 0.72f)).rectTransform;
            questPanel.anchorMin = questPanel.anchorMax = new Vector2(0, 1); questPanel.pivot = new Vector2(0, 1);
            questPanel.anchoredPosition = new Vector2(32, -128); questPanel.sizeDelta = new Vector2(420, 60);
            var qv = UIFactory.VLayout(questPanel.gameObject, 6, 0, TextAnchor.UpperLeft); qv.padding = new RectOffset(20, 20, 14, 16);
            UIFactory.FitHeight(questPanel.gameObject);
            var qh = UIFactory.Label("Title", questPanel, "QUESTS  <size=18><color=#9AA4B5>J: hide</color></size>", 30, P.Accent, TextAnchor.UpperLeft); qh.font = UIFactory.TitleFont;
            markerLayer = UIFactory.Rect("Markers", Root).Fill();
            markerLayer.SetAsFirstSibling();

            menuRoot = UIFactory.Rect("Menu", Overlay).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-470, 120), new Vector2(470, 760));
            menuRoot.gameObject.SetActive(false);
        }

        // --- cinematic caption (endings): a place and time, and one line, low in the frame ---
        CanvasGroup capGroup; Text capTitle, capSub; Coroutine capFade;

        public void Caption(string title, string sub, Color color)
        {
            if (!capGroup)
            {
                var r = UIFactory.Rect("Caption", Overlay).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-700, 120), new Vector2(700, 270));
                capGroup = r.gameObject.AddComponent<CanvasGroup>();
                capGroup.blocksRaycasts = false; capGroup.interactable = false;
                capTitle = UIFactory.Shadow(UIFactory.Label("Title", r, "", 58, P.Text, TextAnchor.UpperCenter), 3, 0.9f);
                capTitle.font = UIFactory.TitleFont;
                capTitle.rectTransform.Place(new Vector2(0, 0.45f), Vector2.one, Vector2.zero, Vector2.zero);
                capSub = UIFactory.Shadow(UIFactory.Label("Sub", r, "", 28, new Color(1, 1, 1, 0.9f), TextAnchor.UpperCenter, FontStyle.Italic), 2, 0.9f);
                capSub.rectTransform.Place(Vector2.zero, new Vector2(1, 0.45f), Vector2.zero, Vector2.zero);
            }
            capTitle.text = (title ?? "").ToUpperInvariant(); capTitle.color = color;
            capSub.text = sub ?? "";
            FadeCaption(1, 0.9f);
        }

        public void HideCaption(float seconds = 0.5f) { if (capGroup) FadeCaption(0, seconds); }

        void FadeCaption(float to, float seconds)
        {
            if (capFade != null) StopCoroutine(capFade);
            capFade = StartCoroutine(FadeCap(to, seconds));
        }

        IEnumerator FadeCap(float to, float seconds)
        {
            var a0 = capGroup.alpha;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime) { capGroup.alpha = Mathf.Lerp(a0, to, t / seconds); yield return null; }
            capGroup.alpha = to;
        }

        public void ShowHud(bool on)
        {
            Root.gameObject.SetActive(on);
        }

        public void SetClock(string time, string stage, float severity, string eta)
        {
            clockText.text = time;
            stageText.text = stage;
            var c = Color.Lerp(P.Accent, P.Danger, severity);
            stageText.color = c;
            stageDot.color = new Color(c.r, c.g, c.b, 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * Mathf.Lerp(2.4f, 5f, severity))));
            etaText.text = eta ?? "";
        }

        public void SetObjective(string s) => objectiveText.text = s ?? "";

        // ---------------------------------------------------------------------
        // Quest log and markers
        // ---------------------------------------------------------------------

        public class QuestRow { public string title, hint, kind; public bool done; }
        RectTransform questPanel, markerLayer;
        readonly List<Text> questTexts = new List<Text>();
        readonly List<(RectTransform r, Text t, Image arrow)> markerPool = new List<(RectTransform, Text, Image)>();
        /// <summary>Quest log hidden (J or the top bar's quest button); open quest count, -1 when there is no log.</summary>
        public static bool QuestsHidden;
        public static int QuestRows = -1;
        string questKey;

        public void SetQuests(List<QuestRow> rows)
        {
            if (Input.GetKeyDown(KeyCode.J)) QuestsHidden = !QuestsHidden;
            QuestRows = rows.Count == 0 ? -1 : rows.Count(r => !r.done);
            questPanel.gameObject.SetActive(!QuestsHidden && rows.Count > 0);
            var key = string.Join("|", rows.Select(r => r.title + r.hint + r.done));
            if (key == questKey) return;
            questKey = key;
            foreach (var t in questTexts) Destroy(t.gameObject);
            questTexts.Clear();
            // open quests first, the main goal last, finished ones at the bottom
            foreach (var r in rows.Where(r => !r.done && r.kind != "main").Concat(rows.Where(r => r.kind == "main")).Concat(rows.Where(r => r.done)))
            {
                var col = r.done ? "#6B7385" : r.kind == "approach" ? "#7FB2FF" : r.kind == "main" ? "#4CC38A" : "#FFB547";
                var mark = r.done ? "-" : r.kind == "approach" ? "o" : r.kind == "main" ? "+" : ">";
                var title = r.done ? $"<color={col}>{mark}  {r.title}</color>" : $"<color={col}><b>{mark}</b></color>  {r.title}";
                var t = UIFactory.Label("Q", questPanel, $"{title}\n<size=17><color=#9AA4B5>     {r.hint}</color></size>", 21, r.done ? UIFactory.Hex("#6B7385") : P.Text, TextAnchor.UpperLeft);
                questTexts.Add(t);
            }
        }

        /// <summary>Diamond markers over the people a quest sends you to; clamped to the screen edge when off-screen.</summary>
        public void SetMarkers(List<(Vector3 at, string label)> list)
        {
            while (markerPool.Count < list.Count)
            {
                var r = UIFactory.Rect("Marker", markerLayer); r.sizeDelta = new Vector2(300, 80);
                var d = UIFactory.Panel("Diamond", r, P.Accent); d.rectTransform.sizeDelta = new Vector2(26, 26);
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = new Vector2(0.5f, 1); d.rectTransform.anchoredPosition = new Vector2(0, -16);
                d.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); d.raycastTarget = false;
                UIFactory.Shadow(d, 2, 0.8f);
                var t = UIFactory.Shadow(UIFactory.Label("Label", r, "", 20, P.Accent, TextAnchor.UpperCenter, FontStyle.Bold), 2, 0.95f);
                t.rectTransform.Place(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -36));
                markerPool.Add((r, t, d));
            }
            var scale = Root.rect.width / Mathf.Max(1, Screen.width);
            var half = Root.rect.size / 2;
            for (int i = 0; i < markerPool.Count; i++)
            {
                var (r, t, d) = markerPool[i];
                var on = i < list.Count && cam != null;
                r.gameObject.SetActive(on);
                if (!on) continue;
                var sp = cam.WorldToScreenPoint(list[i].at);
                var behind = sp.z < 0;
                var pos = new Vector2(sp.x * scale, sp.y * scale) - half;
                var margin = new Vector2(half.x - 90, half.y - 120);
                // behind you: pinned to the bottom edge, on the side it is on, never in the middle of the screen
                if (behind) { pos = -pos; pos = new Vector2(Mathf.Clamp(pos.x, -margin.x, margin.x), -margin.y); }
                var off = behind || Mathf.Abs(pos.x) > margin.x || Mathf.Abs(pos.y) > margin.y;
                if (off && !behind) { var k = Mathf.Min(margin.x / Mathf.Max(1, Mathf.Abs(pos.x)), margin.y / Mathf.Max(1, Mathf.Abs(pos.y))); if (k < 1) pos *= k; }
                if (off) pos = AvoidHud(pos, half);
                r.anchoredPosition = pos + new Vector2(0, 20);
                t.text = list[i].label;
                var pulse = 1f + 0.12f * Mathf.Sin(Time.time * 4f);
                d.rectTransform.localScale = Vector3.one * (off ? 0.8f : pulse);
            }
        }
        /// <summary>An edge marker never sits on the top HUD: the top-left bar (health, quests, stats, sound, menu), the
        /// quest log under it, the clock and objective (top centre), and the stats panel (top
        /// right). It moves down below the box or sideways past it, whichever is the shorter move. Centre-origin units.</summary>
        Vector2 AvoidHud(Vector2 pos, Vector2 half)
        {
            hudBoxes.Clear();
            hudBoxes.Add(Rect.MinMaxRect(-half.x + 32, half.y - 112, -half.x + 690, half.y - 32));
            if (questPanel.gameObject.activeSelf)
                hudBoxes.Add(Rect.MinMaxRect(-half.x + 32, half.y - 128 - questPanel.rect.height, -half.x + 32 + questPanel.rect.width, half.y - 128));
            hudBoxes.Add(Rect.MinMaxRect(-280, half.y - 214, 280, half.y - 32));
            if (HealthChoices.Game.TopBar.StatsBottom > 0) hudBoxes.Add(Rect.MinMaxRect(half.x - 400, half.y - HealthChoices.Game.TopBar.StatsBottom, half.x - 32, half.y - 32));
            for (int pass = 0; pass < 3; pass++)
                foreach (var b in hudBoxes)
                {
                    // the marker's box: 220 wide (label), 80 tall, centred 20 above pos
                    if (!new Rect(pos.x - 110, pos.y - 20, 220, 80).Overlaps(b)) continue;
                    var down = b.yMin - 68;
                    // sideways means away from the screen edge the box hangs on (else to the nearer side)
                    var left = b.xMax > half.x - 40 || (b.xMin > -half.x + 40 && pos.x < (b.xMin + b.xMax) / 2);
                    var side = left ? b.xMin - 118 : b.xMax + 118;
                    if (Mathf.Abs(down - pos.y) <= Mathf.Abs(side - pos.x)) pos.y = down; else pos.x = side;
                }
            pos.x = Mathf.Clamp(pos.x, -half.x + 90, half.x - 90);
            return pos;
        }
        readonly List<Rect> hudBoxes = new List<Rect>();

        public void SetLocation(string s) => locationText.text = (s ?? "").ToUpperInvariant();
        public void ShowWalkHint(bool on) { if (hintText) hintText.gameObject.SetActive(on); }

        public void SetBattery(float pct, bool charging)
        {
            batteryFill.fillAmount = Mathf.Clamp01(pct / 100f);
            batteryFill.color = pct <= 5 ? P.Danger : pct <= 15 ? P.Accent : P.Good;
            batteryText.text = charging ? $"{Mathf.CeilToInt(pct)}%  charging" : $"{Mathf.CeilToInt(pct)}%";
        }

        public void SetPrompt(string text)
        {
            prompt.gameObject.SetActive(!string.IsNullOrEmpty(text));
            if (!string.IsNullOrEmpty(text)) promptText.text = text;
        }

        // ---------------------------------------------------------------------
        // Name tags and speech bubbles over people
        // ---------------------------------------------------------------------

        public void Tag(Transform who, string name, Color color)
        {
            if (tags.ContainsKey(who)) return;
            var t = UIFactory.Rect("Tag_" + name, Root);
            t.sizeDelta = new Vector2(360, 40);
            var n = UIFactory.Shadow(UIFactory.Label("Name", t, name, 22, color, TextAnchor.MiddleCenter, FontStyle.Bold), 2, 0.95f);
            n.rectTransform.Fill();
            var b = UIFactory.RoundPanel("Bubble", Root, new Color(0.97f, 0.96f, 0.93f, 0.96f), 0.8f).rectTransform;
            b.sizeDelta = new Vector2(420, 90);
            UIFactory.VLayout(b.gameObject, 0, 14, TextAnchor.MiddleCenter);
            var fit = b.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var s = UIFactory.Label("Say", b, "", 22, UIFactory.Hex("#1A1D24"), TextAnchor.MiddleCenter);
            b.pivot = new Vector2(0.5f, 0);
            b.gameObject.SetActive(false);
            tags[who] = (t, n, b, s);
        }

        public void UpdateTag(Transform who, Vector3 head, bool visible, string bubble, bool highlight)
        {
            if (!tags.TryGetValue(who, out var x) || cam == null) return;
            var sp = cam.WorldToScreenPoint(head);
            var on = visible && sp.z > 0.5f && sp.z < 30f;
            x.tag.gameObject.SetActive(on);
            var hasBubble = on && !string.IsNullOrEmpty(bubble);
            x.bubble.gameObject.SetActive(hasBubble);
            if (!on) return;
            var scale = Root.rect.width / Mathf.Max(1, Screen.width);
            var pos = new Vector2(sp.x * scale, sp.y * scale) - Root.rect.size / 2;
            x.tag.anchoredPosition = pos + new Vector2(0, 24);
            x.name.fontSize = highlight ? 26 : 22;
            if (hasBubble) { x.say.text = bubble; x.bubble.anchoredPosition = pos + new Vector2(0, 56); }
        }

        public void RemoveTag(Transform who)
        {
            if (!tags.TryGetValue(who, out var x)) return;
            Destroy(x.tag.gameObject); Destroy(x.bubble.gameObject); tags.Remove(who);
        }

        // ---------------------------------------------------------------------
        // Menu: a short list of choices. Returns the index, or -1 for "leave".
        // ---------------------------------------------------------------------

        public class Item { public string label; public bool locked; public string hint; public Color? color; }

        /// <summary>Autoplay only: menu items starting with one of these are picked first (the bot that wants to drive off).</summary>
        public string[] AutoPrefer;

        public IEnumerator Menu(string title, string sub, List<Item> items, Action<int> result, bool allowLeave = true, float autoDelay = 0.6f)
        {
            UIFactory.Clear(menuRoot);
            menuRoot.gameObject.SetActive(true);
            var panel = UIFactory.RoundPanel("Panel", menuRoot, new Color(0.02f, 0.03f, 0.06f, 0.92f), 1.2f).rectTransform;
            panel.Fill();
            var col = UIFactory.Rect("Col", panel).Fill(26);
            var v = UIFactory.VLayout(col.gameObject, 10, 0, TextAnchor.LowerCenter); v.childForceExpandHeight = false;
            var head = UIFactory.Label("Title", col, title, 40, P.Accent, TextAnchor.UpperLeft); head.font = UIFactory.TitleFont;
            if (!string.IsNullOrEmpty(sub)) UIFactory.Label("Sub", col, sub, 22, P.Muted, TextAnchor.UpperLeft, FontStyle.Italic);
            var picked = -2;
            for (int i = 0; i < items.Count; i++)
            {
                var k = i; var it = items[i];
                var label = it.locked ? $"<color=#7A8292>{it.label}</color>" + (string.IsNullOrEmpty(it.hint) ? "" : $"   <size=18><i>({it.hint})</i></size>") : $"<b>{i + 1}</b>   {it.label}";
                var b = UIFactory.Button("Opt" + i, col, label, () => { if (!it.locked) picked = k; }, 26, it.locked ? P.Locked : (it.color ?? P.Button), TextAnchor.MiddleLeft, 60);
                b.interactable = !it.locked;
            }
            if (allowLeave) UIFactory.Button("Leave", col, "<color=#9AA4B5>Esc   Leave</color>", () => picked = -1, 22, new Color(0.1f, 0.12f, 0.16f, 0.9f), TextAnchor.MiddleLeft, 50);
            // the panel grows from the bottom
            var fitter = col.gameObject.AddComponent<ContentSizeFitter>(); fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            col.anchorMin = new Vector2(0, 0); col.anchorMax = new Vector2(1, 0); col.pivot = new Vector2(0.5f, 0); col.anchoredPosition = new Vector2(0, 26);
            yield return null;
            panel.anchorMin = new Vector2(0, 0); panel.anchorMax = new Vector2(1, 0); panel.pivot = new Vector2(0.5f, 0);
            panel.sizeDelta = new Vector2(0, col.rect.height + 52); panel.anchoredPosition = Vector2.zero;
            var autoAt = Time.unscaledTime + autoDelay;
            while (picked == -2)
            {
                if (AutoPlay && Time.unscaledTime > autoAt)
                {
                    var open = Enumerable.Range(0, items.Count).Where(i => !items[i].locked).ToList();
                    picked = open.Count == 0 || (allowLeave && Rng.NextDouble() < 0.12) ? -1 : open[Rng.Next(open.Count)];
                    var pref = AutoPrefer == null ? -1 : open.Where(i => AutoPrefer.Any(p => items[i].label.StartsWith(p))).DefaultIfEmpty(-1).First();
                    if (pref >= 0 && Rng.NextDouble() < 0.85) picked = pref;
                }
                for (int i = 0; i < Mathf.Min(9, items.Count); i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) && !items[i].locked) picked = i;
                if (allowLeave && Input.GetKeyDown(KeyCode.Escape)) picked = -1;
                yield return null;
            }
            menuRoot.gameObject.SetActive(false);
            UIFactory.Clear(menuRoot);
            result(picked);
        }

        public bool MenuOpen => menuRoot.gameObject.activeSelf;
    }
}
