using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace HealthChoices.Hub
{
    // =====================================================================
    // StreamingAssets/hub_layer.json: the exploration layer on top of stories.json
    // =====================================================================

    public class HubLayer
    {
        public string version, scenario;
        public PlayerDef player = new PlayerDef();
        public ClockDef clock = new ClockDef();
        public Dictionary<string, float[]> spots = new Dictionary<string, float[]>();
        public List<LocationDef> locations = new List<LocationDef>();
        public List<DoorDef> doors = new List<DoorDef>();
        public List<string> roots = new List<string>();
        public Dictionary<string, OnNodeDef> onNode = new Dictionary<string, OnNodeDef>();
        public List<EncounterDef> encounters = new List<EncounterDef>();
        public Dictionary<string, NpcDef> npcs = new Dictionary<string, NpcDef>();
        public List<HotspotDef> hotspots = new List<HotspotDef>();
        public PhoneDef phone = new PhoneDef();
        public DriveDef drive = new DriveDef();
        public GamesDef games = new GamesDef();
        public List<PathDef> paths = new List<PathDef>();

        public Vector3 Spot(string id, out float rotY)
        {
            rotY = 0;
            if (id == null || !spots.TryGetValue(id, out var s) || s.Length < 3) return Vector3.zero;
            if (s.Length > 3) rotY = s[3];
            return new Vector3(s[0], s[1], s[2]);
        }
        public Vector3 Spot(string id) => Spot(id, out _);
        public bool HasSpot(string id) => id != null && spots.ContainsKey(id);

        public static T LoadJson<T>(string file, out string error) where T : class
        {
            error = null;
            var path = Path.Combine(Application.streamingAssetsPath, file);
            try
            {
                if (!File.Exists(path)) { error = file + " not found"; return null; }
                return JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
            }
            catch (System.Exception e) { error = $"{file}: {e.Message}"; return null; }
        }
    }

    public class PlayerDef { public string model = "character-male-b", spawn = "player_spawn"; public float speed = 3.1f; }

    public class ClockDef
    {
        public string start = "23:48";
        public float secondsPerMinute = 7, autoplaySecondsPerMinute = 1;
        public List<StageDef> stages = new List<StageDef>();
        public int gatherAt = 26, crisisAt = 30, ambulanceMinutes = 8;
        /// <summary>The crisis waits, after gatherAt, until these story nodes have been played (or until gatherMax).</summary>
        public List<string> gatherAfter = new List<string>();
        public int gatherMax = 0;
        /// <summary>After a conversation nobody walks up to you and no call comes in for this many seconds.</summary>
        public float calmSeconds = 45;
        public Call118Def call118 = new Call118Def();
    }
    public class StageDef { public int at; public string name, text, warn; public float blur, timer = 1; public Dictionary<string, int> effects; }
    public class Call118Def { public Dictionary<string, int> effects; public int earlyBefore = 16; public string text; }
    public class LocationDef { public string id, label, spot; public bool interior; }
    public class DoorDef { public string id, to, label; public float[] at; public float radius = 1.1f; }
    public class OnNodeDef { public List<string> flags = new List<string>(); }

    public class EncounterDef
    {
        public string node, npc, trigger = "talk", prompt, call, missed, skipTo;
        /// <summary>Quest log: title and one-line hint. kind "goto" = you walk to them (marker on screen);
        /// "approach" = they walk up to you when approachIf holds.</summary>
        public string quest, hint, kind = "goto";
        public int[] window;
        public int cost = 3;
        public JArray requires, requiresAny, approachIf, approachIfAny;
    }

    public class NpcDef
    {
        public string model, name, start;
        public bool glasses;
        public int arriveAt, leaveAt = 999;
        public JArray leaveIf;
        public CarDef car;
        public List<RoutineStep> routine = new List<RoutineStep>();
    }
    public class CarDef { public string model; public float[] at; public bool flat; public List<float[]> arrive; }
    public class RoutineStep { public int from; public string spot, activity = "idle"; }

    public class HotspotDef
    {
        public string id, spot, label, verb = "Look", npc;
        public float radius = 1.8f; // how close you need to be for the E prompt
        public List<HotspotOption> options = new List<HotspotOption>();
        public List<string> notices = new List<string>();
    }
    public class HotspotOption
    {
        public string label, text, action, lockHint, @event;
        public List<string> flags = new List<string>();
        public Dictionary<string, int> effects;
        public JArray requires;
        public int minutes = 1;
        public bool once;
    }

    public class PhoneDef
    {
        public int battery = 14;
        public Dictionary<string, int> drain = new Dictionary<string, int>();
        public int chargePerMinute = 2;
        public List<ContactDef> contacts = new List<ContactDef>();
        public Dictionary<string, List<ChatLine>> threads = new Dictionary<string, List<ChatLine>>();
        public List<IncomingDef> incoming = new List<IncomingDef>();
        public List<SearchDef> searches = new List<SearchDef>();
        public List<PageDef> pages = new List<PageDef>();
        public SourceCheckDef sourceCheck = new SourceCheckDef();
        public int Drain(string k) => drain != null && drain.TryGetValue(k, out var v) ? v : 1;
    }
    public class ContactDef { public string id, label, action, node, thread; }
    public class ChatLine { public string from, text; public List<string> options; }
    public class IncomingDef { public int at; public string from, thread, text; }
    public class SearchDef { public string q; public List<string> results = new List<string>(); }
    public class PageDef
    {
        public string id, url, title, kind, task;
        public bool reliable;
        public float time;
        public List<PageBlock> blocks = new List<PageBlock>();
        public List<string> visitFlags = new List<string>();
    }
    public class PageBlock { public string id, style = "p", text, flag = "none", why, sets; }
    public class SourceCheckDef
    {
        public string title = "Source Check";
        public List<string> pages = new List<string>();
        public Dictionary<string, int> reward, perHit, perMiss;
    }

    public class DriveDef
    {
        public float speedLimit = 90;
        public List<RoadDef> roads = new List<RoadDef>();
        public float[] station;
        public IntroDef intro = new IntroDef();
        public Dictionary<string, List<string>> routes = new Dictionary<string, List<string>>();
        public Dictionary<string, float[]> buildings = new Dictionary<string, float[]>();
        public RoadDef Road(string id) => roads.Find(r => r.id == id);
        public string fuelFlag, noFuelText;
        public List<HazardDef> hazards = new List<HazardDef>();
        public OutcomeText pullOver, crash;
        public List<DestinationDef> destinations = new List<DestinationDef>();
        public Dictionary<string, ArrivalDef> arrivals = new Dictionary<string, ArrivalDef>();
    }
    public class RoadDef { public string id; public float width = 7, speed = 60; public List<float[]> points = new List<float[]>(); }
    public class IntroDef { public List<string> route = new List<string>(), ramp = new List<string>(); public float start = 0.1f, choiceAt = 0.2f, exitAt = 0.6f; }
    public class HazardDef { public string type, text; public float at; }
    public class OutcomeText { public string text; public Dictionary<string, int> effects; public List<string> flags = new List<string>(); }
    public class DestinationDef { public string id, label, arrive, route; public float km; public JArray requires; }
    public class ArrivalDef { public string text, game, then; public Dictionary<string, int> effects; public List<string> flags = new List<string>(); }

    public class GamesDef
    {
        public Call118Game call118;
        public HealthPalGame healthpal;
        public FseGame fse;
        public LabelGame label;
        public DriveGame drive;
    }
    public class Call118Game { public string title; public float time = 12; public Dictionary<string, int> reward, perCorrect; public List<CallQuestion> questions = new List<CallQuestion>(); }
    public class CallQuestion { public string id, q; public bool multi; public List<CallOption> options = new List<CallOption>(); }
    public class CallOption { public string text, why, action, reveals, lockHint; public bool correct, partial; public JArray requires; }
    public class HealthPalGame { public string title; public Dictionary<string, int> reward; public List<HpStage> stages = new List<HpStage>(); }
    public class HpStage { public string type, title, intro, accept, save, close; public List<HpItem> items = new List<HpItem>(); }
    public class HpItem { public string label, why; public bool needed, ticked, keep, red; }
    public class FseGame { public string title, intro; public Dictionary<string, int> reward; public List<HpItem> items = new List<HpItem>(); public List<string> flags = new List<string>(); }
    public class LabelGame { public string title; public Dictionary<string, int> reward, perCorrect; public List<LabelStage> stages = new List<LabelStage>(); }
    public class LabelStage { public string type, intro, outro; public List<string> box = new List<string>(), targets = new List<string>(), options = new List<string>(); public int answer; public float time = 15; }
    public class DriveGame { public string title; public Dictionary<string, int> perHazard, reward; }
    public class PathDef { public string id, label, how; }

    // =====================================================================
    // StreamingAssets/personas.json: how each NPC behaves
    // =====================================================================

    public class PersonaFile
    {
        public Dictionary<string, string> kinds = new Dictionary<string, string>();
        public Dictionary<string, EvidenceDef> evidence = new Dictionary<string, EvidenceDef>();
        public Dictionary<string, Persona> people = new Dictionary<string, Persona>();
    }
    public class EvidenceDef { public string flag, kind, label; }
    public class Persona
    {
        public string name, role, archetype, quote, trustVar, helps, misleads;
        public int age;
        public JObject scores;
        public List<string> behaviour = new List<string>(), accepts = new List<string>(), rejects = new List<string>(), tells = new List<string>();
        public Dictionary<string, Reaction> reactions = new Dictionary<string, Reaction>();
        public List<HelpDef> help = new List<HelpDef>();
        public Dictionary<string, string> events = new Dictionary<string, string>();
        public Dictionary<string, List<string>> barks = new Dictionary<string, List<string>>();
        public string Bark(string kind, System.Random r)
        {
            if (barks == null || !barks.TryGetValue(kind, out var l) || l == null || l.Count == 0) return null;
            return l[r.Next(l.Count)];
        }
    }
    public class Reaction { public int delta; public string line, note; }
    public class HelpDef { public string id, label, yes, no, action; public int minTrust; public int minutes = 1; public List<string> flags = new List<string>(); }
}

