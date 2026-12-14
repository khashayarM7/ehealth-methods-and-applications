using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HealthChoices.Game;
using HealthChoices.UI;
using UnityEngine;
using UnityEngine.UI;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Hub
{
    /// <summary>
    /// The car. The motorway intro (autopilot, the first checkpoint plays while you drive, then the exit ramp) and the
    /// real drive away from the station: pick the pharmacy, the hospital or home, then steer (A/D), speed up and brake
    /// (W/S) while the headache blurs the road and pulls the wheel. Sat-nav arrow, hazards (a truck, roadworks,
    /// standing water), pull over (P) and call 118 (C, once stopped). Arrivals and crashes end the night.
    /// </summary>
    public class DriveMode : MonoBehaviour
    {
        HubDirector D;
        HubLayer L => D.L;
        GameController Gc => D.Gc;
        static bool Auto => HubUI.AutoPlay;
        static System.Random R => HubUI.Rng;

        public bool Active { get; private set; }
        public Transform Car => car;
        public bool AutoWantsToDrive;

        Transform car;
        Camera cam;
        RoadMath.Path path;
        RoadDef road;
        float speed, yaw, steerS, along, lateral, maxSpeed = 30f;
        bool autopilot, manual, stopped;
        float autoTarget = 20f, autoLane = 2f, weave;
        Vector3 camPos; bool camInit;
        int hits;
        float puddleUntil, offroadTime;
        string outcome;            // arrive | crash | collapse
        bool wantPull, wantCall;
        DestinationDef dest;
        readonly List<Hz> hazards = new List<Hz>();
        class Hz { public HazardDef def; public Transform t; public float d, lat, spd; public bool warned, done, avoid; }
        float baseLane;

        RectTransform hud;
        Text speedText, navText, distText, hintText;
        RectTransform arrow;

        public void Init(HubDirector d) { D = d; }

        // =====================================================================
        // Paths and the car
        // =====================================================================

        RoadMath.Path BuildPath(IEnumerable<string> ids)
        {
            // one smooth curve through all the roads of the route: smoothing each road on its own left a sharp
            // corner at every junction, where the car (and its lane) jumped from one road to the next
            var pts = new List<float[]>();
            foreach (var id in ids)
            {
                var r = L.drive.Road(id);
                if (r == null) continue;
                road ??= r;
                foreach (var q in r.points)
                    if (pts.Count == 0 || Mathf.Abs(pts[pts.Count - 1][0] - q[0]) + Mathf.Abs(pts[pts.Count - 1][1] - q[1]) > 0.5f) pts.Add(q);
            }
            return new RoadMath.Path(new List<List<Vector3>> { RoadMath.Smooth(pts, 2f) });
        }

        void SpawnCar(Vector3 pos, Vector3 dir)
        {
            if (!car)
            {
                var tpl = HubWorld.Find(D.World.Drive, "PlayerCar");
                if (tpl)
                {
                    car = Instantiate(tpl.gameObject, D.World.Drive.transform).transform;
                    car.name = "MyCar";
                    foreach (var c in car.GetComponentsInChildren<Collider>(true)) Destroy(c);
                }
                else car = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            }
            car.gameObject.SetActive(true);
            car.position = pos;
            yaw = Quaternion.LookRotation(new Vector3(dir.x, 0, dir.z)).eulerAngles.y;
            car.rotation = Quaternion.Euler(0, yaw, 0);
            cam = D.World.Cam;
            camInit = false;
        }

        // =====================================================================
        // Physics, autopilot, hazards (every frame while Active)
        // =====================================================================

        void Update()
        {
            if (!Active || !car || path == null) return;
            var dt = Time.deltaTime;
            var sym = D.Symptom;

            float throttle = 0, steer = 0, brake = 0;
            if (!stopped)
            {
                if (autopilot || (manual && Auto)) Autopilot(out throttle, out steer, out brake);
                else if (manual)
                {
                    throttle = Mathf.Max(0, Input.GetAxisRaw("Vertical"));
                    brake = Mathf.Max(0, -Input.GetAxisRaw("Vertical")) + (Input.GetKey(KeyCode.Space) ? 1 : 0);
                    steer = Input.GetAxisRaw("Horizontal");
                }
                if (manual && !Auto)
                {
                    if (Input.GetKeyDown(KeyCode.P)) wantPull = true;
                    if (Input.GetKeyDown(KeyCode.C)) wantCall = true;
                }
            }
            else brake = 1;

            // engine and brakes
            if (throttle > 0) speed += throttle * Mathf.Lerp(7f, 3f, speed / maxSpeed) * dt;
            speed -= brake * 14f * dt;
            speed -= (0.6f + speed * 0.012f) * dt;
            speed = Mathf.Clamp(speed, 0, maxSpeed);

            // steering: the headache slows your reactions and pulls the wheel
            steerS = Mathf.Lerp(steerS, steer, dt * Mathf.Lerp(9f, 3f, sym));
            // gentler at speed, so a tap of A/D is a lane change and not a swerve off the road
            var turn = steerS * Mathf.Lerp(0, 45f, speed / 6f) * Mathf.Lerp(1f, 0.35f, speed / maxSpeed);
            if (manual && !autopilot && Mathf.Abs(steer) < 0.1f && speed > 2f)
            {
                // hands off the wheel: the car straightens up with the road (and keeps the lane it is in)
                path.At(along + 6f, out var rd);
                var roadYaw = Quaternion.LookRotation(rd).eulerAngles.y;
                yaw = Mathf.MoveTowardsAngle(yaw, roadYaw, dt * Mathf.Lerp(28f, 12f, sym));
            }
            weave += dt;
            var drift = (Mathf.PerlinNoise(weave * 0.35f, 7.3f) - 0.5f) * sym * (manual ? 26f : 6f) * Mathf.Clamp01(speed / 12f);
            if (Time.time < puddleUntil) { drift += Mathf.Sin(Time.time * 9f) * 38f; turn *= 0.4f; }
            yaw += (turn + drift) * dt;
            car.rotation = Quaternion.Euler(0, yaw, 0);
            car.position += car.forward * speed * dt;
            var p = car.position; p.y = 0; car.position = p;

            // where on the road are we?
            along = path.Project(car.position, along, out lateral);
            var half = (road?.width ?? 7f) / 2f;
            if (Mathf.Abs(lateral) > half + 0.6f)
            {
                speed *= 1 - 0.8f * dt;
                offroadTime += dt;
                if (D.Cam) D.Cam.Shake = 0.6f;
                if (Mathf.Abs(lateral) > half + 5f || offroadTime > 4f) { if (manual) outcome ??= "crash"; else Recentre(); }
            }
            else offroadTime = Mathf.Max(0, offroadTime - dt);

            Hazards(dt);
            Camera(dt);
            Hud();
        }

        void Recentre()
        {
            var at = path.At(along, out var dir);
            car.position = at + Vector3.Cross(Vector3.up, dir) * autoLane;
            yaw = Quaternion.LookRotation(dir).eulerAngles.y;
        }

        void Autopilot(out float throttle, out float steer, out float brake)
        {
            // swerve round hazards it has decided to avoid
            var lane = baseLane;
            var half = (road?.width ?? 7f) / 2f;
            foreach (var h in hazards)
                if (!h.done && h.avoid && h.t && h.d - along < 40 && h.d - along > -6) lane = h.lat > 0.3f ? -half * 0.45f : half - 0.7f;
            autoLane = Mathf.MoveTowards(autoLane, lane, Time.deltaTime * 2.2f);
            var ahead = path.At(along + Mathf.Max(8f, speed * 0.9f), out var dir);
            var right = Vector3.Cross(Vector3.up, dir).normalized;
            var aim = ahead + right * autoLane;
            var to = aim - car.position; to.y = 0;
            var ang = Vector3.SignedAngle(car.forward, to, Vector3.up);
            steer = Mathf.Clamp(ang / 20f, -1, 1);
            // the bot drives like someone with blurred vision: it brakes for hazards it sees late
            var hz = hazards.FirstOrDefault(h => !h.done && h.d - along > 0 && h.d - along < 30 && Mathf.Abs(h.lat - lateral) < 2.6f);
            var want = autoTarget;
            // slow down for bends and junctions
            path.At(along, out var dirNow);
            path.At(along + Mathf.Max(18f, speed * 1.6f), out var dirFar);
            var bend = Vector3.Angle(dirNow, dirFar) + Vector3.Angle(car.forward, dirNow) * 0.5f;
            if (bend > 25f) want = Mathf.Min(want, Mathf.Lerp(12f, 6f, Mathf.InverseLerp(25f, 80f, bend)));
            if (hz != null && (!manual || R.NextDouble() < 0.02 + (1 - D.Symptom) * 0.04)) want = 6;
            // proportional, so the speed settles instead of see-sawing between full throttle and the brake
            throttle = Mathf.Clamp01((want - speed) * 0.35f);
            brake = Mathf.Clamp01((speed - want - 1f) * 0.25f);
        }

        void Hazards(float dt)
        {
            foreach (var h in hazards)
            {
                if (h.done) continue;
                if (!h.t && along > h.d - 140)
                {
                    var name = h.def.type == "truck" ? "Truck" : h.def.type == "cones" ? "Cones" : "Puddle";
                    var tpl = HubWorld.Find(D.World.Drive, name);
                    if (tpl)
                    {
                        h.t = Instantiate(tpl.gameObject, D.World.Drive.transform).transform;
                        foreach (var c in h.t.GetComponentsInChildren<Collider>(true)) Destroy(c);
                        h.t.gameObject.SetActive(true);
                    }
                    var half = (road?.width ?? 7f) / 2f;
                    h.lat = h.def.type == "truck" ? -half * 0.55f : h.def.type == "cones" ? half * 0.4f : 0;
                    h.spd = h.def.type == "truck" ? 13f : 0;
                }
                if (!h.t) continue;
                if (h.def.type == "truck")
                {
                    h.d += h.spd * dt;
                    var gap = h.d - along;
                    if (gap < 45 && gap > -8) h.lat = Mathf.MoveTowards(h.lat, (road?.width ?? 7f) * 0.1f, dt * 0.9f); // drifting into your lane
                    if (gap > 220) h.done = true;
                }
                var pos = path.At(h.d, out var dir);
                h.t.position = pos + Vector3.Cross(Vector3.up, dir).normalized * h.lat;
                h.t.rotation = Quaternion.LookRotation(dir);
                var dAlong = h.d - along;
                if (!h.warned && dAlong < 55 && dAlong > 0) { h.warned = true; h.avoid = Auto && h.def.type != "puddle" && R.NextDouble() < 0.6; if (!string.IsNullOrEmpty(h.def.text)) Gc.HubToast(h.def.text); D.SnapOnce("drive_hazard_" + h.def.type); }
                var len = h.def.type == "truck" ? 6f : 2.5f;
                if (Mathf.Abs(dAlong) < len && Mathf.Abs(h.lat - lateral) < (h.def.type == "puddle" ? 3f : h.def.type == "truck" ? 1.9f : 2.0f))
                {
                    h.done = true;
                    if (h.def.type == "puddle") { puddleUntil = Time.time + 1.6f; D.World.Fx.extraBlur = 0.4f; continue; }
                    hits++;
                    speed *= 0.35f;
                    if (D.Cam) D.Cam.Shake = 2f;
                    D.World.Fx.extraBlur = 0.8f;
                    Gc.SceneFx.Sfx("sfx_impact", 0.7f);
                    Gc.SceneFx.Shake(14, 0.4f);
                    Gc.ApplyEffects(L.games.drive?.perHazard, null, h.def.type == "truck" ? "Clipped the truck" : "Hit the cones", "drive");
                    Gc.HubLog("drive", "hazard", h.def.type);
                    if (hits >= 3 && manual) outcome ??= "crash";
                }
                if (dAlong < -40) h.done = true;
            }
        }

        void Camera(float dt)
        {
            if (!cam) return;
            var want = car.position - car.forward * 7.2f + Vector3.up * 2.9f;
            if (!camInit) { camPos = want; camInit = true; }
            camPos = Vector3.Lerp(camPos, want, 1 - Mathf.Exp(-dt * (manual ? 5f : 3f)));
            var shake = D.Cam && D.Cam.Shake > 0 ? UnityEngine.Random.insideUnitSphere * D.Cam.Shake * 0.04f : Vector3.zero;
            cam.transform.position = camPos + shake;
            cam.transform.LookAt(car.position + car.forward * 7f + Vector3.up * 1.1f);
            cam.fieldOfView = Mathf.Lerp(55, manual ? 66 : 60, speed / maxSpeed);
        }

        // =====================================================================
        // HUD: speed, sat-nav arrow, distance, controls
        // =====================================================================

        void BuildHud()
        {
            if (hud) Destroy(hud.gameObject);
            hud = UIFactory.RoundPanel("DriveHud", D.Ui.Root, new Color(0.02f, 0.03f, 0.06f, 0.8f), 1.2f).rectTransform;
            hud.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-430, 26), new Vector2(430, 156));
            var circle = UIFactory.RoundPanel("Nav", hud, UIFactory.Hex("#1B3A5A"), 2f).rectTransform;
            circle.anchorMin = circle.anchorMax = new Vector2(0, 0.5f); circle.sizeDelta = new Vector2(100, 100); circle.anchoredPosition = new Vector2(70, 0);
            arrow = UIFactory.IconImage("Arrow", circle, "chevron-right", P.Text, 70).rectTransform;
            arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0.5f); arrow.anchoredPosition = Vector2.zero;
            navText = UIFactory.Label("Nav", hud, "", 30, P.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            navText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(140, 60), new Vector2(-220, -12));
            distText = UIFactory.Label("Dist", hud, "", 22, P.Muted, TextAnchor.LowerLeft);
            distText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(140, 14), new Vector2(-220, -70));
            speedText = UIFactory.Label("Speed", hud, "", 64, P.Accent, TextAnchor.MiddleRight);
            speedText.font = UIFactory.TitleFont;
            speedText.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 1), new Vector2(-210, 0), new Vector2(-24, 0));
            hintText = UIFactory.Shadow(UIFactory.Label("Hint", D.Ui.Root, "W / S: speed    A / D: steer    P: pull over    C: call (when stopped)", 18, new Color(1, 1, 1, 0.7f), TextAnchor.LowerCenter), 2, 0.9f);
            hintText.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-500, 160), new Vector2(500, 190));
        }

        void Hud()
        {
            if (!hud) return;
            hud.gameObject.SetActive(manual);
            hintText.gameObject.SetActive(manual);
            if (!manual) return;
            speedText.text = $"{Mathf.RoundToInt(speed * 3.6f)} <size=26>km/h</size>";
            speedText.color = speed * 3.6f > L.drive.speedLimit ? P.Danger : P.Accent;
            var look = path.At(along + 45, out _);
            var to = look - car.position; to.y = 0;
            var ang = Vector3.SignedAngle(car.forward, to, Vector3.up);
            arrow.localRotation = Quaternion.Euler(0, 0, 90 - ang);
            var left = Mathf.Max(0, path.Length - along);
            var km = dest != null ? left / Mathf.Max(1, path.Length) * dest.km : left / 1000f;
            navText.text = Mathf.Abs(ang) < 25 ? "Keep straight" : ang > 0 ? "Turn right" : "Turn left";
            distText.text = $"{dest?.label}   {km:0.0} km";
            D.Ui.SetClock(D.TimeText(D.Clock), D.Stage?.name ?? "", D.Symptom, null);
        }

        // =====================================================================
        // The motorway intro
        // =====================================================================

        /// <summary>
        /// The motorway intro, kept simple: the car cruises at one steady speed (no crawl, no jump cut, no lane slide
        /// onto the ramp) while the first checkpoint plays; a few seconds after it the picture fades and the car is
        /// seen pulling up at pump 2 (HubDirector.Arrival).
        /// </summary>
        public IEnumerator Intro()
        {
            var it = L.drive.intro;
            D.ClockPaused = true;
            D.World.ShowDrive();
            road = null;
            path = BuildPath(it.route);
            if (path.Length < 10) yield break;
            along = it.start * path.Length;
            var p0 = path.At(along, out var d0);
            autoLane = baseLane = (road?.width ?? 10) * 0.22f;
            SpawnCar(p0 + Vector3.Cross(Vector3.up, d0).normalized * autoLane, d0);
            const float cruise = 20f;               // 72 km/h in the rain, the same all the way
            speed = cruise; autoTarget = cruise; autopilot = true; manual = false;
            Active = true; hazards.Clear();
            Gc.SceneFx.Ambience("amb_car_wipers");
            Gc.SceneFx.Letterbox(90);
            Gc.SceneFx.FadeInAsync(1.0f);
            yield return new WaitForSeconds(1.3f);
            D.SnapOnce("intro_motorway");
            while (along < it.choiceAt * path.Length) yield return null;

            // the first checkpoint plays while you drive; the speed does not change
            string stop = null;
            var chainDone = false;
            var trafficOn = true;
            StartCoroutine(HoldOnStraight(() => chainDone));
            StartCoroutine(Traffic(() => trafficOn));
            // "Keep driving" leads to the hard shoulder (v1_shoulder): the car pulls over when that scene starts, and the
            // chain stops before the paramedic (v1_para), who comes to you on the road instead of at the station
            var stops = new List<string>(L.roots) { "v1_para" };
            yield return Gc.RunChain(Gc.Scenario.start, stops, r => stop = r, id => id == "v1_shoulder" ? PullOntoShoulder() : null);
            chainDone = true;
            if (stop == "v1_para")
            {
                D.SnapOnce("intro_shoulder");
                yield return D.WaitForAmbulance(false, car.position - car.forward * 30f + Vector3.up * 2.5f);
                D.SnapOnce("shoulder_blue_lights");
                trafficOn = false;
                Active = false; autopilot = false;     // the car stays where it stopped; the camera holds the shot
                Gc.SceneFx.Letterbox(0);
                D.EndNode = "v1_para";
                Gc.HubLog("drive", "intro", "shoulder");
                yield break;
            }
            Gc.SceneFx.Letterbox(90);
            Gc.SceneFx.Ambience("amb_car_engine");
            D.SnapOnce("intro_ramp");
            // a short, quiet stretch of road before the cut (or less, if the road runs out)
            for (float t = 0; t < 2.5f && along < path.Length - 40; t += Time.deltaTime) yield return null;
            yield return Gc.SceneFx.FadeOut(0.8f);
            trafficOn = false;
            Active = false; autopilot = false;
            if (car) car.gameObject.SetActive(false);
            Gc.SceneFx.Letterbox(0);
            Gc.HubLog("drive", "intro", stop ?? "");
        }

        class Passing { public Transform t; public float d, lat, v; }
        readonly List<Passing> cars = new List<Passing>();

        /// <summary>
        /// Now and then a car overtakes in the left lane (every 5 to 12 s, at most two at a time): the motorway at night
        /// is quiet, not empty. They come from behind the camera and go on ahead; the ones on the road keep going after
        /// 'on' turns false.
        /// </summary>
        IEnumerator Traffic(Func<bool> on)
        {
            var tpl = HubWorld.Find(D.World.Drive, "Traffic");
            if (!tpl || path == null) yield break;
            var next = Time.time + UnityEngine.Random.Range(3f, 7f);
            while (on() || cars.Count > 0)
            {
                if (on() && Time.time > next && cars.Count < 2)
                {
                    next = Time.time + UnityEngine.Random.Range(5f, 12f);
                    var t = Instantiate(tpl.gameObject, D.World.Drive.transform).transform;
                    foreach (var col in t.GetComponentsInChildren<Collider>(true)) Destroy(col);
                    t.gameObject.SetActive(true);
                    cars.Add(new Passing { t = t, d = along - 70f, lat = -(road?.width ?? 10f) * 0.22f, v = UnityEngine.Random.Range(27f, 33f) });
                }
                for (int i = cars.Count - 1; i >= 0; i--)
                {
                    var c = cars[i];
                    c.d += c.v * Time.deltaTime;
                    if (!c.t || c.d > along + 260f || c.d > path.Length - 5f) { if (c.t) Destroy(c.t.gameObject); cars.RemoveAt(i); continue; }
                    var pos = path.At(c.d, out var dir);
                    c.t.position = pos + Vector3.Cross(Vector3.up, dir).normalized * c.lat;
                    c.t.rotation = Quaternion.LookRotation(dir);
                }
                yield return null;
            }
        }

        /// <summary>
        /// Leaving the station for home (any time while exploring) joins the "Keep driving" story line: back on the
        /// motorway the headache wins, a near miss with a truck (-15 HP), the hard shoulder (v1_shoulder, the same three
        /// choices), the call, the wait and the ambulance on the road. Asks first, because it ends the exploration.
        /// </summary>
        IEnumerator HomeViaShoulder()
        {
            var confirm = -2;
            yield return D.Ui.Menu("Drive home?", "You leave the station for the night: twenty kilometres of motorway, with this headache.",
                new List<HubUI.Item> { new HubUI.Item { label = "Drive home" }, new HubUI.Item { label = "Stay here" } }, i => confirm = i);
            if (confirm != 0) yield break;
            D.LastDest = "home";
            Gc.HubLog("hub", "path", "drive:home_shoulder");
            Gc.ApplyEffects(null, new[] { "HUB_DROVE_OFF", "LEFT_STATION" }, null, "drive");

            yield return Gc.SceneFx.FadeOut(0.5f);
            D.Ui.SetPrompt(null);
            D.Ui.ShowHud(false);
            D.ShowActors(false);
            if (D.Cam) D.Cam.enabled = false;
            D.World.ShowDrive();
            D.SetInHub(false);
            road = null;
            path = BuildPath(L.drive.intro.route);
            along = Mathf.Min(path.Length - 300f, L.drive.intro.exitAt * path.Length + 80f);   // back on the motorway, past exit 24
            var p0 = path.At(along, out var d0);
            autoLane = baseLane = (road?.width ?? 10f) * 0.22f;
            SpawnCar(p0 + Vector3.Cross(Vector3.up, d0).normalized * autoLane, d0);
            speed = 20f; autoTarget = 20f; autopilot = true; manual = false; stopped = false; outcome = null;
            hazards.Clear();
            Active = true;
            var trafficOn = true;
            StartCoroutine(Traffic(() => trafficOn));
            Gc.SceneFx.Ambience("amb_car_wipers");
            Gc.SceneFx.Letterbox(90);
            Gc.SceneFx.FadeInAsync(0.8f);
            yield return new WaitForSeconds(2.5f);
            D.SnapOnce("home_motorway");
            yield return Gc.Say("NARRATOR", "alarmed", "Back on the motorway, the lane markings double. You drift across the line and a truck horn blares, inches away.", "hub_home_drift");
            Gc.ApplyEffects(new Dictionary<string, int> { { "HP", -15 } }, null, "Kept driving", "drive");
            yield return PullOntoShoulder();
            for (float t = 0; t < 8f && speed > 0.5f; t += Time.deltaTime) yield return null;
            string stop = null;
            yield return Gc.RunChain("v1_shoulder", new List<string> { "v1_para" }, r => stop = r);
            yield return D.WaitForAmbulance(false, car.position - car.forward * 30f + Vector3.up * 2.5f);
            D.SnapOnce("home_shoulder_blue_lights");
            trafficOn = false;
            Active = false; autopilot = false;     // the car stays on the shoulder; the camera holds the shot
            Gc.SceneFx.Letterbox(0);
            D.EndNode = "v1_para";
        }

        /// <summary>Kept driving past the exit: the car eases onto the hard shoulder (right edge of the road) and stops.</summary>
        IEnumerator PullOntoShoulder()
        {
            baseLane = (road?.width ?? 10f) / 2f - 0.9f;
            StartCoroutine(EaseSpeed(0f, 4f));
            Gc.SceneFx.Ambience("amb_rain_roof");
            yield break;
        }

        IEnumerator EaseSpeed(float to, float seconds)
        {
            var from = autoTarget;
            for (float t = 0; t < seconds && Active; t += Time.deltaTime) { autoTarget = Mathf.Lerp(from, to, t / seconds); yield return null; }
            autoTarget = to;
        }

        /// <summary>
        /// The first checkpoint waits as long as the player likes, but the motorway is only 1.3 km: left alone, the car
        /// reached the end of the road and circled in the dark, jumping back each time it left the tarmac. While the
        /// choice is open the car stays on the straight after the choice point: every 120 m (two lamp gaps, so the
        /// lamps line up) it and the camera are moved back 120 m, which you cannot see in the rain.
        /// </summary>
        IEnumerator HoldOnStraight(Func<bool> done)
        {
            const float loop = 120f;
            var from = L.drive.intro.choiceAt * path.Length;
            while (!done() && Active && car)
            {
                if (along > from + loop)
                {
                    path.At(along, out var dir); dir.y = 0; dir.Normalize();
                    var back = dir * loop;
                    car.position -= back; camPos -= back;
                    foreach (var c in cars) c.d -= loop;
                    if (cam) cam.transform.position -= back;
                    along -= loop;
                }
                yield return null;
            }
        }

        // =====================================================================
        // Driving away from the station
        // =====================================================================

        public IEnumerator DriveAway()
        {
            if (!string.IsNullOrEmpty(L.drive.fuelFlag) && !Gc.State.flags.Contains(L.drive.fuelFlag))
            {
                D.Ui.ShowHud(false);
                yield return Gc.Say("NARRATOR", null, L.drive.noFuelText, "hub_nofuel");
                D.Ui.ShowHud(true);
                yield break;
            }
            var ds = L.drive.destinations;
            var planned = D.GetComponent<PhoneUI>()?.PlannedDestination;
            var items = ds.Select(d => new HubUI.Item { label = $"{d.label}  ({d.km} km)" + (d.id == planned ? "   <color=#4FB6E8>route saved</color>" : ""), locked = d.requires != null && !D.Cond(d.requires) }).ToList();
            var pick = -2;
            yield return D.Ui.Menu("Where to?", "Blurred vision and a pounding head. Driving now puts you, and everyone on the road, at risk.", items, i => pick = i);
            if (pick < 0) yield break;
            dest = ds[pick];
            if (dest.id == "home") { yield return HomeViaShoulder(); yield break; }
            D.LastDest = dest.id;
            Gc.HubLog("hub", "path", "drive:" + dest.id);
            Gc.ApplyEffects(null, new[] { "HUB_DROVE_OFF" }, null, "drive");

            // leave the station
            yield return Gc.SceneFx.FadeOut(0.5f);
            D.Ui.SetPrompt(null);
            D.ShowActors(false);
            if (D.Cam) D.Cam.enabled = false;
            D.World.ShowDrive();
            D.SetInHub(false);
            road = null;
            var routeIds = L.drive.routes.TryGetValue(dest.route ?? dest.id, out var rr) ? rr : new List<string>();
            path = BuildPath(routeIds);
            along = 0;
            var p0 = path.At(4, out var d0);
            autoLane = baseLane = (road?.width ?? 7) * 0.22f;
            SpawnCar(p0 + Vector3.Cross(Vector3.up, d0).normalized * autoLane, d0);
            speed = 0; hits = 0; outcome = null; stopped = false; wantPull = wantCall = false; offroadTime = 0;
            autopilot = false; manual = true; autoTarget = 21;
            hazards.Clear();
            foreach (var h in L.drive.hazards) hazards.Add(new Hz { def = h, d = h.at * path.Length });
            BuildHud();
            Active = true;
            D.Ui.SetLocation("On the road");
            D.Ui.ShowWalkHint(false);
            D.Ui.SetObjective($"Drive to: {dest.label}");
            Gc.SceneFx.Ambience("amb_car_wipers");
            Gc.SceneFx.FadeInAsync(0.6f);
            yield return new WaitForSeconds(0.8f);
            D.SnapOnce("drive_start");
            var autoPull = Auto && R.NextDouble() < 0.4 ? path.Length * (0.25f + (float)R.NextDouble() * 0.4f) : -1;

            while (outcome == null)
            {
                if (along >= path.Length - 14) { outcome = "arrive"; break; }
                if (D.Clock >= L.clock.crisisAt) { outcome = "collapse"; break; }
                if (autoPull > 0 && along > autoPull) { autoPull = -1; wantPull = true; }
                if (wantCall && !wantPull)
                {
                    wantCall = false;
                    if (speed > 3) { Gc.HubToast("Eyes on the road. Pull over first (P)."); steerS += 0.6f; D.World.Fx.extraBlur = 0.3f; }
                    else wantPull = true;
                }
                if (wantPull)
                {
                    wantPull = false;
                    var go = false;
                    yield return PullOver(r => go = r);
                    if (outcome != null || !go) break;
                }
                yield return null;
            }

            stopped = true;
            Active = false;
            if (hud) { Destroy(hud.gameObject); Destroy(hintText.gameObject); }
            D.Ui.ShowWalkHint(true);
            Gc.HubLog("drive", "end", $"{outcome ?? "called"} hits:{hits} at:{along / Mathf.Max(1, path.Length):0.00}");
            if (outcome == "arrive") yield return Arrive();
            else if (outcome == "crash") yield return Crash(L.drive.crash);
            else if (outcome == "collapse") yield return Crash(new OutcomeText { text = "Your vision doubles and the road tilts. You brake hard and stop on the shoulder. A driver behind you calls 118.", flags = new List<string> { "DROVE" } });
            if (D.EndNode == null) D.EndNode = "v1_para";
        }

        /// <summary>Stopped on the hard shoulder: call 118, rest, or drive on. done(false) = the drive is over.</summary>
        IEnumerator PullOver(Action<bool> done)
        {
            stopped = true;
            while (speed > 0.3f) yield return null;
            D.Ui.ShowHud(false);
            yield return Gc.Say("NARRATOR", null, L.drive.pullOver?.text ?? "You pull over.", "hub_pullover");
            Gc.ApplyEffects(L.drive.pullOver?.effects, new[] { "HUB_PULLED_OVER" }, null, "drive");
            D.SnapOnce("drive_pullover");
            while (true)
            {
                var items = new List<HubUI.Item>
                {
                    new HubUI.Item { label = "Call 118 from here", locked = D.Battery <= 0 || Gc.State.flags.Contains("HUB_DIALLED"), hint = D.Battery <= 0 ? "phone dead" : "already called" },
                    new HubUI.Item { label = "Rest for two minutes" },
                    new HubUI.Item { label = "Drive on" },
                };
                var pick = -2;
                yield return D.Ui.Menu("Hard shoulder", "Hazard lights on. Rain on the windscreen.", items, i => pick = i, false);
                if (pick == 0)
                {
                    yield return D.Dial118();
                    Gc.ApplyEffects(L.games.drive?.reward, new[] { "CALLED_118" }, "Pulled over and called", "drive");
                    yield return Gc.Say("NARRATOR", null, "You stay in the car, hazards on. Eight minutes later, blue lights fill the mirror.", "hub_drive_ambulance");
                    Gc.ApplyEffects(null, new[] { "DROVE" }, null, "drive");
                    D.EndNode = "v1_para";
                    outcome = "called";
                    done(false);
                    yield break;
                }
                if (pick == 1) { D.Advance(2); yield return Gc.SceneFx.FadeOut(0.3f); Gc.SceneFx.FadeInAsync(0.6f); Gc.HubToast("The pain doesn't ease. Resting is not treatment."); continue; }
                break;
            }
            D.Ui.ShowHud(true);
            stopped = false;
            done(true);
        }

        IEnumerator Arrive()
        {
            L.drive.arrivals.TryGetValue(dest.arrive ?? dest.id, out var a);
            D.SnapOnce("drive_arrive_" + dest.id);
            if (a == null) yield break;
            D.Ui.ShowHud(false);
            yield return Gc.Say("NARRATOR", null, a.text, "hub_arrive_" + dest.id);
            if (a.game == "label") { D.ClockPaused = true; yield return D.Games.Label(s => { }); }
            Gc.ApplyEffects(a.effects, a.flags, dest.label, "drive");
            D.EndNode = a.then ?? "v1_para";
        }

        IEnumerator Crash(OutcomeText c)
        {
            Gc.SceneFx.Sfx("sfx_impact", 0.9f);
            Gc.SceneFx.FlashWhite(0.7f);
            D.World.Fx.extraBlur = 1f;
            D.SnapOnce("drive_crash");
            D.Ui.ShowHud(false);
            yield return Gc.Say("NARRATOR", null, c?.text ?? "The car leaves the road.", "hub_crash");
            Gc.ApplyEffects(c?.effects, c?.flags, null, "drive");
            D.EndNode = "v1_para";
        }
    }
}
