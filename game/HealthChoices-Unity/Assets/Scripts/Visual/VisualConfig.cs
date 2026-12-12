using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace HealthChoices.Visual
{
    /// <summary>
    /// The look of each story node (Resources/visuals.json). Story text stays in stories.json;
    /// this file only says which background, sound and overlay to use.
    /// </summary>
    public class VisualConfig
    {
        public Look title, menu;
        public Dictionary<string, Look> phases = new Dictionary<string, Look>();
        public Dictionary<string, Look> nodes = new Dictionary<string, Look>();
        public Dictionary<string, Look> outcomes = new Dictionary<string, Look>();
        public Dictionary<string, SpeakerLook> speakers = new Dictionary<string, SpeakerLook>();
        public Dictionary<string, List<string>> emotions = new Dictionary<string, List<string>>();
        /// <summary>Playable moments by node id (see Interactions.cs).</summary>
        public Dictionary<string, InteractionDef> interactions = new Dictionary<string, InteractionDef>();
        /// <summary>Dial-118 game, played after any choice whose label mentions 118.</summary>
        public InteractionDef dial118;

        Dictionary<string, string> emotionBucket;

        public static VisualConfig Load()
        {
            var ta = Resources.Load<TextAsset>("visuals");
            if (ta == null) return new VisualConfig();
            try { return JsonConvert.DeserializeObject<VisualConfig>(ta.text) ?? new VisualConfig(); }
            catch (System.Exception e) { Debug.LogWarning("visuals.json: " + e.Message); return new VisualConfig(); }
        }

        /// <summary>Node settings merged over its phase settings.</summary>
        public Look For(string nodeId, string phase)
        {
            phases.TryGetValue(phase ?? "", out var p);
            nodes.TryGetValue(nodeId ?? "", out var n);
            return Look.Merge(p, n);
        }

        /// <summary>Maps a story emotion tag (e.g. "conspiratorial") to a portrait set (e.g. "sly").</summary>
        public string Bucket(string emotion)
        {
            if (emotionBucket == null)
            {
                emotionBucket = new Dictionary<string, string>();
                foreach (var kv in emotions) foreach (var e in kv.Value) emotionBucket[e] = kv.Key;
            }
            return emotion != null && emotionBucket.TryGetValue(emotion, out var b) ? b : "neutral";
        }
    }

    public class Look
    {
        public string bg, ambience, music, overlay, overlayTitle, source, sourceTitle, sourceHeader, flicker;
        public bool? rain, crisis, siren;

        public static Look Merge(Look a, Look b)
        {
            a = a ?? new Look(); b = b ?? new Look();
            return new Look
            {
                bg = b.bg ?? a.bg, ambience = b.ambience ?? a.ambience, music = b.music ?? a.music,
                overlay = b.overlay ?? a.overlay, overlayTitle = b.overlayTitle ?? a.overlayTitle,
                source = b.source ?? a.source, sourceTitle = b.sourceTitle ?? a.sourceTitle, sourceHeader = b.sourceHeader ?? a.sourceHeader,
                flicker = b.flicker ?? a.flicker, rain = b.rain ?? a.rain, crisis = b.crisis ?? a.crisis, siren = b.siren ?? a.siren,
            };
        }
    }

    public class SpeakerLook
    {
        public string icon;
        public bool call;
    }
}
