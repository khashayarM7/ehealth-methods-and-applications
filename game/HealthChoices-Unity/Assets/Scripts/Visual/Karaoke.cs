using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HealthChoices.Visual
{
    /// <summary>
    /// Word-by-word ("karaoke") subtitles. A line is split into words; each word gets a start and end time:
    ///  - from Resources/Voice/{lineId}_words.json (an array of start times in seconds), when a recorded voice has exact timings;
    ///  - else spread over the voice clip length (longer words and punctuation pauses get more time);
    ///  - else spread over an estimated speaking time (about 14 characters a second).
    /// Render() returns rich text: spoken words bright, the current word highlighted, the rest dimmed.
    /// </summary>
    public class Karaoke
    {
        public struct Word { public int start, end; public float t0, t1; }
        public readonly List<Word> Words = new List<Word>();
        public float Duration { get; private set; }
        readonly string text;

        public Karaoke(string text, float clipLength, string lineId, float speed = 1f)
        {
            this.text = text ?? "";
            for (int i = 0; i < this.text.Length;)
            {
                while (i < this.text.Length && char.IsWhiteSpace(this.text[i])) i++;
                if (i >= this.text.Length) break;
                var s = i;
                while (i < this.text.Length && !char.IsWhiteSpace(this.text[i])) i++;
                Words.Add(new Word { start = s, end = i });
            }
            if (Words.Count == 0) { Duration = 0.5f; return; }

            // weights: letters + a pause after punctuation
            var talk = new float[Words.Count]; var pause = new float[Words.Count];
            for (int k = 0; k < Words.Count; k++)
            {
                var w = this.text.Substring(Words[k].start, Words[k].end - Words[k].start);
                talk[k] = Mathf.Max(2, w.Length) / 14f;
                var last = w[w.Length - 1];
                pause[k] = ".!?".IndexOf(last) >= 0 ? 0.38f : ",;:".IndexOf(last) >= 0 ? 0.2f : w.EndsWith("...") || last == '…' ? 0.45f : 0.04f;
            }
            float sum = 0; for (int k = 0; k < Words.Count; k++) sum += talk[k] + pause[k];
            Duration = clipLength > 0 ? clipLength : Mathf.Max(1.0f, sum / Mathf.Max(0.2f, speed));
            var scale = Duration / sum;

            var exact = LoadTimes(lineId);
            float t = 0;
            for (int k = 0; k < Words.Count; k++)
            {
                var w = Words[k];
                if (exact != null && k < exact.Length)
                {
                    w.t0 = exact[k];
                    w.t1 = k + 1 < exact.Length ? exact[k + 1] : Duration;
                }
                else { w.t0 = t; w.t1 = t + talk[k] * scale; t += (talk[k] + pause[k]) * scale; }
                Words[k] = w;
            }
        }

        static float[] LoadTimes(string lineId)
        {
            if (string.IsNullOrEmpty(lineId)) return null;
            var ta = Resources.Load<TextAsset>("Voice/" + lineId + "_words");
            if (!ta) return null;
            try { return Newtonsoft.Json.JsonConvert.DeserializeObject<float[]>(ta.text); } catch { return null; }
        }

        /// <summary>Index of the word being spoken at time t (-1 before the first, Count after the last).</summary>
        public int Current(float t)
        {
            if (Words.Count == 0 || t < Words[0].t0) return -1;
            if (t >= Duration) return Words.Count;
            for (int k = Words.Count - 1; k >= 0; k--) if (t >= Words[k].t0) return k;
            return -1;
        }

        /// <summary>True while a word is being said (not in a pause): drives the mouth of the speaker.</summary>
        public bool Speaking(float t)
        {
            var k = Current(t);
            return k >= 0 && k < Words.Count && t < Words[k].t1;
        }

        public string Render(float t, Color spoken, Color current, Color upcoming)
        {
            var k = Current(t);
            if (k >= Words.Count) return text;
            var sb = new StringBuilder();
            var cut1 = k < 0 ? 0 : Words[k].start;
            var cut2 = k < 0 ? 0 : Words[k].end;
            if (cut1 > 0) sb.Append(Wrap(text.Substring(0, cut1), spoken));
            if (k >= 0)
            {
                // the current word lights up as it is said
                var p = Mathf.Clamp01((t - Words[k].t0) / Mathf.Max(0.01f, Words[k].t1 - Words[k].t0));
                sb.Append(Wrap(text.Substring(cut1, cut2 - cut1), Color.Lerp(current, spoken, Mathf.SmoothStep(0.6f, 1f, p) * 0.5f)));
            }
            if (cut2 < text.Length) sb.Append(Wrap(text.Substring(cut2), upcoming));
            return sb.ToString();
        }

        static string Wrap(string s, Color c) => $"<color=#{ColorUtility.ToHtmlStringRGBA(c)}>{s}</color>";
    }
}
