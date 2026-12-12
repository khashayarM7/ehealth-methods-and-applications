using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace HealthChoices.Hub
{
    /// <summary>
    /// Someone at the station. Follows a routine tied to the headache clock (hub_layer.json > npcs): arrives (by car),
    /// moves between spots, does something there (laptop, filming, refilling...), may walk up to you, and leaves.
    /// The director decides when they talk; personas.json decides what they say on their own and how they react.
    /// </summary>
    public class HubNpc : MonoBehaviour
    {
        public enum Phase { Absent, Arriving, Here, Leaving, Gone }

        public string Id;
        public NpcDef Def;
        public Persona Persona;
        public HubActor Actor;
        public Phase State = Phase.Absent;
        public bool Met, Talking, Hostile;
        public string Bubble; public float BubbleUntil;
        public float NextBark, ApproachRetryAt;
        public Transform Approaching;        // set by the director: walk up to the player
        public string DisplayName => Persona?.name ?? Def?.name ?? Id;
        public bool Inside => transform.position.x > 50;
        public bool Present => State == Phase.Here || State == Phase.Leaving;
        public Func<JArray, bool> Check;

        HubLayer layer;
        GameObject hubRoot;
        Transform car;
        readonly Queue<Vector3> path = new Queue<Vector3>();
        Vector3? teleportAfter; Vector3 teleportTo;
        RoutineStep step;
        string spot; float spotRot;
        float activityTimer;
        float carT; List<Vector3> carPath; bool carLeaving;

        public static HubNpc Create(string id, NpcDef def, Persona persona, HubLayer layer, GameObject hubRoot, Transform parent)
        {
            var go = new GameObject("NPC_" + id);
            go.transform.SetParent(parent, false);
            var n = go.AddComponent<HubNpc>();
            n.Id = id; n.Def = def; n.Persona = persona; n.layer = layer; n.hubRoot = hubRoot;
            n.Actor = HubActor.Spawn(def.model, go.transform, id == "ROSA" ? 1.6f : 1.72f, def.glasses);
            go.SetActive(false);
            if (def.car != null)
            {
                n.car = HubWorld.Find(hubRoot, "Car_" + id);
                if (n.car) n.car.gameObject.SetActive(false);
            }
            return n;
        }

        public void Say(string text, float seconds = 3.2f)
        {
            if (string.IsNullOrEmpty(text)) return;
            Bubble = text; BubbleUntil = Time.time + seconds;
        }

        /// <summary>
        /// While a conversation, menu or cutscene runs the routine is paused (Tick is not called), so whoever was
        /// walking would keep the walk cycle on the spot: stand them still.
        /// </summary>
        public void HoldStill()
        {
            if (Actor && (Actor.Current == "walk" || Actor.Current == "sprint")) Actor.Play("idle", 0.15f);
        }

        public void Face(Vector3 p)
        {
            var d = p - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
        }

        /// <summary>Called every frame by the director with the clock (minutes since arrival).</summary>
        public void Tick(float clock, float dt)
        {
            switch (State)
            {
                case Phase.Absent:
                    if (clock >= Def.arriveAt) Arrive();
                    break;
                case Phase.Arriving:
                    if (DriveCar(dt)) { Appear(); }
                    break;
                case Phase.Here:
                    if (!Talking && (clock >= Def.leaveAt || (Def.leaveIf != null && Def.leaveIf.Count > 0 && Check != null && Check(Def.leaveIf)))) { Leave(); break; }
                    if (Talking) { Actor.Play("idle"); break; }
                    if (Approaching) { WalkTowards(Approaching.position, 1.4f, 2.0f, dt); break; }
                    var want = Def.routine.LastOrDefault(r => r.from <= clock) ?? Def.routine.FirstOrDefault();
                    if (want != null && want != step) GoTo(want);
                    Walk(dt);
                    break;
                case Phase.Leaving:
                    if (path.Count == 0 && !teleportAfter.HasValue)
                    {
                        if (car && !carLeaving) { carLeaving = true; Actor.gameObject.SetActive(false); StartCarLeave(); }
                        if (!car || DriveCar(dt)) { State = Phase.Gone; gameObject.SetActive(false); if (car) car.gameObject.SetActive(false); }
                    }
                    else Walk(dt);
                    break;
            }
        }

        void Arrive()
        {
            if (car && Def.car.arrive != null && Def.car.arrive.Count > 0 && Def.car.at != null)
            {
                carPath = Def.car.arrive.Select(V).ToList();
                carPath.Add(V(Def.car.at));
                car.gameObject.SetActive(true);
                car.position = carPath[0]; carT = 0;
                State = Phase.Arriving;
                return;
            }
            if (car && Def.car.at != null) { car.gameObject.SetActive(true); Park(); }
            Appear();
        }

        void Park()
        {
            car.position = V(Def.car.at);
            car.rotation = Quaternion.Euler(0, Def.car.at.Length > 3 ? Def.car.at[3] : 0, 0);
            if (Def.car.flat) car.rotation *= Quaternion.Euler(0, 0, 2.5f);
        }

        void Appear()
        {
            if (car && Def.car?.at != null) Park();
            gameObject.SetActive(true);
            var p = layer.Spot(Def.start, out var r);
            if (car && Def.car?.at != null)
            {
                // step out of the car on the driver's side
                p = car.position + car.right * -1.4f; p.y = 0;
            }
            transform.position = p; transform.rotation = Quaternion.Euler(0, r, 0);
            State = Phase.Here; step = null;
        }

        public void Leave()
        {
            if (State != Phase.Here) return;
            State = Phase.Leaving;
            path.Clear(); teleportAfter = null; Approaching = null;
            if (car) Plan(car.position + car.right * -1.4f);
            else Plan(Inside ? layer.Spot("shop_door_in") : layer.Spot("shop_door_out") + new Vector3(0, 0, 3));
        }

        void StartCarLeave()
        {
            carPath = new List<Vector3> { car.position, car.position + car.forward * 6f };
            if (Def.car.arrive != null) carPath.AddRange(Def.car.arrive.Select(V).Reverse());
            else carPath.Add(new Vector3(30, 0, 24));
            carT = 0;
        }

        /// <summary>Moves the car along carPath at ~6 m/s. True when done.</summary>
        bool DriveCar(float dt)
        {
            if (!car || carPath == null || carPath.Count < 2) return true;
            carT += dt * 6f;
            float acc = 0;
            for (int i = 0; i < carPath.Count - 1; i++)
            {
                var seg = Vector3.Distance(carPath[i], carPath[i + 1]);
                if (carT <= acc + seg)
                {
                    var k = (carT - acc) / Mathf.Max(0.01f, seg);
                    car.position = Vector3.Lerp(carPath[i], carPath[i + 1], k);
                    var dir = carPath[i + 1] - carPath[i]; dir.y = 0;
                    if (dir.sqrMagnitude > 0.01f) car.rotation = Quaternion.Slerp(car.rotation, Quaternion.LookRotation(dir), dt * 4f);
                    return false;
                }
                acc += seg;
            }
            return true;
        }

        void GoTo(RoutineStep s)
        {
            step = s; spot = s.spot;
            var target = layer.Spot(s.spot, out spotRot);
            Plan(target);
        }

        /// <summary>Waypoints to target, through the shop door when going in or out.</summary>
        void Plan(Vector3 target)
        {
            path.Clear(); teleportAfter = null;
            var inNow = Inside; var inThen = target.x > 50;
            if (inNow != inThen)
            {
                var doorHere = inNow ? layer.Spot("shop_door_in") : layer.Spot("shop_door_out");
                var doorThere = inNow ? layer.Spot("shop_door_out") : layer.Spot("shop_door_in");
                if (inNow) path.Enqueue(layer.Spot("in_mid"));
                else if (Mathf.Abs(transform.position.z - doorHere.z) > 6) path.Enqueue(layer.Spot("fc_mid"));
                path.Enqueue(doorHere);
                teleportAfter = doorHere; teleportTo = doorThere;
                // the rest is planned after the teleport
                pendingTarget = target;
                return;
            }
            if (inThen && Vector3.Distance(transform.position, target) > 3f) path.Enqueue(layer.Spot("in_mid"));
            else if (!inThen && Mathf.Sign(transform.position.z + 4) != Mathf.Sign(target.z + 4) && Vector3.Distance(transform.position, target) > 6f) path.Enqueue(layer.Spot("fc_mid"));
            path.Enqueue(target);
        }
        Vector3? pendingTarget;

        void Walk(float dt)
        {
            if (path.Count == 0)
            {
                if (State == Phase.Here && step != null)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, spotRot, 0), dt * 5f);
                    DoActivity(step.activity, dt);
                }
                return;
            }
            var to = path.Peek();
            if (WalkTowards(to, 0.12f, Inside ? 1.2f : 1.45f, dt))
            {
                path.Dequeue();
                if (teleportAfter.HasValue && path.Count == 0)
                {
                    transform.position = teleportTo; teleportAfter = null;
                    if (pendingTarget.HasValue) { var t = pendingTarget.Value; pendingTarget = null; Plan(t); }
                }
            }
        }

        /// <summary>Walks towards p, stopping at 'stop' metres. True when there.</summary>
        public bool WalkTowards(Vector3 p, float stop, float speed, float dt)
        {
            var d = p - transform.position; d.y = 0;
            if (d.magnitude <= stop) { if (Actor.Current == "walk") Actor.Play("idle"); return true; }
            var step = Mathf.Min(d.magnitude - stop * 0.5f, speed * dt);
            transform.position += d.normalized * step;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 8f);
            Actor.Play("walk");
            return false;
        }

        void DoActivity(string a, float dt)
        {
            activityTimer -= dt;
            switch (a)
            {
                case "laptop": case "sit": Actor.Play("sit"); break;
                case "film": case "phone": Actor.Play(Actor.Has("holding-right") ? "holding-right" : "idle"); break;
                case "refill": case "monitor":
                    if (activityTimer <= 0) { Actor.Play(Actor.Current == "interact-right" ? "idle" : "interact-right", 0.25f); activityTimer = UnityEngine.Random.Range(1.6f, 3.5f); }
                    break;
                default: Actor.Play("idle"); break;
            }
        }

        public string Activity => step?.activity;

        static Vector3 V(float[] a) => a == null || a.Length < 3 ? Vector3.zero : new Vector3(a[0], a[1], a[2]);
    }
}
