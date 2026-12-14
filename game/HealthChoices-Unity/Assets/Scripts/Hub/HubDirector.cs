using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HealthChoices.Game;
using HealthChoices.Story;
using HealthChoices.UI;
using Newtonsoft.Json.Linq;
using UnityEngine;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Hub
{
    /// <summary>
    /// Runs the open-world version of "Last Stop": the motorway intro, then free roaming at the station while the
    /// headache clock runs. People follow their routines, walk up to you, react to what you do and leave; story nodes
    /// play as encounters (hub_layer.json > encounters); the phone, the counter and the car open the other paths.
    /// The night ends with the ambulance, the crisis by the pumps, or wherever you drove to; then the usual ending.
    /// </summary>
    public class HubDirector : MonoBehaviour
    {
        public static bool CanRun(string scenario)
        {
            if (scenario != "V1") return false;
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "hub_layer.json"))) return false;
            return Resources.Load<GameObject>("World/Hub") != null && Resources.Load<GameObject>("World/Drive") != null;
        }

        public GameController Gc { get; private set; }
        public HubLayer L { get; private set; }
        public PersonaFile PF { get; private set; }
        public HubWorld World { get; private set; }
        public HubUI Ui { get; private set; }
        public HubGames Games { get; private set; }
        public HubPlayer Player { get; private set; }
        public HubCamera Cam { get; private set; }
        PhoneUI phone;
        public HubSound Sound { get; private set; }
        /// <summary>Free roaming at the station (not driving, the night not over): the quiet sound bed plays.</summary>
        public bool Roaming => inHub && drive != null && !drive.Active && EndNode == null;
        DriveMode drive;

        public float Clock { get; private set; }     // minutes since 23:48
        public float Symptom { get; private set; }   // 0..1
        public float Battery;
        public bool Charging;
        public bool ClockPaused;
        static readonly bool WatchSnaps = System.Environment.GetCommandLineArgs().Contains("-watch");
        float nextWatch;
        public bool Busy => busy;
        /// <summary>Nothing on screen uses Esc right now (free roaming or driving, no menu, phone or mini-game).</summary>
        public bool EscFree => !busy && pending == null && (Roaming || (drive != null && drive.Active)) && Ui != null && !Ui.MenuOpen && Games != null && !Games.IsOpen;
        float calmUntil;
        public float? AmbulanceAt { get; private set; }
        public string EndNode;                        // set: the night is over, play from here to END
        public bool EndPlayed;                        // the chain to END has already been played
        GameState S => Gc.State;
        static bool Auto => HubUI.AutoPlay;
        System.Random R => HubUI.Rng;

        readonly Dictionary<string, HubNpc> npcs = new Dictionary<string, HubNpc>();
        readonly HashSet<string> played = new HashSet<string>(), missed = new HashSet<string>(), used = new HashSet<string>();
        readonly HashSet<string> snapped = new HashSet<string>();
        readonly Dictionary<string, HashSet<string>> shownTo = new Dictionary<string, HashSet<string>>();
        readonly Dictionary<string, bool> doorArmed = new Dictionary<string, bool>();
        readonly HashSet<int> incomingDone = new HashSet<int>();
        Transform actors;
        int stage = -1;
        IEnumerator pending;
        bool busy, wantInteract, wantPhone, ambulanceHere, inHub;
        string nextRoot;                // the encounter the last chain pointed at (for the objective)
        object target;

        // =====================================================================
        // Run
        // =====================================================================

        public IEnumerator Run(GameController gc, Action<bool> done)
        {
            Gc = gc;
            L = HubLayer.LoadJson<HubLayer>("hub_layer.json", out var err);
            if (L == null) { Debug.LogError("[Hub] " + err); done(false); yield break; }
            PF = HubLayer.LoadJson<PersonaFile>("personas.json", out var err2) ?? new PersonaFile();
            if (err2 != null) Debug.LogWarning("[Hub] " + err2);

            World = HubWorld.Create();
            World.transform.SetParent(transform, false);
            if (!World.Load()) { done(false); yield break; }
            World.Activate(true);
            gc.SceneFx.SetWorldMode(true);

            HubUI.AutoPlay = GameController.AutoPlay;
            HubPlayer.GameControllerAutoPlay = GameController.AutoPlay;
            HubUI.Rng = new System.Random(gc.Rng.Next());
            Ui = new GameObject("HubUI").AddComponent<HubUI>();
            Ui.transform.SetParent(transform, false);
            Ui.Build(World.Cam);
            Ui.PhoneClicked = () => wantPhone = true;
            Ui.PromptClicked = () => wantInteract = true;
            Ui.ShowHud(false);
            Games = gameObject.AddComponent<HubGames>();
            Games.Init(gc, L, Ui.Overlay);
            Games.Symptom = () => Symptom;
            phone = gameObject.AddComponent<PhoneUI>();
            phone.Init(this);
            drive = gameObject.AddComponent<DriveMode>();
            drive.Init(this);
            Sound = gameObject.AddComponent<HubSound>();
            Sound.Init(this);
            Battery = L.phone.battery;
            actors = new GameObject("Actors").transform;
            actors.SetParent(transform, false);
            foreach (var d in L.doors) doorArmed[d.id] = true;
            gc.HubLog("hub", "start", "clock " + L.clock.start);

            // 1. On the motorway: the first checkpoint plays while you drive, then the exit to the station.
            yield return drive.Intro();

            // 2. The station
            if (EndNode == null) yield return EnterHub();
            while (EndNode == null)
            {
                if (pending != null)
                {
                    var p = pending; pending = null; busy = true;
                    yield return p;
                    busy = false;
                    Player.Frozen = false;
                    continue;
                }
                RoamStep();
                yield return null;
            }

            // 3. The end of the night
            if (!EndPlayed && EndNode != "END")
            {
                ClockPaused = true;
                Ui.ShowHud(false); Ui.SetPrompt(null);
                string stop = null;
                yield return gc.RunChain(EndNode, null, r => stop = r, BeforeNode, AfterNode);
            }
            gc.HubLog("hub", "end", $"clock {Clock:0} called:{S.flags.Contains("CALLED_118")} drove:{S.flags.Contains("DROVE")}");
            // 4. The ride: you board the ambulance, it drives off, and it pulls in at the hospital (one look per ending)
            yield return Epilogue();
            done(true);
        }

        public void Shutdown()
        {
            if (World) World.Activate(false);
            if (Ui) Ui.ShowHud(false);
        }

        // =====================================================================
        // Clock, stages, symptoms
        // =====================================================================

        void Update()
        {
            if (Auto && WatchSnaps && Time.time > nextWatch) { nextWatch = Time.time + 12; Gc.HubSnap($"watch_{(int)Time.time}_c{(int)Clock}_p{(ClockPaused ? 1 : 0)}_h{(inHub ? 1 : 0)}_d{(drive.Active ? 1 : 0)}_e{(EndNode != null ? 1 : 0)}"); }
            if (busy || EndNode != null) foreach (var n in npcs.Values) if (n && n.gameObject.activeInHierarchy) n.HoldStill();
            if (Gc == null || L == null || Gc.State == null || EndNode != null && EndPlayed) return;
            if (!ClockPaused && (inHub || drive.Active))
            {
                var spm = Auto ? L.clock.autoplaySecondsPerMinute : L.clock.secondsPerMinute;
                Advance(Time.deltaTime / Mathf.Max(0.1f, spm));
            }
            // symptoms on screen
            var st = Stage;
            var blur = st?.blur ?? 0.1f;
            Symptom = Mathf.Clamp01(blur / 0.65f);
            var fx = World ? World.Fx : null;
            if (fx)
            {
                var k = Time.deltaTime * 0.6f;
                fx.blur = Mathf.MoveTowards(fx.blur, blur * 0.75f, k);
                fx.doubleVision = Mathf.MoveTowards(fx.doubleVision, Mathf.Max(0, blur - 0.3f) * 1.3f, k);
                fx.desat = Mathf.MoveTowards(fx.desat, blur * 0.35f, k);
                fx.heartRate = Mathf.Lerp(1.15f, 2.0f, Symptom);
                fx.tint = new Color(1f, 0.82f, 0.8f, Mathf.Max(0, blur - 0.4f) * 0.6f);
            }
            if (Player) Player.Symptom = Symptom * 0.85f;
            Games.TimerScale = st?.timer ?? 1;
            if (Charging)
            {
                if (Player && (Vector3.Distance(Player.transform.position, L.Spot("counter_front")) > 3.5f || drive.Active)) { Charging = false; Gc.HubToast("You walked away: the charger cable is short."); }
            }
            if (!AmbulanceAt.HasValue && S.flags.Contains("CALLED_118")) OnCalled();
            if (Ui) Ui.SetBattery(Battery, Charging);
        }

        /// <summary>The crisis comes once you have had time to meet people: the story conversations in gatherAfter are
        /// done, or the clock has reached gatherMax (so it never waits for ever).</summary>
        bool CrisisReady() =>
            L.clock.gatherMax <= 0 || Clock >= L.clock.gatherMax || L.clock.gatherAfter.All(played.Contains);

        readonly HashSet<int> warned = new HashSet<int>();

        public StageDef Stage => stage >= 0 && stage < L.clock.stages.Count ? L.clock.stages[stage] : null;
        public int StageIndex => Mathf.Max(0, stage);

        public void Advance(float minutes)
        {
            if (minutes <= 0) return;
            var before = Clock;
            Clock += minutes;
            if (Charging) Battery = Mathf.Min(100, Battery + L.phone.chargePerMinute * minutes);
            // an early warning a couple of minutes before each new symptom, so it does not come out of nowhere
            for (int i = 0; i < L.clock.stages.Count; i++)
                if (i > stage && !warned.Contains(i) && !string.IsNullOrEmpty(L.clock.stages[i].warn) && Clock >= L.clock.stages[i].at - 2 && Clock < L.clock.stages[i].at)
                {
                    warned.Add(i);
                    Gc.HubToast(L.clock.stages[i].warn);
                }
            for (int i = 0; i < L.clock.stages.Count; i++)
                if (i > stage && Clock >= L.clock.stages[i].at)
                {
                    stage = i;
                    var s = L.clock.stages[i];
                    if (i > 0)
                    {
                        Gc.ApplyEffects(s.effects, null, s.name, "clock");
                        Gc.HubToast(s.text);
                        if (World && World.Fx) World.Fx.extraBlur = 0.5f;
                        Gc.SceneFx.Sfx("sfx_tinnitus", 0.35f);
                        if (Cam) Cam.Shake = 1.2f;
                        Gc.HubLog("clock", "stage", s.name);
                        SnapOnce("stage_" + i);
                    }
                }
        }

        public string TimeText(float minutes)
        {
            var parts = (L.clock.start ?? "23:48").Split(':');
            var t = int.Parse(parts[0]) * 60 + int.Parse(parts[1]) + Mathf.FloorToInt(minutes);
            t %= 24 * 60;
            return $"{t / 60:00}:{t % 60:00}";
        }

        void OnCalled()
        {
            AmbulanceAt = Clock + L.clock.ambulanceMinutes;
            var early = Clock < L.clock.call118.earlyBefore;
            Gc.HubLog("hub", "path", early ? "call_early" : "call_late");
            if (early)
            {
                Gc.ApplyEffects(L.clock.call118.effects, null, "Called early", "clock");
                if (!string.IsNullOrEmpty(L.clock.call118.text)) Gc.HubToast(L.clock.call118.text);
            }
            React("call118");
        }

        public bool Drain(string kind)
        {
            var cost = L.phone.Drain(kind);
            if (Battery <= 0) return false;
            Battery = Mathf.Max(0, Battery - cost);
            return true;
        }

        // =====================================================================
        // Arrival at the station
        // =====================================================================

        IEnumerator EnterHub()
        {
            yield return Gc.SceneFx.FadeOut(0.4f);
            World.ShowHub(false);
            yield return Arrival();
            var spawn = L.Spot(L.player.spawn, out var rot);
            Player = HubPlayer.Spawn(actors, L.player.model, spawn, rot);
            Player.Speed = L.player.speed;
            Cam = World.Cam.gameObject.GetComponent<HubCamera>();
            if (!Cam) Cam = World.Cam.gameObject.AddComponent<HubCamera>();
            Cam.enabled = true;
            // the supermarket interior runs from x 81 to 107 (WorldBaker.ShopLeft = -19, moved by +100)
            Cam.Interior = new Bounds(new Vector3(94, 1.55f, 0.25f), new Vector3(25.0f, 2.6f, 9.4f));
            Cam.Init(World.Cam, Player.transform);
            Player.CameraRef = World.Cam.transform;
            foreach (var kv in L.npcs)
            {
                PF.people.TryGetValue(kv.Key, out var persona);
                var n = HubNpc.Create(kv.Key, kv.Value, persona, L, World.Hub, actors);
                n.Check = Cond;
                n.NextBark = Time.time + 6 + R.Next(8);
                npcs[kv.Key] = n;
                Ui.Tag(n.transform, kv.Key == "CASHIER" ? (persona?.name ?? "Marco") : "", Color.white);
            }
            inHub = true;
            Gc.SceneFx.Ambience("amb_rain_roof");
            Ui.ShowHud(true);
            if (Stage == null) Advance(0.0001f);
            Gc.SceneFx.FadeInAsync(0.8f);
            Gc.HubToast("Da Rosa service station, A1 exit 24.");
            yield return new WaitForSeconds(0.9f);
            SnapOnce("hub_arrival");
            ClockPaused = false; // the night starts ticking once you are at the station
        }

        /// <summary>After the motorway: your car comes off the slip road, rolls under the canopy and stops at pump 2,
        /// seen from beside the shop. Then you get out (the usual start of free roaming).</summary>
        IEnumerator Arrival()
        {
            var car = HubWorld.Find(World.Hub, "CarKit/sedan");
            if (!car) yield break;
            var park = car.position; var parkRot = car.rotation;
            var path = new[] { new Vector3(30, 0, 24), new Vector3(16, 0, 14.5f), new Vector3(park.x + 1.2f, 0, park.z + 9.5f), new Vector3(park.x, 0, park.z + 4.5f), park };
            var cam = World.Cam.transform;
            var camPos = new Vector3(-13.5f, 1.9f, -1.5f);
            cam.position = camPos; cam.LookAt(path[1] + Vector3.up);
            Gc.SceneFx.Ambience("amb_rain_roof");
            Gc.SceneFx.Letterbox(90);
            Gc.SceneFx.FadeInAsync(0.7f);
            var go = DriveAlong(car, path, 9f, 0f);
            var t0 = Time.time;
            while (go.MoveNext() && Time.time - t0 < 9f)
            {
                Shot(cam, camPos, car.position + Vector3.up * 0.9f, 1 - Mathf.Exp(-Time.deltaTime * 2.5f));
                yield return go.Current;
            }
            car.position = park; car.rotation = parkRot;
            SnapOnce("hub_car_arrives");
            Gc.SceneFx.Sfx("sfx_car_door", 0.45f);
            yield return new WaitForSeconds(0.6f);
            yield return Gc.SceneFx.FadeOut(0.45f);
            Gc.SceneFx.Letterbox(0);
        }

        // =====================================================================
        // One frame of free roaming
        // =====================================================================

        void RoamStep()
        {
            if (Game.PauseMenu.IsOpen) return;
            var dt = Time.deltaTime;
            var pp = Player.transform.position;
            var inside = pp.x > 50;
            Player.Frozen = false;

            // people
            foreach (var n in npcs.Values)
            {
                n.Hostile = n.Id == "ALEX" && S.flags.Contains("ALEX_HOSTILE");
                n.Tick(Clock, dt);
                var dist = Vector3.Distance(pp, n.transform.position);
                var same = n.Inside == inside;
                if (n.Present && !n.Talking && same && Time.time > n.NextBark && dist < 9 && n.Persona != null)
                {
                    var kind = n.Hostile ? "hostile" : !n.Met && dist < 4.5f ? "near" : "idle";
                    var line = n.Persona.Bark(kind, R) ?? n.Persona.Bark("idle", R);
                    if (line != null) n.Say(line, 3.6f);
                    n.NextBark = Time.time + 14 + R.Next(14);
                }
                var name = n.Met || n.Id == "CASHIER" ? n.DisplayName : "";
                Ui.UpdateTag(n.transform, n.transform.position + Vector3.up * 2.05f, n.gameObject.activeInHierarchy && n.Present && same && dist < 14,
                    Time.time < n.BubbleUntil ? n.Bubble : null, ReferenceEquals(target, n));
            }

            // encounters: missed ones, and people who walk up to you
            foreach (var e in L.encounters)
            {
                if (e.npc == null || played.Contains(e.node) || missed.Contains(e.node)) continue;
                if (!npcs.TryGetValue(e.npc, out var n)) continue;
                var over = e.window != null && Clock > e.window[1];
                if (n.State == HubNpc.Phase.Gone || n.State == HubNpc.Phase.Leaving || over)
                {
                    if (n.State == HubNpc.Phase.Absent && !over) continue;
                    missed.Add(e.node);
                    n.Approaching = null;
                    Gc.HubLog(e.node, "missed", e.npc);
                    if (!string.IsNullOrEmpty(e.missed)) Gc.HubToast(e.missed);
                    continue;
                }
                if (e.kind != "approach" || e.approachIf == null || !Available(e)) continue;
                var leaving = Auto && botDrives && S.flags.Contains("HUB_FUELLED"); // the bot is on its way out
                if (n.Approaching)
                {
                    if (leaving) { n.Approaching = null; continue; }
                    var d = Vector3.Distance(n.transform.position, pp);
                    if (n.Inside != inside || d > 16) { n.Approaching = null; n.ApproachRetryAt = Clock + 3; continue; }
                    if (d < 2.1f) { StartEncounter(e, true); return; }
                    continue;
                }
                if (!leaving && Time.time > calmUntil && Clock >= n.ApproachRetryAt && n.Inside == inside && !n.Talking && Cond(e.approachIf, n) && CondAny(e.approachIfAny, n))
                {
                    n.Approaching = Player.transform;
                    n.Say(n.Persona?.Bark("called", R) ?? e.call, 3f);
                    Gc.HubLog(e.node, "approach", e.npc);
                }
            }

            // the end of the night
            if (AmbulanceAt.HasValue && Clock >= AmbulanceAt.Value && !played.Contains("v1_conflict")) { pending = Finale(false); return; }
            if (Clock >= L.clock.gatherAt && !played.Contains("v1_conflict") && CrisisReady()) { pending = Finale(true); return; }

            // incoming calls (not straight after a conversation)
            foreach (var inc in L.phone.incoming)
                if (!incomingDone.Contains(inc.at) && Clock >= inc.at && Time.time > calmUntil)
                {
                    incomingDone.Add(inc.at);
                    if (Battery > 0) { pending = phone.Incoming(inc); return; }
                }

            // doors open by walking into them
            foreach (var d in L.doors)
            {
                if (d.at == null || d.at.Length < 3) continue;
                var at = new Vector3(d.at[0], 0, d.at[2]);
                var flat = pp; flat.y = 0;
                var dd = Vector3.Distance(flat, at);
                if (!doorArmed[d.id]) { if (dd > d.radius + 0.5f) doorArmed[d.id] = true; continue; }
                if ((at.x > 50) == inside && dd < d.radius) { pending = UseDoor(d); return; }
            }

            // what can you interact with here?
            target = FindTarget(pp, inside, out var prompt);
            Ui.SetPrompt(prompt);
            Ui.SetLocation(LocationName(pp, inside));
            Ui.SetObjective(Objective());
            UpdateQuests(pp, inside);
            var eta = AmbulanceAt.HasValue ? $"Ambulance: {Mathf.Max(0, Mathf.CeilToInt(AmbulanceAt.Value - Clock))} min" : null;
            Ui.SetClock(TimeText(Clock), Stage?.name ?? "", Symptom, eta);

            if (Auto) AutoStep(pp, inside);
            var pressE = !Auto && Input.GetKeyDown(KeyCode.E);
            if ((pressE || wantInteract) && target != null) { wantInteract = false; pending = Interact(target); return; }
            wantInteract = false;
            if (!Auto && Input.GetKeyDown(KeyCode.P)) wantPhone = true;
            if (wantPhone) { wantPhone = false; pending = phone.Open(); return; }
        }

        object FindTarget(Vector3 pp, bool inside, out string prompt)
        {
            prompt = null; object best = null; var bestD = 999f;
            foreach (var n in npcs.Values)
            {
                if (!n.Present || n.Inside != inside || !n.gameObject.activeInHierarchy) continue;
                var d = Vector3.Distance(pp, n.transform.position);
                if (d < 2.3f && d < bestD)
                {
                    bestD = d; best = n;
                    var e = EncounterFor(n.Id);
                    prompt = n.Id == "CASHIER" ? $"Talk to {n.DisplayName}" : e != null && Available(e) && !string.IsNullOrEmpty(e.prompt) && !n.Met ? e.prompt : $"Talk to {(n.Met ? n.DisplayName : "them")}";
                }
            }
            foreach (var h in L.hotspots)
            {
                if (h.npc != null) continue; // the cashier counter opens by talking to Marco
                var at = L.Spot(h.spot);
                if ((at.x > 50) != inside) continue;
                var d = Vector3.Distance(pp, at);
                if (d < h.radius && d + 0.4f < bestD) { bestD = d + 0.4f; best = h; prompt = $"{h.verb}:  {h.label}"; }
            }
            return best;
        }

        string LocationName(Vector3 pp, bool inside)
        {
            string Label(string id) => L.locations.FirstOrDefault(l => l.id == id)?.label ?? id;
            if (inside) return Vector3.Distance(pp, L.Spot("counter_front")) < 3f ? Label("counter") : pp.x < 92.5f ? Label("aisles") : Label("shop");
            if (Vector3.Distance(pp, L.Spot("car_door")) < 3.5f) return Label("car");
            if (pp.z > 13) return Label("road_edge");
            return Label("forecourt");
        }

        string Objective()
        {
            if (AmbulanceAt.HasValue) return "Help is coming. Sit down and stay where the crew can see you.";
            if (Battery <= 0) return "Your phone is dead. Marco at the counter has a charger.";
            if (nextRoot != null)
            {
                var e = L.encounters.FirstOrDefault(x => x.node == nextRoot);
                if (e != null && !played.Contains(e.node) && !missed.Contains(e.node) && e.npc != null && npcs.TryGetValue(e.npc, out var n) && n.Present)
                    return (n.Met ? n.DisplayName : "Someone") + (n.Inside ? " is in the shop." : " is outside, by the pumps.");
            }
            return StageIndex >= 2 ? "Your vision is going. Who can help you, and how fast?" : "Your head is pounding. Ask someone, use your phone, or look around.";
        }

        // =====================================================================
        // Quests: every encounter with a "quest" title is listed. "goto" ones get a marker over the person
        // (or on the door, when they are on the other side of it); "approach" ones say the person may come to you.
        // =====================================================================

        void UpdateQuests(Vector3 pp, bool inside)
        {
            var rows = new List<HubUI.QuestRow>();
            var markers = new List<(Vector3 at, string label)>();
            foreach (var e in L.encounters)
            {
                if (string.IsNullOrEmpty(e.quest)) continue;
                var done = played.Contains(e.node);
                var gone = missed.Contains(e.node);
                if (!done && !gone && !Available(e)) continue;
                var n = e.npc != null && npcs.TryGetValue(e.npc, out var x) ? x : null;
                var where = n == null ? "" : n.Inside ? "Shop" : "Forecourt";
                rows.Add(new HubUI.QuestRow { title = e.quest, hint = done ? "done" : gone ? "missed" : e.kind == "approach" ? "they may come to you" : where, kind = e.kind, done = done || gone });
                if (done || gone || e.kind == "approach" || n == null) continue;
                if (n.Inside == inside) markers.Add((n.transform.position + Vector3.up * 2.55f, (n.Met ? n.DisplayName : e.quest) + $"  {Mathf.RoundToInt(Vector3.Distance(pp, n.transform.position))} m"));
                else
                {
                    var door = L.doors.FirstOrDefault(d => d.at != null && (d.at[0] > 50) == inside);
                    if (door != null) markers.Add((new Vector3(door.at[0], 2.6f, door.at[2]), inside ? "Go outside" : "Into the shop"));
                }
            }
            // the always-on goal: get help
            if (!S.flags.Contains("CALLED_118"))
                rows.Add(new HubUI.QuestRow { title = "Get help for your headache", hint = "phone (P), Marco at the counter, or a person", kind = "main" });
            Ui.SetQuests(rows);
            Ui.SetMarkers(markers);
        }

        // =====================================================================
        // Conditions: the stories.json syntax plus clock / stage / near / sitting / inside / here / met
        // =====================================================================

        public bool Cond(JArray cond) => Cond(cond, null);

        bool Cond(JArray cond, HubNpc who)
        {
            if (cond == null) return true;
            foreach (var t in cond) if (t is JArray c && !One(c, who)) return false;
            return true;
        }

        bool CondAny(JArray cond, HubNpc who)
        {
            if (cond == null || cond.Count == 0) return true;
            foreach (var t in cond) if (t is JArray c && One(c, who)) return true;
            return false;
        }

        bool One(JArray c, HubNpc who)
        {
            if (c.Count == 0) return true;
            var a = (string)c[0];
            float Num(int i) => c.Count > i ? (float)c[i] : 0;
            bool Cmp(float v, string op, float x) => op == ">=" ? v >= x : op == "<=" ? v <= x : op == ">" ? v > x : op == "<" ? v < x : op == "!=" ? v != x : Mathf.Approximately(v, x);
            switch (a)
            {
                case "clock": return Cmp(Clock, (string)c[1], Num(2));
                case "stage": return Cmp(StageIndex, (string)c[1], Num(2));
                case "near": return who != null && Player && Vector3.Distance(who.transform.position, Player.transform.position) <= Num(1);
                case "sitting": return Player && Player.Sitting;
                case "inside": return Player && Player.transform.position.x > 50;
                case "here": return npcs.TryGetValue((string)c[1], out var h) && h.Present;
                case "met": return npcs.TryGetValue((string)c[1], out var m) && m.Met;
                case "played": return played.Contains((string)c[1]);
                case "notmet": return !npcs.TryGetValue((string)c[1], out var nm) || !nm.Met;
                default: return S.Check(new JArray(c));
            }
        }

        EncounterDef EncounterFor(string npc) => L.encounters.FirstOrDefault(e => e.npc == npc && !played.Contains(e.node) && !missed.Contains(e.node));

        bool Available(EncounterDef e)
        {
            if (e == null || played.Contains(e.node) || missed.Contains(e.node) || e.trigger != "talk") return false;
            if (e.npc == null || !npcs.TryGetValue(e.npc, out var n) || n.State != HubNpc.Phase.Here) return false;
            if (e.window != null && e.window.Length == 2 && (Clock < e.window[0] || Clock > e.window[1])) return false;
            return Cond(e.requires) && (e.requiresAny == null || CondAny(e.requiresAny, n));
        }

        // =====================================================================
        // Interactions
        // =====================================================================

        IEnumerator Interact(object t)
        {
            Ui.SetPrompt(null);
            Player.Target = null;
            if (t is HubNpc n)
            {
                if (n.Id == "CASHIER") { yield return Hotspot(L.hotspots.FirstOrDefault(h => h.npc == "CASHIER"), n); yield break; }
                var e = EncounterFor(n.Id);
                if (e != null && Available(e)) { yield return Encounter(e, false); yield break; }
                yield return PersonaTalk(n);
            }
            else if (t is HotspotDef h) yield return Hotspot(h, null);
        }

        void StartEncounter(EncounterDef e, bool approached) { pending = Encounter(e, approached); }

        IEnumerator Encounter(EncounterDef e, bool approached)
        {
            var n = e.npc != null && npcs.TryGetValue(e.npc, out var x) ? x : null;
            played.Add(e.node);
            ClockPaused = true;
            Player.Frozen = true; Player.Target = null; Player.Sit(false);
            Ui.ShowHud(false); Ui.SetPrompt(null);
            if (n)
            {
                n.Approaching = null; n.Talking = true; n.Met = true;
                n.Face(Player.transform.position); Player.Face(n.transform.position);
                Cam.Frame(Player.transform.position, n.transform.position, Player.transform.position.x > 50);
                if (approached && !string.IsNullOrEmpty(e.call)) n.Say(e.call, 2.5f);
            }
            Gc.HubLog(e.node, "encounter", approached ? "approached" : "talked");
            yield return new WaitForSeconds(0.7f);
            SnapOnce("enc_" + e.node);
            string stop = null;
            yield return Gc.RunChain(e.node, L.roots, r => stop = r, BeforeNode, AfterNode);
            if (n) n.Talking = false;
            foreach (var o in npcs.Values) o.Talking = false;
            Cam.Release();
            ClockPaused = false;
            Advance(e.cost);
            calmUntil = Time.time + (Auto ? 3 : L.clock.calmSeconds);
            Ui.ShowHud(true);
            if (stop == "END") { EndNode = "END"; EndPlayed = true; yield break; }
            nextRoot = stop;
            if (S.flags.Contains("DROVE") && !drive.Active) { /* chose to drive in a story choice: handled by the gather */ }
        }

        /// <summary>Camera follows whoever the next node is about; the ambulance pulls in before the paramedic scene.</summary>
        IEnumerator BeforeNode(string id)
        {
            var node = Gc.Scenario.GetNode(id);
            if (id == "v1_para" && inHub && !drive.Active) { yield return WaitForAmbulance(ambulanceDue); yield return AmbulanceArrives(); yield break; }
            if (node == null || Player == null || drive.Active || !inHub) yield break;
            var who = node.lines.Select(l => l.speaker).Where(s => s != null && npcs.ContainsKey(s)).Select(s => npcs[s]).FirstOrDefault(n => n.Present);
            if (who)
            {
                who.Talking = true; who.Met = true;
                who.Face(Player.transform.position);
                Cam.Frame(Player.transform.position, who.transform.position, Player.transform.position.x > 50);
            }
        }

        void AfterNode(string id)
        {
            if (L.onNode.TryGetValue(id, out var on) && on.flags.Count > 0) Gc.ApplyEffects(null, on.flags, null, id);
            if (id == "v1_line") played.Add("v1_line");
        }

        /// <summary>Plays a story node from the phone or the car (e.g. the 116117 line), up to the next root.</summary>
        public IEnumerator PlayNode(string id)
        {
            ClockPaused = true;
            Ui.ShowHud(false);
            string stop = null;
            yield return Gc.RunChain(id, L.roots, r => stop = r, null, AfterNode);
            ClockPaused = false;
            Ui.ShowHud(true);
            if (stop == "END") { EndNode = "END"; EndPlayed = true; }
            else if (stop != null) nextRoot = stop;
        }

        public bool Played(string node) => played.Contains(node);

        // --- persona conversations (personas.json) ---

        IEnumerator PersonaTalk(HubNpc n)
        {
            var p = n.Persona;
            if (p == null) yield break;
            if (n.Hostile) { n.Say(p.Bark("hostile", R) ?? "...", 3f); n.Actor.Play("emote-no"); yield break; }
            if (!n.Met && EncounterFor(n.Id) != null) { n.Say(p.Bark("near", R) ?? "Hm?", 3f); yield break; }
            n.Talking = true; n.Met = true;
            Player.Frozen = true; Player.Sit(false);
            n.Face(Player.transform.position); Player.Face(n.transform.position);
            Cam.Frame(Player.transform.position, n.transform.position, Player.transform.position.x > 50);
            Ui.ShowHud(false);
            if (!shownTo.TryGetValue(n.Id, out var shown)) shownTo[n.Id] = shown = new HashSet<string>();
            var asked = new HashSet<string>();
            var picks = 0;
            SnapOnce("talk_" + n.Id);
            while (true)
            {
                var items = new List<HubUI.Item>();
                var acts = new List<Func<IEnumerator>>();
                foreach (var kv in PF.evidence)
                {
                    var ev = kv.Value;
                    if (!S.flags.Contains(ev.flag) || shown.Contains(kv.Key)) continue;
                    var key = kv.Key;
                    items.Add(new HubUI.Item { label = $"Show: {ev.label}", color = UIFactory.Hex("#24364E") });
                    acts.Add(() => ShowEvidence(n, key, ev));
                }
                foreach (var h in p.help)
                {
                    if (asked.Contains(h.id) || used.Contains(n.Id + ":" + h.id)) continue;
                    if (h.action == "call118_other" && S.flags.Contains("CALLED_118")) continue;
                    var help = h;
                    items.Add(new HubUI.Item { label = h.label });
                    acts.Add(() => AskHelp(n, help, asked));
                }
                if (!asked.Contains("who")) { items.Add(new HubUI.Item { label = "\"Tell me about you.\"" }); acts.Add(() => Who(n, asked)); }
                if (items.Count == 0 || (Auto && picks >= 3)) break;
                var pick = -2;
                var trust = p.trustVar != null ? $"   Trust: {S.Get(p.trustVar):+0;-0;0}" : "";
                yield return Ui.Menu(n.DisplayName, $"{p.role}. Trusts: {string.Join(", ", p.accepts)}" + (p.rejects.Count > 0 ? $". Distrusts: {string.Join(", ", p.rejects)}" : "") + trust, items, i => pick = i);
                if (pick < 0) break;
                picks++;
                yield return acts[pick]();
            }
            Gc.EndSay();
            n.Talking = false;
            Cam.Release();
            Ui.ShowHud(true);
        }

        IEnumerator ShowEvidence(HubNpc n, string key, EvidenceDef ev)
        {
            shownTo[n.Id].Add(key);
            var p = n.Persona;
            if (!p.reactions.TryGetValue(ev.kind, out var r)) r = new Reaction { line = "Hm." };
            n.Actor.Play(r.delta > 0 ? "emote-yes" : r.delta < 0 ? "emote-no" : "idle", 0.2f);
            if (p.trustVar != null && r.delta != 0) Gc.ApplyEffects(new Dictionary<string, int> { { p.trustVar, r.delta } }, null, null, "persona");
            if (r.delta > 0) Gc.ApplyEffects(new Dictionary<string, int> { { "CLARITY", 1 } }, null, null, "persona");
            Gc.HubLog("persona", n.Id, $"{key}:{ev.kind}:{r.delta}");
            yield return Gc.Say(n.Id, r.delta > 0 ? "surprised" : r.delta < 0 ? "angry" : "neutral", r.line, $"hub_{n.Id}_{ev.kind}");
            var kindText = PF.kinds.TryGetValue(ev.kind, out var kt) ? kt : ev.kind;
            Gc.HubToast(!string.IsNullOrEmpty(r.note) ? r.note : $"{(r.delta > 0 ? "It landed" : r.delta < 0 ? "It backfired" : "No effect")}: {n.DisplayName} {(r.delta > 0 ? "trusts" : "doesn't trust")} {ev.kind} evidence ({kindText.TrimEnd('.').ToLowerInvariant()}).");
            n.Actor.Play("idle", 0.3f);
        }

        IEnumerator AskHelp(HubNpc n, HelpDef h, HashSet<string> asked)
        {
            asked.Add(h.id);
            var p = n.Persona;
            var trust = p.trustVar != null ? S.Get(p.trustVar) : 0;
            var yes = trust >= h.minTrust;
            Gc.HubLog("persona", n.Id, $"help:{h.id}:{(yes ? "yes" : "no")}");
            n.Actor.Play(yes ? "emote-yes" : "emote-no", 0.2f);
            yield return Gc.Say(n.Id, yes ? "neutral" : "angry", yes ? h.yes : h.no ?? "Sorry.", $"hub_{n.Id}_help_{h.id}_{(yes ? "yes" : "no")}");
            if (yes)
            {
                used.Add(n.Id + ":" + h.id);
                if (h.flags != null && h.flags.Count > 0) Gc.ApplyEffects(null, h.flags, null, "persona");
                if (h.action == "call118_other") CallForMe(n.DisplayName);
                Advance(h.minutes);
            }
            else if (p.trustVar != null) Gc.HubToast($"{n.DisplayName} doesn't trust you enough yet. Show them evidence they believe.");
            n.Actor.Play("idle", 0.3f);
        }

        IEnumerator Who(HubNpc n, HashSet<string> asked)
        {
            asked.Add("who");
            var p = n.Persona;
            yield return Gc.Say(n.Id, "neutral", p.quote ?? $"I'm {p.name}.", $"hub_{n.Id}_who");
            Gc.HubToast($"{p.name}, {p.age}: {p.archetype}.");
        }

        void CallForMe(string who)
        {
            if (S.flags.Contains("CALLED_118")) return;
            Gc.ApplyEffects(null, new[] { "CALLED_118" }, $"{who} called 118", "hub");
            Gc.HubLog("hub", "path", "stranger_called");
        }

        // --- hotspots and the counter ---

        IEnumerator Hotspot(HotspotDef h, HubNpc owner)
        {
            if (h == null) yield break;
            Player.Frozen = true;
            if (owner) { owner.Talking = true; owner.Face(Player.transform.position); Player.Face(owner.transform.position); Cam.Frame(Player.transform.position, owner.transform.position, true); }
            else Player.Face(L.Spot(h.spot) + (L.Spot(h.spot) - Player.transform.position));
            var picks = 0;
            SnapOnce("hot_" + h.id);
            while (true)
            {
                var opts = new List<(HotspotOption o, int i)>();
                var items = new List<HubUI.Item>();
                for (int i = 0; i < h.options.Count; i++)
                {
                    var o = h.options[i];
                    if (o.once && used.Contains(h.id + i)) continue;
                    var ok = Cond(o.requires);
                    items.Add(new HubUI.Item { label = o.label, locked = !ok, hint = o.lockHint });
                    opts.Add((o, i));
                }
                if (items.Count == 0 || items.All(x => x.locked) && Auto || (Auto && picks >= 2)) break;
                var pick = -2;
                yield return Ui.Menu(h.label, h.verb, items, i => pick = i);
                if (pick < 0) break;
                picks++;
                var (opt, idx) = opts[pick];
                if (opt.once) used.Add(h.id + idx);
                yield return DoOption(h, opt, owner);
                if (EndNode != null || drive.Active) break;
                if (Auto && botDrives && opt.flags.Contains("HUB_FUELLED")) break;
            }
            Gc.EndSay();
            if (owner) { owner.Talking = false; Cam.Release(); }
        }

        IEnumerator DoOption(HotspotDef h, HotspotOption o, HubNpc owner)
        {
            Gc.HubLog(h.id, "use", o.label);
            Sound.ForOption(h, o);
            if (o.action == "drive") { yield return drive.DriveAway(); yield break; }
            if (!string.IsNullOrEmpty(o.text))
            {
                Ui.ShowHud(false);
                var speaker = owner && o.text.StartsWith(owner.DisplayName.Split(' ')[0] + ":") ? "NARRATOR" : "NARRATOR";
                yield return Gc.Say(speaker, null, o.text, $"hub_{h.id}_{h.options.IndexOf(o)}");
                Ui.ShowHud(true);
            }
            if (o.effects != null || o.flags.Count > 0) Gc.ApplyEffects(o.effects, o.flags, null, h.id);
            if (!string.IsNullOrEmpty(o.@event)) React(o.@event);
            switch (o.action)
            {
                case "rest":
                    if (h.id == "table")
                    {
                        Player.Teleport(L.Spot("table_seat", out var r), r);
                        Player.Sit(true);
                    }
                    else { yield return Gc.SceneFx.FadeOut(0.3f); Gc.SceneFx.FadeInAsync(0.6f); }
                    break;
                case "charge":
                    if (Battery >= 100) Gc.HubToast("Your phone is already full.");
                    else { Charging = true; Gc.HubToast("Charging. Stay near the counter."); }
                    break;
                case "notices":
                    Ui.ShowHud(false);
                    yield return Gc.Say("NARRATOR", null, "The notice board: " + string.Join("  /  ", h.notices), "hub_notices");
                    Ui.ShowHud(true);
                    break;
                case "call118_other":
                    CallForMe(owner ? owner.DisplayName : "Someone");
                    break;
            }
            Advance(o.minutes);
        }

        /// <summary>People nearby react to what you just did (personas.json > events).</summary>
        void React(string ev)
        {
            if (Player == null) return;
            var pp = Player.transform.position;
            foreach (var n in npcs.Values)
            {
                if (!n.Present || n.Persona?.events == null || !n.Persona.events.TryGetValue(ev, out var line)) continue;
                if (Vector3.Distance(n.transform.position, pp) > 8 || n.Inside != pp.x > 50) continue;
                n.Say(line, 4f);
                n.NextBark = Time.time + 10;
                Gc.HubLog("persona", n.Id, "event:" + ev);
            }
        }

        IEnumerator UseDoor(DoorDef d)
        {
            Player.Frozen = true;
            yield return Gc.SceneFx.FadeOut(0.25f);
            var to = L.Spot(d.to, out var rot);
            Player.Teleport(to, rot);
            Sound.Play("sfx_door_chime", 0.3f, 0);
            World.SetInside(to.x > 50);
            Gc.SceneFx.Ambience(to.x > 50 ? "amb_fluorescent" : "amb_rain_roof");
            foreach (var other in L.doors) if (other.at != null && Vector3.Distance(new Vector3(other.at[0], 0, other.at[2]), new Vector3(to.x, 0, to.z)) < other.radius + 0.6f) doorArmed[other.id] = false;
            doorArmed[d.id] = false;
            Cam.Yaw = rot; Cam.Snap();
            Gc.SceneFx.FadeInAsync(0.35f);
            yield return new WaitForSeconds(0.4f);
            SnapOnce(to.x > 50 ? "hub_shop" : "hub_forecourt");
        }

        // =====================================================================
        // Hooks for the story player (dial 118, app permissions, 2D hotspots)
        // =====================================================================

        public IEnumerator InteractionHook(Node n, Visual.InteractionDef d, Action<bool> handled)
        {
            switch (d.type)
            {
                case "hotspots":
                    handled(true); // in the world you look around yourself
                    yield break;
                case "permissions":
                    handled(true);
                    if (Games.IsOpen) yield break;
                    yield return Games.HealthPal(false, (shared, paid) => { });
                    yield break;
                case "dial":
                    handled(true);
                    yield return Dial118();
                    yield break;
            }
            handled(false);
        }

        /// <summary>The full 118 call (phone, pulled over in the car, or a story choice). Sets CALLED_118.</summary>
        public IEnumerator Dial118()
        {
            if (S.flags.Contains("HUB_DIALLED")) yield break;
            var was = ClockPaused; ClockPaused = true;
            Drain("call");
            yield return Games.Call118((c, t) => { });
            Gc.ApplyEffects(null, new[] { "CALLED_118", "HUB_DIALLED" }, null, "call118");
            ClockPaused = was;
        }

        // =====================================================================
        // The end of the night: the ambulance, or everyone gathering round you
        // =====================================================================

        // Where people stand at the end: in a loose arc east of you, under the canopy edge, clear of the pumps, of
        // your car and of the lane the ambulance comes in and leaves by (it stops north-west of you, rear to the east).
        // Alex keeps his distance on the other side. The cashier stays at the till.
        static readonly Dictionary<string, Vector3> Watchers = new Dictionary<string, Vector3>
        {
            { "ROSA", new Vector3(-3.6f, 0, 3.3f) },
            { "DANIEL", new Vector3(-1.9f, 0, 4.6f) },
            { "SOFIA", new Vector3(-0.9f, 0, 6.3f) },
            { "ALEX", new Vector3(-9.8f, 0, 2.6f) },
        };
        static readonly Vector3[] WatchSpare = { new Vector3(-2.2f, 0, 3.0f), new Vector3(-0.6f, 0, 4.4f) };

        void StageWatchers(Vector3 face)
        {
            var spare = 0;
            foreach (var n in npcs.Values.Where(n => n.Present && n.Id != "CASHIER"))
            {
                var pos = Watchers.TryGetValue(n.Id, out var w) ? w : WatchSpare[Mathf.Min(spare++, WatchSpare.Length - 1)];
                n.Approaching = null; n.Talking = true;
                n.transform.position = pos;
                n.Face(face);
                n.Actor.Play(n.Id == "SOFIA" && S.flags.Contains("STREAMED") && n.Actor.Has("holding-right") ? "holding-right" : "idle", 0);
            }
        }

        IEnumerator Finale(bool gather)
        {
            ClockPaused = true;
            Player.Frozen = true; Player.Target = null;
            Ui.ShowHud(false); Ui.SetPrompt(null);
            foreach (var n in npcs.Values) { n.Approaching = null; n.Talking = true; }
            yield return Gc.SceneFx.FadeOut(0.5f);
            var g = L.Spot("gather", out var rot);
            Player.Teleport(g, rot);
            Player.Sit(false);
            World.SetInside(false);
            Gc.SceneFx.Ambience(gather ? "amb_heartbeat" : "amb_rain_roof");
            StageWatchers(g);
            var around = npcs.Values.Where(n => n.Present && n.Id != "CASHIER").ToList();
            Player.Face(g + Quaternion.Euler(0, rot, 0) * Vector3.forward);
            var look = around.Count > 0 ? around.Aggregate(Vector3.zero, (s, n) => s + n.transform.position) / around.Count : g + Vector3.forward * 2;
            Cam.Frame(g, look, false);
            Cam.Snap();
            Gc.SceneFx.FadeInAsync(0.6f);
            yield return new WaitForSeconds(0.7f);
            string node;
            if (gather)
            {
                var e = L.encounters.FirstOrDefault(x => x.trigger == "gather");
                played.Add(e?.node ?? "v1_conflict");
                node = e != null && CondAny(e.requiresAny, null) ? e.node : e?.skipTo ?? "v1_timed";
                Gc.HubLog("hub", "finale", "gather:" + node);
                SnapOnce("finale_gather");
            }
            else
            {
                node = "v1_para";
                ambulanceDue = true;   // you called earlier and the minutes have already passed in play
                played.Add("v1_conflict");
                Gc.HubLog("hub", "finale", "ambulance");
            }
            EndNode = node;
        }

        HubActor medic;
        Transform ambulance;
        bool ambulanceDue;

        /// <summary>
        /// The minutes between the call and the crew, so the ambulance does not appear the moment it is called:
        /// the clock runs on under a caption, the heartbeat, then a siren far away that grows louder while blue
        /// light starts to sweep the forecourt. Shorter when you already waited for it in play.
        /// </summary>
        public IEnumerator WaitForAmbulance(bool waited, Vector3? glowAt = null)
        {
            if (World == null) yield break;
            Gc.SetRoam(true);   // close the call overlay, scene card and busts before the wait
            var seconds = Auto ? 1.5f : waited ? 3.5f : 8f;
            var from = Clock;
            var to = waited ? Clock : Clock + Mathf.Max(3f, AmbulanceAt.HasValue && AmbulanceAt.Value > Clock ? AmbulanceAt.Value - Clock : L.clock.ambulanceMinutes);
            Gc.SceneFx.Ambience("amb_heartbeat");
            // the siren on its own source, so it can come from far away
            var src = new GameObject("SirenFar").AddComponent<AudioSource>();
            src.clip = Resources.Load<AudioClip>("Audio/amb_siren"); src.loop = true; src.volume = 0; src.spatialBlend = 0;
            if (src.clip) src.Play();
            // blue light out on the slip road, sweeping in as it comes
            var lt = new GameObject("SirenGlow").AddComponent<Light>();
            lt.type = LightType.Point; lt.color = new Color(0.25f, 0.45f, 1f); lt.range = 45; lt.intensity = 0;
            lt.transform.SetParent((glowAt.HasValue ? World.Drive : World.Hub).transform, false);
            lt.transform.position = glowAt ?? new Vector3(24, 3, 20);
            if (!waited) Ui.Caption(TimeText(from), "The ambulance is on its way. Eight long minutes.", P.Text);
            var sirenShown = false;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                var k = t / seconds;
                Clock = Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, k));
                var near = Mathf.InverseLerp(waited ? 0f : 0.45f, 1f, k);       // the siren starts about halfway
                if (near > 0 && !sirenShown) { sirenShown = true; Ui.Caption(TimeText(Clock), "A siren, far away. Then closer.", P.Text); }
                src.volume = Mathf.Lerp(0, 0.5f, near * near);
                lt.intensity = near * (Mathf.Repeat(Time.time * 2.4f, 1) < 0.5f ? 3.5f : 0.4f);
                yield return null;
            }
            Clock = to;
            Ui.HideCaption(0.6f);
            // hand over to the ambulance's own siren and lights
            StartCoroutine(FadeOutAndDestroy(src, lt, 1.5f));
        }

        IEnumerator FadeOutAndDestroy(AudioSource src, Light lt, float seconds)
        {
            var v0 = src ? src.volume : 0; var i0 = lt ? lt.intensity : 0;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                if (src) src.volume = Mathf.Lerp(v0, 0, t / seconds);
                if (lt) lt.intensity = Mathf.Lerp(i0, 0, t / seconds);
                yield return null;
            }
            if (src) Destroy(src.gameObject);
            if (lt) Destroy(lt.gameObject);
        }
        readonly HashSet<Transform> quietSirens = new HashSet<Transform>();

        /// <summary>The ambulance at the station: comes off the motorway, pulls up north-west of you and the paramedic
        /// walks over and kneels beside you (you sink to the ground).</summary>
        IEnumerator AmbulanceArrives()
        {
            if (ambulanceHere || World == null) yield break;
            ambulanceHere = true;
            var amb = ambulance = HubWorld.Find(World.Hub, "Ambulance");
            if (!amb) yield break;
            Gc.SceneFx.Ambience("amb_siren");
            if (Vector3.Distance(Flat(Player.transform.position), Flat(L.Spot("gather"))) > 2.5f)
            {
                // wherever you were (the shop, the road): the scene plays by the pumps, everyone in their place
                yield return Gc.SceneFx.FadeOut(0.3f);
                Player.Teleport(L.Spot("gather", out var r), r);
                World.SetInside(false);
                StageWatchers(Player.transform.position);
                Gc.SceneFx.FadeInAsync(0.4f);
            }
            amb.gameObject.SetActive(true);
            var stop = L.Spot("ambulance_stop", out var rot);
            var fwd = Quaternion.Euler(0, rot, 0) * Vector3.forward;
            // in from the motorway, round the canopy and straight along the stop line (no turn on the spot at the end)
            var path = new[] { new Vector3(30, 0, 24), new Vector3(14, 0, 13), stop - fwd * 9f + Vector3.forward * 0.3f, stop - fwd * 4f, stop };
            StartCoroutine(Sirens(amb));
            // a fixed shot from the south-west corner of the forecourt: the ambulance's lane (in from the north-east,
            // along z = 8.6) never comes near it. The old two-shot could put the camera on that lane.
            Cam.FixedShot(new Vector3(-12.5f, 2.3f, 0.5f), new Vector3(-4.5f, 1.1f, 7.5f));
            var braked = false;
            yield return DriveAlong(amb, path, 13f, 0f, left =>
            {
                if (!braked && left < 16f) { braked = true; Gc.SceneFx.Sfx("sfx_ambulance_arrive", 0.55f); Gc.SceneFx.Ambience("amb_rain_roof"); }
            });
            amb.position = stop; amb.rotation = Quaternion.Euler(0, rot, 0);
            SnapOnce("ambulance");

            // the paramedic: out of the back, over to you
            var rear = stop - fwd * 2.9f;
            var you = Player.transform.position;
            foreach (var n in npcs.Values.Where(n => n.Present && n.Id != "CASHIER")) n.Face(rear);
            medic = HubActor.Spawn("character-female-d", actors, 1.68f);
            medic.name = "Paramedic";
            medic.transform.position = rear; medic.transform.rotation = Quaternion.LookRotation(you - rear);
            Gc.SceneFx.Sfx("sfx_car_door", 0.4f);
            var side = Vector3.Cross(Vector3.up, (you - rear).normalized);
            var kneel = you + (rear - you).normalized * 0.75f + side * 0.35f;
            Player.Sit(true); // your legs give way: you sit down on the wet concrete
            Player.Face(rear);
            Cam.Frame(you, kneel, false);
            yield return WalkTo(medic.transform, medic, kneel, 2.2f);
            medic.transform.rotation = Quaternion.LookRotation(Flat(you - kneel));
            medic.Play("interact-right", 0.3f);
            yield return new WaitForSeconds(0.4f);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-4f ? Vector3.forward : v; }

        /// <summary>Walks someone in a straight line (a cutscene, not the roaming routine).</summary>
        IEnumerator WalkTo(Transform t, HubActor a, Vector3 to, float speed)
        {
            if (a) a.Play("walk", 0.15f);
            for (float guard = 0; guard < 12f; guard += Time.deltaTime)
            {
                var d = Flat(to - t.position);
                if ((to - t.position).sqrMagnitude < 0.0025f) break;
                t.position = Vector3.MoveTowards(t.position, new Vector3(to.x, t.position.y, to.z), speed * Time.deltaTime);
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(d), Time.deltaTime * 8f);
                yield return null;
            }
            if (a) a.Play("idle", 0.2f);
        }

        /// <summary>Drives a vehicle along a polyline, speed eased from v0 to v1 (v1 = 0: it brakes to a stop at the
        /// end). onLeft gets the distance still to go each frame.</summary>
        IEnumerator DriveAlong(Transform car, Vector3[] pts, float v0, float v1, Action<float> onLeft = null)
        {
            var seg = new float[pts.Length - 1]; var total = 0f;
            for (int i = 0; i < seg.Length; i++) { seg[i] = Vector3.Distance(pts[i], pts[i + 1]); total += seg[i]; }
            if (total < 0.01f) yield break;
            var s = 0f;
            car.position = pts[0];
            car.rotation = Quaternion.LookRotation(Flat(pts[1] - pts[0]));
            while (s < total)
            {
                var k = s / total;
                // brake over the last stretch, accelerate smoothly from a standstill
                var v = v1 <= 0.01f ? Mathf.Max(1.3f, v0 * Mathf.Sqrt(Mathf.Clamp01((total - s) / Mathf.Min(total, 22f)))) : Mathf.Lerp(Mathf.Max(v0, 1.5f), v1, Mathf.SmoothStep(0, 1, k));
                s = Mathf.Min(total, s + v * Time.deltaTime);
                var d = s; var i = 0;
                while (i < seg.Length - 1 && d > seg[i]) { d -= seg[i]; i++; }
                var dir = Flat(pts[i + 1] - pts[i]);
                car.position = Vector3.Lerp(pts[i], pts[i + 1], seg[i] < 1e-3f ? 1 : d / seg[i]);
                car.rotation = Quaternion.Slerp(car.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 3.2f);
                onLeft?.Invoke(total - s);
                yield return null;
            }
        }

        IEnumerator Sirens(Transform amb)
        {
            var red = HubWorld.Find(amb.gameObject, "SirenLightRed")?.GetComponent<Light>();
            var blue = HubWorld.Find(amb.gameObject, "SirenLightBlue")?.GetComponent<Light>();
            var rr = HubWorld.Find(amb.gameObject, "SirenRed")?.GetComponent<Renderer>();
            var br = HubWorld.Find(amb.gameObject, "SirenBlue")?.GetComponent<Renderer>();
            while (amb && amb.gameObject.activeInHierarchy)
            {
                var quiet = quietSirens.Contains(amb);
                var on = Mathf.Repeat(Time.time * 2.4f, 1) < 0.5f;
                if (red) red.intensity = quiet ? 0 : on ? 6 : 0.2f;
                if (blue) blue.intensity = quiet ? 0 : on ? 0.2f : 6;
                if (rr) rr.enabled = !quiet && on;
                if (br) br.enabled = !quiet && !on;
                yield return null;
            }
        }

        // =====================================================================
        // Epilogue: the ride to hospital, then the ending screen
        // =====================================================================

        IEnumerator Epilogue()
        {
            if (World == null || Gc?.Scenario == null) yield break;
            EndPlayed = true; ClockPaused = true;   // the director stops driving the symptom effects
            if (Sound) Sound.Muted = true;
            Ui.ShowHud(false); Ui.SetPrompt(null);
            var o = Gc.Scenario.outcomes.FirstOrDefault(x => S.Check(x.cond));
            var id = o?.id ?? "mid";
            var drove = S.flags.Contains("HUB_DROVE_OFF") || S.flags.Contains("SHOULDER");   // not at the station at the end
            var droveToHospital = drove && S.flags.Contains("HUB_DROVE_OFF") && LastDest == "hospital";
            Gc.HubLog("hub", "epilogue", $"{id} drove:{drove} dest:{LastDest}");
            Gc.SceneFx.Letterbox(90);
            if (!drove && Player) yield return StationExit(id);
            yield return HospitalArrival(id, droveToHospital);
        }

        public string LastDest;  // set by the drive (pharmacy, hospital, home)

        void Shot(Transform cam, Vector3 pos, Vector3 look, float k)
        {
            cam.position = Vector3.Lerp(cam.position, pos, k);
            var want = Quaternion.LookRotation(look - cam.position);
            cam.rotation = Quaternion.Slerp(cam.rotation, want, k);
        }

        /// <summary>At the station: you walk to the back of the ambulance with the paramedic, the doors close and it
        /// drives off with the siren on while the others watch.</summary>
        IEnumerator StationExit(string id)
        {
            var fx = Gc.SceneFx;
            yield return fx.FadeOut(0.5f);
            if (Cam) Cam.enabled = false;
            var cam = World.Cam.transform;
            World.ShowHub(false);
            ShowActors(true);
            var stop = L.Spot("ambulance_stop", out var rot);
            var amb = ambulance ? ambulance : ambulance = HubWorld.Find(World.Hub, "Ambulance");
            if (!amb) yield break;
            if (!amb.gameObject.activeSelf || !ambulanceHere)
            {
                ambulanceHere = true;
                amb.gameObject.SetActive(true);
                StartCoroutine(Sirens(amb));
            }
            amb.position = stop; amb.rotation = Quaternion.Euler(0, rot, 0);
            var fwd = amb.forward;
            var rear = stop - fwd * 2.95f;
            StageWatchers(rear + new Vector3(-0.8f, 0, -1.8f));
            fx.Ambience("amb_rain_roof");

            // you do not walk: the crew lifts you onto the stretcher and wheels you to the back doors, head first
            Player.Sit(false);
            Player.Scripted = true;
            Player.Body.enabled = false;
            var side = Vector3.Cross(Vector3.up, fwd);
            // in along the lane behind the ambulance (z = 8.6), clear of the people watching from the canopy edge
            var behind = rear - fwd * 2.4f;
            var route = new[] { behind - fwd * 3.6f + side * 2.6f, behind - fwd * 1.6f, behind, rear + fwd * 1.6f };
            RearDoors(amb);
            var bed = Stretcher();
            bed.position = route[0]; bed.rotation = Quaternion.LookRotation(Flat(route[1] - route[0]));
            LieOn(bed);
            if (!medic) { medic = HubActor.Spawn("character-female-d", actors, 1.68f); medic.name = "Paramedic"; }
            if (!medic2) { medic2 = HubActor.Spawn("character-male-c", actors, 1.76f); medic2.name = "Paramedic2"; }
            medic.gameObject.SetActive(true); medic2.gameObject.SetActive(true);
            // side-on to the lane, a little high: the medics walk at the two ends, so you on the stretcher stay in view
            var camPos = new Vector3(-1.5f, 3.2f, 15.0f);
            cam.position = camPos; cam.LookAt(bed.position + Vector3.up);
            fx.FadeInAsync(0.6f);
            var t0 = Time.time;
            var doorsOpen = false;
            yield return Wheel(bed, route, 1.1f, 2, k =>
            {
                Shot(cam, camPos, bed.position + Vector3.up * 0.9f + fwd * 0.8f, 1 - Mathf.Exp(-Time.deltaTime * 2.5f));
                if (Time.time - t0 > 1.4f) SnapOnce("epi_board");
                if (Time.time - t0 > 1.55f) SnapOnce("epi_board_b");
                // the crew opens the back doors while you are still a few metres away, so you go in through them
                if (!doorsOpen && k > 0.35f) { doorsOpen = true; fx.Sfx("sfx_ambulance_doors", 0.45f); StartCoroutine(SwingDoors(amb, true)); }
            });
            if (!doorsOpen) yield return SwingDoors(amb, true);
            SnapOnce("epi_loaded");

            // you are inside: the medic at the back steps clear and shuts the doors
            var clear = rear - fwd * 1.6f + side * 1.3f;
            medic2.Play("walk", 0.15f);
            while ((medic2.transform.position - clear).sqrMagnitude > 0.01f)
            {
                medic2.transform.position = Vector3.MoveTowards(medic2.transform.position, clear, 1.6f * Time.deltaTime);
                medic2.transform.rotation = Quaternion.Slerp(medic2.transform.rotation, Quaternion.LookRotation(Flat(rear - medic2.transform.position)), Time.deltaTime * 6f);
                Shot(cam, camPos, rear + Vector3.up * 1.2f, 1 - Mathf.Exp(-Time.deltaTime * 2.5f));
                yield return null;
            }
            medic2.Play("idle", 0.2f);
            bed.gameObject.SetActive(false);   // hidden in the dark bay; the doors are about to cover it
            fx.Sfx("sfx_ambulance_doors", 0.6f);
            yield return SwingDoors(amb, false, 0.55f);
            SnapOnce("epi_doors_shut");
            yield return new WaitForSeconds(0.4f);
            yield return fx.FadeOut(0.35f);
            medic.gameObject.SetActive(false); medic2.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.5f);

            // and it goes, siren on; the others watch it leave
            var watchFrom = new Vector3(1.2f, 2.3f, 3.4f);
            cam.position = watchFrom; cam.LookAt(amb.position + Vector3.up);
            foreach (var n in npcs.Values.Where(n => n.Present && n.Id != "CASHIER"))
            {
                n.Face(amb.position);
                if (n.Id == "ROSA" || n.Id == "DANIEL") n.Actor.Play("emote-yes", 0.3f);
            }
            fx.FadeInAsync(0.5f);
            fx.Sfx("sfx_ambulance_leave", 0.75f);
            var exit = new[] { stop, stop + fwd * 7f, new Vector3(-19.5f, 0, 11.5f), new Vector3(-23.5f, 0, 17f), new Vector3(-27f, 0, 23.5f), new Vector3(-45f, 0, 25.5f), new Vector3(-160f, 0, 26f) };
            var drive1 = DriveAlong(amb, exit, 1.5f, 17f);
            t0 = Time.time;
            while (drive1.MoveNext() && Time.time - t0 < 6.2f)
            {
                Shot(cam, watchFrom, amb.position + Vector3.up * 1.2f, 1 - Mathf.Exp(-Time.deltaTime * 3f));
                foreach (var n in npcs.Values.Where(n => n.Present && n.Id != "CASHIER")) n.Face(amb.position);
                if (Time.time - t0 > 2.2f) SnapOnce("epi_leave");
                if (Time.time - t0 > 5.2f && !fading) StartCoroutine(FadeOutFlag(fx, 0.9f));
                yield return drive1.Current;
            }
            while (fading) yield return null;
            amb.gameObject.SetActive(false);
        }

        HubActor medic2;
        Transform stretcher;

        /// <summary>Rear doors for an ambulance model whose doors are painted on: a dark cargo opening on the back
        /// face and two white door leaves hinged at its sides (built once per ambulance, sized from the model).</summary>
        (Transform left, Transform right) RearDoors(Transform amb)
        {
            var have = amb.Find("RearDoors");
            if (have) return (have.Find("HingeL"), have.Find("HingeR"));
            // the model's extent in the ambulance's own space (without siren bars, lights and other added parts)
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue, z0 = float.MaxValue;
            foreach (var r in amb.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name.StartsWith("Siren")) continue;
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = amb.InverseTransformPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x); y0 = Mathf.Min(y0, c.y); y1 = Mathf.Max(y1, c.y); z0 = Mathf.Min(z0, c.z);
                }
            }
            if (x0 > x1) { x0 = -1.1f; x1 = 1.1f; y0 = 0; y1 = 2.6f; z0 = -2.95f; }
            var w = (x1 - x0) * 0.74f; var h = y1 - y0;
            var bottom = y0 + h * 0.2f; var top = y0 + h * 0.82f; var midX = (x0 + x1) * 0.5f;
            var root = new GameObject("RearDoors").transform;
            root.SetParent(amb, false);
            Material M(string hex, float gloss)
            {
                var m = new Material(Shader.Find("Standard")) { color = UIFactory.Hex(hex) };
                m.SetFloat("_Glossiness", gloss);
                return m;
            }
            GameObject Box(Transform parent, Vector3 pos, Vector3 size, Material m)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = size;
                g.GetComponent<Renderer>().sharedMaterial = m;
                return g;
            }
            // the open cargo bay: a near-black panel just off the back face, with a dim cabin light strip
            Box(root, new Vector3(midX, (bottom + top) / 2, z0 - 0.015f), new Vector3(w, top - bottom, 0.02f), M("#0B0D12", 0.1f)).name = "Opening";
            var glow = new Material(Shader.Find("Standard")) { color = UIFactory.Hex("#C8D6E8") };
            glow.EnableKeyword("_EMISSION"); glow.SetColor("_EmissionColor", UIFactory.Hex("#C8D6E8") * 0.6f);
            Box(root, new Vector3(midX, top - 0.08f, z0 - 0.03f), new Vector3(w * 0.8f, 0.04f, 0.01f), glow);
            var white = M("#EEF0F2", 0.45f); var red = M("#D3322C", 0.3f); var glass = M("#1C2533", 0.85f);
            Transform Leaf(string name, float hingeX, float dir)
            {
                var hinge = new GameObject(name).transform;
                hinge.SetParent(root, false);
                hinge.localPosition = new Vector3(hingeX, (bottom + top) / 2, z0 - 0.06f);
                var lw = w / 2 - 0.01f;
                Box(hinge, new Vector3(dir * lw / 2, 0, 0), new Vector3(lw, top - bottom, 0.05f), white);
                Box(hinge, new Vector3(dir * lw / 2, -(top - bottom) * 0.12f, -0.03f), new Vector3(lw, 0.12f, 0.01f), red);
                Box(hinge, new Vector3(dir * lw / 2, (top - bottom) * 0.24f, -0.03f), new Vector3(lw * 0.7f, (top - bottom) * 0.28f, 0.01f), glass);
                return hinge;
            }
            return (Leaf("HingeL", midX - w / 2, 1), Leaf("HingeR", midX + w / 2, -1));
        }

        /// <summary>Swing the rear doors open (outwards, about 100 degrees) or shut.</summary>
        IEnumerator SwingDoors(Transform amb, bool open, float seconds = 0.7f)
        {
            var (l, r) = RearDoors(amb);
            if (!l || !r) yield break;
            var a0 = l.localEulerAngles.y; if (a0 > 180) a0 -= 360;
            var a1 = open ? 100f : 0f;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                var a = Mathf.Lerp(a0, a1, Mathf.SmoothStep(0, 1, t / seconds));
                l.localRotation = Quaternion.Euler(0, a, 0); r.localRotation = Quaternion.Euler(0, -a, 0);
                yield return null;
            }
            l.localRotation = Quaternion.Euler(0, a1, 0); r.localRotation = Quaternion.Euler(0, -a1, 0);
        }

        /// <summary>A wheeled ambulance stretcher built from primitives (frame, orange mattress, pillow, straps, wheels).</summary>
        Transform Stretcher()
        {
            if (stretcher) { stretcher.gameObject.SetActive(true); stretcher.SetParent(actors, true); return stretcher; }
            var root = new GameObject("Stretcher").transform;
            root.SetParent(actors, false);
            Material M(string hex, float gloss = 0.3f)
            {
                var m = new Material(Shader.Find("Standard")) { color = UIFactory.Hex(hex) };
                m.SetFloat("_Glossiness", gloss);
                return m;
            }
            void Part(PrimitiveType type, Vector3 pos, Vector3 size, Material m, Vector3? euler = null)
            {
                var g = GameObject.CreatePrimitive(type);
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root, false);
                g.transform.localPosition = pos; g.transform.localScale = size;
                if (euler.HasValue) g.transform.localRotation = Quaternion.Euler(euler.Value);
                g.GetComponent<Renderer>().sharedMaterial = m;
            }
            var metal = M("#B9C0C8", 0.7f); var dark = M("#2B2F38", 0.4f);
            Part(PrimitiveType.Cube, new Vector3(0, 0.78f, 0), new Vector3(0.62f, 0.06f, 2.0f), metal);          // frame
            Part(PrimitiveType.Cube, new Vector3(0, 0.86f, 0), new Vector3(0.56f, 0.1f, 1.92f), M("#E8742A"));  // mattress
            Part(PrimitiveType.Cube, new Vector3(0, 0.95f, 0.78f), new Vector3(0.42f, 0.08f, 0.3f), M("#F4F4F2")); // pillow (head end, +z)
            foreach (var x in new[] { -0.33f, 0.33f }) Part(PrimitiveType.Cube, new Vector3(x, 0.92f, 0), new Vector3(0.03f, 0.04f, 1.5f), metal); // rails
            foreach (var z in new[] { -0.35f, 0.25f }) Part(PrimitiveType.Cube, new Vector3(0, 0.98f, z), new Vector3(0.6f, 0.02f, 0.08f), dark); // straps
            foreach (var x in new[] { -0.26f, 0.26f })
                foreach (var z in new[] { -0.8f, 0.8f })
                {
                    Part(PrimitiveType.Cube, new Vector3(x, 0.44f, z), new Vector3(0.04f, 0.68f, 0.04f), metal);   // legs
                    Part(PrimitiveType.Cylinder, new Vector3(x, 0.07f, z), new Vector3(0.14f, 0.025f, 0.14f), dark, new Vector3(0, 0, 90)); // wheels
                }
            return stretcher = root;
        }

        /// <summary>You, lying on your back on the stretcher, head at its front end.</summary>
        void LieOn(Transform bed)
        {
            // only the stretcher moves you now: no walking script, no character controller, no feet-on-floor fix
            Player.Scripted = true; Player.Target = null;
            if (Player.Body) Player.Body.enabled = false;
            if (Player.Actor) Player.Actor.Ungrounded = true;
            Player.transform.SetParent(bed, false);
            // feet at the back end; Euler(-90, 180, 0) turns the body's up (+y) to the bed's front (+z), face up.
            // y 1.13: back and legs on the mattress (top 0.91), not sunk into it; z -0.61: the big head on the pillow
            Player.transform.localPosition = new Vector3(0, 1.13f, -0.61f);
            Player.transform.localRotation = Quaternion.Euler(-90, 180, 0);
            Player.gameObject.SetActive(true);
            // flat on the back, legs straight: hold the standing pose (not walk or sit, which lift the legs off the bed)
            if (Player.Actor) Player.Actor.Freeze("idle");
        }

        /// <summary>Two paramedics wheel the stretcher along a path: one at the head end pulling, one at the foot end
        /// pushing. With load = 2 the head-end medic steps aside for the last stretch and the stretcher rolls in.</summary>
        IEnumerator Wheel(Transform bed, Vector3[] pts, float speed, int loadLast, Action<float> each)
        {
            var seg = new float[pts.Length - 1]; var total = 0f;
            for (int i = 0; i < seg.Length; i++) { seg[i] = Vector3.Distance(pts[i], pts[i + 1]); total += seg[i]; }
            var lastStart = total - (loadLast > 0 ? seg[seg.Length - 1] : 0);
            if (medic) medic.Play("walk", 0.15f);
            if (medic2) medic2.Play("walk", 0.15f);
            Vector3 aside = Vector3.zero; var asideSet = false;
            for (float s = 0; s < total; )
            {
                s = Mathf.Min(total, s + speed * Time.deltaTime);
                var d = s; var i = 0;
                while (i < seg.Length - 1 && d > seg[i]) { d -= seg[i]; i++; }
                var dir = Flat(pts[i + 1] - pts[i]);
                bed.position = Vector3.Lerp(pts[i], pts[i + 1], seg[i] < 1e-3f ? 1 : d / seg[i]);
                bed.rotation = Quaternion.Slerp(bed.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 3f);
                var front = bed.position + bed.forward * 1.35f; var back = bed.position - bed.forward * 1.3f;
                if (medic2) { medic2.transform.position = back; medic2.transform.rotation = bed.rotation; }
                if (medic)
                {
                    if (s < lastStart) { medic.transform.position = front; medic.transform.rotation = bed.rotation; }
                    else
                    {
                        // at the doors the head-end medic steps to the side and holds the door
                        if (!asideSet) { aside = front + bed.right * 1.2f - bed.forward * 0.8f; asideSet = true; }
                        medic.transform.position = Vector3.MoveTowards(medic.transform.position, aside, 1.6f * Time.deltaTime);
                        medic.transform.rotation = Quaternion.Slerp(medic.transform.rotation, Quaternion.LookRotation(Flat(bed.position - medic.transform.position)), Time.deltaTime * 6f);
                    }
                }
                each?.Invoke(s / total);
                yield return null;
            }
            if (medic) medic.Play("idle", 0.2f);
            if (medic2) medic2.Play("idle", 0.2f);
        }

        bool fading;
        IEnumerator FadeOutFlag(Visual.SceneFX fx, float s) { fading = true; yield return fx.FadeOut(s); fading = false; }

        /// <summary>The ER doors at night: the ambulance pulls in (or your own car is there, parked crooked). The light,
        /// the sound and the caption follow the ending: calm, uncertain, or a red pulse.</summary>
        IEnumerator HospitalArrival(string id, bool byCar)
        {
            var fx = Gc.SceneFx;
            if (!fading) yield return fx.FadeOut(0.6f);
            while (fading) yield return null;
            if (Cam) Cam.enabled = false;
            ShowActors(false);
            World.ShowDrive();
            var d = HubWorld.Find(World.Drive, "Dest_hospital");
            if (!d) { yield break; }
            var cam = World.Cam.transform;
            Vector3 P(float x, float y, float z) => d.TransformPoint(new Vector3(x, y, z));

            // the mood of the ending
            var hfx = World.Fx;
            if (hfx)
            {
                hfx.extraBlur = 0; hfx.doubleVision = 0;
                hfx.blur = id == "bad" ? 0.22f : id == "mid" ? 0.06f : 0f;
                hfx.desat = id == "bad" ? 0.45f : id == "mid" ? 0.15f : 0f;
                hfx.heartRate = id == "bad" ? 2.1f : 1.1f;
                hfx.tint = new Color(1, 1, 1, 0);
            }
            fx.Ambience(id == "bad" ? "amb_heartbeat" : "amb_hospital");
            if (id == "good") fx.Music("music_piano_night", 0.28f);

            var car = drive != null ? drive.Car : null;
            Transform amb = null;
            if (byCar)
            {
                if (car) { car.gameObject.SetActive(true); car.position = P(-7.6f, 0, 12.4f); car.rotation = d.rotation * Quaternion.Euler(0, 152, 0); }
            }
            else
            {
                if (car) car.gameObject.SetActive(false);
                var tpl = HubWorld.Find(World.Hub, "Ambulance");
                if (tpl)
                {
                    amb = Instantiate(tpl.gameObject, World.Drive.transform).transform;
                    amb.name = "AmbulanceER";
                    amb.gameObject.SetActive(true);
                    foreach (var c in amb.GetComponentsInChildren<Collider>(true)) Destroy(c);
                    StartCoroutine(Sirens(amb));
                }
            }
            // camera to the right of the drop-off canopy; the ambulance comes in from the left of the picture and
            // stops in the yellow bay, so it never drives through (or right past) the lens
            var camPos = P(8.5f, 2.1f, 12.5f);
            var door = P(0, 1.8f, 1.5f);
            cam.position = camPos; cam.LookAt(door);
            fx.FadeInAsync(0.9f);

            var time = TimeText(Clock + (byCar ? 3 : 19));
            var col = id == "good" ? new Color(0.5f, 0.92f, 0.62f) : id == "mid" ? new Color(0.95f, 0.55f, 0.43f) : new Color(1f, 0.38f, 0.33f);
            var line = id == "good" ? "Treated in time." : id == "mid" ? "A long night on the ward begins." : "Straight to intensive care.";
            if (byCar) line = "You drove yourself here.  " + line;

            if (amb)
            {
                fx.Sfx("sfx_ambulance_arrive", 0.6f);
                var path = new[] { P(-16, 0, 24), P(-6, 0, 17), P(-2.6f, 0, 11), P(-2.6f, 0, 7.5f), P(-2.6f, 0, 4.6f) };
                var go = DriveAlong(amb, path, 11f, 0f);
                var t0 = Time.time;
                while (go.MoveNext() && Time.time - t0 < 8f)
                {
                    Shot(cam, camPos, Vector3.Lerp(door, amb.position + Vector3.up * 1.2f, 0.5f), 1 - Mathf.Exp(-Time.deltaTime * 2.2f));
                    yield return go.Current;
                }
                if (id == "good") quietSirens.Add(amb);   // no hurry now

                // out of the back on the stretcher, round the ambulance and in through the sliding doors
                // the back doors open first; the stretcher comes out through them
                fx.Sfx("sfx_ambulance_doors", 0.5f);
                yield return SwingDoors(amb, true);
                var bed = Stretcher();
                if (bed && Player)
                {
                    bed.SetParent(World.Drive.transform, true);
                    var rearER = amb.position - amb.forward * 3.1f;
                    var right = Vector3.Cross(Vector3.up, -amb.forward).normalized;
                    var route = new[] { amb.position - amb.forward * 1.0f, rearER, rearER + right * 2.2f, P(0.6f, 0, 6.0f), P(0.2f, 0, 2.2f), P(0, 0, -0.4f) };
                    bed.position = route[0]; bed.rotation = Quaternion.LookRotation(Flat(route[1] - route[0]));
                    LieOn(bed);
                    bed.gameObject.SetActive(true);
                    if (!medic) medic = HubActor.Spawn("character-female-d", World.Drive.transform, 1.68f);
                    if (!medic2) medic2 = HubActor.Spawn("character-male-c", World.Drive.transform, 1.76f);
                    medic.transform.SetParent(World.Drive.transform, true); medic2.transform.SetParent(World.Drive.transform, true);
                    medic.gameObject.SetActive(true); medic2.gameObject.SetActive(true);
                    var t1 = Time.time;
                    yield return Wheel(bed, route, 1.4f, 0, k =>
                    {
                        Shot(cam, camPos, Vector3.Lerp(bed.position + Vector3.up * 1f, door, 0.35f), 1 - Mathf.Exp(-Time.deltaTime * 2.2f));
                        if (Time.time - t1 > 1.5f) SnapOnce("epi_stretcher_er");
                        if (Time.time - t1 > 1.65f) SnapOnce("epi_stretcher_er_b");
                    });
                }
            }
            else yield return new WaitForSeconds(1.2f);

            Ui.Caption("Pronto Soccorso", $"{time}   {line}", col);
            SnapOnce("epi_hospital_" + id);
            for (float t = 0; t < 3.6f; t += Time.deltaTime)
            {
                // a slow push in towards the doors; the red pulse of the worst night
                Shot(cam, Vector3.Lerp(camPos, door, 0.18f * t / 3.6f), door + Vector3.up * 0.2f, 1 - Mathf.Exp(-Time.deltaTime * 1.5f));
                if (hfx && id == "bad") hfx.tint = new Color(1f, 0.15f, 0.12f, 0.18f + 0.16f * Mathf.Abs(Mathf.Sin(t * 3.2f)));
                yield return null;
            }
            Ui.HideCaption(0.6f);
            if (hfx) { hfx.tint = new Color(1, 1, 1, 0); hfx.blur = 0; hfx.desat = 0; }
            if (Sound) Sound.Muted = true;
        }

        // =====================================================================
        // Autoplay: a bot that wanders, talks, reads, buys, phones and sometimes drives off
        // =====================================================================

        object goal; Vector3 goalPos; float goalUntil, lastPhone = -30, stuckSince; Vector3 lastPos;
        bool botDrives, botCallsEarly, botDecided;

        void AutoStep(Vector3 pp, bool inside)
        {
            if (!botDecided)
            {
                botDecided = true;
                var args = System.Environment.GetCommandLineArgs();
                botDrives = R.NextDouble() < 0.35 || System.Environment.GetCommandLineArgs().Contains("-botdrive");
                botCallsEarly = R.NextDouble() < 0.35 && !args.Contains("-botdrive");
                var di = Array.IndexOf(args, "-botdest");
                if (botDrives) Ui.AutoPrefer = di >= 0 && di + 1 < args.Length ? new[] { "Pay for fuel", "Fill up", "Drive away", args[di + 1] } : new[] { "Pay for fuel", "Fill up", "Drive away" };
                Gc.HubLog("autoplay", "plan", $"drive:{botDrives} callEarly:{botCallsEarly}");
            }
            if (botCallsEarly && Clock > 4 && !S.flags.Contains("CALLED_118") && Time.time - lastPhone > 8) { lastPhone = Time.time; phone.AutoIntent = "call118"; wantPhone = true; return; }
            if (goal == null || Time.time > goalUntil) PickGoal(inside);
            if (goal == null) return;
            // go through the door if the goal is on the other side
            var goalInside = goalPos.x > 50;
            Vector3 dest = goalPos;
            if (goalInside != inside)
            {
                var door = L.doors.FirstOrDefault(d => d.at != null && (d.at[0] > 50) == inside);
                if (door != null) dest = new Vector3(door.at[0], 0, door.at[2]);
            }
            Player.Target = dest;
            if (goal is string s && s == "phone") { goal = null; lastPhone = Time.time; wantPhone = true; return; }
            if (target != null && ReferenceEquals(target, goal)) { wantInteract = true; goal = null; return; }
            if (goal is HubNpc gn) goalPos = gn.transform.position;
            if ((pp - lastPos).sqrMagnitude > 0.01f) { lastPos = pp; stuckSince = Time.time; }
            else if (Time.time - stuckSince > 4f) { goal = null; stuckSince = Time.time; }
        }

        void PickGoal(bool inside)
        {
            if (botDrives && Clock > 5 && !drive.Active)
            {
                // the driver plan: pay, fill up, leave
                object g = !S.flags.Contains("HUB_FUEL_PAID") ? Npc("CASHIER") : !S.flags.Contains("HUB_FUELLED") ? L.hotspots.FirstOrDefault(x => x.id == "pump") : L.hotspots.FirstOrDefault(x => x.id == "car");
                if (g is HubNpc gn2 && gn2.Present) { goal = gn2; goalPos = gn2.transform.position; goalUntil = Time.time + 25; drive.AutoWantsToDrive = true; return; }
                if (g is HotspotDef gh) { goal = gh; goalPos = L.Spot(gh.spot); goalUntil = Time.time + 25; drive.AutoWantsToDrive = true; return; }
            }
            var options = new List<(object g, Vector3 p, float w)>();
            foreach (var n in npcs.Values)
                if (n.Present && n.gameObject.activeInHierarchy)
                {
                    var e = EncounterFor(n.Id);
                    var w = e != null && Available(e) ? 3.5f : n.Met && n.Persona != null ? 0.8f : n.Id == "CASHIER" ? (botDrives && Clock > 6 && !S.flags.Contains("HUB_FUEL_PAID") ? 6f : 1.4f) : 0.1f;
                    options.Add((n, n.transform.position, w));
                }
            foreach (var h in L.hotspots)
            {
                if (h.npc != null) continue;
                var left = h.options.Where((o, i) => !(o.once && used.Contains(h.id + i))).Count();
                if (left == 0) continue;
                var w = h.id == "car" ? (botDrives && S.flags.Contains("HUB_FUELLED") ? 12f : 0.5f) : h.id == "pump" ? (S.flags.Contains("HUB_FUEL_PAID") && !S.flags.Contains("HUB_FUELLED") ? 8f : 0.2f) : 1f;
                options.Add((h, L.Spot(h.spot), w));
            }
            if (Time.time - lastPhone > 20) options.Add(("phone", Player.transform.position, 1.2f));
            var total = options.Sum(o => o.w);
            var roll = (float)R.NextDouble() * total;
            foreach (var o in options)
            {
                roll -= o.w;
                if (roll <= 0) { goal = o.g; goalPos = o.p; goalUntil = Time.time + 18; drive.AutoWantsToDrive = botDrives; return; }
            }
        }

        public void SnapOnce(string name)
        {
            if (!Auto || snapped.Contains(name)) return;
            snapped.Add(name);
            StartCoroutine(SnapLater(name));
        }

        IEnumerator SnapLater(string name)
        {
            yield return new WaitForEndOfFrame();
            Gc.HubSnap(name);
        }

        public HubNpc Npc(string id) => npcs.TryGetValue(id, out var n) ? n : null;
        public void SetInHub(bool on) => inHub = on;
        public void ShowActors(bool on) { if (actors) actors.gameObject.SetActive(on); }
        public void SetTarget(object t) => target = t;
    }
}
