using UnityEngine;
using UnityEngine.EventSystems;

namespace HealthChoices.Hub
{
    /// <summary>
    /// You, walking: WASD / arrows (relative to the camera) or click on the ground to walk there.
    /// The headache slows you down and makes you sway; sitting plays the sit animation.
    /// </summary>
    public class HubPlayer : MonoBehaviour
    {
        public HubActor Actor { get; private set; }
        public CharacterController Body { get; private set; }
        public float Speed = 3.1f;
        public float Symptom;           // 0..1 (headache stage), set by the director
        public bool Frozen;             // dialogue, menus, phone
        public bool Scripted;           // a cutscene moves you (the director sets position and clip)
        public bool Sitting { get; private set; }
        public Vector3? Target;          // click-to-walk / autoplay destination
        public Transform CameraRef;
        Vector3 velocity; float sway;

        public static HubPlayer Spawn(Transform parent, string model, Vector3 pos, float rotY)
        {
            var go = new GameObject("Player");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<HubPlayer>();
            p.Body = go.AddComponent<CharacterController>();
            p.Body.radius = 0.32f; p.Body.height = 1.6f; p.Body.center = new Vector3(0, 0.82f, 0); p.Body.stepOffset = 0.35f; p.Body.slopeLimit = 50;
            p.Actor = HubActor.Spawn(model, go.transform, 1.7f);
            p.Teleport(pos, rotY);
            return p;
        }

        public void Teleport(Vector3 pos, float rotY)
        {
            Body.enabled = false;
            transform.position = pos + Vector3.up * 0.02f;
            transform.rotation = Quaternion.Euler(0, rotY, 0);
            Body.enabled = true;
            Target = null; velocity = Vector3.zero;
        }

        float sitSince;

        public void Sit(bool on)
        {
            Sitting = on;
            if (on) sitSince = Time.time;
            Actor.Play(on ? "sit" : "idle");
        }

        public void Face(Vector3 p)
        {
            var d = p - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
        }

        void Update()
        {
            var dt = Time.deltaTime;
            var move = Vector3.zero;
            if (Scripted) return;
            if (!Frozen && !Sitting)
            {
                var h = Input.GetAxisRaw("Horizontal"); var v = Input.GetAxisRaw("Vertical");
                if (GameControllerAutoPlay) { h = v = 0; }
                if (Mathf.Abs(h) + Mathf.Abs(v) > 0.1f)
                {
                    Target = null;
                    var f = CameraRef ? CameraRef.forward : Vector3.forward; f.y = 0; f.Normalize();
                    var r = CameraRef ? CameraRef.right : Vector3.right; r.y = 0; r.Normalize();
                    move = (f * v + r * h);
                    if (move.sqrMagnitude > 1) move.Normalize();
                }
                else if (!GameControllerAutoPlay && Input.GetMouseButtonDown(0) && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                {
                    var cam = Camera.main;
                    if (cam && Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition), out var hit, 80f) && hit.normal.y > 0.6f)
                        Target = hit.point;
                }
                if (Target.HasValue)
                {
                    var d = Target.Value - transform.position; d.y = 0;
                    if (d.magnitude < 0.25f) Target = null;
                    else move = d.normalized * Mathf.Clamp01(d.magnitude / 0.6f + 0.4f);
                }
            }
            else if (Sitting && !Frozen && (Input.GetAxisRaw("Horizontal") != 0 || Input.GetAxisRaw("Vertical") != 0
                || (!GameControllerAutoPlay && Input.GetMouseButtonDown(0) && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                || (GameControllerAutoPlay && Target.HasValue && Time.time - sitSince > 4f))) Sit(false);

            // the headache: slower, with a drunk-like sway that grows with the symptoms
            sway += dt * (0.8f + Symptom);
            var speed = Speed * Mathf.Lerp(1f, 0.62f, Symptom);
            if (move.sqrMagnitude > 0.01f)
            {
                var side = Vector3.Cross(Vector3.up, move.normalized) * Mathf.Sin(sway * 2.1f) * Symptom * 0.35f;
                var dir = (move + side);
                var look = Quaternion.LookRotation(new Vector3(dir.x, 0, dir.z));
                transform.rotation = Quaternion.Slerp(transform.rotation, look, dt * 10f);
                velocity = Vector3.Lerp(velocity, dir * speed, dt * 8f);
                if (!Sitting) Actor.Play("walk");
            }
            else
            {
                velocity = Vector3.Lerp(velocity, Vector3.zero, dt * 10f);
                if (!Sitting && velocity.magnitude < 0.3f && Actor.Current == "walk") Actor.Play("idle");
            }
            if (Body.enabled)
            {
                var g = Body.isGrounded ? -1f : -9f;
                Body.Move((velocity + Vector3.up * g) * dt);
            }
            if (Actor && Actor.Anim)
            {
                foreach (AnimationState s in Actor.Anim) if (s.name.ToLowerInvariant().Contains("walk")) s.speed = Mathf.Lerp(0.8f, 1.25f, velocity.magnitude / Mathf.Max(0.1f, Speed));
            }
        }

