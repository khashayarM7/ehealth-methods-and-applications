using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace HealthChoices.Hub
{
    /// <summary>
    /// The 3D side of the game: loads the baked worlds (Resources/World/Hub, Drive), sets night lighting, fog and
    /// reflections, keeps a sky dome and 3D rain around the camera, and owns the screen effect (HeadacheFX).
    /// </summary>
    public class HubWorld : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public HeadacheFX Fx { get; private set; }
        public GameObject Hub { get; private set; }
        public GameObject Drive { get; private set; }
        public bool Inside { get; private set; }

        Transform sky;
        ParticleSystem rain;
        Cubemap hubRefl, driveRefl;
        CameraClearFlags oldClear; Color oldBg; float oldFar; bool oldOrtho; bool active;

        static readonly Color FogBlue = new Color(0.078f, 0.106f, 0.188f);

        public static HubWorld Create()
        {
            var go = new GameObject("HubWorld");
            return go.AddComponent<HubWorld>();
        }

        public bool Load()
        {
            var hp = Resources.Load<GameObject>("World/Hub");
            var dp = Resources.Load<GameObject>("World/Drive");
            if (!hp || !dp) { Debug.LogError("[LastStop] World prefabs missing: run Last Stop > Bake 3D worlds"); return false; }
            Hub = Instantiate(hp, transform); Hub.name = "Hub"; Hub.SetActive(false);
            Drive = Instantiate(dp, transform); Drive.name = "Drive"; Drive.SetActive(false);
            FixWorldText(Hub); FixWorldText(Drive);
            hubRefl = Resources.Load<Cubemap>("World/HubReflection");
            driveRefl = Resources.Load<Cubemap>("World/DriveReflection");
            QualitySettings.pixelLightCount = 6;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 45;
            QualitySettings.antiAliasing = 4;
            return true;
        }

        /// <summary>Takes over the main camera (the 2D game draws its UI on top of it).</summary>
        public void Activate(bool on)
        {
            if (Cam == null)
            {
                Cam = Camera.main;
                if (Cam == null) { Cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>(); Cam.tag = "MainCamera"; }
                oldClear = Cam.clearFlags; oldBg = Cam.backgroundColor; oldFar = Cam.farClipPlane; oldOrtho = Cam.orthographic;
                Fx = Cam.gameObject.GetComponent<HeadacheFX>(); if (!Fx) Fx = Cam.gameObject.AddComponent<HeadacheFX>();
                BuildSky(); BuildRain();
            }
            active = on;
            Fx.enabled = on;
            sky.gameObject.SetActive(on);
            if (!on)
            {
                Hub.SetActive(false); Drive.SetActive(false);
                rain.gameObject.SetActive(false);
                Cam.clearFlags = oldClear; Cam.backgroundColor = oldBg; Cam.farClipPlane = oldFar; Cam.orthographic = oldOrtho;
                Cam.transform.SetParent(null);
                return;
            }
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = FogBlue;
            // the 2D game's camera is orthographic: in 3D that flattens the world (no depth, the shop seen from outside
            // like a doll's house, trees drawn over the road behind them)
            Cam.orthographic = false;
            Cam.nearClipPlane = 0.08f; Cam.farClipPlane = 1400; Cam.fieldOfView = 55; Cam.allowHDR = true; Cam.allowMSAA = true;
        }

        public void ShowHub(bool inside)
        {
            Drive.SetActive(false); Hub.SetActive(true);
            SetInside(inside);
        }

        public void ShowDrive()
        {
            Hub.SetActive(false); Drive.SetActive(true);
            Inside = false;
            Exterior(0.006f, driveRefl);
            rain.gameObject.SetActive(true);
        }

        public void SetInside(bool inside)
        {
            Inside = inside;
            if (inside)
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = Hex("#5E6B80"); RenderSettings.ambientEquatorColor = Hex("#3C4556"); RenderSettings.ambientGroundColor = Hex("#222632");
                RenderSettings.fog = false;
                Cam.backgroundColor = Hex("#0A0E18");
                if (hubRefl) { RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = hubRefl; RenderSettings.reflectionIntensity = 0.35f; }
                rain.gameObject.SetActive(false);
                sky.gameObject.SetActive(false);
            }
            else
            {
                Exterior(0.012f, hubRefl);
                rain.gameObject.SetActive(true);
                sky.gameObject.SetActive(active);
            }
        }

        void Exterior(float fog, Cubemap refl)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#2E3D6B"); RenderSettings.ambientEquatorColor = Hex("#1C2542"); RenderSettings.ambientGroundColor = Hex("#0E121C");
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = fog; RenderSettings.fogColor = FogBlue;
            RenderSettings.skybox = null;
            if (refl) { RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = refl; RenderSettings.reflectionIntensity = 1f; }
            Cam.backgroundColor = FogBlue;
        }

        void LateUpdate()
        {
            if (!active || Cam == null) return;
            sky.position = Cam.transform.position;
            if (rain) rain.transform.position = Cam.transform.position + Vector3.up * 6 + Cam.transform.forward * 6;
        }

        // ---------------------------------------------------------------------

        void BuildSky()
        {
            const int w = 512, h = 512;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var r = new System.Random(7);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                var v = y / (float)(h - 1); // 0 bottom .. 1 top of the sphere
                var up = Mathf.Clamp01((v - 0.5f) * 2f);
                var col = v < 0.5f ? FogBlue : Color.Lerp(FogBlue * 1.25f, Hex("#04060D"), Mathf.SmoothStep(0, 1, Mathf.Pow(up, 0.5f)));
                col.a = 1;
                for (int x = 0; x < w; x++) px[y * w + x] = col;
            }
            for (int i = 0; i < 900; i++)
            {
                int x = r.Next(w), y = h / 2 + 30 + r.Next(h / 2 - 30);
                px[y * w + x] = Color.Lerp(px[y * w + x], Color.white, 0.25f + (float)r.NextDouble() * 0.6f);
            }
            // moon
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    var d = new Vector2(x - 150, (y - 360) * 1.6f).magnitude;
                    if (d < 7) px[y * w + x] = Hex("#E8ECF5");
                    else if (d < 70) px[y * w + x] += Hex("#3A4A80") * Mathf.Exp(-d * d / 900f) * 0.6f;
                }
            tex.SetPixels(px); tex.Apply();
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "SkyDome";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * 1200;
            var m = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex, renderQueue = 1000 };
            var rr = go.GetComponent<Renderer>();
            rr.sharedMaterial = m; rr.shadowCastingMode = ShadowCastingMode.Off; rr.receiveShadows = false;
            sky = go.transform;
        }

        void BuildRain()
        {
            var go = new GameObject("Rain3D");
            go.transform.SetParent(transform, false);
            rain = go.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.loop = true; main.startLifetime = 1.4f; main.startSpeed = 0; main.maxParticles = 4000;
            main.startSize3D = true; main.startSizeX = 0.018f; main.startSizeY = 0.55f; main.startSizeZ = 1;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.75f, 0.83f, 1f, 0.32f);
            var em = rain.emission; em.rateOverTime = 2600;
            var sh = rain.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(34, 1, 34);
            var vel = rain.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.2f); vel.y = new ParticleSystem.MinMaxCurve(-16f); vel.z = new ParticleSystem.MinMaxCurve(0.4f);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = 0.03f; pr.lengthScale = 2.2f;
            var t = new Texture2D(4, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++) for (int x = 0; x < 4; x++) t.SetPixel(x, y, new Color(1, 1, 1, (x == 1 || x == 2 ? 1f : 0.3f) * Mathf.Sin(y / 15f * Mathf.PI)));
            t.Apply();
            pr.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = t };
            pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
            rain.Play();
            go.SetActive(false);
        }

        /// <summary>
        /// 3D signs use the font's GUI/Text material, whose depth test comes from a global that is "always" outside UI
        /// rendering: the text then shows through walls and shelves. Give them a copy that depth-tests like everything else.
        /// </summary>
        public static void FixWorldText(GameObject root)
        {
            var cache = new Dictionary<Material, Material>();
            var front = Resources.Load<Shader>("World/WorldText"); // front faces only: no mirrored text on the back of a sign
            foreach (var tm in root.GetComponentsInChildren<TextMesh>(true))
            {
                var r = tm.GetComponent<MeshRenderer>();
                var m = r ? r.sharedMaterial : null;
                if (!m) continue;
                if (!cache.TryGetValue(m, out var f))
                {
                    f = new Material(m) { name = m.name + " (depth)" };
                    f.SetFloat("unity_GUIZTestMode", (float)CompareFunction.LessEqual);
                    if (front && front.isSupported) f.shader = front;
                    cache[m] = f;
                }
                r.sharedMaterial = f;
            }
        }

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        /// <summary>Finds a baked child (template) by name anywhere under a world root.</summary>
        public static Transform Find(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
    }

    /// <summary>Camera image effect: bloom + headache symptoms (blur, double vision, tunnel vignette, heartbeat pulse).</summary>
    [RequireComponent(typeof(Camera))]
    public class HeadacheFX : MonoBehaviour
    {
        public float blur, doubleVision, vignette = 0.3f, bloom = 0.55f, threshold = 0.9f, desat, heartRate = 1.25f;
        public Color tint = new Color(1, 1, 1, 0);
        public float extraBlur; // short spikes (stagger, braking)
        Material m; bool failed;

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (!m && !failed)
            {
                var sh = Resources.Load<Shader>("World/HeadacheFX");
                if (sh == null || !sh.isSupported) failed = true; else m = new Material(sh) { hideFlags = HideFlags.DontSave };
            }
            if (!m) { Graphics.Blit(src, dst); return; }
            var w = Mathf.Max(1, src.width / 4); var h = Mathf.Max(1, src.height / 4);
            var a = RenderTexture.GetTemporary(w, h, 0, src.format);
            var b = RenderTexture.GetTemporary(w, h, 0, src.format);
            m.SetFloat("_Threshold", threshold);
            Graphics.Blit(src, a, m, 0);
            Graphics.Blit(a, b, m, 1);
            Graphics.Blit(b, a, m, 1);
            var beat = Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * heartRate)), 10);
            m.SetTexture("_BloomTex", a);
            m.SetFloat("_Bloom", bloom);
            m.SetFloat("_Blur", Mathf.Clamp01(blur + extraBlur + beat * blur * 0.25f));
            m.SetFloat("_Double", Mathf.Clamp01(doubleVision));
            m.SetFloat("_Vignette", vignette + blur * 0.35f);
            m.SetFloat("_Pulse", beat * Mathf.Clamp01(blur * 1.6f));
            m.SetFloat("_Desat", desat);
            m.SetColor("_Tint", tint);
            Graphics.Blit(src, dst, m, 2);
            RenderTexture.ReleaseTemporary(a); RenderTexture.ReleaseTemporary(b);
            extraBlur = Mathf.MoveTowards(extraBlur, 0, Time.unscaledDeltaTime * 0.6f);
        }
    }

    /// <summary>A person in the 3D world: a Kenney mini character with its legacy animations (idle, walk, sit, ...).</summary>
    public class HubActor : MonoBehaviour
    {
        public Animation Anim { get; private set; }
        public float Height = 1.7f;
        string current;
        readonly Dictionary<string, string> clipFor = new Dictionary<string, string>();
        // The Kenney clips move the root bone: interact and sit drop the body below the feet line, holding and the
        // emotes raise it, so at 1.7 m people stood in the floor or hovered over it. For the clips that keep the feet
        // down, LateUpdate puts the lowest point of the posed mesh back on the floor.
        Transform model; float lift, seat; bool grounded;

        /// <summary>Top of the chair under a sitting actor (the sit clip has straight legs, so it rests on the seat).</summary>
        float SeatBelow()
        {
            var at = transform.position;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var n = r.name.ToLowerInvariant();
                if (!(n.StartsWith("chair") || n.StartsWith("bench") || n.StartsWith("stool"))) continue;
                var c = r.bounds.center; c.y = at.y;
                if (Vector3.Distance(c, at) < 0.8f) return Mathf.Max(0, r.bounds.max.y * 0.51f - at.y);
            }
            return 0f;
        }

        public static HubActor Spawn(string model, Transform parent, float height = 1.7f, bool glasses = false)
        {
            var src = Resources.Load<GameObject>("Characters/" + model);
            var holder = new GameObject("Actor_" + model);
            holder.transform.SetParent(parent, false);
            var a = holder.AddComponent<HubActor>();
            a.Height = height;
            if (!src)
            {
                Debug.LogWarning("[LastStop] Missing character " + model);
                var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule); Destroy(cap.GetComponent<Collider>());
                cap.transform.SetParent(holder.transform, false); cap.transform.localPosition = Vector3.up * 0.9f;
                return a;
            }
            var inst = Instantiate(src, holder.transform);
            inst.name = "Model";
            var rs = inst.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                var s = height / Mathf.Max(0.01f, b.size.y);
                inst.transform.localScale = Vector3.one * s;
                foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; }
            }
            a.Anim = inst.GetComponentInChildren<Animation>();
            if (a.Anim)
            {
                foreach (AnimationState st in a.Anim)
                {
                    var n = st.name.ToLowerInvariant();
                    var key = n.Contains("|") ? n.Substring(n.LastIndexOf('|') + 1) : n;
                    a.clipFor[key] = st.name;
                    st.wrapMode = key.Contains("die") || key.Contains("pick") || key.Contains("emote") || key.Contains("interact") ? WrapMode.ClampForever : WrapMode.Loop;
                }
                a.model = inst.transform;
                a.Play("idle", 0);
            }
            if (glasses)
            {
                var g = Resources.Load<GameObject>("Characters/aid-glasses");
                var head = inst.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.ToLowerInvariant().Contains("head"));
                if (g && head) { var gi = Instantiate(g, head); gi.transform.localPosition = Vector3.zero; gi.transform.localRotation = Quaternion.identity; gi.transform.localScale = Vector3.one; }
            }
            return a;
        }

        static readonly string[] Grounded = { "idle", "walk", "sit", "interact-right", "holding-right", "emote-yes", "emote-no", "pick-up" };

        SkinnedMeshRenderer[] skins; Mesh probe;

        /// <summary>Off while lying on the stretcher: the feet-on-floor correction works along world up, which is along
        /// the bed for a body lying down, so it slid the body back and forth with every breath of the idle clip.</summary>
        public bool Ungrounded;

        /// <summary>After the animation: for clips that keep the feet down, move the body so its lowest point sits on
        /// the floor in this very pose (tracks crossfades and the walk bob). Others (jump, die) are left as authored.</summary>
        void LateUpdate()
        {
            if (!model) return;
            if (Ungrounded)
            {
                lift = 0;
                var q = model.localPosition; q.y = 0; model.localPosition = q;
                return;
            }
            var target = 0f;
            if (grounded || Mathf.Abs(lift) > 0.001f)
            {
                skins ??= model.GetComponentsInChildren<SkinnedMeshRenderer>();
                probe ??= new Mesh();
                var min = float.MaxValue;
                foreach (var smr in skins)
                {
                    if (!smr.gameObject.activeInHierarchy) continue;
                    // BakeMesh(useScale: true) gives the posed mesh in the renderer's own space, so it needs the full
                    // local-to-world matrix. (Applying only position and rotation shrank the pose to 1/2.2 of its size:
                    // the drop of the interact and sit clips was under-corrected and people stood knee-deep in the floor.)
                    smr.BakeMesh(probe, true);
                    var m = smr.transform.localToWorldMatrix;
                    foreach (var v in probe.vertices) min = Mathf.Min(min, m.MultiplyPoint3x4(v).y);
                }
                if (grounded && min < float.MaxValue) target = Mathf.Clamp(transform.position.y + seat - (min - lift), -0.6f, 0.9f);
            }
            lift = snap ? target : Mathf.MoveTowards(lift, target, Time.deltaTime * 3f);
            var p = model.localPosition; p.y = lift / Mathf.Max(0.001f, transform.lossyScale.y); model.localPosition = p;
        }

        void OnDestroy() { if (probe) Destroy(probe); }

        bool snap;
        /// <summary>Editor checks: pose the model at time t of a clip and ground it at once.</summary>
        public void PoseForCheck(string name, float t)
        {
            if (!Anim || !clipFor.TryGetValue(name, out var clip)) return;
            current = name; grounded = Grounded.Contains(name); seat = name == "sit" ? SeatBelow() : 0f;
            Anim[clip].clip.SampleAnimation(model.gameObject, Anim[clip].clip.length * t);
            snap = true; LateUpdate(); snap = false;
        }

        /// <summary>Plays a clip by short name (idle, walk, sit, emote-yes, emote-no, interact-right, pick-up, holding-right, die).</summary>
        public void Play(string name, float fade = 0.2f)
        {
            if (!Anim || name == current) return;
            if (!clipFor.TryGetValue(name, out var clip))
            {
                clip = clipFor.Keys.FirstOrDefault(k => k.Contains(name));
                if (clip == null) return;
                clip = clipFor[clip];
            }
            current = name;
            grounded = Grounded.Any(g => name.Contains(g)); seat = name == "sit" ? SeatBelow() : 0f;
            if (fade <= 0) Anim.Play(clip); else Anim.CrossFade(clip, fade);
        }

        /// <summary>Hold the first frame of a clip and stop animating (lying flat on the stretcher: the standing pose
        /// turned on its back, legs straight, no walk or sit pose and no breathing sway left in it).</summary>
        public void Freeze(string name)
        {
            if (!Anim || !model) return;
            if (!clipFor.TryGetValue(name, out var clip)) { var k = clipFor.Keys.FirstOrDefault(x => x.Contains(name)); if (k == null) return; clip = clipFor[k]; }
            Anim.Stop();
            Anim[clip].clip.SampleAnimation(Anim.gameObject, 0);
            Anim.enabled = false;
            current = "frozen";
            grounded = false;
        }

        /// <summary>Undo Freeze (animation back on, idle).</summary>
        public void Unfreeze()
        {
            if (!Anim || Anim.enabled) return;
            Anim.enabled = true; Ungrounded = false; current = null;
            Play("idle", 0);
        }

        public string Current => current;
        public bool Has(string name) => clipFor.Keys.Any(k => k.Contains(name));
    }
}