namespace HealthChoices.Hub
{
    /// <summary>Smoothed road polylines (used by the editor baker to build the road meshes and by the game to drive them).</summary>
    public static class RoadMath
    {
        public static List<Vector3> Smooth(IList<float[]> pts, float step = 2f)
        {
            var p = new List<Vector3>();
            foreach (var q in pts) p.Add(new Vector3(q[0], 0, q[1]));
            var o = new List<Vector3>();
            if (p.Count < 2) return p;
            for (int i = 0; i < p.Count - 1; i++)
            {
                var p0 = p[Mathf.Max(0, i - 1)]; var p1 = p[i]; var p2 = p[i + 1]; var p3 = p[Mathf.Min(p.Count - 1, i + 2)];
                var n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(p1, p2) / step));
                for (int k = 0; k < n; k++)
                {
                    var t = k / (float)n; var t2 = t * t; var t3 = t2 * t;
                    o.Add(0.5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3));
                }
            }
            o.Add(p[p.Count - 1]);
            return o;
        }

        /// <summary>A route: several roads joined, as one smoothed path with cumulative distances.</summary>
        public class Path
        {
            public readonly List<Vector3> pts = new List<Vector3>();
            public readonly List<float> dist = new List<float>();
            public float Length => dist.Count > 0 ? dist[dist.Count - 1] : 0;

            public Path(IEnumerable<List<Vector3>> parts)
            {
                foreach (var part in parts)
                    foreach (var v in part)
                    {
                        if (pts.Count > 0 && (pts[pts.Count - 1] - v).sqrMagnitude < 0.25f) continue;
                        dist.Add(pts.Count == 0 ? 0 : dist[dist.Count - 1] + Vector3.Distance(pts[pts.Count - 1], v));
                        pts.Add(v);
                    }
            }

            public Vector3 At(float d, out Vector3 dir)
            {
                dir = Vector3.forward;
                if (pts.Count < 2) return pts.Count == 1 ? pts[0] : Vector3.zero;
                d = Mathf.Clamp(d, 0, Length);
                int lo = 0, hi = dist.Count - 1;
                while (hi - lo > 1) { var mid = (lo + hi) / 2; if (dist[mid] <= d) lo = mid; else hi = mid; }
                var seg = dist[hi] - dist[lo];
                dir = (pts[hi] - pts[lo]).normalized;
                return Vector3.Lerp(pts[lo], pts[hi], seg > 0 ? (d - dist[lo]) / seg : 0);
            }

            /// <summary>Distance along the path of the point nearest to p (searching near a hint for speed), and the lateral offset.</summary>
            public float Project(Vector3 p, float hint, out float lateral, float window = 60f)
            {
                lateral = 0; var best = float.MaxValue; var bestD = hint;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    if (dist[i] < hint - window || dist[i] > hint + window) continue;
                    var a = pts[i]; var b = pts[i + 1]; var ab = b - a; ab.y = 0;
                    var t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0;
                    var q = a + ab * t; var off = p - q; off.y = 0;
                    if (off.sqrMagnitude < best)
                    {
                        best = off.sqrMagnitude; bestD = dist[i] + (dist[i + 1] - dist[i]) * t;
                        lateral = Vector3.Cross(ab.normalized, off).y > 0 ? off.magnitude : -off.magnitude; // + = right of travel
                    }
                }
                if (best == float.MaxValue && window < 100000) return Project(p, hint, out lateral, 1e9f);
                return bestD;
            }
        }
    }
}
