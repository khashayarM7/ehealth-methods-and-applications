using System.Collections.Generic;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Visual
{
    /// <summary>
    /// Diegetic overlays in the top-centre of the screen: the car dashboard (warning light, clock, voice assistant),
    /// a phone call, a phone app screen and the blood-pressure monitor. Also builds the phone / product-label frames
    /// used by the Source Check panel.
    /// </summary>
    public class Overlays : MonoBehaviour
    {
        RectTransform root, current;
        string kind;
        float shownAt;
        Image blink;
        Text clock, callTimer;
        readonly List<RectTransform> bars = new List<RectTransform>();
        bool voiceActive;

        public bool Visible => current != null;
        public string Kind => kind;

        public void Build(Transform parent)
        {
            root = UIFactory.Rect("Overlays", parent);
            root.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-330, -590), new Vector2(330, -128));
        }

        public void Hide()
        {
            if (current != null) Destroy(current.gameObject);
            current = null; kind = null; blink = null; clock = callTimer = null; bars.Clear();
        }

        /// <summary>kind: car | call | app | monitor.</summary>
        public void Show(string what, string title, string body)
        {
            if (what == kind) return;
            Hide();
            if (string.IsNullOrEmpty(what)) return;
            kind = what; shownAt = Time.unscaledTime;
            switch (what)
            {
                case "car": current = Car(); break;
                case "call": current = Call(title ?? "Phone"); break;
                case "app": current = App(title ?? "App", body); break;
                case "monitor": current = Monitor(title ?? "--/--"); break;
                default: kind = null; break;
            }
        }

        /// <summary>The voice assistant / caller is talking: animate the waveform.</summary>
        public void Voice(bool on) => voiceActive = on;

        // ---------------------------------------------------------------------

        RectTransform Card(string name, Vector2 size, Color bg)
        {
            var img = UIFactory.RoundPanel(name, root, bg, 1.2f);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = size; rt.anchoredPosition = new Vector2(0, 0);
            UIFactory.Shadow(img, 6, 0.6f);
            return rt;
        }

        static Text Txt(Transform p, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter, bool title = false)
        {
            var t = UIFactory.Label("T", p, s, size, c, a);
            if (title) t.font = UIFactory.TitleFont;
            return t;
        }

        RectTransform Car()
        {
            var rt = Card("Dashboard", new Vector2(560, 150), new Color(0.02f, 0.03f, 0.05f, 0.82f));
            blink = UIFactory.IconImage("Warn", rt, "triangle-alert", P.Accent, 64);
            blink.rectTransform.anchorMin = blink.rectTransform.anchorMax = new Vector2(0, 0.5f);
            blink.rectTransform.anchoredPosition = new Vector2(70, 8);
            var w = Txt(rt, "ENGINE", 22, P.Accent, TextAnchor.MiddleCenter, true);
            w.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(20, 8), new Vector2(120, 40));
            clock = Txt(rt, "23:40", 64, new Color(0.55f, 0.9f, 1f), TextAnchor.MiddleCenter, true);
            clock.rectTransform.Place(new Vector2(0.25f, 0), new Vector2(0.6f, 1));
            var fuel = UIFactory.IconImage("Fuel", rt, "fuel", new Color(0.55f, 0.9f, 1f, 0.8f), 40);
            fuel.rectTransform.anchorMin = fuel.rectTransform.anchorMax = new Vector2(0.68f, 0.5f);
            fuel.rectTransform.anchoredPosition = new Vector2(0, 20);
            var km = Txt(rt, "20 km", 22, new Color(0.55f, 0.9f, 1f, 0.8f));
            km.rectTransform.Place(new Vector2(0.6f, 0), new Vector2(0.76f, 0.45f));
            Waveform(rt, new Vector2(0.78f, 0.2f), new Vector2(0.97f, 0.8f), new Color(0.6f, 0.5f, 1f));
            return rt;
        }

        RectTransform Call(string title)
        {
            var rt = Card("Call", new Vector2(640, 190), new Color(0.05f, 0.08f, 0.1f, 0.92f));
            var ring = UIFactory.RoundPanel("Avatar", rt, UIFactory.Hex("#2E7D7D"), 3f);
            ring.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, -60), new Vector2(148, 60));
            var head = UIFactory.IconImage("Icon", ring.transform, "headset", Color.white, 70);
            head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            head.rectTransform.anchoredPosition = Vector2.zero;
            var t = Txt(rt, title, 26, P.Text, TextAnchor.UpperLeft); t.fontStyle = FontStyle.Bold;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(170, -70), new Vector2(-110, -22));
            callTimer = Txt(rt, "00:00", 26, new Color(0.55f, 0.9f, 0.8f), TextAnchor.UpperLeft);
            callTimer.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(170, -110), new Vector2(-110, -74));
            Waveform(rt, new Vector2(0, 0), new Vector2(0.75f, 0), new Color(0.4f, 0.85f, 0.75f), new Vector2(170, 22), new Vector2(0, 62));
            var hang = UIFactory.RoundPanel("HangUp", rt, P.Danger, 3f);
            hang.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-100, -38), new Vector2(-24, 38));
            var ph = UIFactory.IconImage("Icon", hang.transform, "phone", Color.white, 40);
            ph.rectTransform.anchorMin = ph.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ph.rectTransform.anchoredPosition = Vector2.zero; ph.rectTransform.localRotation = Quaternion.Euler(0, 0, 135);
            return rt;
        }

        RectTransform App(string title, string body)
        {
            var rt = Card("Phone", new Vector2(400, 460), new Color(0.03f, 0.03f, 0.04f, 0.96f));
            var screen = UIFactory.RoundPanel("Screen", rt, UIFactory.Hex("#F6F7FB"), 0.9f).rectTransform;
            screen.Fill(12);
            StatusBar(screen, new Color(0.1f, 0.1f, 0.12f));
            var head = UIFactory.RoundPanel("AppBar", screen, UIFactory.Hex("#2F6FEB"), 0.5f).rectTransform;
            head.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -110), new Vector2(-10, -42));
            var h = UIFactory.IconImage("Logo", head, "heart-pulse", Color.white, 40);
            h.rectTransform.anchorMin = h.rectTransform.anchorMax = new Vector2(0, 0.5f); h.rectTransform.anchoredPosition = new Vector2(36, 0);
            var ht = Txt(head, title, 32, Color.white, TextAnchor.MiddleLeft); ht.fontStyle = FontStyle.Bold;
            ht.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(70, 0), Vector2.zero);
            var b = Txt(screen, body ?? "", 22, UIFactory.Hex("#1A1D24"), TextAnchor.UpperLeft);
            b.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(22, 90), new Vector2(-22, -126));
            var allow = UIFactory.RoundPanel("Allow", screen, UIFactory.Hex("#2F6FEB"), 0.5f).rectTransform;
            allow.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(22, 22), new Vector2(-22, 74));
            var at = Txt(allow, "Allow all", 26, Color.white); at.fontStyle = FontStyle.Bold; at.rectTransform.Fill();
            return rt;
        }

        RectTransform Monitor(string value)
        {
            var rt = Card("Monitor", new Vector2(460, 250), UIFactory.Hex("#E9ECEF"));
            var lcd = UIFactory.RoundPanel("Lcd", rt, UIFactory.Hex("#9FB59A"), 0.6f).rectTransform;
            lcd.Fill(22);
            var v = Txt(lcd, value, 110, UIFactory.Hex("#16221A"), TextAnchor.MiddleCenter, true);
            v.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 30), new Vector2(-10, 0));
            var u = Txt(lcd, "mmHg", 26, UIFactory.Hex("#16221A"), TextAnchor.LowerRight, true);
            u.rectTransform.Fill(12);
            blink = UIFactory.IconImage("Heart", lcd, "heart-pulse", UIFactory.Hex("#B3261E"), 42);
            blink.rectTransform.anchorMin = blink.rectTransform.anchorMax = new Vector2(0, 0); blink.rectTransform.anchoredPosition = new Vector2(36, 34);
            return rt;
        }

        void Waveform(RectTransform parent, Vector2 aMin, Vector2 aMax, Color c, Vector2 oMin = default, Vector2 oMax = default)
        {
            var w = UIFactory.Rect("Wave", parent).Place(aMin, aMax, oMin, oMax);
            var h = UIFactory.HLayout(w.gameObject, 5, 0);
            h.childControlHeight = false; h.childForceExpandHeight = false;
            for (int i = 0; i < 14; i++)
            {
                var bar = UIFactory.Panel("Bar", w, c);
                bar.raycastTarget = false;
                bars.Add(bar.rectTransform);
            }
        }

        public static void StatusBar(RectTransform screen, Color c)
        {
            var bar = UIFactory.Rect("StatusBar", screen).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -36), new Vector2(-18, -6));
            var t = UIFactory.Label("Time", bar, "23:52", 20, c, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Fill();
            var icons = new[] { "battery-low", "wifi", "signal" };
            for (int i = 0; i < icons.Length; i++)
            {
                var im = UIFactory.IconImage(icons[i], bar, icons[i], i == 0 ? P.Danger : c, 22);
                im.rectTransform.anchorMin = im.rectTransform.anchorMax = new Vector2(1, 0.5f);
                im.rectTransform.anchoredPosition = new Vector2(-14 - i * 30, 0);
            }
        }

        /// <summary>A phone with a browser bar, for Source Check. Returns the scrollable page content.</summary>
        public static RectTransform PhoneFrame(RectTransform panel, string url)
        {
            var body = UIFactory.RoundPanel("PhoneBody", panel, UIFactory.Hex("#050507"), 2.2f);
            body.rectTransform.Fill();
            UIFactory.Shadow(body, 10, 0.7f);
            var screen = UIFactory.RoundPanel("Screen", body.transform, UIFactory.Hex("#F3F4F7"), 1.6f).rectTransform.Fill(16);
            StatusBar(screen, UIFactory.Hex("#202228"));
            var urlBar = UIFactory.RoundPanel("Url", screen, UIFactory.Hex("#E2E4EA"), 1.5f).rectTransform;
            urlBar.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(18, -92), new Vector2(-18, -46));
            var lockI = UIFactory.IconImage("Lock", urlBar, "globe", UIFactory.Hex("#6B7080"), 22);
            lockI.rectTransform.anchorMin = lockI.rectTransform.anchorMax = new Vector2(0, 0.5f); lockI.rectTransform.anchoredPosition = new Vector2(24, 0);
            var u = UIFactory.Label("UrlText", urlBar, url ?? "", 20, UIFactory.Hex("#3A3F4C"), TextAnchor.MiddleLeft);
            u.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(46, 0), new Vector2(-10, 0));
            var page = UIFactory.Rect("Page", screen).Place(Vector2.zero, Vector2.one, new Vector2(0, 10), new Vector2(0, -98));
            var content = UIFactory.Scroll("Scroll", page, out _, 18, 10);
            ((RectTransform)content.parent.parent).Fill();
            return content;
        }

        /// <summary>A product pouch / label card, for Source Check on a product.</summary>
        public static RectTransform LabelFrame(RectTransform panel, string brand, string subtitle)
        {
            var body = UIFactory.RoundPanel("Pouch", panel, UIFactory.Hex("#7B2CBF"), 2f);
            body.rectTransform.Fill();
            UIFactory.Shadow(body, 10, 0.7f);
            var top = UIFactory.Rect("Brand", body.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -150), new Vector2(-24, -20));
            var b = UIFactory.Label("BrandText", top, brand ?? "", 74, Color.white, TextAnchor.UpperCenter);
            b.font = UIFactory.TitleFont; b.rectTransform.Fill();
            var s = UIFactory.Label("Sub", top, subtitle ?? "", 22, new Color(1, 0.85f, 1f), TextAnchor.LowerCenter, FontStyle.Italic);
            s.rectTransform.Fill();
            var paper = UIFactory.RoundPanel("Label", body.transform, UIFactory.Hex("#FBF7EE"), 1.2f).rectTransform;
            paper.Place(Vector2.zero, Vector2.one, new Vector2(18, 18), new Vector2(-18, -160));
            var content = UIFactory.Scroll("Scroll", paper, out _, 18, 10);
            ((RectTransform)content.parent.parent).Fill();
            return content;
        }

        void Update()
        {
            if (current == null) return;
            var t = Time.unscaledTime;
            if (blink != null) blink.color = new Color(blink.color.r, blink.color.g, blink.color.b, Mathf.PingPong(t * 2.2f, 1) > 0.45f ? 1 : 0.15f);
            if (callTimer != null) { var s = (int)(t - shownAt); callTimer.text = $"{s / 60:00}:{s % 60:00}"; }
            var active = voiceActive || kind == "call";
            for (int i = 0; i < bars.Count; i++)
            {
                var h = active ? 6 + Mathf.Abs(Mathf.Sin(t * (7 + i * 1.3f) + i)) * (voiceActive ? 38 : 12) : 6;
                bars[i].sizeDelta = new Vector2(bars[i].sizeDelta.x, Mathf.Lerp(bars[i].sizeDelta.y, h, Time.unscaledDeltaTime * 14));
            }
        }
    }
}