        /// <summary>Set by the director (autoplay ignores the real mouse and keyboard).</summary>
        public static bool GameControllerAutoPlay;
    }

    /// <summary>
    /// Third-person camera: follows you over the shoulder, orbit with the right mouse button or Q / E, zoom with the
    /// wheel, pulls in against walls. For conversations it frames you and the other person (two-shot).
    /// </summary>
    public class HubCamera : MonoBehaviour
    {
        public Transform Target;
        public float Yaw, Pitch = 16f, Distance = 4.6f, Height = 1.55f;
        public float MinDistance = 1.6f, MaxDistance = 7.5f;
        Camera cam;
        Vector3 shotPos, shotLook; bool shot; float shotBlend;
        Vector3 currentPos, currentLook;
        public float Shake;
        public Bounds? Interior;   // the camera stays inside the shop

        public void Init(Camera c, Transform target)
        {
            cam = c; Target = target;
            // the component stays on the main camera between runs (Try again): start clean, not in the last run's
            // cutscene shot (the ambulance or the collapse), which left the camera away from the player
            shot = false; shotBlend = 0; Shake = 0;
            Pitch = 16f; Distance = 4.6f;
            Yaw = target.eulerAngles.y;
            Snap();
        }

        public void Snap()
        {
            if (!Target) return;
            ComputeFollow(out currentPos, out currentLook);
            if (Interior.HasValue && Target.position.x > 50)
            {
                var b = Interior.Value;
                currentPos = new Vector3(Mathf.Clamp(currentPos.x, b.min.x, b.max.x), Mathf.Clamp(currentPos.y, b.min.y, b.max.y), Mathf.Clamp(currentPos.z, b.min.z, b.max.z));
            }
            cam.transform.position = currentPos; cam.transform.LookAt(currentLook);
        }

        /// <summary>Two-shot for a conversation: camera to the side of the line between a and b.</summary>
        public void Frame(Vector3 a, Vector3 b, bool interior)
        {
            var mid = (a + b) / 2 + Vector3.up * 1.35f;
            var ab = b - a; ab.y = 0;
            if (ab.sqrMagnitude < 0.01f) ab = Vector3.forward;
            var side = Vector3.Cross(Vector3.up, ab.normalized);
            // prefer the side the camera is already on
            if (Vector3.Dot(side, cam.transform.position - mid) < 0) side = -side;
            var dist = Mathf.Clamp(ab.magnitude * 1.2f + 2.2f, 2.6f, interior ? 3.4f : 4.8f);
            if (interior && Interior.HasValue)
            {
                // The shop is small and full of tables and shelves: shoot from a bit higher (over the furniture) and
                // from whichever side has room, instead of being pushed into someone's head by the nearest chair.
                var up = Vector3.up * 0.7f;
                Vector3 At(Vector3 s) => ClampInside(mid + s * dist - ab.normalized * 0.9f + up);
                var p1 = At(side); var p2 = At(-side);
                shotPos = (p2 - mid).sqrMagnitude > (p1 - mid).sqrMagnitude * 1.3f ? p2 : p1;
                shotLook = mid - Vector3.up * 0.1f;
                shot = true;
                return;
            }
            // keep it out of walls and cars; if this side is blocked close in, shoot from the other side
            Vector3 Try(Vector3 sd, out float room)
            {
                var want = mid + sd * dist - ab.normalized * 0.9f + Vector3.up * 0.25f;
                var dir = want - mid;
                room = CamCast(mid, want, 0.2f, true);
                return room < dir.magnitude ? mid + dir.normalized * Mathf.Max(1.0f, room - 0.2f) : want;
            }
            var s1 = Try(side, out var r1); var s2 = Try(-side, out var r2);
            shotPos = r2 > r1 + 0.3f ? s2 : s1;
            shotLook = mid;
            shot = true;
        }

        bool InsideNow => Interior.HasValue && Target && Target.position.x > 50;

