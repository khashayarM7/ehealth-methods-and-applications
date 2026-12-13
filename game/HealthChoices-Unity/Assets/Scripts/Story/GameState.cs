using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace HealthChoices.Story
{
    /// <summary>Counters (HP, EVID, PRIV, ...), flags and found clues. Rules follow stories.json "rules".</summary>
    public class GameState
    {
        public const int HpMax = 100;         // health is shown as "x / 100"; story HP steps are multiples of 5
        public const int ClarityMax = 100;

        public readonly Dictionary<string, int> vars = new Dictionary<string, int>();
        public readonly HashSet<string> flags = new HashSet<string>();
        public readonly HashSet<string> cluesFound = new HashSet<string>();
        public string nodeId;

        public GameState(StoryFile story)
        {
            foreach (var kv in story.vars) vars[kv.Key] = kv.Value;
        }

        public int Get(string key) => vars.TryGetValue(key, out var v) ? v : 0;

        /// <summary>cond: [[var, op, value] | ["flag"|"noflag", NAME]]. Null or empty = always true. All must hold.</summary>
        public bool Check(JArray cond)
        {
            if (cond == null) return true;
            foreach (var token in cond)
            {
                if (!(token is JArray c) || c.Count < 2) continue;
                var a = (string)c[0];
                if (a == "flag") { if (!flags.Contains((string)c[1])) return false; continue; }
                if (a == "noflag") { if (flags.Contains((string)c[1])) return false; continue; }
                var op = (string)c[1];
                var x = c.Count > 2 ? (float)c[2] : 0f;
                var v = Get(a);
                bool ok;
                switch (op)
                {
                    case ">=": ok = v >= x; break;
                    case "<=": ok = v <= x; break;
                    case ">": ok = v > x; break;
                    case "<": ok = v < x; break;
                    case "!=": ok = v != x; break;
                    default: ok = v == x; break; // "==" or "="
                }
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>Applies effects and flags. Returns the effective deltas (after clamping) for feedback.</summary>
        public Dictionary<string, int> Apply(Dictionary<string, int> effects, IEnumerable<string> newFlags)
        {
            var deltas = new Dictionary<string, int>();
            if (effects != null)
                foreach (var kv in effects)
                {
                    var before = Get(kv.Key);
                    var after = before + kv.Value;
                    if (kv.Key == "HP") after = System.Math.Max(0, System.Math.Min(HpMax, after));
                    if (kv.Key == "CLARITY") after = System.Math.Min(ClarityMax, after);
                    vars[kv.Key] = after;
                    if (after != before) deltas[kv.Key] = after - before;
                }
            if (newFlags != null) foreach (var f in newFlags) flags.Add(f);
            return deltas;
        }
    }
}
