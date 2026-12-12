using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace HealthChoices.Game
{
    /// <summary>
    /// Per-line audio hook. Looks up an AudioClip by line id (see LineIds), in this order:
    ///   1. Resources/Voice/{lineId}            (imported clip, any format Unity imports)
    ///   2. StreamingAssets/Voice/{lineId}.ogg|.wav|.mp3   (drop-in files, no reimport needed)
    /// If nothing is found the line is silent and the subtitle waits for a click.
    /// </summary>
    public class VoicePlayer : MonoBehaviour
    {
        static readonly string[] Exts = { ".ogg", ".wav", ".mp3" };
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        readonly HashSet<string> missing = new HashSet<string>();
        AudioSource source;

        public bool IsPlaying => source != null && source.isPlaying;
        public float Volume { get => source.volume; set => source.volume = value; }

        void Awake()
        {
            // own child object: audio filters act on every AudioSource of their GameObject, and music/ambience live on ours
            var go = new GameObject("Voice");
            go.transform.SetParent(transform, false);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        public void Stop() { if (source) source.Stop(); }

        // --- lip sync: loudness of what is playing right now, 0..1 relative to the loudest moment of this line
        readonly float[] buf = new float[512];
        float peak;

        /// <summary>-1 when no voice is playing, else 0..1: how loud the voice is at this moment (drives the mouth).</summary>
        public float Level { get; private set; } = -1;

        void Update()
        {
            if (source == null || !source.isPlaying) { Level = -1; peak = 0; return; }
            source.GetOutputData(buf, 0);
            float sum = 0; for (int i = 0; i < buf.Length; i++) sum += buf[i] * buf[i];
            var rms = Mathf.Sqrt(sum / buf.Length);
            peak = Mathf.Max(peak * Mathf.Pow(0.6f, Time.unscaledDeltaTime), rms, 0.02f);
            Level = Mathf.Clamp01(rms / peak);
        }

        AudioHighPassFilter hp; AudioLowPassFilter lp;

        /// <summary>Phone-line sound (300-3400 Hz band) for voices heard through a phone: operator, a caller.</summary>
        public void Phone(bool on)
        {
            if (on && hp == null)
            {
                hp = source.gameObject.AddComponent<AudioHighPassFilter>(); hp.cutoffFrequency = 320; hp.highpassResonanceQ = 1.2f;
                lp = source.gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 3400; lp.lowpassResonanceQ = 1.4f;
            }
            if (hp) { hp.enabled = on; lp.enabled = on; }
        }

        /// <summary>Finds and plays the clip. Result: the clip, or null if this line has no audio.</summary>
        public IEnumerator Play(string lineId, System.Action<AudioClip> result)
        {
            Stop();
            AudioClip clip = null;
            if (!string.IsNullOrEmpty(lineId) && !missing.Contains(lineId))
            {
                if (!cache.TryGetValue(lineId, out clip))
                {
                    clip = Resources.Load<AudioClip>("Voice/" + lineId);
                    if (clip == null) yield return LoadFromStreamingAssets(lineId, c => clip = c);
                    if (clip != null) cache[lineId] = clip; else missing.Add(lineId);
                }
            }
            if (clip != null) { source.clip = clip; source.Play(); }
            result?.Invoke(clip);
        }

        IEnumerator LoadFromStreamingAssets(string lineId, System.Action<AudioClip> done)
        {
            foreach (var ext in Exts)
            {
                var path = Path.Combine(Application.streamingAssetsPath, "Voice", lineId + ext);
                if (!File.Exists(path)) continue;
                var type = ext == ".ogg" ? AudioType.OGGVORBIS : ext == ".wav" ? AudioType.WAV : AudioType.MPEG;
                using (var req = UnityWebRequestMultimedia.GetAudioClip(new System.Uri(path).AbsoluteUri, type))
                {
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) { done(DownloadHandlerAudioClip.GetContent(req)); yield break; }
                    Debug.LogWarning($"Voice {lineId}: {req.error}");
                }
            }
            done(null);
        }
    }
}
