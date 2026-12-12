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

        public void Build(Camera c)
        {
            cam = c;
            canvas = UIFactory.CreateCanvas("HubCanvas", 1);
            canvas.transform.SetParent(transform, false);
            Root = (RectTransform)canvas.transform;
            topCanvas = UIFactory.CreateCanvas("HubTop", 6);
            topCanvas.transform.SetParent(transform, false);
            Overlay = UIFactory.Rect("Overlay", topCanvas.transform).Fill();

            // Clock + symptom (top centre)
            hud = UIFactory.RoundPanel("Clock", Root, new Color(0.02f, 0.03f, 0.06f, 0.74f)).rectTransform;
            hud.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-260, -128), new Vector2(260, -24));
            clockText = UIFactory.Label("Time", hud, "23:48", 52, P.Text, TextAnchor.UpperLeft);
            clockText.font = UIFactory.TitleFont; clockText.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(24, 8), new Vector2(170, -6));
            stageDot = UIFactory.Panel("Dot", hud, P.Accent); stageDot.sprite = UIFactory.Radial(true, 0, 0.6f);
            stageDot.rectTransform.anchorMin = stageDot.rectTransform.anchorMax = new Vector2(0, 1); stageDot.rectTransform.sizeDelta = new Vector2(22, 22); stageDot.rectTransform.anchoredPosition = new Vector2(186, -36);
            stageText = UIFactory.Label("Stage", hud, "", 24, P.Accent, TextAnchor.UpperLeft, FontStyle.Bold);
            stageText.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(204, 40), new Vector2(-16, -20));
            etaText = UIFactory.Label("Eta", hud, "", 20, P.Good, TextAnchor.LowerLeft, FontStyle.Bold);
            etaText.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(204, 12), new Vector2(-16, -60));
            objectiveText = UIFactory.Shadow(UIFactory.Label("Objective", Root, "", 22, new Color(1, 1, 1, 0.85f), TextAnchor.UpperCenter, FontStyle.Italic), 2, 0.9f);
            objectiveText.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-420, -180), new Vector2(420, -134));

            // Location (bottom left) and controls
            locationText = UIFactory.Shadow(UIFactory.Label("Location", Root, "", 40, P.Text, TextAnchor.LowerLeft), 3, 0.9f);
            locationText.font = UIFactory.TitleFont;
            locationText.rectTransform.Place(new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(34, 66), new Vector2(0, 120));
            hintText = UIFactory.Shadow(UIFactory.Label("Hint", Root, "WASD / click: walk    E: interact    P: phone    Right mouse / Q R: look around", 18, new Color(1, 1, 1, 0.65f), TextAnchor.LowerLeft), 2, 0.9f);
            hintText.rectTransform.Place(new Vector2(0, 0), new Vector2(0.7f, 0), new Vector2(34, 30), new Vector2(0, 60));

            // Phone button + battery (bottom right)
            battery = UIFactory.RoundPanel("Phone", Root, new Color(0.02f, 0.03f, 0.06f, 0.8f)).rectTransform;
            battery.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-300, 30), new Vector2(-30, 120));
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
