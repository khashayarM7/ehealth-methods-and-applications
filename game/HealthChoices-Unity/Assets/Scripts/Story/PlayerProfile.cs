using System.Collections.Generic;
using System.Globalization;

namespace HealthChoices.Story
{
    /// <summary>
    /// Result of the onboarding quiz. Evaluates session.onboarding.profile_rules ("when" strings such as
    /// "confidence >= 70 and q2 <= 3", or "otherwise") and turns the "effect" text into game settings.
    /// </summary>
    public class PlayerProfile
    {
        public string name = "Balanced";
        public string effect = "default timers and hints";
        public float timerMultiplier = 1f;
        public bool showHints = true;
        public bool privacyHints;
        public bool operationalHints;
        public string debriefFocus = "";

        public static PlayerProfile Evaluate(Onboarding ob, Dictionary<string, int> answers)
        {
            var p = new PlayerProfile();
            if (ob?.profile_rules == null) return p;
            foreach (var rule in ob.profile_rules)
            {
                if (!Matches(rule.when, answers)) continue;
                p.name = rule.profile;
                p.effect = rule.effect ?? "";
                var e = p.effect.ToLowerInvariant();
                if (e.Contains("timers +50%")) p.timerMultiplier = 1.5f;
                if (e.Contains("fewer hints")) p.showHints = false;
                if (e.Contains("privacy hints on")) p.privacyHints = true;
                if (e.Contains("operational hints on")) p.operationalHints = true;
                var i = e.IndexOf("debrief focus:");
                if (i >= 0) p.debriefFocus = p.effect.Substring(i + "debrief focus:".Length).Trim();
                break;
            }
            return p;
        }

        static bool Matches(string when, Dictionary<string, int> answers)
        {
            if (string.IsNullOrWhiteSpace(when) || when.Trim() == "otherwise") return true;
            foreach (var part in when.Split(new[] { " and " }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var t = part.Trim().Split(' ');
                if (t.Length != 3) return false;
                if (!answers.TryGetValue(t[0], out var v)) return false;
                if (!float.TryParse(t[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return false;
                bool ok = t[1] == ">=" ? v >= x : t[1] == "<=" ? v <= x : t[1] == ">" ? v > x : t[1] == "<" ? v < x : v == x;
                if (!ok) return false;
            }
            return true;
        }
    }
}
