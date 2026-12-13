using System.Collections;
using System.Collections.Generic;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HealthChoices.Visual
{
    /// <summary>
    /// Everything that makes a node look and sound like a place: background crossfade with a slow Ken Burns zoom and
    /// mouse parallax, rain, fluorescent / sign light flicker, ambulance lights, crisis pulse, vignette, low-HP red
    /// vignette, screen shake, fades and the ambience / music / sound-effect players. Built from code on the game canvas.
    /// </summary>
    public class SceneFX : MonoBehaviour
    {
        public static bool Calm; // autoplay screenshots: no shake

        RectTransform bgRoot, rainRoot, stageTarget, barTop, barBottom;
        RawImage grain;
        float barTarget, barSize, push;
        /// <summary>Layer that moves with the background photo (zoom, pan, parallax): put clickable hotspots here.</summary>
        public RectTransform HotspotLayer { get; private set; }
        Image bgBase;
        /// <summary>World mode: the 3D hub / drive camera shows through (no 2D background, no 2D rain, no flicker overlay).</summary>
        public bool WorldMode { get; private set; }
        public void SetWorldMode(bool on)
        {
            WorldMode = on;
            if (bgBase) bgBase.enabled = !on;
            if (bgRoot) bgRoot.gameObject.SetActive(!on);
            if (bottomShade) bottomShade.enabled = !on;
            if (vignette) vignette.enabled = !on;
            if (on) { rainTarget = rainAlpha = 0; flickerMode = null; }
        }
        Image bottomShade;
        Image bgA, bgB, flicker, flickerDark, sirenL, sirenR, crisisTint, vignette, lowHp, flash, fade;
        string bgKey;
        float bgStart, bgDim = 1f;
        Vector2 kbFrom, kbTo; float kbZoomFrom = 1.03f, kbZoomTo = 1.1f;
        const float KenBurnsSeconds = 28f;

        readonly List<RectTransform> drops = new List<RectTransform>();
        readonly List<float> dropSpeed = new List<float>();
        float rainAlpha, rainTarget;

        string flickerMode; float nextFlicker, flickerUntil;
        bool siren, crisis;
        float hpIntensity, flashAlpha, shakeAmount, shakeUntil;

        AudioSource ambA, ambB, music, sfx, heart;
        string ambKey, musicKey;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        // =====================================================================
        // Build
        // =====================================================================

        /// <summary>Layers behind the game UI.</summary>
        public void BuildBack(Transform root)
        {
            bgBase = UIFactory.Panel("BgBase", root, UIFactory.Palette.Bg);
            bgBase.rectTransform.Fill();
            bgRoot = UIFactory.Rect("BgRoot", root).Fill();
            bgA = BgImage("BgA"); bgB = BgImage("BgB");
            HotspotLayer = UIFactory.Rect("Hotspots", bgRoot).Fill();
            var hfit = HotspotLayer.gameObject.AddComponent<AspectRatioFitter>();
            hfit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; hfit.aspectRatio = 16f / 9f;

            crisisTint = Full("CrisisTint", root, new Color(0.6f, 0, 0.05f, 0));
            flicker = Full("Flicker", root, new Color(1, 0.8f, 0.5f, 0));
            flickerDark = Full("FlickerDark", root, new Color(0, 0, 0, 0));
            sirenL = Glow("SirenL", root, new Color(1, 0.1f, 0.1f, 0), new Vector2(0, 1));
            sirenR = Glow("SirenR", root, new Color(0.15f, 0.35f, 1, 0), new Vector2(1, 1));

            rainRoot = UIFactory.Rect("Rain", root).Fill();
            rainRoot.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            for (int i = 0; i < 170; i++)
            {
                var d = UIFactory.Panel("Drop", rainRoot, new Color(0.78f, 0.86f, 1f, Random.Range(0.12f, 0.32f)));
                d.raycastTarget = false;
                var rt = d.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                var near = Random.value;
                rt.sizeDelta = new Vector2(near > 0.85f ? 3 : 2, Mathf.Lerp(34, 110, near));
                rt.localRotation = Quaternion.Euler(0, 0, 11);
                rt.anchoredPosition = new Vector2(Random.Range(0, 2100f), Random.Range(-100, 1200f));
                drops.Add(rt); dropSpeed.Add(Mathf.Lerp(1300, 2600, near));
            }

            var gradient = bottomShade = UIFactory.Panel("BottomShade", root, new Color(0, 0, 0, 0.75f));
            gradient.sprite = UIFactory.VerticalGradient; gradient.raycastTarget = false;
            gradient.rectTransform.Place(Vector2.zero, new Vector2(1, 0.42f));
            vignette = Full("Vignette", root, new Color(0, 0, 0, 0.85f));
            vignette.sprite = UIFactory.Radial(false, 0.45f, 1.4f);

            // Film grain: a tiled noise texture jittered every frame
            var gt = new Texture2D(256, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[256 * 256];
            for (int i = 0; i < px.Length; i++) { var v = (byte)Random.Range(0, 256); px[i] = new Color32(v, v, v, (byte)Random.Range(0, 256)); }
            gt.SetPixels32(px); gt.Apply();
            var gg = new GameObject("Grain", typeof(RectTransform), typeof(RawImage));
            gg.transform.SetParent(root, false);
            grain = gg.GetComponent<RawImage>(); grain.texture = gt; grain.raycastTarget = false;
            grain.color = new Color(1, 1, 1, 0.07f);
            ((RectTransform)gg.transform).Fill();

            // Letterbox bars (cinema framing), behind the HUD
            barTop = UIFactory.Panel("BarTop", root, Color.black).rectTransform;
            barTop.Place(new Vector2(0, 1), new Vector2(1, 1)); barTop.pivot = new Vector2(0.5f, 1);
            barBottom = UIFactory.Panel("BarBottom", root, Color.black).rectTransform;
            barBottom.Place(new Vector2(0, 0), new Vector2(1, 0)); barBottom.pivot = new Vector2(0.5f, 0);
            barTop.GetComponent<Image>().raycastTarget = barBottom.GetComponent<Image>().raycastTarget = false;
        }

        /// <summary>Letterbox bar height in reference pixels (0 = off). Animated.</summary>
        public void Letterbox(float height, bool instant = false) { barTarget = height; if (instant || Calm) barSize = height; }

        /// <summary>A small camera push-in (new beat in the same place).</summary>
        public void PushIn(float amount = 0.035f) => push = Mathf.Max(push, amount);

        /// <summary>Hard cut for the crisis: white flash, impact, ringing ears, shake.</summary>
        public void CrisisCut()
        {
            flashAlpha = 0.9f; flashWhite = true;
            Sfx("sfx_impact", 0.8f); Sfx("sfx_tinnitus", 0.35f);
            Shake(26, 0.8f); PushIn(0.08f); Letterbox(120);
        }
        bool flashWhite;

        /// <summary>White flash (headlights, camera flash).</summary>
        public void FlashWhite(float alpha = 0.9f) { flashAlpha = alpha; flashWhite = true; }

        /// <summary>Layers above the game UI (low-HP vignette, damage flash, fade to black).</summary>
        public void BuildFront(Transform root, RectTransform stage)
        {
            stageTarget = stage;
            lowHp = Full("LowHp", root, new Color(0.75f, 0, 0.02f, 0));
            lowHp.sprite = UIFactory.Radial(false, 0.25f, 1.2f);
            flash = Full("Flash", root, new Color(0.8f, 0.05f, 0.05f, 0));
            fade = Full("Fade", root, new Color(0, 0, 0, 1));

            ambA = Source(true); ambB = Source(true); music = Source(true); sfx = Source(false); heart = Source(true);
            heart.clip = Clip("amb_heartbeat"); heart.volume = 0;
            UIFactory.ButtonClicked += () => Sfx("sfx_click", 0.35f);
        }

        Image BgImage(string name)
        {
            var img = UIFactory.Panel(name, bgRoot, Color.white);
            img.raycastTarget = false; img.enabled = false;
            var fit = img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = 16f / 9f;
            return img;
        }

        static Image Full(string name, Transform root, Color c)
        {
            var img = UIFactory.Panel(name, root, c);
            img.raycastTarget = false; img.rectTransform.Fill();
            return img;
        }

        static Image Glow(string name, Transform root, Color c, Vector2 anchor)
        {
            var img = UIFactory.Panel(name, root, c);
            img.sprite = UIFactory.Radial(true, 0, 1.8f); img.raycastTarget = false;
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = anchor;
            img.rectTransform.sizeDelta = new Vector2(1500, 1500);
            img.rectTransform.anchoredPosition = Vector2.zero;
            return img;
        }

        AudioSource Source(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = loop; s.playOnAwake = false; s.spatialBlend = 0; s.volume = 0;
            return s;
        }

        // =====================================================================
        // Public API
        // =====================================================================

        /// <summary>Applies a node / phase look (background, weather, light, sound).</summary>
        public void Apply(Look look, bool instant = false)
        {
            look = look ?? new Look();
            if (!WorldMode) SetBackground(look.bg, 1f, instant);
            rainTarget = look.rain == true && !WorldMode ? 1 : 0;
            if (instant) rainAlpha = rainTarget;
            flickerMode = WorldMode ? null : look.flicker;
            siren = look.siren == true;
            crisis = look.crisis == true;
            Ambience(look.ambience);
            if (look.music != null) Music(look.music);
        }

        public void SetBackground(string key, float dim = 1f, bool instant = false)
        {
            bgDim = dim;
            if (string.IsNullOrEmpty(key) || key == bgKey) return;
            var sprite = Load(key);
            if (sprite == null) return;
            bgKey = key;
            // old image goes to the back, new one fades in on top
            var front = bgB; bgB = bgA; bgA = front;
            bgA.transform.SetAsLastSibling();
            bgA.sprite = sprite; bgA.enabled = true;
            bgA.color = new Color(bgDim, bgDim, bgDim, instant ? 1 : 0);
            bgStart = Time.time;
            kbFrom = new Vector2(Random.Range(-30f, 30f), Random.Range(-14f, 14f));
            kbTo = new Vector2(Random.Range(-30f, 30f), Random.Range(-14f, 14f));
            kbZoomFrom = Random.Range(1.07f, 1.09f); kbZoomTo = kbZoomFrom + Random.Range(0.04f, 0.07f);
        }

        public static Sprite Load(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var s = Resources.Load<Sprite>("Backgrounds/" + key);
            if (s != null) return s;
            var t = Resources.Load<Texture2D>("Backgrounds/" + key);
            return t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.one * 0.5f) : null;
        }

        public void Ambience(string key)
        {
            if (key == ambKey) return;
            ambKey = key;
            var next = ambA.isPlaying && ambA.volume > 0.01f ? ambB : ambA;
            var prev = next == ambA ? ambB : ambA;
            var clip = Clip(key);
            StartCoroutine(Crossfade(prev, next, clip, 0.55f, 1.5f));
        }

        public void Music(string key, float volume = 0.45f)
        {
            if (key == musicKey) return;
            musicKey = key;
            StartCoroutine(Crossfade(music, music, Clip(key), volume, 1.2f));
        }

        public void StopMusic() { musicKey = null; StartCoroutine(Crossfade(music, music, null, 0, 1.5f)); }

        IEnumerator Crossfade(AudioSource from, AudioSource to, AudioClip clip, float volume, float seconds)
        {
            var v0 = from.volume;
            if (from == to)
            {
                for (float t = 0; t < seconds / 2; t += Time.unscaledDeltaTime) { from.volume = Mathf.Lerp(v0, 0, t / (seconds / 2)); yield return null; }
                from.Stop();
                if (clip == null) yield break;
                to.clip = clip; to.Play();
                for (float t = 0; t < seconds / 2; t += Time.unscaledDeltaTime) { to.volume = Mathf.Lerp(0, volume, t / (seconds / 2)); yield return null; }
                to.volume = volume;
                yield break;
            }
            if (clip != null) { to.clip = clip; to.volume = 0; to.Play(); }
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                var k = t / seconds;
                from.volume = Mathf.Lerp(v0, 0, k);
                if (clip != null) to.volume = Mathf.Lerp(0, volume, k);
                yield return null;
            }
            from.volume = 0; from.Stop();
            if (clip != null) to.volume = volume;
        }

        public void Sfx(string key, float volume = 0.7f)
        {
            var c = Clip(key);
            if (c != null) sfx.PlayOneShot(c, volume);
        }

        AudioClip Clip(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!clips.TryGetValue(key, out var c)) clips[key] = c = Resources.Load<AudioClip>("Audio/" + key);
            return c;
        }

        /// <summary>HP feedback: red vignette below 5 HP, heartbeat, and a hit (shake + red flash) when HP drops.</summary>
        public void SetHp(int hp, int max, int delta)
        {
            // low-health vignette from half health down (the line between the middle and the worst ending)
            var half = max * 0.5f;
            hpIntensity = hp <= half ? Mathf.Lerp(0.35f, 1f, 1f - hp / half) : 0f;
            if (delta < 0)
            {
                var steps = -delta * 20f / max;          // one step = 5 health on the 100 scale
                Shake(Mathf.Clamp(steps * 7f, 8, 26), 0.45f);
                flashAlpha = Mathf.Clamp(0.12f * steps, 0.15f, 0.45f);
                Sfx("sfx_whoosh", 0.25f);
            }
        }

        public void Shake(float amount, float seconds) { shakeAmount = amount; shakeUntil = Time.unscaledTime + seconds; }

        public void FadeInAsync(float seconds = 0.6f) => StartCoroutine(FadeIn(seconds));
        public IEnumerator FadeOut(float seconds = 0.45f) { yield return FadeTo(1, seconds); }
        public IEnumerator FadeIn(float seconds = 0.6f) { yield return FadeTo(0, seconds); }

        IEnumerator FadeTo(float target, float seconds)
        {
            fade.raycastTarget = target > 0.5f;
            if (Calm) seconds *= 0.3f;
            var a0 = fade.color.a;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0, 0, 0, Mathf.Lerp(a0, target, t / seconds));
                yield return null;
            }
            fade.color = new Color(0, 0, 0, target);
        }

        // =====================================================================
        // Per-frame animation
        // =====================================================================

        void Update()
        {
            var dt = Time.unscaledDeltaTime;
            var now = Time.unscaledTime;

            // Background crossfade + Ken Burns + parallax
            if (bgA != null && bgA.enabled)
            {
                var a = Mathf.MoveTowards(bgA.color.a, 1, dt / 1.1f);
                bgA.color = new Color(bgDim, bgDim, bgDim, a);
                if (a >= 1 && bgB.enabled) bgB.enabled = false;
                else if (bgB.enabled) bgB.color = new Color(bgDim, bgDim, bgDim, 1);
            }
            var k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((Time.time - bgStart) / KenBurnsSeconds));
            var mouse = Application.isFocused ? (Vector2)Input.mousePosition : new Vector2(Screen.width / 2f, Screen.height / 2f);
            var par = new Vector2(mouse.x / Mathf.Max(1, Screen.width) - 0.5f, mouse.y / Mathf.Max(1, Screen.height) - 0.5f);
            var pulse = crisis ? Mathf.Pow(Mathf.Abs(Mathf.Sin(now * 2.6f)), 8) : 0;
            var shake = !Calm && now < shakeUntil ? Random.insideUnitCircle * shakeAmount * ((shakeUntil - now) / 0.45f) : Vector2.zero;
            if (crisis && !Calm) shake += Random.insideUnitCircle * 1.5f;
            if (bgRoot != null)
            {
                push = Mathf.MoveTowards(push, 0, dt * 0.012f);
                bgRoot.localScale = Vector3.one * (Mathf.Lerp(kbZoomFrom, kbZoomTo, k) + pulse * 0.012f + Mathf.SmoothStep(0, 1, push / 0.08f) * 0.08f);
                bgRoot.anchoredPosition = Vector2.Lerp(kbFrom, kbTo, k) - par * 26f + shake;
            }
            if (stageTarget != null) stageTarget.anchoredPosition = shake * 0.6f;

            // Grain + letterbox
            if (grain != null) grain.uvRect = new Rect(Random.value, Random.value, Screen.width / 256f, Screen.height / 256f);
            barSize = Mathf.Lerp(barSize, barTarget, dt * 3f);
            if (barTop != null) { barTop.sizeDelta = new Vector2(0, barSize); barBottom.sizeDelta = new Vector2(0, barSize); }

            // Rain
            rainAlpha = Mathf.MoveTowards(rainAlpha, rainTarget, dt / 1.2f);
            if (rainRoot != null)
            {
                rainRoot.gameObject.SetActive(rainAlpha > 0.01f);
                if (rainAlpha > 0.01f)
                {
                    var size = rainRoot.rect.size;
                    rainRoot.GetComponent<CanvasGroup>().alpha = rainAlpha;
                    rainRoot.anchoredPosition = -par * 50f;
                    for (int i = 0; i < drops.Count; i++)
                    {
                        var p = drops[i].anchoredPosition;
                        p += new Vector2(-0.19f, -1f) * dropSpeed[i] * dt;
                        if (p.y < -120) p = new Vector2(Random.Range(0, size.x + 260), size.y + Random.Range(40, 260));
                        drops[i].anchoredPosition = p;
                    }
                }
            }

            // Light flicker
            var fl = 0f; var dark = 0f; var col = new Color(1, 0.8f, 0.5f);
            if (flickerMode == "tube")
            {
                col = new Color(0.85f, 0.95f, 1f);
                fl = 0.035f + Mathf.PerlinNoise(now * 3f, 0) * 0.03f;
                if (now > nextFlicker) { flickerUntil = now + Random.Range(0.05f, 0.35f); nextFlicker = now + Random.Range(2.5f, 7f); }
                if (now < flickerUntil) dark = Random.value < 0.5f ? 0.28f : 0.05f;
            }
            else if (flickerMode == "sign")
            {
                fl = 0.04f + Mathf.PerlinNoise(now * 1.7f, 3) * 0.06f;
                if (now > nextFlicker) { flickerUntil = now + Random.Range(0.08f, 0.5f); nextFlicker = now + Random.Range(4f, 10f); }
                if (now < flickerUntil) { dark = Random.value < 0.5f ? 0.18f : 0f; fl = 0; }
            }
            if (flicker != null) { flicker.color = new Color(col.r, col.g, col.b, fl); flickerDark.color = new Color(0, 0, 0, dark); }

            // Ambulance lights
            if (sirenL != null)
            {
                var s = siren ? 1f : 0f;
                var ph = now * Mathf.PI * 2.2f;
                sirenL.color = new Color(1, 0.08f, 0.1f, s * Mathf.Max(0, Mathf.Sin(ph)) * 0.38f);
                sirenR.color = new Color(0.15f, 0.35f, 1, s * Mathf.Max(0, -Mathf.Sin(ph)) * 0.38f);
            }

            // Crisis pulse
            if (crisisTint != null)
                crisisTint.color = new Color(0.55f, 0, 0.04f, Mathf.MoveTowards(crisisTint.color.a, crisis ? 0.12f + pulse * 0.22f : 0, dt * 2));

            // Low HP vignette + heartbeat
            if (lowHp != null)
            {
                var beat = Mathf.Pow(Mathf.Abs(Mathf.Sin(now * Mathf.Lerp(2.2f, 3.4f, hpIntensity))), 6);
                lowHp.color = new Color(0.7f, 0, 0.02f, hpIntensity * (0.45f + beat * 0.4f));
                flashAlpha = Mathf.MoveTowards(flashAlpha, 0, dt * 0.9f);
                if (flashAlpha <= 0.01f) flashWhite = false;
                flash.color = flashWhite ? new Color(1, 0.97f, 0.92f, flashAlpha) : new Color(0.8f, 0.05f, 0.05f, flashAlpha);
                var hv = crisis ? 0f : hpIntensity * 0.5f;
                if (hv > 0.01f && !heart.isPlaying && heart.clip != null) heart.Play();
                heart.volume = Mathf.MoveTowards(heart.volume, hv, dt * 0.5f);
                if (heart.volume < 0.01f && hv <= 0.01f && heart.isPlaying) heart.Stop();
            }
        }
    }
}
