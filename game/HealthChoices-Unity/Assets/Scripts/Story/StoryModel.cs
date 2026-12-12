// Data model for StreamingAssets/stories.json (schema v3.x).
// The JSON is the single source of truth: never hard-code story content in C#.
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace HealthChoices.Story
{
    public class StoryFile
    {
        public string version;
        public string game;
        public Dictionary<string, int> vars = new Dictionary<string, int>();
        public Dictionary<string, string> lessons = new Dictionary<string, string>();
        public Dictionary<string, string> rules = new Dictionary<string, string>();
        public List<Scenario> scenarios = new List<Scenario>();
        public Session session;
    }

    public class Scenario
    {
        public string id, title, setting, hpLabel, premise, start;
        public List<string> lessons = new List<string>();
        public List<Node> nodes = new List<Node>();
        public List<Outcome> outcomes = new List<Outcome>();
        public List<Epilogue> epilogues = new List<Epilogue>();
        public Dictionary<string, List<Fate>> fates = new Dictionary<string, List<Fate>>();
        public List<DebriefLine> debrief = new List<DebriefLine>();
        public Dictionary<string, Voice> voices = new Dictionary<string, Voice>();

        public Node GetNode(string nodeId) => nodes.Find(n => n.id == nodeId);
    }

    /// <summary>type: scene | checkpoint | investigate | timed</summary>
    public class Node
    {
        public string id, phase, type, text, hint, next, timeoutNext;
        public float timer;
        public List<Choice> choices = new List<Choice>();
        public List<Clue> clues = new List<Clue>();
        public List<Line> lines = new List<Line>();
        public List<Variant> variants = new List<Variant>();
        public List<string> timeoutFlags = new List<string>();
        public Choice timeoutChoice;
    }

    public class Choice
    {
        public string label, next, lockHint;
        public Dictionary<string, int> effects = new Dictionary<string, int>();
        public List<string> flags = new List<string>();
        public List<Line> reply = new List<Line>();
        public JArray req;
    }

    public class Clue
    {
        public string id, label, find;
        public Dictionary<string, int> effects = new Dictionary<string, int>();
        public List<string> flags = new List<string>();
    }

    public class Line
    {
        public string speaker, emotion, text;
        public JArray cond;
        /// <summary>Stable id used for audio lookup, e.g. v1_highway-L0 (assigned by LineIds).</summary>
        [JsonIgnore] public string lineId;
    }

    public class Variant { public JArray cond; public string text; }
    public class Outcome { public string id, title, text; public JArray cond; }
    public class Epilogue { public string title, text; public JArray cond; }
    public class Fate { public string text; public JArray cond; }
    public class DebriefLine { public string text; public JArray cond; }
    public class Voice { public string name, voice; }

    public class Session
    {
        public Consent consent;
        public TitleInfo title;
        public Objectives objectives;
        public Onboarding onboarding;
        public PostQuiz post_quiz;
    }

    public class Consent { public string title, button; public List<string> text = new List<string>(); }
    public class TitleInfo { public string theme, message; }
    public class Objectives { public string @explicit, @implicit; }

    public class Onboarding
    {
        public string intro;
        public List<string> scale = new List<string>();
        public List<QuizItem> items = new List<QuizItem>();
        public Confidence confidence;
        public List<ProfileRule> profile_rules = new List<ProfileRule>();
    }

    public class QuizItem { public string id, text, domain, source; }
    public class Confidence { public string text, unit; public int min, max; }
    public class ProfileRule { public string profile, when, effect; }

    public class PostQuiz
    {
        public bool repeat_items;
        public List<Knowledge> knowledge = new List<Knowledge>();
        public string sus, log;
    }

    public class Knowledge { public string q; public List<string> options = new List<string>(); public int answer; }
}
