using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HealthChoices.UI
{
    /// <summary>Small helpers that build uGUI from code, so the scene template has no hand-made UI to maintain.</summary>
    public static class UIFactory
    {
        static Font font, titleFont;
        /// <summary>Body font: Atkinson Hyperlegible (Braille Institute, OFL), made for low-vision readers. Falls back to Unity's built-in font.</summary>
        public static Font Font => font ? font : (font = Resources.Load<Font>("Fonts/AtkinsonHyperlegible-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        /// <summary>Display font for titles and HUD numbers: Bebas Neue (OFL).</summary>
        public static Font TitleFont => titleFont ? titleFont : (titleFont = Resources.Load<Font>("Fonts/BebasNeue-Regular") ?? Font);

        public static class Palette
        {
            public static readonly Color Bg = Hex("#0A0F18");
            public static readonly Color Panel = Hex("#0C121CE0");
            public static readonly Color Solid = Hex("#0E1522F2");
            public static readonly Color PanelLight = Hex("#1A2436F2");
            public static readonly Color Button = Hex("#1B2638E6");
            public static readonly Color ButtonHover = Hex("#2A3A56");
            public static readonly Color Locked = Hex("#121824D0");
            public static readonly Color Accent = Hex("#4FB6E8");   // calm medical blue (was amber)
            /// <summary>Caution / partly right: soft coral, between Good and Danger.</summary>
            public static readonly Color Warn = Hex("#F28B6E");
            public static readonly Color Danger = Hex("#E5534B");
            public static readonly Color Good = Hex("#4CC38A");
            public static readonly Color Text = Hex("#EDEFF3");
            public static readonly Color Muted = Hex("#9AA4B5");
        }

        public static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        public static Canvas CreateCanvas(string name, int sortOrder)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            var scaler = go.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Anchors in 0..1, offsets in reference pixels.</summary>
        public static RectTransform Place(this RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
            return rt;
        }

        public static RectTransform Fill(this RectTransform rt, float pad = 0) =>
            rt.Place(Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -pad));

        public static UnityEngine.UI.Image Panel(string name, Transform parent, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.color = color;
            return img;
        }

        /// <summary>A panel with rounded corners (9-sliced procedural sprite).</summary>
        public static UnityEngine.UI.Image RoundPanel(string name, Transform parent, Color color, float radiusScale = 1f)
        {
            var img = Panel(name, parent, color);
            Round(img, radiusScale);
            return img;
        }

        public static UnityEngine.UI.Image Round(UnityEngine.UI.Image img, float radiusScale = 1f)
        {
            img.sprite = Rounded; img.type = UnityEngine.UI.Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.05f, radiusScale);
            return img;
        }

        static Sprite rounded;
        /// <summary>64x64 white rounded rectangle, radius 20 px, sliced.</summary>
        public static Sprite Rounded
        {
            get
            {
                if (rounded) return rounded;
                const int n = 64; const float r = 20f;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float cx = Mathf.Clamp(x + 0.5f, r, n - r), cy = Mathf.Clamp(y + 0.5f, r, n - r);
                        var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d + 0.5f) * 255));
                    }
                t.SetPixels32(px); t.Apply();
                return rounded = Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, Sprite> radial = new System.Collections.Generic.Dictionary<string, Sprite>();
        /// <summary>Radial gradient: alpha 0 in the middle rising to 1 at the edge (vignette), or the inverse (glow).</summary>
        public static Sprite Radial(bool glow, float inner = 0.35f, float power = 1.6f)
        {
            var key = $"{glow}{inner}{power}";
            if (radial.TryGetValue(key, out var s)) return s;
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    var a = Mathf.Pow(Mathf.Clamp01((d - inner) / (1.42f - inner)), power);
                    if (glow) a = Mathf.Pow(Mathf.Clamp01(1 - d), power);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return radial[key] = Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one * 0.5f);
        }

        static Sprite vgrad;
        /// <summary>Vertical gradient, transparent at the top, opaque at the bottom.</summary>
        public static Sprite VerticalGradient
        {
            get
            {
                if (vgrad) return vgrad;
                var t = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) t.SetPixel(0, y, new Color(1, 1, 1, Mathf.SmoothStep(1, 0, y / 63f)));
                t.Apply();
                return vgrad = Sprite.Create(t, new Rect(0, 0, 1, 64), Vector2.one * 0.5f);
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, Sprite> icons = new System.Collections.Generic.Dictionary<string, Sprite>();
        /// <summary>White Lucide icon from Resources/Icons (tint it with Image.color).</summary>
        public static Sprite Icon(string name)
        {
            if (icons.TryGetValue(name, out var s)) return s;
            var t = Resources.Load<Texture2D>("Icons/" + name);
            return icons[name] = t ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.one * 0.5f) : null;
        }

        public static UnityEngine.UI.Image IconImage(string name, Transform parent, string icon, Color color, float size)
        {
            var img = Panel(name, parent, color);
            img.sprite = Icon(icon); img.preserveAspect = true; img.raycastTarget = false;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            var le = img.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredWidth = le.minWidth = size; le.preferredHeight = le.minHeight = size;
            return img;
        }

        public static T Shadow<T>(T g, float dist = 2f, float alpha = 0.8f) where T : Graphic
        {
            var sh = g.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            sh.effectColor = new Color(0, 0, 0, alpha); sh.effectDistance = new Vector2(dist, -dist);
            return g;
        }

        public static UnityEngine.UI.Text Label(string name, Transform parent, string text, int size, Color color,
            TextAnchor align = TextAnchor.UpperLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<UnityEngine.UI.Text>();
            t.font = Font; t.text = text; t.fontSize = size; t.color = color; t.alignment = align; t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true; t.raycastTarget = false; t.lineSpacing = 1.1f;
            return t;
        }

        public static UnityEngine.UI.VerticalLayoutGroup VLayout(GameObject go, float spacing, int pad, TextAnchor align = TextAnchor.UpperLeft)
        {
            var v = go.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(pad, pad, pad, pad); v.childAlignment = align;
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return v;
        }

        public static UnityEngine.UI.HorizontalLayoutGroup HLayout(GameObject go, float spacing, int pad, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var h = go.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.spacing = spacing; h.padding = new RectOffset(pad, pad, pad, pad); h.childAlignment = align;
            h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            return h;
        }

        public static void FitHeight(GameObject go)
        {
            var f = go.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            f.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
        }

        public static UnityEngine.UI.LayoutElement Size(GameObject go, float minHeight = -1, float preferredWidth = -1, float flexibleWidth = -1)
        {
            var le = go.GetComponent<UnityEngine.UI.LayoutElement>();
            if (le == null) le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            if (minHeight >= 0) le.minHeight = minHeight;
            if (preferredWidth >= 0) le.preferredWidth = preferredWidth;
            if (flexibleWidth >= 0) le.flexibleWidth = flexibleWidth;
            return le;
        }

        /// <summary>Raised on every button click (used for the click sound).</summary>
        public static event System.Action ButtonClicked;

        /// <summary>A button whose height grows with its (wrapping) text. Put it inside a layout group.</summary>
        /// <summary>Narrow side padding for buttons packed in a row, so short labels ("Quit", "100 %") do not wrap.</summary>
        public static UnityEngine.UI.Button Tight(UnityEngine.UI.Button b, int side = 6)
        {
            var v = b.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            if (v != null) v.padding = new RectOffset(side, side, v.padding.top, v.padding.bottom);
            return b;
        }

        public static UnityEngine.UI.Button Button(string name, Transform parent, string text, UnityAction onClick,
            int size = 30, Color? bg = null, TextAnchor align = TextAnchor.MiddleLeft, float minHeight = 72)
        {
            var img = RoundPanel(name, parent, bg ?? Palette.Button, 0.6f);
            var btn = img.gameObject.AddComponent<UnityEngine.UI.Button>();
            btn.onClick.AddListener(() => ButtonClicked?.Invoke());
            var colors = btn.colors;
            colors.normalColor = new Color(0.8f, 0.8f, 0.8f); colors.highlightedColor = Color.white; colors.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            colors.selectedColor = new Color(0.8f, 0.8f, 0.8f); colors.colorMultiplier = 1f; colors.fadeDuration = 0.08f;
            btn.colors = colors;
            var v = VLayout(img.gameObject, 4, 18, align);
            v.padding = new RectOffset(28, 28, 16, 16);
            Size(img.gameObject, minHeight);
            Label("Label", img.transform, text, size, Palette.Text, align);
            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        /// <summary>ScrollRect with a vertical content column. Returns the Content transform.</summary>
        public static RectTransform Scroll(string name, Transform parent, out UnityEngine.UI.ScrollRect scroll, int pad = 40, float spacing = 18)
        {
            var root = Rect(name, parent);
            scroll = root.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            scroll.horizontal = false; scroll.scrollSensitivity = 40; scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            var viewport = Panel("Viewport", root, new Color(1, 1, 1, 0.003f)).rectTransform.Fill();
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero; content.offsetMax = Vector2.zero;
            VLayout(content.gameObject, spacing, pad);
            FitHeight(content.gameObject);
            scroll.viewport = viewport; scroll.content = content;
            return content;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.Destroy(t.GetChild(i).gameObject);
        }
    }
}