        Vector3 ClampInside(Vector3 p)
        {
            var b = Interior.Value;
            return new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), Mathf.Clamp(p.y, b.min.y, b.max.y), Mathf.Clamp(p.z, b.min.z, b.max.z));
        }

        /// <summary>Walls, buildings, big vehicles (any car, for conversation shots) and the ground stop the camera; low props (bins, cones, chairs,
        /// pump islands) and people do not, so the camera no longer jumps into the back of your head.</summary>
        static bool Blocks(Collider c, bool cars)
        {
            if (c is CharacterController) return false;
            var b = c.bounds;
            return b.max.y > 1.9f || b.size.x > 8f || b.size.z > 8f
                || (cars && b.size.y > 1.1f && Mathf.Max(b.size.x, b.size.z) > 3f); // cars and vans (conversation shots only)
        }

        static float CamCast(Vector3 from, Vector3 to, float radius, bool cars = false)
        {
            var d = to - from; var len = d.magnitude;
            if (len < 1e-3f) return len;
            var best = len;
            foreach (var h in Physics.SphereCastAll(from, radius, d / len, len, ~0, QueryTriggerInteraction.Ignore))
                if (h.distance > 0 && Blocks(h.collider, cars)) best = Mathf.Min(best, h.distance);
            return best;
        }

        public void Release() { shot = false; }

        /// <summary>A fixed camera for a cutscene beat (e.g. the ambulance pulling in), clear of any vehicle path.</summary>
        public void FixedShot(Vector3 pos, Vector3 look) { shotPos = pos; shotLook = look; shot = true; }

        void ComputeFollow(out Vector3 pos, out Vector3 look)
        {
            var pivot = Target.position + Vector3.up * Height;
            var inside = InsideNow;
            // indoors: a little closer and higher, looking over the shelves; the room bounds keep it inside
            var rot = Quaternion.Euler(inside ? Mathf.Clamp(Pitch, 13f, 24f) : Pitch, Yaw, 0); // not too steep: from above, the short legs hide behind the body
            var dist = inside ? Mathf.Min(Distance, 3.6f) : Distance;
            var want = pivot - rot * Vector3.forward * dist;
            if (!inside)
            {
                var dir = want - pivot;
                var free = CamCast(pivot, want, 0.22f);
                if (free < dir.magnitude) want = pivot + dir.normalized * Mathf.Max(0.5f, free - 0.1f);
            }
            pos = want; look = pivot + rot * Vector3.forward * 2f;
            // indoors the camera sits under the ceiling: aim level across the room, not down at the tiles
            if (inside) look = pivot + Quaternion.Euler(0, Yaw, 0) * Vector3.forward * 2.5f - Vector3.up * 0.35f;
        }

        void LateUpdate()
        {
            if (!cam || !Target) return;
            var dt = Time.unscaledDeltaTime;
            if (!HubPlayer.GameControllerAutoPlay)
            {
                if (Input.GetMouseButton(1)) { Yaw += Input.GetAxis("Mouse X") * 3.2f; Pitch = Mathf.Clamp(Pitch - Input.GetAxis("Mouse Y") * 2.2f, -5, 55); }
                if (Input.GetKey(KeyCode.Q)) Yaw -= 90 * dt;
                // E is "interact": orbit right with R
                if (Input.GetKey(KeyCode.R)) Yaw += 90 * dt;
                var wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f) Distance = Mathf.Clamp(Distance - wheel * 0.5f, MinDistance, MaxDistance);
            }
            ComputeFollow(out var fp, out var fl);
            shotBlend = Mathf.MoveTowards(shotBlend, shot ? 1 : 0, dt * 1.6f);
            var k = Mathf.SmoothStep(0, 1, shotBlend);
            var wantPos = Vector3.Lerp(fp, shotPos, k);
            var wantLook = Vector3.Lerp(fl, shotLook, k);
            currentPos = Vector3.Lerp(currentPos, wantPos, 1 - Mathf.Exp(-dt * 7f));
            currentLook = Vector3.Lerp(currentLook, wantLook, 1 - Mathf.Exp(-dt * 7f));
            var shake = Shake > 0 ? Random.insideUnitSphere * Shake * 0.05f : Vector3.zero;
            Shake = Mathf.MoveTowards(Shake, 0, dt * 2f);
            var p = currentPos + shake;
            if (Interior.HasValue && Target.position.x > 50)
            {
                var b = Interior.Value;
                p = new Vector3(Mathf.Clamp(p.x, b.min.x, b.max.x), Mathf.Clamp(p.y, b.min.y, b.max.y), Mathf.Clamp(p.z, b.min.z, b.max.z));
            }
            cam.transform.position = p;
            cam.transform.LookAt(currentLook);
        }

        /// <summary>Slowly turns the camera behind the player while walking (so W always means "forward").</summary>
        public void Follow(Vector3 moveDir, float dt)
        {
            if (moveDir.sqrMagnitude < 0.01f) return;
            var want = Quaternion.LookRotation(moveDir).eulerAngles.y;
            Yaw = Mathf.LerpAngle(Yaw, want, dt * 0.8f);
        }
    }
}
