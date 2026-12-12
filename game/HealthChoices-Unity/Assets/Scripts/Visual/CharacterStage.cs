using System.Collections.Generic;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HealthChoices.Visual
{
    /// <summary>
    /// Visual-novel style character busts on the stage. Two slots (left, right): the first person who speaks in a node
    /// takes the left slot, a second person the right one. The speaker is lit and slightly larger; the listener is dimmed.
    /// Portraits: Resources/Portraits/{SPEAKER}_{emotion set}.png (neutral, happy, worried, angry, surprised, sad, sly).
    /// </summary>
    public class CharacterStage : MonoBehaviour
    {
        class Slot
        {
            public RectTransform root; public Image img, shadow, rim; public string speaker, sprite, bucket;
            public float alpha, targetAlpha, light, targetLight, pop; public float x;
            public Sprite face, blink, talk; public float nextBlink, blinkUntil, nextFlap; public bool mouthOpen; public float tilt, targetTilt;
        }

        readonly Slot[] slots = new Slot[2];
        readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        VisualConfig config;

        public void Build(Transform parent, VisualConfig cfg)
        {
            config = cfg;
            for (int i = 0; i < 2; i++)
            {
                var s = new Slot();
                s.root = UIFactory.Rect(i == 0 ? "LeftBust" : "RightBust", parent);
                s.root.anchorMin = s.root.anchorMax = new Vector2(i == 0 ? 0 : 1, 0);
                s.root.pivot = new Vector2(0.5f, 0);
                s.root.sizeDelta = new Vector2(Size, Size);
                s.x = i == 0 ? 360 : -360;
                s.root.anchoredPosition = new Vector2(s.x, BaseY);
                s.rim = UIFactory.Panel("Rim", s.root, new Color(1, 1, 1, 0));
                s.rim.sprite = UIFactory.Radial(true, 0, 1.6f); s.rim.raycastTarget = false;
                s.rim.rectTransform.Place(new Vector2(-0.25f, 0.05f), new Vector2(1.25f, 1.15f));
                s.shadow = UIFactory.Panel("Shadow", s.root, new Color(0, 0, 0, 0));
                s.shadow.sprite = UIFactory.Radial(true, 0, 1.3f); s.shadow.raycastTarget = false;
                s.shadow.rectTransform.Place(new Vector2(-0.1f, -0.05f), new Vector2(1.1f, 0.7f));
                s.img = UIFactory.Panel("Bust", s.root, new Color(1, 1, 1, 0));
                s.img.rectTransform.Fill(); s.img.preserveAspect = true; s.img.raycastTarget = false;
                if (i == 1) s.img.rectTransform.localScale = new Vector3(-1, 1, 1); // face the other person
                slots[i] = s;
            }
        }

        const float Size = 700, BaseY = 150;
        Color light = Color.white, rimColor = new Color(1, 0.75f, 0.4f, 0);
        bool talking;

        /// <summary>Scene light on the characters (cool on the motorway, red in the crisis...) and the colour of the glow behind them.</summary>
        public void SetLight(Color tint, Color rim) { light = tint; rimColor = rim; }

        /// <summary>Mouth moves while a word is being said (driven by the karaoke subtitles / voice).</summary>
        public void SetTalking(bool on) => talking = on;

        /// <summary>Loudness of the voice clip now playing (0..1, or -1 for none). When set, the mouth follows the audio (lip sync).</summary>
        public System.Func<float> VoiceLevel;

        /// <summary>0 = left, 1 = right: the slot of the last speaker shown.</summary>
        public int LastSlot { get; private set; }

        public bool HasPortrait(string speaker) => Get(speaker, "neutral") != null;

        bool LastSlotIs(Slot s) => slots[LastSlot] == s;

        /// <summary>Shows the speaker (with the emotion of the line) and dims the other slot. Returns false if there is no art.</summary>
        public bool Speak(string speaker, string emotion)
        {
            var bucket = config.Bucket(emotion);
            var sprite = Get(speaker, bucket) ?? Get(speaker, "neutral");
            if (sprite == null) { DimAll(); return false; }
            var slot = System.Array.Find(slots, x => x.speaker == speaker);
            if (slot == null)
            {
                slot = slots[0].speaker == null ? slots[0] : slots[1].speaker == null ? slots[1] :
                       slots[0].targetLight < slots[1].targetLight ? slots[0] : slots[1];
                slot.speaker = speaker; slot.alpha = 0;
                slot.root.anchoredPosition = new Vector2(slot.x + (slot == slots[0] ? -140 : 140), BaseY - 40);
            }
            if (slot.sprite != speaker + bucket) { slot.pop = 1; slot.sprite = speaker + bucket; slot.targetTilt = bucket == "surprised" ? -4 : bucket == "angry" ? 3 : bucket == "sad" ? 2.5f : bucket == "happy" ? -1.5f : 0; }
            slot.face = sprite; slot.bucket = bucket;
            slot.blink = Get(speaker, bucket + "_blink"); slot.talk = Get(speaker, bucket + "_talk");
            slot.img.sprite = sprite;
            LastSlot = slot == slots[0] ? 0 : 1;
            foreach (var s in slots)
            {
                s.targetAlpha = s.speaker != null ? 1 : 0;
                s.targetLight = s == slot ? 1 : 0.45f;
            }
            return true;
        }

        public void DimAll() { foreach (var s in slots) s.targetLight = Mathf.Min(s.targetLight, 0.55f); }

        public void Clear() { talking = false; foreach (var s in slots) { s.speaker = null; s.targetAlpha = 0; s.sprite = null; } }

        public void HideNow() { foreach (var s in slots) { s.speaker = null; s.targetAlpha = s.alpha = 0; s.sprite = null; s.img.color = new Color(1, 1, 1, 0); } }

        Sprite Get(string speaker, string bucket)
        {
            var key = speaker + "_" + bucket;
            if (cache.TryGetValue(key, out var sp)) return sp;
            var t = Resources.Load<Texture2D>("Portraits/" + key);
            return cache[key] = t ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0)) : null;
        }

        void Update()
        {
            var dt = Time.unscaledDeltaTime;
            foreach (var s in slots)
            {
                if (s == null) continue;
                s.alpha = Mathf.MoveTowards(s.alpha, s.targetAlpha, dt * 3.5f);
                s.light = Mathf.MoveTowards(s.light, s.targetLight, dt * 3f);
                s.pop = Mathf.MoveTowards(s.pop, 0, dt * 4f);
                var l = Mathf.Lerp(0.35f, 0.98f, s.light);
                s.img.color = new Color(l * light.r, l * light.g, l * light.b, s.alpha);
                s.shadow.color = new Color(0, 0, 0, s.alpha * 0.55f);
                s.rim.color = new Color(rimColor.r, rimColor.g, rimColor.b, s.alpha * rimColor.a * Mathf.Lerp(0.4f, 1f, s.light));
                // blink, mouth, small head tilt for the emotion, breathing
                var now = Time.unscaledTime;
                if (s.nextBlink <= 0) s.nextBlink = now + Random.Range(1.5f, 4.5f);
                if (now >= s.nextBlink) { s.blinkUntil = now + 0.13f; s.nextBlink = now + Random.Range(2.2f, 5.5f); }
                var speakingNow = talking && s.light > 0.9f && s.speaker != null && LastSlotIs(s);
                var level = VoiceLevel != null ? VoiceLevel() : -1f;
                if (speakingNow && level >= 0)
                {
                    // lip sync: open on loud syllables, close in the gaps (hysteresis + a minimum hold so it doesn't buzz)
                    var open = s.mouthOpen ? level > 0.22f : level > 0.38f;
                    if (open != s.mouthOpen && now >= s.nextFlap) { s.mouthOpen = open; s.nextFlap = now + 0.055f; }
                }
                else if (speakingNow && now >= s.nextFlap) { s.mouthOpen = !s.mouthOpen; s.nextFlap = now + Random.Range(0.08f, 0.16f); }
                if (!speakingNow) s.mouthOpen = false;
                var frame = now < s.blinkUntil && s.blink ? s.blink : s.mouthOpen && s.talk ? s.talk : s.face;
                if (frame && s.img.sprite != frame) s.img.sprite = frame;
                s.tilt = Mathf.Lerp(s.tilt, s.targetTilt + (speakingNow ? Mathf.Sin(now * 2.1f) * 1.2f : 0), dt * 4f);
                var scale = Mathf.Lerp(0.9f, 1f, s.light) * (1 + Mathf.Sin(s.pop * Mathf.PI) * 0.035f);
                var breath = 1 + Mathf.Sin(now * 1.3f + (s == slots[0] ? 0 : 1.7f)) * 0.008f;
                s.root.localScale = new Vector3(scale, scale * breath, 1);
                s.root.localRotation = Quaternion.Euler(0, 0, s == slots[0] ? s.tilt : -s.tilt);
                var p = s.root.anchoredPosition;
                var breathe = Mathf.Sin(now * 1.3f + (s == slots[0] ? 0 : 1.7f)) * 3f;
                var exitX = s.targetAlpha <= 0 ? (s == slots[0] ? -160 : 160) : 0;
                s.root.anchoredPosition = new Vector2(Mathf.Lerp(p.x, s.x + exitX, dt * 6f), BaseY + breathe + (speakingNow ? 4 : 0));
                if (s.alpha <= 0 && s.targetAlpha <= 0) s.speaker = null;
            }
        }
    }
}
