using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace HealthChoices.Story
{
    /// <summary>
    /// In-memory log of one play session (session.post_quiz.log: choices, time per scene, timeouts, clues found, ending).
    /// Nothing is written to disk unless the player presses "Save" on the results screen (matches the consent text).
    /// </summary>
    public class SessionLog
    {
        public string sessionId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string startedAt = DateTime.Now.ToString("s");
        public string storyVersion, scenario, profile;
        public Dictionary<string, int> preQuiz = new Dictionary<string, int>();
        public Dictionary<string, int> postQuiz = new Dictionary<string, int>();
        public List<int> knowledgeAnswers = new List<int>();
        public int knowledgeScore;
        public List<int> sus = new List<int>();
        public float susScore = -1;
        public List<Entry> events = new List<Entry>();
        public Dictionary<string, float> secondsPerNode = new Dictionary<string, float>();
        public string ending;
        public Dictionary<string, int> finalVars;
        public List<string> finalFlags;
        public bool usedDebugJump;

        public class Entry
        {
            public float t;
            public string node, kind, value;
        }

        public void Add(string node, string kind, string value) =>
            events.Add(new Entry { t = Mathf.Round(Time.realtimeSinceStartup * 10f) / 10f, node = node, kind = kind, value = value });

        public void AddTime(string node, float seconds)
        {
            secondsPerNode.TryGetValue(node, out var s);
            secondsPerNode[node] = Mathf.Round((s + seconds) * 10f) / 10f;
        }

        /// <summary>SUS: odd items (score-1), even items (5-score), sum * 2.5. Needs 10 answers on a 1..5 scale.</summary>
        public static float SusScore(List<int> a)
        {
            if (a == null || a.Count != 10) return -1;
            int sum = 0;
            for (int i = 0; i < 10; i++) sum += (i % 2 == 0) ? a[i] - 1 : 5 - a[i];
            return sum * 2.5f;
        }

        public string Save()
        {
            var dir = Path.Combine(Application.persistentDataPath, "sessions");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"session_{DateTime.Now:yyyyMMdd_HHmmss}_{sessionId}.json");
            File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
            return path;
        }
    }
}
