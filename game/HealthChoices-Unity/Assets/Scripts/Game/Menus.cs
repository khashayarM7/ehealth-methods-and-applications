using System;
using System.Collections;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Game
{
    /// <summary>
    /// Player settings kept between sessions (PlayerPrefs): master volume, text speed, fullscreen.
    /// </summary>
    public static class Settings
    {
        const string KVolume = "ls_volume", KText = "ls_textspeed", KFull = "ls_fullscreen";
        public static readonly string[] TextSpeeds = { "Slow", "Normal", "Fast", "Instant" };
        static readonly float[] Cps = { 35f, 55f, 85f, 0f };

        public static float Volume { get => PlayerPrefs.GetFloat(KVolume, 0.8f); set { PlayerPrefs.SetFloat(KVolume, Mathf.Clamp01(value)); Apply(); } }
        public static int TextSpeed { get => Mathf.Clamp(PlayerPrefs.GetInt(KText, 1), 0, TextSpeeds.Length - 1); set { PlayerPrefs.SetInt(KText, Mathf.Clamp(value, 0, TextSpeeds.Length - 1)); Apply(); } }
        public static bool Fullscreen { get => PlayerPrefs.GetInt(KFull, Screen.fullScreen ? 1 : 0) == 1; set { PlayerPrefs.SetInt(KFull, value ? 1 : 0); Apply(); } }

        public static void Apply()
        {
            AudioListener.volume = Volume;
            var gc = GameController.Instance;
            if (gc) gc.charsPerSecond = Cps[TextSpeed];
#if !UNITY_EDITOR
            if (Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
#endif
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Main menu (title screen before the consent card) and the pause menu (Esc, or the Menu button) with
    /// resume, settings, restart and quit. The pause menu stops game time and audio while it is open.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        /// <summary>Esc opens the pause menu only when this says nothing else uses Esc right now.</summary>
        public static Func<bool> CanOpenWithEsc = () => false;
        /// <summary>The Menu button is shown when this is true (in the game, not on the title or quiz cards).</summary>
        public static Func<bool> InGame = () => false;

        Canvas canvas;
        RectTransform root, panel;
        float oldScale = 1;
        bool settingsOpen;

        public void Build()
        {
            canvas = UIFactory.CreateCanvas("PauseCanvas", 50);
            canvas.transform.SetParent(transform, false);
            root = (RectTransform)canvas.transform;

            // the Menu button lives in the top bar (TopBar)
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            if (IsOpen) { if (settingsOpen) ShowMain(); else Close(); }
            else if (InGame() && CanOpenWithEsc()) Open();
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            oldScale = Time.timeScale;
            Time.timeScale = 0;
            AudioListener.pause = true;
            ShowMain();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            settingsOpen = false;
            if (panel) Destroy(panel.gameObject);
            Time.timeScale = oldScale <= 0 ? 1 : oldScale;
            AudioListener.pause = false;
        }

        RectTransform Card(string title)
        {
            if (panel) Destroy(panel.gameObject);
            panel = UIFactory.Panel("Pause", root, new Color(0, 0, 0, 0.62f)).rectTransform.Fill();
            var card = UIFactory.RoundPanel("Card", panel, new Color(0.04f, 0.06f, 0.1f, 0.96f), 1.6f).rectTransform;
            card.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-300, -330), new Vector2(300, 330));
            var accent = UIFactory.Panel("Accent", card, P.Accent);
            accent.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -4), new Vector2(-40, 0));
            var col = UIFactory.Rect("Col", card).Fill(48);
            var v = UIFactory.VLayout(col.gameObject, 16, 0, TextAnchor.UpperCenter);
            v.childForceExpandHeight = false;
            var h = UIFactory.Label("Title", col, title, 64, P.Accent, TextAnchor.UpperCenter);
            h.font = UIFactory.TitleFont;
            return col;
        }

        void ShowMain()
        {
            settingsOpen = false;
            var col = Card("PAUSED");
            UIFactory.Button("Resume", col, "Resume", Close, 30, P.Accent * 0.75f, TextAnchor.MiddleCenter, 72);
            UIFactory.Button("Settings", col, "Settings", ShowSettings, 30, P.Button, TextAnchor.MiddleCenter, 72);
            UIFactory.Button("Restart", col, "Restart from the title", () => { Close(); GameController.Instance?.Restart(); }, 30, P.Button, TextAnchor.MiddleCenter, 72);
            UIFactory.Button("Quit", col, "Quit the game", QuitGame, 30, P.Button, TextAnchor.MiddleCenter, 72);
            UIFactory.Label("Hint", col, "Esc: resume", 20, P.Muted, TextAnchor.MiddleCenter);
        }

        void ShowSettings()
        {
            settingsOpen = true;
            var col = Card("SETTINGS");
            SettingsRows(col, ShowSettings);
            UIFactory.Button("Back", col, "Back", ShowMain, 28, P.Accent * 0.75f, TextAnchor.MiddleCenter, 64);
        }

        /// <summary>Volume, text speed and fullscreen rows (shared by the title screen and the pause menu).</summary>
        public static void SettingsRows(Transform col, Action redraw)
        {
            Row(col, "Volume", $"{Mathf.RoundToInt(Settings.Volume * 100)} %",
                () => { Settings.Volume -= 0.1f; redraw(); }, () => { Settings.Volume += 0.1f; redraw(); });
            Row(col, "Text speed", Settings.TextSpeeds[Settings.TextSpeed],
                () => { Settings.TextSpeed--; redraw(); }, () => { Settings.TextSpeed++; redraw(); });
            Row(col, "Fullscreen", Settings.Fullscreen ? "On" : "Off",
                () => { Settings.Fullscreen = !Settings.Fullscreen; redraw(); }, () => { Settings.Fullscreen = !Settings.Fullscreen; redraw(); });
        }

        static void Row(Transform parent, string label, string value, Action minus, Action plus)
        {
            var row = UIFactory.Rect(label, parent);
            UIFactory.Size(row.gameObject, 64);
            UIFactory.HLayout(row.gameObject, 12, 0, TextAnchor.MiddleCenter).childForceExpandWidth = false;
            var l = UIFactory.Label("Label", row, label, 28, P.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Size(l.gameObject, 64, 190);
            UIFactory.Size(UIFactory.Button("Minus", row, "<", () => minus(), 30, P.Button, TextAnchor.MiddleCenter, 60).gameObject, 60, 70);
            var v = UIFactory.Label("Value", row, value, 28, P.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Size(v.gameObject, 64, 150);
            UIFactory.Size(UIFactory.Button("Plus", row, ">", () => plus(), 30, P.Button, TextAnchor.MiddleCenter, 60).gameObject, 60, 70);
        }

        public static void QuitGame()
        {
            Time.timeScale = 1; AudioListener.pause = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>
    /// HUD bars on the 32 px grid. Top left: health, quests (J), stats (Tab), sound and the pause menu (Esc).
    /// Top right: a panel with one row per counter (label, meter, value) and one per person (five pips). Changes
    /// ease in over about half a second with a floating +n / -n, green when it helps you and red when it does not.
    /// Every button lifts, lights up and shows an accent underline on hover, dims when pressed, and names itself
    /// in a small tooltip under the bar.
    /// </summary>
    public class TopBar : MonoBehaviour
    {
        public static TopBar Instance { get; private set; }
        /// <summary>True while the pointer is over the bar, so a click on it does not also advance the dialogue.</summary>
        public static bool Hovered;
        public static Func<bool> Visible = () => false, MenuEnabled = () => false;
        public static Func<int> QuestCount = () => -1;          // open quests; -1 hides the button (no quest log)
        public static Func<bool> QuestsShown = () => true, StatsShown = () => true;
        /// <summary>Lowest edge of the stats panel in pixels from the top of the 1920 x 1080 canvas; 0 while it is hidden.</summary>
        public static float StatsBottom { get; private set; }
        public static Action OpenMenu, ToggleQuests, ToggleStats;

        public Text HpLabel, HpValue;
        public Image HpFill;

        /// <summary>One counter row in the stats panel: key, label, tooltip, value, shown as a percentage, higher is worse.</summary>
        public struct Stat { public string key, label, tip; public int value; public bool percent, invert; }
        /// <summary>One person row in the stats panel (level -2 hostile .. +2 trusting).</summary>
        public struct Rel { public string name, state; public int level; }

        const float H = 64;                                     // button height; bar = 64 + 2 x 8 = 80 px
        static readonly Color BarBg = new Color(0.03f, 0.05f, 0.09f, 0.9f);
        static readonly Color SegBg = new Color(1, 1, 1, 0.04f), SegHover = new Color(1, 1, 1, 0.14f);

        CanvasGroup group;
        RectTransform bar, tip, heart, hpSeg;
        Text tipText, questCount;
        GameObject questsSeg, menuSeg, badge;
        Graphic questsIcon, statsIcon, soundIcon;
        Image hpSegBg, hpGhostImg;
        string lastHp;
        float flash, lastVolume = 0.8f;
        Color flashColor;

        CanvasGroup statsGroup;
        RectTransform root, statsPanel, statRows, relRows;
        /// <summary>One row of the stats panel: label, meter, value. The meter and the number ease to the new value
        /// and a small +n / -n floats up beside it, so every change is visible and reads in the right direction.</summary>
        class Row
        {
            public RectTransform rt; public Text value; public Image bg, pos, neg, fill; public Stat stat;
            public float shown, target; public bool init; public float flash; public Color flashCol;
        }
        readonly System.Collections.Generic.Dictionary<string, Row> rows = new System.Collections.Generic.Dictionary<string, Row>();
        const float MeterRange = 6f;                            // counters run about -6..+6; the meter is full at 6
        string relKey;
        // health, animated
        int hpTarget = -1, hpMax = 100;
        float hpShown, hpGhost, hpGhostHold;

        public static TopBar Create(Transform parent, int sortOrder = 5)
        {
            var canvas = UIFactory.CreateCanvas("TopBarCanvas", sortOrder);
            canvas.transform.SetParent(parent, false);
            var tb = canvas.gameObject.AddComponent<TopBar>();
            Instance = tb;
            tb.Build((RectTransform)canvas.transform);
            return tb;
        }

        void Build(RectTransform canvasRoot)
        {
            root = canvasRoot;
            var bg = UIFactory.Shadow(UIFactory.RoundPanel("TopBar", root, BarBg, 1.1f), 4, 0.45f);
            bar = bg.rectTransform;
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0, 1);
            bar.anchoredPosition = new Vector2(32, -32);
            var h = UIFactory.HLayout(bar.gameObject, 8, 8, TextAnchor.MiddleLeft);
            h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            var fit = bar.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            group = bar.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            bar.gameObject.AddComponent<BarHover>().barRoot = true;
            var accent = UIFactory.Panel("Accent", bar, P.Accent);
            accent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            accent.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -3), new Vector2(-28, 0));

            // Health: pulsing heart, label, big value, slim bar
            hpSeg = Segment("Health", 232, SegBg, null, null, out hpSegBg);
            heart = Icon(hpSeg, "heart-pulse", "+", P.Danger, 32, new Vector2(30, 0)).rectTransform;
            HpLabel = UIFactory.Label("HpLabel", hpSeg, "HEALTH", 15, P.Muted, TextAnchor.UpperLeft, FontStyle.Bold);
            HpLabel.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(58, -30), new Vector2(-96, -10));
            HpValue = UIFactory.Label("HpValue", hpSeg, "", 36, P.Text, TextAnchor.UpperRight);
            HpValue.font = UIFactory.TitleFont;
            HpValue.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(96, -44), new Vector2(-14, -4));
            var hpBg = UIFactory.RoundPanel("HpBar", hpSeg, new Color(1, 1, 1, 0.12f), 0.25f);
            hpBg.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(58, 12), new Vector2(-14, 20));
            // ghost: the part just lost stays light for a moment, then drains (you see how much a choice cost)
            hpGhostImg = UIFactory.Panel("Ghost", hpBg.transform, new Color(1, 1, 1, 0.55f));
            hpGhostImg.rectTransform.Fill(1);
            hpGhostImg.sprite = White; hpGhostImg.type = Image.Type.Filled; hpGhostImg.fillMethod = Image.FillMethod.Horizontal; hpGhostImg.fillAmount = 1;
            HpFill = UIFactory.Panel("Fill", hpBg.transform, P.Good);
            HpFill.rectTransform.Fill(1);
            HpFill.sprite = White; HpFill.type = Image.Type.Filled; HpFill.fillMethod = Image.FillMethod.Horizontal; HpFill.fillAmount = 1;

            var div = UIFactory.Panel("Divider", bar, new Color(1, 1, 1, 0.12f));
            var dle = div.gameObject.AddComponent<LayoutElement>(); dle.preferredWidth = dle.minWidth = 2; dle.preferredHeight = dle.minHeight = 40;

            // Quests: icon, count badge, key chip
            var q = Segment("Quests", 96, SegBg, "Quests   J", () => ToggleQuests?.Invoke(), out _);
            questsSeg = q.gameObject;
            questsIcon = Icon(q, "list-checks", "Q", P.Accent, 30, new Vector2(36, 2));
            badge = UIFactory.RoundPanel("Badge", q, P.Accent, 0.5f).gameObject;
            var brt = (RectTransform)badge.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(0, 0.5f); brt.sizeDelta = new Vector2(26, 26); brt.anchoredPosition = new Vector2(62, 12);
            questCount = UIFactory.Label("N", brt, "0", 16, Color.black, TextAnchor.MiddleCenter, FontStyle.Bold);
            questCount.rectTransform.Fill();
            KeyHint(q, "J");

            // Stats (hidden counters panel, top right)
            var st = Segment("Stats", 64, SegBg, "Stats   Tab", () => ToggleStats?.Invoke(), out _);
            statsIcon = Icon(st, "chart-no-axes-column", "#", P.Accent, 28, new Vector2(32, 2));
            KeyHint(st, "Tab");

            // Sound on/off
            var so = Segment("Sound", 64, SegBg, "Sound on / off", ToggleSound, out _);
            soundIcon = Icon(so, "volume-2", "ON", P.Text, 28, new Vector2(32, 0));

            // Menu (accent button)
            var m = Segment("Menu", 132, P.Accent, "Pause menu   Esc", () => OpenMenu?.Invoke(), out _, P.Accent * 1.15f);
            menuSeg = m.gameObject;
            Icon(m, "menu", "=", Color.black, 26, new Vector2(30, 0));
            var ml = UIFactory.Label("Label", m, "MENU", 32, Color.black, TextAnchor.MiddleLeft);
            ml.font = UIFactory.TitleFont;
            ml.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(54, 0), new Vector2(-8, 2));

            // Stats (top right): one panel, a row per counter (label, meter, value) and a row per person you met.
            // Tab or the Stats button hides it.
            statsGroup = UIFactory.Rect("Stats", root).Fill().gameObject.AddComponent<CanvasGroup>();
            statsGroup.alpha = 0;
            var sp = UIFactory.Shadow(UIFactory.RoundPanel("StatsPanel", statsGroup.transform, BarBg, 1.1f), 4, 0.45f);
            statsPanel = sp.rectTransform;
            statsPanel.anchorMin = statsPanel.anchorMax = statsPanel.pivot = new Vector2(1, 1);
            statsPanel.anchoredPosition = new Vector2(-32, -32);
            statsPanel.sizeDelta = new Vector2(360, 100);
            var sv = UIFactory.VLayout(statsPanel.gameObject, 4, 0, TextAnchor.UpperLeft);
            sv.padding = new RectOffset(18, 18, 14, 16);
            UIFactory.FitHeight(statsPanel.gameObject);
            statsPanel.gameObject.AddComponent<BarHover>().barRoot = true;
            var sAccent = UIFactory.Panel("Accent", statsPanel, P.Accent);
            sAccent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            sAccent.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -3), new Vector2(-28, 0));
            var head = UIFactory.Label("Title", statsPanel, "YOUR CHOICES  <size=16><color=#9AA4B5>Tab: hide</color></size>", 26, P.Accent, TextAnchor.UpperLeft);
            head.font = UIFactory.TitleFont;
            UIFactory.Size(head.gameObject, 34);
            statRows = UIFactory.Rect("Counters", statsPanel);
            var cv = UIFactory.VLayout(statRows.gameObject, 2, 0); UIFactory.FitHeight(statRows.gameObject);
            var div2 = UIFactory.Panel("Divider", statsPanel, new Color(1, 1, 1, 0.1f));
            UIFactory.Size(div2.gameObject, 2).preferredHeight = 2;
            relRows = UIFactory.Rect("People", statsPanel);
            UIFactory.VLayout(relRows.gameObject, 2, 0); UIFactory.FitHeight(relRows.gameObject);

            // Tooltip under the hovered button
            var ti = UIFactory.Shadow(UIFactory.RoundPanel("Tip", root, P.Solid, 0.5f), 3, 0.5f);
            tip = ti.rectTransform; tip.pivot = new Vector2(0.5f, 1); tip.anchorMin = tip.anchorMax = new Vector2(0, 1);
            var th = UIFactory.HLayout(tip.gameObject, 0, 0); th.padding = new RectOffset(14, 14, 6, 8);
            var tf = tip.gameObject.AddComponent<ContentSizeFitter>();
            tf.horizontalFit = tf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            tipText = UIFactory.Label("Text", tip, "", 18, P.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            tipText.horizontalOverflow = HorizontalWrapMode.Overflow;
            ti.raycastTarget = false;
            tip.gameObject.SetActive(false);
        }

        RectTransform Segment(string name, float width, Color bg, string tipText, Action onClick, out Image img, Color? hover = null)
        {
            img = UIFactory.RoundPanel(name, bar, bg, 0.7f);
            var rt = img.rectTransform;
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = le.minWidth = width; le.preferredHeight = le.minHeight = H;
            if (onClick == null) { img.raycastTarget = false; return rt; }
            var b = rt.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = cb.highlightedColor = cb.selectedColor = Color.white;
            cb.pressedColor = new Color(0.68f, 0.68f, 0.68f); cb.fadeDuration = 0.06f;
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick());
            var under = UIFactory.Panel("Underline", rt, bg == P.Accent ? Color.white : P.Accent);
            under.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 4), new Vector2(-14, 7));
            under.color = new Color(under.color.r, under.color.g, under.color.b, 0); under.raycastTarget = false;
            var hv = rt.gameObject.AddComponent<BarHover>();
            hv.tip = tipText; hv.underline = under; hv.bg = img; hv.normal = bg; hv.hover = hover ?? SegHover;
            return rt;
        }

        static Graphic Icon(Transform parent, string icon, string fallback, Color color, float size, Vector2 pos)
        {
            Graphic g;
            if (UIFactory.Icon(icon) != null) g = UIFactory.IconImage(icon, parent, icon, color, size);
            else
            {
                var t = UIFactory.Label(icon, parent, fallback, fallback.Length > 1 ? 16 : (int)(size * 0.85f), color, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.sizeDelta = new Vector2(size + 8, size);
                g = t;
            }
            var rt = g.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f); rt.anchoredPosition = pos;
            return g;
        }

        static void KeyHint(Transform parent, string key)
        {
            var t = UIFactory.Label("Key", parent, key, 13, P.Muted, TextAnchor.LowerRight, FontStyle.Bold);
            t.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(0, 6), new Vector2(-8, 0));
        }

        static Sprite white;
        static Sprite White => white ? white : (white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f));

        /// <summary>Health on a fixed scale ("80 / 100"). The number counts and the bar eases to the new value; the
        /// lost part stays light for a moment; a floating -n / +n shows the change.</summary>
        public void SetHp(int hp, int max, string label)
        {
            hpMax = Mathf.Max(1, max);
            HpLabel.text = string.IsNullOrEmpty(label) ? "HEALTH" : label.ToUpperInvariant();
            if (hpTarget < 0) { hpTarget = hp; hpShown = hpGhost = hp; lastHp = hp.ToString(); return; }
            if (hp == hpTarget) return;
            var d = hp - hpTarget;
            Float(hpSeg, (d > 0 ? "+" : "") + d, d > 0 ? P.Good : P.Danger);
            flash = 1; flashColor = d < 0 ? P.Danger : P.Good;
            if (d < 0) hpGhostHold = 0.6f; else hpGhost = hp;
            hpTarget = hp;
        }

        /// <summary>Update the counter rows (built on first use) and the people rows.</summary>
        public void SetStats(System.Collections.Generic.IList<Stat> stats, System.Collections.Generic.IList<Rel> rels)
        {
            foreach (var st in stats)
            {
                if (!rows.TryGetValue(st.key, out var r)) rows[st.key] = r = MakeRow(st);
                r.stat = st;
                if (!r.init) { r.init = true; r.shown = r.target = st.value; continue; }
                if (Mathf.Approximately(r.target, st.value)) continue;
                var d = st.value - Mathf.RoundToInt(r.target);
                var good = (d > 0) != st.invert;
                r.flash = 1; r.flashCol = good ? P.Good : P.Danger;
                Float(r.rt, (d > 0 ? "+" : "") + d + (st.percent ? "%" : ""), good ? P.Good : P.Danger);
                r.target = st.value;
            }
            var key = string.Join("|", System.Linq.Enumerable.Select(rels, x => x.name + x.level));
            if (key == relKey) return;
            relKey = key;
            UIFactory.Clear(relRows);
            foreach (var x in rels)
            {
                var col = x.level >= 2 ? P.Good : x.level >= 1 ? UIFactory.Hex("#9BE3B8") : x.level <= -2 ? P.Danger : x.level < 0 ? P.Accent : P.Muted;
                var row = UIFactory.Rect(x.name, relRows);
                UIFactory.Size(row.gameObject, 30);
                var n = UIFactory.Label("Name", row, x.name, 17, P.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                n.rectTransform.Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(110, 0));
                // five pips: hostile .. trusting, filled up to the current level
                for (int i = 0; i < 5; i++)
                {
                    var on = i <= x.level + 2;
                    var pip = UIFactory.RoundPanel("Pip", row, on ? col : new Color(1, 1, 1, 0.12f), 0.3f).rectTransform;
                    pip.anchorMin = pip.anchorMax = new Vector2(0, 0.5f); pip.sizeDelta = new Vector2(20, 8);
                    pip.anchoredPosition = new Vector2(124 + i * 24, 0);
                }
                var stt = UIFactory.Label("State", row, x.state, 16, col, TextAnchor.MiddleRight, FontStyle.Bold);
                stt.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(240, 0), Vector2.zero);
            }
        }

        Row MakeRow(Stat st)
        {
            var r = new Row { stat = st };
            r.bg = UIFactory.RoundPanel(st.key, statRows, new Color(1, 1, 1, 0), 0.5f);
            r.rt = r.bg.rectTransform;
            UIFactory.Size(r.rt.gameObject, 34);
            var l = UIFactory.Label("Label", r.rt, st.label, 17, P.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            l.rectTransform.Place(Vector2.zero, new Vector2(0, 1), new Vector2(6, 0), new Vector2(112, 0));
            var track = UIFactory.RoundPanel("Track", r.rt, new Color(1, 1, 1, 0.1f), 0.25f).rectTransform;
            track.Place(new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(118, -5), new Vector2(-62, 5));
            Image Fill(string name, Color c, Image.OriginHorizontal origin, Vector2 aMin, Vector2 aMax)
            {
                var f = UIFactory.Panel(name, track, c);
                f.rectTransform.Place(aMin, aMax, new Vector2(1, 1), new Vector2(-1, -1));
                f.sprite = White; f.type = Image.Type.Filled; f.fillMethod = Image.FillMethod.Horizontal; f.fillOrigin = (int)origin; f.fillAmount = 0;
                f.raycastTarget = false;
                return f;
            }
            if (st.percent) r.fill = Fill("Fill", P.Accent, Image.OriginHorizontal.Left, Vector2.zero, Vector2.one);
            else
            {
                // centred meter: right of the tick = above zero, left = below; green when it helps you, red when not
                r.neg = Fill("Neg", P.Danger, Image.OriginHorizontal.Right, Vector2.zero, new Vector2(0.5f, 1));
                r.pos = Fill("Pos", P.Good, Image.OriginHorizontal.Left, new Vector2(0.5f, 0), Vector2.one);
                var tick = UIFactory.Panel("Zero", track, new Color(1, 1, 1, 0.5f)).rectTransform;
                tick.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(-1, -3), new Vector2(1, 3));
            }
            r.value = UIFactory.Label("Value", r.rt, "", 24, P.Text, TextAnchor.MiddleRight);
            r.value.font = UIFactory.TitleFont;
            r.value.rectTransform.Place(new Vector2(1, 0), Vector2.one, new Vector2(-58, 0), new Vector2(-6, 0));
            var hv = r.rt.gameObject.AddComponent<BarHover>();
            hv.tip = st.tip; hv.bg = r.bg; hv.normal = new Color(1, 1, 1, 0); hv.hover = new Color(1, 1, 1, 0.08f);
            return r;
        }

        void DrawRow(Row r)
        {
            var st = r.stat; var v = Mathf.RoundToInt(r.shown);
            if (st.percent)
            {
                r.fill.fillAmount = Mathf.Clamp01(r.shown / 100f);
                r.value.text = v + "<size=16>%</size>";
                r.value.color = P.Text;
                return;
            }
            var k = Mathf.Clamp01(Mathf.Abs(r.shown) / MeterRange);
            var helps = (r.shown > 0) != st.invert;
            r.pos.fillAmount = r.shown > 0 ? k : 0; r.neg.fillAmount = r.shown < 0 ? k : 0;
            r.pos.color = helps ? P.Good : P.Danger; r.neg.color = helps ? P.Good : P.Danger;
            r.value.text = v > 0 ? "+" + v : v.ToString();
            r.value.color = v == 0 ? P.Muted : (v > 0) != st.invert ? P.Good : P.Danger;
        }

        /// <summary>A small +n / -n that rises and fades next to a HUD element.</summary>
        void Float(RectTransform at, string text, Color color)
        {
            if (!at || !root) return;
            var t = UIFactory.Shadow(UIFactory.Label("Delta", root, text, 26, color, TextAnchor.MiddleCenter, FontStyle.Bold), 2, 0.9f);
            t.font = UIFactory.TitleFont; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var rt = t.rectTransform; rt.sizeDelta = new Vector2(80, 32);
            var leftSide = at.position.x > Screen.width * 0.5f;
            rt.position = at.TransformPoint(new Vector3(leftSide ? at.rect.xMin - 36 : at.rect.xMax + 36, at.rect.center.y, 0));
            StartCoroutine(Rise(t));
        }

        IEnumerator Rise(Text t)
        {
            var rt = t.rectTransform; var p0 = rt.anchoredPosition; var c = t.color;
            for (float a = 0; a < 1.1f; a += Time.unscaledDeltaTime)
            {
                var k = a / 1.1f;
                rt.anchoredPosition = p0 + new Vector2(0, 30 * Mathf.SmoothStep(0, 1, k));
                rt.localScale = Vector3.one * (k < 0.15f ? Mathf.Lerp(0.6f, 1.15f, k / 0.15f) : Mathf.Lerp(1.15f, 1f, (k - 0.15f) / 0.85f));
                t.color = new Color(c.r, c.g, c.b, k < 0.6f ? 1 : 1 - (k - 0.6f) / 0.4f);
                yield return null;
            }
            Destroy(t.gameObject);
        }

        void ToggleSound()
        {
            if (Settings.Volume > 0.001f) { lastVolume = Settings.Volume; Settings.Volume = 0; }
            else Settings.Volume = lastVolume > 0.001f ? lastVolume : 0.8f;
        }

        public void ShowTip(RectTransform seg, string text)
        {
            if (!tip) return;
            if (seg == null || string.IsNullOrEmpty(text)) { tip.gameObject.SetActive(false); return; }
            tipText.text = text;
            tip.gameObject.SetActive(true);
            tip.position = seg.TransformPoint(new Vector3(seg.rect.center.x, seg.rect.yMin - 22, 0));
        }

        void Update()
        {
            var vis = Visible();
            group.alpha = Mathf.MoveTowards(group.alpha, vis ? 1 : 0, Time.unscaledDeltaTime * 6);
            group.blocksRaycasts = group.interactable = vis && group.alpha > 0.5f;
            if (!group.blocksRaycasts && tip.gameObject.activeSelf) tip.gameObject.SetActive(false);

            var statsOn = vis && StatsShown();
            statsGroup.alpha = Mathf.MoveTowards(statsGroup.alpha, statsOn ? 1 : 0, Time.unscaledDeltaTime * 6);
            statsGroup.blocksRaycasts = statsOn && statsGroup.alpha > 0.5f;
            StatsBottom = statsGroup.alpha > 0.05f ? 32 + statsPanel.rect.height : 0;
            if (!group.blocksRaycasts && !statsGroup.blocksRaycasts) Hovered = false;
            var ease = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 7f);   // about 0.4 s to settle
            foreach (var r in rows.Values)
            {
                if (Mathf.Abs(r.shown - r.target) > 0.01f) r.shown = Mathf.Lerp(r.shown, r.target, ease); else r.shown = r.target;
                DrawRow(r);
                if (r.flash <= 0) continue;
                r.flash = Mathf.MoveTowards(r.flash, 0, Time.unscaledDeltaTime * 1.4f);
                r.bg.color = new Color(r.flashCol.r, r.flashCol.g, r.flashCol.b, 0.3f * r.flash);
            }

            var menuOn = MenuEnabled();
            if (menuSeg.activeSelf != menuOn) menuSeg.SetActive(menuOn);
            var n = QuestCount();
            if (questsSeg.activeSelf != n >= 0) questsSeg.SetActive(n >= 0);
            badge.SetActive(n > 0);
            questCount.text = n.ToString();
            questsIcon.color = QuestsShown() ? P.Accent : P.Muted;
            statsIcon.color = StatsShown() ? P.Accent : P.Muted;

            var soundOn = Settings.Volume > 0.001f;
            if (soundIcon is Image im) { var s = UIFactory.Icon(soundOn ? "volume-2" : "volume-x"); if (s) im.sprite = s; }
            else if (soundIcon is Text tx) tx.text = soundOn ? "ON" : "OFF";
            soundIcon.color = soundOn ? P.Text : P.Danger;

            // health: the number counts and the bar eases to the new value; the lost part drains after a moment
            if (hpTarget >= 0)
            {
                hpShown = Mathf.Abs(hpShown - hpTarget) > 0.05f ? Mathf.Lerp(hpShown, hpTarget, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 5f)) : hpTarget;
                if (hpGhostHold > 0) hpGhostHold -= Time.unscaledDeltaTime;
                else hpGhost = Mathf.MoveTowards(hpGhost, hpShown, Time.unscaledDeltaTime * hpMax * 0.5f);
                if (hpGhost < hpShown) hpGhost = hpShown;
                var frac = hpShown / hpMax;
                HpFill.fillAmount = frac; hpGhostImg.fillAmount = hpGhost / hpMax;
                HpFill.color = frac >= 0.7f ? P.Good : frac >= 0.5f ? P.Accent : P.Danger;
                HpValue.text = $"{Mathf.RoundToInt(hpShown)}<size=20><color=#9AA4B5> / {hpMax}</color></size>";
            }
            // heart beats faster as health drops
            var fill = HpFill.fillAmount;
            heart.localScale = Vector3.one * (1 + 0.08f * Mathf.Max(0, Mathf.Sin(Time.unscaledTime * Mathf.Lerp(9f, 3.5f, fill))));
            flash = Mathf.MoveTowards(flash, 0, Time.unscaledDeltaTime * 1.5f);
            hpSegBg.color = Color.Lerp(SegBg, new Color(flashColor.r, flashColor.g, flashColor.b, 0.45f), flash);
            hpSeg.localScale = Vector3.one * (1 + 0.06f * flash);
        }

        class BarHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public bool barRoot;
            public string tip;
            public Image underline, bg;
            public Color normal, hover;
            bool over;

            public void OnPointerEnter(PointerEventData e)
            {
                if (barRoot) { Hovered = true; return; }
                over = true; Instance?.ShowTip((RectTransform)transform, tip);
            }

            public void OnPointerExit(PointerEventData e)
            {
                if (barRoot) { Hovered = false; return; }
                over = false; Instance?.ShowTip(null, null);
            }

            void OnDisable()
            {
                if (barRoot) Hovered = false;
                else if (over) { over = false; Instance?.ShowTip(null, null); transform.localScale = Vector3.one; }
            }

            void Update()
            {
                if (barRoot) return;
                var k = Mathf.Clamp01(Time.unscaledDeltaTime * 14);
                transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one * (over ? 1.05f : 1f), k);
                if (bg) bg.color = Color.Lerp(bg.color, over ? hover : normal, k);
                if (underline) { var c = underline.color; c.a = Mathf.Lerp(c.a, over ? 1 : 0, k); underline.color = c; }
            }
        }
    }
}
