using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HealthChoices.EditorTools
{
    /// <summary>
    /// Builds every location of the game as a small low-poly 3D set (Kenney CC0 kits + simple blocks), lights it
    /// at night and renders it to Resources/Backgrounds/{key}.png. The 3D sets are only used here, in the editor:
    /// the game shows the rendered pictures (so the build stays small and the 2D pipeline stays the same).
    /// It also writes Resources/anchors.json: where named objects (coffee machine, fridges...) are on each picture,
    /// so the look-around hotspots sit exactly on them.
    ///   Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.SceneRenderer.RenderAll [-only bg_a,bg_b] [-review dir]
    /// Art bible: "Low-poly night diorama: flat-shaded toy-like models under a rainy blue night; pools of warm
    /// canopy light, one red brand colour; everything that matters glows."
    /// </summary>
    public static partial class SceneRenderer
    {
        const string K = "Assets/ThirdParty/Kenney/";
        const int W = 2048, H = 1152;
        const float City = 7f, Furn = 0.25f;

        // Palette (art bible)
        static readonly Color Asphalt = Hex("#20232B"), Concrete = Hex("#8C909A"), CanopyWhite = Hex("#ECE9E2"),
            Brand = Hex("#D93A3A"), Warm = Hex("#FFE3B0"), Sodium = Hex("#FFB25A"), Cool = Hex("#E8F2FF"),
            Night = Hex("#0B1022"), FogBlue = Hex("#141B30"), Grass = Hex("#17261D"), Wall = Hex("#E3DED2"),
            Dark = Hex("#2A2F3A"), Teal = Hex("#7FE0D0");

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static Dictionary<string, Vector3> anchors;
        static Font bebas, atkinson;
        static System.Random rng;

        class Grade { public float exposure = 1f, bloom = 0.55f, threshold = 0.78f, sat = 1.05f; public Color lift = new Color(0.03f, 0.04f, 0.09f); }

        // =====================================================================
        // Entry points
        // =====================================================================

        [MenuItem("Last Stop/Render backgrounds")]
        public static void RenderAll()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            var only = Arg("-only")?.Split(',').ToHashSet();
            var review = Arg("-review");

            var q = (QualitySettings.pixelLightCount, QualitySettings.shadows, QualitySettings.shadowResolution, QualitySettings.shadowDistance, QualitySettings.antiAliasing);
            QualitySettings.pixelLightCount = 64; QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh; QualitySettings.shadowDistance = 140;

            bebas = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Fonts/BebasNeue-Regular.ttf");
            atkinson = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Fonts/AtkinsonHyperlegible-Bold.ttf");
            var anchorPath = "Assets/Resources/anchors.json";
            var all = File.Exists(anchorPath) ? Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, float[]>>>(File.ReadAllText(anchorPath)) : null;
            all ??= new Dictionary<string, Dictionary<string, float[]>>();

            foreach (var (key, build) in Scenes)
            {
                if (only != null && !only.Contains(key)) continue;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                mats.Clear(); anchors = new Dictionary<string, Vector3>(); rng = new System.Random(key.GetHashCode());
                var grade = new Grade();
                var cam = build(grade);
                var png = Shoot(cam, grade);
                Directory.CreateDirectory("Assets/Resources/Backgrounds");
                File.WriteAllBytes($"Assets/Resources/Backgrounds/{key}.png", png);
                if (!string.IsNullOrEmpty(review)) { Directory.CreateDirectory(review); File.WriteAllBytes(Path.Combine(review, key + ".png"), png); }
                var a = new Dictionary<string, float[]>();
                foreach (var kv in anchors)
                {
                    var v = cam.WorldToViewportPoint(kv.Value);
                    a[kv.Key] = new[] { (float)Math.Round(v.x, 3), (float)Math.Round(1 - v.y, 3) };
                }
                all[key] = a;
                Debug.Log($"[LastStop] Rendered {key} ({a.Count} anchors)");
            }
            File.WriteAllText(anchorPath, Newtonsoft.Json.JsonConvert.SerializeObject(all, Newtonsoft.Json.Formatting.Indented));
            (QualitySettings.pixelLightCount, QualitySettings.shadows, QualitySettings.shadowResolution, QualitySettings.shadowDistance, QualitySettings.antiAliasing) = q;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.Refresh();
        }

        static readonly (string key, Func<Grade, Camera> build)[] Scenes =
        {
            ("bg_title", g => { Exterior(0.008f); Station(new Opt { cars = true }); Highway(26, -300, 300, true); CarOnRoad(new Vector3(-30, 0, 24.2f), 90, "sedan", true);
                                g.bloom = 0.75f; return Cam(new Vector3(-44, 3.2f, 33), new Vector3(-22, 3.4f, 12), 40); }),
            ("bg_car_night", g => { Exterior(0.007f); Highway2(); var car = CarOnRoad(new Vector3(1.9f, 0, 0), 180, "sedan", true);
                                Pylon(new Vector3(-12, 0, -115), 160, 1.8f); g.bloom = 0.75f;
                                return Cam(new Vector3(1.9f, 2.3f, 7.4f), new Vector3(1.0f, 2.6f, -24), 52); }),
            ("bg_exit_ramp", g => { Exterior(0.008f); Highway2(); Gantry(new Vector3(0, 0, -24));
                                var car = CarOnRoad(new Vector3(6.2f, 0, -2), 172, "sedan", false); Hazards(car); Pylon(new Vector3(24, 0, -120), 200, 1.5f);
                                g.bloom = 0.7f; return Cam(new Vector3(3.2f, 1.7f, 6.5f), new Vector3(5.5f, 2.6f, -30), 50, 1.5f); }),
            ("bg_forecourt", g => { Exterior(); Station(new Opt { cars = true }); Highway(26, -200, 200, false);
                                return Cam(new Vector3(-17, 2.1f, 21), new Vector3(0, 1.9f, -5), 42); }),
            ("bg_pumps", g => { Exterior(); Station(new Opt { cars = true, playerAtPump = true });
                                return Cam(new Vector3(-0.5f, 1.65f, 6.5f), new Vector3(-4.2f, 1.6f, -1.5f), 46); }),
            ("bg_forecourt_far", g => { Exterior(0.02f); Station(new Opt { cars = true }); Highway(26, -200, 200, false);
                                g.exposure = 1.05f; return Cam(new Vector3(30, 2.4f, 33), new Vector3(0, 3.0f, -4), 34, -1f); }),
            ("bg_pump_close", g => { Exterior(); Station(new Opt { cars = true, playerAtPump = true });
                                return Cam(new Vector3(-1.6f, 1.05f, 3.6f), new Vector3(-4.2f, 1.55f, 0.6f), 52, 2f); }),
            ("bg_forecourt_wet", g => { Exterior(0.018f); Station(new Opt { cars = true, playerAtPump = true });
                                g.lift = new Color(0.05f, 0.04f, 0.1f); return Cam(new Vector3(9, 1.0f, 9), new Vector3(-1, 2.0f, -11), 50, 7f); }),
            ("bg_crisis", g => { Exterior(0.02f); Station(new Opt { cars = true, playerAtPump = true });
                                g.exposure = 1.05f; g.bloom = 0.9f; g.lift = new Color(0.09f, 0.02f, 0.03f);
                                return Cam(new Vector3(-2.5f, 0.55f, 4.5f), new Vector3(1.5f, 5.0f, -3), 64, -13f); }),
            ("bg_ambulance_night", g => { Exterior(); Station(new Opt { cars = true, playerAtPump = true, ambulance = true }); Highway(26, -200, 200, false);
                                g.bloom = 0.8f; return Cam(new Vector3(-17, 1.6f, 19), new Vector3(-7, 1.6f, 6), 42); }),
            ("bg_shop_coffee", g => { Interior(); Shop(); g.lift = new Color(0.02f, 0.03f, 0.05f);
                                return Cam(new Vector3(-0.6f, 1.62f, 4.6f), new Vector3(-0.9f, 1.3f, -4.5f), 58); }),
            ("bg_shop_aisle", g => { Interior(); Shop(); g.lift = new Color(0.02f, 0.03f, 0.05f);
                                return Cam(new Vector3(-5.0f, 1.55f, 4.4f), new Vector3(-4.9f, 1.15f, -4.5f), 58, 1f); }),
            ("bg_shop_counter", g => { Interior(); Shop(); g.lift = new Color(0.02f, 0.03f, 0.05f);
                                return Cam(new Vector3(3.4f, 1.62f, 3.6f), new Vector3(4.8f, 1.3f, -4.5f), 56); }),
            ("bg_ambulance_inside", g => { Interior(0.7f); AmbulanceInside(); g.lift = new Color(0.02f, 0.03f, 0.06f);
                                return Cam(new Vector3(0.15f, 1.55f, 2.25f), new Vector3(-0.1f, 0.95f, -2.2f), 66); }),
            ("bg_hospital_corridor", g => { Interior(1f); Corridor(); g.lift = new Color(0.03f, 0.03f, 0.05f);
                                return Cam(new Vector3(0.5f, 1.6f, 5), new Vector3(0.0f, 1.4f, -30), 54); }),
            ("bg_icu", g => { Interior(0.75f); Icu(); g.lift = new Color(0.03f, 0.05f, 0.09f); g.bloom = 0.7f;
                                return Cam(new Vector3(-2.0f, 1.65f, 2.6f), new Vector3(0.4f, 0.85f, -1.2f), 54); }),
        };

        // =====================================================================
        // Rendering
        // =====================================================================

        static Camera Cam(Vector3 pos, Vector3 look, float fov, float roll = 0)
        {
            var go = new GameObject("Camera");
            var c = go.AddComponent<Camera>();
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(look - pos) * Quaternion.Euler(0, 0, roll);
            c.fieldOfView = fov; c.nearClipPlane = 0.05f; c.farClipPlane = 900;
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = RenderSettings.fogColor;
            c.allowHDR = true; c.allowMSAA = true;
            Sky(c);
            WetReflections(pos);
            return c;
        }

        static void Sky(Camera c)
        {
            if (RenderSettings.ambientMode != AmbientMode.Trilight || RenderSettings.fogDensity < 0.001f) return; // interiors: no sky
            var tex = new Texture2D(1024, 512, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var r = new System.Random(7);
            for (int y = 0; y < 512; y++)
            {
                var t = y / 511f;
                var col = Color.Lerp(RenderSettings.fogColor * 1.3f, Hex("#04060D"), Mathf.SmoothStep(0, 1, Mathf.Pow(t, 0.55f)));
                for (int x = 0; x < 1024; x++)
                {
                    var px = col;
                    var d = new Vector2((x - 760) / 1024f * 2, (y - 400) / 512f);
                    px += Hex("#3A4A80") * Mathf.Exp(-d.sqrMagnitude * 30) * 0.6f; // moon haze
                    if (d.magnitude < 0.018f) px = Hex("#E8ECF5");
                    tex.SetPixel(x, y, px);
                }
            }
            for (int i = 0; i < 420; i++) { int x = r.Next(1024), y = 180 + r.Next(332); var b = 0.25f + (float)r.NextDouble() * 0.6f; tex.SetPixel(x, y, Color.Lerp(tex.GetPixel(x, y), Color.white, b)); }
            tex.Apply();
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            var fwd = c.transform.forward; fwd.y = 0; fwd.Normalize();
            quad.transform.position = c.transform.position + fwd * 700 + Vector3.up * 120;
            quad.transform.rotation = Quaternion.LookRotation(fwd);
            quad.transform.localScale = new Vector3(2600, 900, 1);
            var m = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
            quad.GetComponent<Renderer>().sharedMaterial = m;
            quad.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>A cubemap rendered from below the ground (mirror of the camera): the wet ground then reflects lights and signs.</summary>
        static void WetReflections(Vector3 camPos)
        {
            var go = new GameObject("WetProbe");
            var probe = go.AddComponent<ReflectionProbe>();
            var mirror = new Vector3(camPos.x, -camPos.y, camPos.z);
            go.transform.position = mirror;
            probe.mode = ReflectionProbeMode.Custom; probe.size = new Vector3(2000, 2000, 2000); probe.importance = 10;
            var cube = new Cubemap(512, TextureFormat.RGBAHalf, true);
            var camGo = new GameObject("ProbeCam"); var pc = camGo.AddComponent<Camera>();
            pc.transform.position = mirror; pc.clearFlags = CameraClearFlags.SolidColor; pc.backgroundColor = RenderSettings.fogColor * 0.6f;
            pc.nearClipPlane = 0.05f; pc.farClipPlane = 900; pc.allowHDR = true;
            pc.RenderToCubemap(cube);
            Object.DestroyImmediate(camGo);
            probe.customBakedTexture = cube;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube; RenderSettings.reflectionIntensity = 1f;
        }

        static byte[] Shoot(Camera cam, Grade g)
        {
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGBHalf) { antiAliasing = 8 };
            var flat = new RenderTexture(W, H, 0, RenderTextureFormat.ARGBHalf);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            Graphics.Blit(rt, flat);
            RenderTexture.active = flat;
            var tex = new Texture2D(W, H, TextureFormat.RGBAHalf, false, true);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            var px = tex.GetPixels();
            rt.Release(); flat.Release();
            var o = new Texture2D(W, H, TextureFormat.RGB24, false);
            o.SetPixels(Post(px, g));
            return o.EncodeToPNG();
        }

        /// <summary>Bloom (two blur sizes), shadow lift towards the night blue, saturation, soft highlight roll-off.</summary>
        static Color[] Post(Color[] px, Grade g)
        {
            int f = 4, bw = W / f, bh = H / f;
            var b1 = new Vector3[bw * bh];
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    var s = Vector3.zero;
                    for (int j = 0; j < f; j++) for (int i = 0; i < f; i++) { var c = px[(y * f + j) * W + x * f + i]; s += new Vector3(c.r, c.g, c.b); }
                    s /= f * f;
                    var lum = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                    b1[y * bw + x] = lum > g.threshold ? s * ((lum - g.threshold) / Mathf.Max(lum, 1e-4f)) : Vector3.zero;
                }
            var b2 = Down(b1, bw, bh, 4, out var cw, out var ch);
            for (int k = 0; k < 3; k++) { Blur(b1, bw, bh, 5); Blur(b2, cw, ch, 6); }
            var o = new Color[px.Length];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var c = px[y * W + x];
                    var v = new Vector3(c.r, c.g, c.b) * g.exposure;
                    v += Sample(b1, bw, bh, (x + 0.5f) / W, (y + 0.5f) / H) * g.bloom + Sample(b2, cw, ch, (x + 0.5f) / W, (y + 0.5f) / H) * (g.bloom * 0.8f);
                    var l = 0.299f * v.x + 0.587f * v.y + 0.114f * v.z;
                    v = Vector3.LerpUnclamped(new Vector3(l, l, l), v, g.sat);
                    var shadow = Mathf.Pow(Mathf.Clamp01(1 - l * 1.6f), 2);
                    v += new Vector3(g.lift.r, g.lift.g, g.lift.b) * shadow;
                    o[y * W + x] = new Color(Shoulder(v.x), Shoulder(v.y), Shoulder(v.z), 1);
                }
            return o;
        }

        static float Shoulder(float x) { x = Mathf.Max(0, x); const float k = 0.78f; return x < k ? x : k + (1 - k) * (1 - Mathf.Exp(-(x - k) / (1 - k))); }

        static Vector3[] Down(Vector3[] a, int w, int h, int f, out int dw, out int dh)
        {
            dw = w / f; dh = h / f; var o = new Vector3[dw * dh];
            for (int y = 0; y < dh; y++) for (int x = 0; x < dw; x++)
                {
                    var s = Vector3.zero;
                    for (int j = 0; j < f; j++) for (int i = 0; i < f; i++) s += a[(y * f + j) * w + x * f + i];
                    o[y * dw + x] = s / (f * f);
                }
            return o;
        }

        static void Blur(Vector3[] a, int w, int h, int r)
        {
            var tmp = new Vector3[a.Length]; var n = 2 * r + 1;
            for (int y = 0; y < h; y++)
            {
                var s = Vector3.zero;
                for (int i = -r; i <= r; i++) s += a[y * w + Mathf.Clamp(i, 0, w - 1)];
                for (int x = 0; x < w; x++)
                {
                    tmp[y * w + x] = s / n;
                    s += a[y * w + Mathf.Min(x + r + 1, w - 1)] - a[y * w + Mathf.Max(x - r, 0)];
                }
            }
            for (int x = 0; x < w; x++)
            {
                var s = Vector3.zero;
                for (int i = -r; i <= r; i++) s += tmp[Mathf.Clamp(i, 0, h - 1) * w + x];
                for (int y = 0; y < h; y++)
                {
                    a[y * w + x] = s / n;
                    s += tmp[Mathf.Min(y + r + 1, h - 1) * w + x] - tmp[Mathf.Max(y - r, 0) * w + x];
                }
            }
        }

        static Vector3 Sample(Vector3[] a, int w, int h, float u, float v)
        {
            var x = u * w - 0.5f; var y = v * h - 0.5f;
            int x0 = Mathf.Clamp((int)Mathf.Floor(x), 0, w - 1), y0 = Mathf.Clamp((int)Mathf.Floor(y), 0, h - 1);
            int x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1);
            float fx = Mathf.Clamp01(x - x0), fy = Mathf.Clamp01(y - y0);
            return Vector3.Lerp(Vector3.Lerp(a[y0 * w + x0], a[y0 * w + x1], fx), Vector3.Lerp(a[y1 * w + x0], a[y1 * w + x1], fx), fy);
        }

        // =====================================================================
        // Building blocks
        // =====================================================================

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        static Material Mat(Color c, float smooth = 0.15f, Color? emit = null, float emitI = 1f, Texture tex = null, Vector2? tiling = null)
        {
            var key = $"{c}{smooth}{emit}{emitI}{tex?.GetInstanceID()}{tiling}";
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(Shader.Find("Standard")) { color = c };
            m.SetFloat("_Glossiness", smooth); m.SetFloat("_Metallic", 0);
            if (tex) { m.mainTexture = tex; if (tiling.HasValue) m.mainTextureScale = tiling.Value; }
            if (emit.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emit.Value * emitI);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return mats[key] = m;
        }

        static Material Wet(Color c, float smooth, float metal)
        {
            var m = Mat(c, smooth); m = new Material(m); m.SetFloat("_Metallic", metal); return m;
        }

        static Material Glow(Color c, float i) => Mat(c * 0.6f, 0.4f, c, i);

        static GameObject Box(Vector3 center, Vector3 size, Material m, float rotY = 0, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center; go.transform.localRotation = Quaternion.Euler(0, rotY, 0); go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>Highest point of a model near (x, z), in the holder's local space (from the mesh vertices), so
        /// things put on a roof sit on it instead of floating at a guessed height. Falls back to the model's top.</summary>
        static float SurfaceY(Transform holder, float x, float z, float r = 0.5f)
        {
            float best = float.MinValue, top = float.MinValue;
            foreach (var mf in holder.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh; if (!m) continue;
                foreach (var v in m.vertices)
                {
                    var p = holder.InverseTransformPoint(mf.transform.TransformPoint(v));
                    top = Mathf.Max(top, p.y);
                    if (Mathf.Abs(p.x - x) < r && Mathf.Abs(p.z - z) < r) best = Mathf.Max(best, p.y);
                }
            }
            return best > float.MinValue ? best : top > float.MinValue ? top : 2.5f;
        }

        /// <summary>Red and blue light bar on the ambulance cab roof, plus the two coloured point lights the siren
        /// coroutine flashes. The model already has a small light block on the cab roof: the glowing bar is built
        /// around it (same front-back position, top 3 cm above it), so it sits on the roof and covers the model's own
        /// light instead of floating on top of it. Named so HubDirector.Sirens finds them.</summary>
        static void SirenBar(Transform amb, bool parentLights)
        {
            var roof = Mathf.Max(SurfaceY(amb, -0.45f, 1.2f), SurfaceY(amb, 0.45f, 1.2f));
            // front-back extent of the model's light block: the vertices within 8 cm of the top there
            float z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var mf in amb.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh; if (!m) continue;
                foreach (var v in m.vertices)
                {
                    var p = amb.InverseTransformPoint(mf.transform.TransformPoint(v));
                    if (Mathf.Abs(p.x) < 1f && Mathf.Abs(p.z - 1.2f) < 0.5f && p.y > roof - 0.08f) { z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); }
                }
            }
            var zc = z0 <= z1 ? (z0 + z1) / 2 : 1.2f;
            var depth = z0 <= z1 ? Mathf.Clamp(z1 - z0 + 0.04f, 0.22f, 0.4f) : 0.3f;
            var y = roof + 0.03f - 0.09f;
            Box(new Vector3(-0.45f, y, zc), new Vector3(0.6f, 0.18f, depth), Glow(Hex("#FF2E2E"), 6f), 0, amb).name = "SirenRed";
            Box(new Vector3(0.45f, y, zc), new Vector3(0.6f, 0.18f, depth), Glow(Hex("#2E6BFF"), 6f), 0, amb).name = "SirenBlue";
            Debug.Log($"[LastStop] Siren bar on the ambulance roof at y = {y:0.00} m, z = {zc:0.00} (was 2.68, 1.20)");
            var lr = Point(amb.TransformPoint(new Vector3(-1.4f, roof + 0.25f, 1.4f)), Hex("#FF2E2E"), 4f, 16);
            var lb = Point(amb.TransformPoint(new Vector3(1.4f, roof + 0.25f, 1.4f)), Hex("#3A6BFF"), 4f, 16);
            if (parentLights) { lr.name = "SirenLightRed"; lr.transform.SetParent(amb, true); lb.name = "SirenLightBlue"; lb.transform.SetParent(amb, true); }
        }

        static GameObject Cyl(Vector3 center, float radius, float height, Material m, Transform parent = null, Vector3? euler = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center; go.transform.localScale = new Vector3(radius * 2, height / 2, radius * 2);
            if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>Places a Kenney model with its bottom-centre at pos (models come with odd pivots).</summary>
        static Transform Model(string path, Vector3 pos, float rotY = 0, float scale = 1, float smooth = 0.12f, Transform parent = null, Func<Material, Material> recolor = null)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(K + path + ".fbx");
            if (!src) { Debug.LogWarning("[LastStop] Missing model " + path); return new GameObject("missing").transform; }
            var holder = new GameObject(path).transform;
            holder.SetParent(parent, false);
            var inst = Object.Instantiate(src, holder);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity; inst.transform.localScale = Vector3.one * scale;
            var rs = inst.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            foreach (var r in rs)
            {
                r.sharedMaterials = r.sharedMaterials.Select(m =>
                {
                    if (!m) return m;
                    var key = "fbx" + m.GetInstanceID() + smooth + (recolor != null);
                    if (mats.TryGetValue(key, out var x)) return x;
                    x = new Material(m); x.SetFloat("_Glossiness", smooth); x.SetFloat("_Metallic", 0);
                    if (recolor != null) x = recolor(x);
                    return mats[key] = x;
                }).ToArray();
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            holder.localPosition = pos; holder.localRotation = Quaternion.Euler(0, rotY, 0);
            return holder;
        }

        static Light Point(Vector3 p, Color c, float intensity, float range, bool shadows = false)
        {
            var l = new GameObject("Point").AddComponent<Light>();
            l.type = LightType.Point; l.transform.position = p; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }

        static Light Spot(Vector3 p, Vector3 dir, Color c, float intensity, float range, float angle, bool shadows = false)
        {
            var l = new GameObject("Spot").AddComponent<Light>();
            l.type = LightType.Spot; l.transform.position = p; l.transform.rotation = Quaternion.LookRotation(dir);
            l.color = c; l.intensity = intensity; l.range = range; l.spotAngle = angle; l.innerSpotAngle = angle * 0.5f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }

        static TextMesh Text(string s, Vector3 p, float rotY, float height, Color c, Font font = null, TextAnchor anchor = TextAnchor.MiddleCenter, Transform parent = null)
        {
            font ??= bebas;
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = p; go.transform.localRotation = Quaternion.Euler(0, rotY + 180, 0); // TextMesh reads from its -z side
            var t = go.AddComponent<TextMesh>();
            t.font = font; t.text = s; t.fontSize = 96; t.characterSize = height * 10f / 96f; t.anchor = anchor; t.alignment = TextAlignment.Center; t.color = c;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            return t;
        }

        static Texture2D Checker(Color a, Color b, int n = 8)
        {
            var t = new Texture2D(256, 256, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 8 };
            for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
                {
                    var cell = ((x * n / 256) + (y * n / 256)) % 2 == 0;
                    var grout = x % (256 / n) < 2 || y % (256 / n) < 2;
                    t.SetPixel(x, y, grout ? Color.Lerp(a, Color.black, 0.25f) : cell ? a : b);
                }
            t.Apply(true);
            return t;
        }

        static void Anchor(string name, Vector3 world) => anchors[name] = world;

        // =====================================================================
        // Environments
        // =====================================================================

        static void Exterior(float fog = 0.012f)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#26335C"); RenderSettings.ambientEquatorColor = Hex("#18203A"); RenderSettings.ambientGroundColor = Hex("#0C0F18");
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = fog; RenderSettings.fogColor = FogBlue;
            RenderSettings.skybox = null; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.type = LightType.Directional; moon.color = Hex("#8EA4D8"); moon.intensity = 0.32f; moon.shadows = LightShadows.Soft; moon.shadowStrength = 0.7f;
            moon.transform.rotation = Quaternion.Euler(38, 145, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.transform.localScale = new Vector3(80, 1, 80);
            ground.GetComponent<Renderer>().sharedMaterial = Wet(Asphalt, 0.9f, 0.3f);
            for (int i = 0; i < 40; i++) // puddles
            {
                var pd = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(pd.GetComponent<Collider>());
                pd.transform.position = new Vector3((float)rng.NextDouble() * 50 - 25, 0.005f, (float)rng.NextDouble() * 40 - 15);
                pd.transform.rotation = Quaternion.Euler(90, (float)rng.NextDouble() * 180, 0);
                pd.transform.localScale = new Vector3(1 + (float)rng.NextDouble() * 4, 0.6f + (float)rng.NextDouble() * 2, 1);
                pd.GetComponent<Renderer>().sharedMaterial = Wet(Hex("#15171D"), 0.98f, 0.7f);
            }
            // distant hills and tree line
            for (int i = 0; i < 26; i++)
            {
                var x = -320 + i * 26 + (float)rng.NextDouble() * 10;
                Box(new Vector3(x, 0, -150 - (float)rng.NextDouble() * 40), new Vector3(40 + (float)rng.NextDouble() * 30, 10 + (float)rng.NextDouble() * 22, 20), Mat(Hex("#0D1322"), 0.05f), (float)rng.NextDouble() * 30);
            }
        }

        static void Interior(float brightness = 1f)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#5E6B80") * brightness; RenderSettings.ambientEquatorColor = Hex("#3C4556") * brightness; RenderSettings.ambientGroundColor = Hex("#222632") * brightness;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.0001f; RenderSettings.fogColor = Hex("#0A0E18");
            RenderSettings.skybox = null;
        }

        static void Trees(Vector3 from, Vector3 to, int n, float scale = City)
        {
            for (int i = 0; i < n; i++)
            {
                var t = i / (float)Mathf.Max(1, n - 1);
                var p = Vector3.Lerp(from, to, t) + new Vector3((float)rng.NextDouble() * 4 - 2, 0, (float)rng.NextDouble() * 4 - 2);
                Model(rng.NextDouble() < 0.6 ? "CitySuburban/tree-large" : "CitySuburban/tree-small", p, (float)rng.NextDouble() * 360, scale * (0.9f + (float)rng.NextDouble() * 0.5f),
                    recolor: m => { m.color = Hex("#6F8A88"); return m; });
            }
        }

        /// <summary>Straight road along x at depth z (Kenney road tiles), lamps on the station side.</summary>
        static void Highway(float z, float x0, float x1, bool lamps)
        {
            for (float x = x0; x <= x1; x += City) Model("CityRoads/road-straight", new Vector3(x, 0.01f, z), 0, City, 0.8f);
            for (float x = x0; x <= x1; x += 35)
            {
                Model("CityRoads/light-curved", new Vector3(x, 0, z - 4.3f), 180, City);
                if (lamps || Mathf.Abs(x) < 80) Point(new Vector3(x, 4.4f, z - 2.6f), Sodium, 1.6f, 15);
            }
            Box(new Vector3((x0 + x1) / 2, 0.02f, z + 9), new Vector3(x1 - x0, 0.04f, 10), Mat(Grass, 0.1f));
            Trees(new Vector3(x0, 0, z + 12), new Vector3(x1, 0, z + 12), (int)((x1 - x0) / 12));
        }

        /// <summary>Two-lane road along z (the motorway the player drives on), guard rails, lamps.</summary>
        static void Highway2()
        {
            for (float z = 30; z >= -320; z -= City) { Model("CityRoads/road-straight", new Vector3(0, 0.01f, z), 90, City, 0.8f); Model("CityRoads/road-straight", new Vector3(City, 0.01f, z), 90, City, 0.8f); }
            var rail = Mat(Hex("#9AA0A8"), 0.5f);
            foreach (var x in new[] { -4.0f, 11.0f })
            {
                Box(new Vector3(x, 0.55f, -145), new Vector3(0.12f, 0.3f, 350), rail);
                for (float z = 30; z > -320; z -= 4) Box(new Vector3(x, 0.3f, z), new Vector3(0.1f, 0.6f, 0.1f), Mat(Dark));
            }
            for (float z = 10; z > -320; z -= 40)
            {
                Model("CityRoads/light-curved", new Vector3(12.2f, 0, z), -90, City * 1.2f);
                Point(new Vector3(9.8f, 5.6f, z), Sodium, 1.4f, 16);
            }
            Box(new Vector3(-30, 0.03f, -145), new Vector3(52, 0.05f, 350), Mat(Grass, 0.1f));
            Box(new Vector3(42, 0.03f, -145), new Vector3(58, 0.05f, 350), Mat(Grass, 0.1f));
            Trees(new Vector3(-12, 0, 20), new Vector3(-12, 0, -300), 34);
            Trees(new Vector3(20, 0, 20), new Vector3(20, 0, -300), 30);
        }

        static Transform CarOnRoad(Vector3 pos, float rotY, string model, bool lightsOn)
        {
            var car = Model("CarKit/" + model, pos, rotY, 1.35f, 0.55f);
            CarLights(car, lightsOn, true);
            return car;
        }

        /// <summary>Head and tail lights. Kenney cars face +Z.</summary>
        static void CarLights(Transform car, bool head, bool tail, float len = 3.4f)
        {
            var half = len / 2;
            foreach (var s in new[] { -0.55f, 0.55f })
            {
                if (head) Box(new Vector3(s, 0.62f, half + 0.02f), new Vector3(0.32f, 0.16f, 0.05f), Glow(Hex("#FFF4D6"), 4f), 0, car);
                if (tail) Box(new Vector3(s, 0.72f, -half - 0.02f), new Vector3(0.34f, 0.14f, 0.05f), Glow(Hex("#FF2A2A"), 3f), 0, car);
            }
            if (head) { var l = Spot(car.TransformPoint(new Vector3(0, 0.7f, half + 0.3f)), car.forward + Vector3.down * 0.12f, Hex("#FFF2D8"), 3.5f, 40, 55, true); }
            if (tail) Point(car.TransformPoint(new Vector3(0, 0.7f, -half - 0.6f)), Hex("#FF3030"), 1.2f, 5);
        }

        static void Hazards(Transform car)
        {
            foreach (var x in new[] { -0.7f, 0.7f })
                foreach (var z in new[] { -1.72f, 1.72f })
                {
                    Box(new Vector3(x, 0.66f, z), new Vector3(0.18f, 0.12f, 0.06f), Glow(Hex("#FFA51F"), 5f), 0, car);
                    Point(car.TransformPoint(new Vector3(x * 1.5f, 0.8f, z * 1.2f)), Hex("#FFA51F"), 1.4f, 5);
                }
        }

        /// <summary>Motorway sign gantry: green panel "AREA DI SERVIZIO / USCITA 24 · 500 m".</summary>
        static void Gantry(Vector3 p)
        {
            var pole = Mat(Hex("#8B9099"), 0.3f);
            Box(p + new Vector3(12.3f, 3.6f, 0), new Vector3(0.35f, 7.2f, 0.35f), pole);
            Box(p + new Vector3(-4.3f, 3.6f, 0), new Vector3(0.35f, 7.2f, 0.35f), pole);
            Box(p + new Vector3(4, 7.0f, 0), new Vector3(16.6f, 0.3f, 0.3f), pole);
            var green = Mat(Hex("#1C6B3F"), 0.35f, Hex("#1C6B3F"), 0.25f);
            Box(p + new Vector3(7.8f, 5.6f, 0.25f), new Vector3(7.2f, 2.6f, 0.15f), green);
            Box(p + new Vector3(7.8f, 5.6f, 0.2f), new Vector3(7.4f, 2.8f, 0.1f), Mat(Hex("#E8EEF0"), 0.3f));
            Text("AREA DI SERVIZIO", p + new Vector3(7.8f, 6.2f, 0.34f), 0, 0.75f, Color.white);
            Text("USCITA 24  -  500 m", p + new Vector3(7.8f, 5.1f, 0.34f), 0, 0.6f, Hex("#FFE27A"));
            Box(p + new Vector3(0.2f, 5.6f, 0.25f), new Vector3(5.6f, 2.0f, 0.15f), green);
            Text("A1  MILANO", p + new Vector3(0.2f, 5.6f, 0.34f), 0, 0.62f, Color.white);
            // the signs face the driver (camera at +z looking -z)
            Spot(p + new Vector3(5, 3.2f, 6), new Vector3(0, 0.5f, -1), Cool, 1.4f, 14, 60);
            Anchor("sign", p + new Vector3(7.8f, 5.6f, 0));
        }

        static void Pylon(Vector3 p, float rotY, float glow = 1f)
        {
            var t = new GameObject("Pylon").transform; t.position = p; t.rotation = Quaternion.Euler(0, rotY, 0);
            Box(new Vector3(0, 3.2f, 0), new Vector3(0.5f, 6.4f, 0.5f), Mat(Hex("#3A3F4A"), 0.3f), 0, t);
            Box(new Vector3(0, 7.6f, 0), new Vector3(3.0f, 3.4f, 0.5f), Mat(Hex("#1B1F2A"), 0.3f), 0, t);
            Box(new Vector3(0, 9.75f, 0), new Vector3(3.2f, 1.2f, 0.6f), Glow(Brand, 2.2f * glow), 0, t);
            foreach (var side in new[] { 1 })
            {
                var z = 0.32f * side; var ry = side > 0 ? 0 : 180;
                Text("DA ROSA", new Vector3(0, 9.75f, z), ry, 0.8f, Color.white, parent: t);
                Text("BENZINA", new Vector3(-0.6f * side, 8.6f, z), ry, 0.42f, Color.white, parent: t);
                Text("1.899", new Vector3(0.75f * side, 8.6f, z), ry, 0.5f, Hex("#FFB547"), parent: t);
                Text("DIESEL", new Vector3(-0.6f * side, 7.7f, z), ry, 0.42f, Color.white, parent: t);
                Text("1.789", new Vector3(0.75f * side, 7.7f, z), ry, 0.5f, Hex("#FFB547"), parent: t);
                Text("APERTO 24h", new Vector3(0, 6.6f, z), ry, 0.42f, Hex("#7FE0D0"), parent: t);
            }
            Point(t.TransformPoint(new Vector3(0, 9.5f, 1.6f)), Brand, 2.2f * glow, 12);
            Point(t.TransformPoint(new Vector3(0, 9.5f, -1.6f)), Brand, 2.2f * glow, 12);
            Anchor("pylon", t.TransformPoint(new Vector3(0, 8.6f, 0)));
        }

        class Opt { public bool cars, playerAtPump, ambulance, bigShop; }

        static void Station(Opt o)
        {
            // Canopy
            var white = Mat(CanopyWhite, 0.3f);
            Box(new Vector3(0, 5.35f, 0), new Vector3(18, 0.6f, 11), white);
            Box(new Vector3(0, 5.45f, 0), new Vector3(18.3f, 0.9f, 11.3f), white);
            Box(new Vector3(0, 5.2f, 0), new Vector3(18.36f, 0.22f, 11.36f), Glow(Brand, 1.6f));
            for (int i = -1; i <= 1; i++)
                foreach (var z in new[] { -2.6f, 2.6f })
                {
                    Box(new Vector3(i * 6, 5.02f, z), new Vector3(2.6f, 0.06f, 0.9f), Glow(Hex("#FFF6E6"), 3.2f));
                    Spot(new Vector3(i * 6, 4.85f, z), Vector3.down, Hex("#FFF2DC"), 4.2f, 12, 130, i == 0);
                }
            Anchor("canopy", new Vector3(0, 5.2f, 0));
            // Islands, pillars, pumps
            foreach (var x in new[] { -4f, 4f })
            {
                Box(new Vector3(x, 0.11f, 0), new Vector3(1.4f, 0.22f, 7.2f), Mat(Concrete, 0.3f));
                Box(new Vector3(x, 0.12f, 3.65f), new Vector3(1.42f, 0.24f, 0.3f), Mat(Hex("#F2C230"), 0.3f));
                Box(new Vector3(x, 0.12f, -3.65f), new Vector3(1.42f, 0.24f, 0.3f), Mat(Hex("#F2C230"), 0.3f));
                Box(new Vector3(x, 2.7f, 0), new Vector3(0.45f, 5.0f, 0.45f), Mat(Hex("#D9D6CF"), 0.3f));
                Pump(new Vector3(x, 0.22f, -1.9f), x < 0 ? 1 : 3);
                Pump(new Vector3(x, 0.22f, 1.9f), x < 0 ? 2 : 4);
                Box(new Vector3(x + 0.3f, 0.55f, 3.0f), new Vector3(0.4f, 0.65f, 0.4f), Mat(Hex("#3E7D5A"), 0.3f)); // bin
            }
            Anchor("pump", new Vector3(-4, 1.4f, 1.9f));
            // Shop
            var shopZ = -15f;
            // the shop is a small supermarket now: the building runs from x -19 to 10 (the interior is 26 m wide)
            var bx = o.bigShop ? -4.5f : 0f; var bw = o.bigShop ? 29f : 20f;
            Box(new Vector3(bx, 2.2f, shopZ), new Vector3(bw, 4.4f, 8), Mat(Wall, 0.2f));
            Box(new Vector3(bx, 4.55f, shopZ), new Vector3(bw + 0.3f, 0.3f, 8.3f), Mat(Dark, 0.3f));
            Box(new Vector3(bx, 3.9f, shopZ + 4.05f), new Vector3(bw + 0.2f, 0.9f, 0.2f), Mat(Brand, 0.35f, Brand, 0.35f));
            Text(o.bigShop ? "SUPERMARKET  -  BAR  -  24h" : "MARKET  -  BAR  -  24h", new Vector3(o.bigShop ? -2f : 0f, 3.9f, shopZ + 4.17f), 0, 0.55f, Color.white);
            var win = Glow(Warm, 1.25f);
            foreach (var wx in o.bigShop ? new[] { -16.0f, -11.5f, -6.5f, -2.2f, 5.5f } : new[] { -6.5f, -2.2f, 5.5f })
            {
                Box(new Vector3(wx, 1.65f, shopZ + 4.0f), new Vector3(3.6f, 2.3f, 0.1f), win);
                for (int k = -1; k <= 1; k++) Box(new Vector3(wx + k * 1.2f, 1.65f, shopZ + 4.07f), new Vector3(0.06f, 2.3f, 0.04f), Mat(Dark));
                Box(new Vector3(wx, 1.2f, shopZ + 4.06f), new Vector3(3.6f, 0.05f, 0.04f), Mat(Dark));
                Point(new Vector3(wx, 1.6f, shopZ + 5.4f), Warm, 1.5f, 7);
            }
            Box(new Vector3(1.7f, 1.2f, shopZ + 4.0f), new Vector3(1.8f, 2.4f, 0.1f), Glow(Warm, 1.6f));
            Box(new Vector3(1.7f, 1.2f, shopZ + 4.07f), new Vector3(0.05f, 2.4f, 0.04f), Mat(Dark));
            Box(new Vector3(-2.2f, 2.3f, shopZ + 4.09f), new Vector3(0.9f, 0.7f, 0.02f), Mat(Hex("#2F6FEB"), 0.2f, Hex("#2F6FEB"), 0.6f)); // poster
            Box(new Vector3(5.5f, 2.35f, shopZ + 4.09f), new Vector3(1.3f, 0.5f, 0.02f), Mat(Hex("#4CC38A"), 0.2f, Hex("#4CC38A"), 0.6f));
            Anchor("shop", new Vector3(1.7f, 1.5f, shopZ + 4f));
            Box(new Vector3(-7, 4.95f, shopZ - 1), new Vector3(1.6f, 0.8f, 1.2f), Mat(Hex("#9AA0A8"), 0.3f));
            Box(new Vector3(6, 4.95f, shopZ - 2), new Vector3(1.2f, 0.7f, 1.0f), Mat(Hex("#9AA0A8"), 0.3f));
            // Air/water stand, ice chest, cones
            Box(new Vector3(9.5f, 0.5f, shopZ + 5.0f), new Vector3(1.6f, 1.0f, 0.8f), Mat(Hex("#E9EEF2"), 0.3f, Hex("#7FC4FF"), 0.2f));
            Text("GHIACCIO", new Vector3(9.5f, 0.55f, shopZ + 5.42f), 0, 0.28f, Hex("#2F6FEB"));
            Model("CarKit/cone", new Vector3(-9.6f, 0, 4.5f), 0, 1.2f, 0.4f);
            Model("CarKit/cone", new Vector3(-10.4f, 0, 4.9f), 30, 1.2f, 0.4f);
            // Pylon near the road, lamps, trees behind
            Pylon(new Vector3(-17, 0, -7), -10);
            Trees(new Vector3(-40, 0, -24), new Vector3(40, 0, -24), 16);
            Trees(new Vector3(-28, 0, -6), new Vector3(-28, 0, 14), 4);
            Box(new Vector3(0, 0.02f, -30), new Vector3(120, 0.04f, 18), Mat(Grass, 0.1f));
            Model("CityRoads/light-curved", new Vector3(-13, 0, -4), 90, City);
            Point(new Vector3(-11.4f, 4.4f, -4), Sodium, 1.6f, 14, true);
            Model("CityRoads/light-curved", new Vector3(13, 0, -6), -90, City);
            Point(new Vector3(11.4f, 4.4f, -6), Sodium, 1.4f, 14);
            // Parking lines in front of the shop
            for (int i = 0; i < 6; i++) Box(new Vector3(-10 + i * 3.2f, 0.012f, shopZ + 7.2f), new Vector3(0.12f, 0.01f, 4.5f), Mat(Hex("#C9CDD4"), 0.6f));
            if (o.cars)
            {
                var suv = Model("CarKit/suv", new Vector3(-7.0f, 0, shopZ + 7.0f), 180, 1.35f, 0.55f);
                Model("CarKit/van", new Vector3(7.8f, 0, shopZ + 7.0f), 180, 1.35f, 0.55f);
                Model("CarKit/hatchback-sports", new Vector3(4.6f, 0, shopZ + 7.2f), 170, 1.35f, 0.55f);
                Anchor("daniel_car", suv.position + Vector3.up);
            }
            if (o.playerAtPump)
            {
                var car = Model("CarKit/sedan", new Vector3(-6.2f, 0, 0.2f), 182, 1.35f, 0.55f);
                CarLights(car, false, true);
                Anchor("player_car", car.position + Vector3.up);
            }
            if (o.ambulance)
            {
                var amb = Model("CarKit/ambulance", new Vector3(-9.5f, 0, 6.5f), 150, 1.45f, 0.5f);
                CarLights(amb, true, false, 4.6f);
                SirenBar(amb, false);
                Anchor("ambulance", amb.position + Vector3.up * 1.4f);
            }
        }

        static void Pump(Vector3 p, int number)
        {
            var t = new GameObject("Pump").transform; t.position = p;
            Box(new Vector3(0, 0.08f, 0), new Vector3(0.75f, 0.16f, 1.0f), Mat(Concrete, 0.3f), 0, t);
            Box(new Vector3(0, 0.95f, 0), new Vector3(0.55f, 1.6f, 0.85f), Mat(Hex("#EDEBE6"), 0.35f), 0, t);
            Box(new Vector3(0, 1.85f, 0), new Vector3(0.6f, 0.28f, 0.9f), Mat(Brand, 0.4f, Brand, 0.5f), 0, t);
            foreach (var s in new[] { -1, 1 })
            {
                Box(new Vector3(0.28f * s, 1.38f, 0), new Vector3(0.02f, 0.32f, 0.5f), Glow(Teal, 1.4f), 0, t);
                Box(new Vector3(0.29f * s, 0.85f, 0.2f), new Vector3(0.03f, 0.35f, 0.12f), Mat(Hex("#1A1D24"), 0.4f), 0, t);
                Box(new Vector3(0.29f * s, 0.85f, -0.2f), new Vector3(0.03f, 0.35f, 0.12f), Mat(Hex("#2E8B57"), 0.4f), 0, t);
                Text(number.ToString(), new Vector3(0.3f * s, 1.85f, 0), s > 0 ? -90 : 90, 0.22f, Color.white, parent: t);
                Cyl(new Vector3(0.36f * s, 0.6f, 0.2f), 0.025f, 0.8f, Mat(Hex("#111318"), 0.5f), t);
            }
        }

        // ---------------------------------------------------------------------
        // Shop interior: x -7..7, z -5..5, h 3.2
        // ---------------------------------------------------------------------

        static void Room(Vector3 min, Vector3 max, Material floor, Material wall, Material ceil)
        {
            var c = (min + max) / 2; var s = max - min;
            var f = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(f.GetComponent<Collider>());
            f.transform.position = new Vector3(c.x, min.y, c.z); f.transform.rotation = Quaternion.Euler(90, 0, 0); f.transform.localScale = new Vector3(s.x, s.z, 1);
            f.GetComponent<Renderer>().sharedMaterial = floor;
            Box(new Vector3(c.x, max.y + 0.05f, c.z), new Vector3(s.x, 0.1f, s.z), ceil);
            Box(new Vector3(c.x, c.y, min.z - 0.05f), new Vector3(s.x, s.y, 0.1f), wall);
            Box(new Vector3(c.x, c.y, max.z + 0.05f), new Vector3(s.x, s.y, 0.1f), wall);
            Box(new Vector3(min.x - 0.05f, c.y, c.z), new Vector3(0.1f, s.y, s.z), wall);
            Box(new Vector3(max.x + 0.05f, c.y, c.z), new Vector3(0.1f, s.y, s.z), wall);
        }

        static readonly string[] ProductColors = { "#D93A3A", "#F2C230", "#2F6FEB", "#4CC38A", "#F08A24", "#8E5CF0", "#E8E4D8", "#22A6B3", "#C0392B", "#F5D6A0" };

        static void Shelf(Vector3 p, float rotY, float width, float height, int levels, float depth = 0.5f, bool products = true, string[] colors = null)
        {
            var t = new GameObject("Shelf").transform; t.position = p; t.rotation = Quaternion.Euler(0, rotY, 0);
            var metal = Mat(Hex("#C7CCD3"), 0.45f);
            Box(new Vector3(0, height / 2, -depth / 2 + 0.02f), new Vector3(width, height, 0.04f), Mat(Hex("#AEB4BD"), 0.3f), 0, t);
            Box(new Vector3(-width / 2, height / 2, 0), new Vector3(0.04f, height, depth), metal, 0, t);
            Box(new Vector3(width / 2, height / 2, 0), new Vector3(0.04f, height, depth), metal, 0, t);
            colors ??= ProductColors;
            for (int l = 0; l < levels; l++)
            {
                var y = 0.12f + l * (height - 0.2f) / levels;
                Box(new Vector3(0, y, 0), new Vector3(width, 0.04f, depth), metal, 0, t);
                Box(new Vector3(0, y + 0.03f, depth / 2), new Vector3(width, 0.06f, 0.01f), Mat(Hex("#F2C230"), 0.3f), 0, t); // price strip
                if (!products) continue;
                var x = -width / 2 + 0.06f;
                while (x < width / 2 - 0.12f)
                {
                    var w = 0.09f + (float)rng.NextDouble() * 0.16f;
                    var h = 0.12f + (float)rng.NextDouble() * 0.22f;
                    var col = Hex(colors[rng.Next(colors.Length)]);
                    var n = 1 + rng.Next(3);
                    for (int d = 0; d < n; d++)
                    {
                        if (rng.NextDouble() < 0.35) Cyl(new Vector3(x + w / 2, y + 0.02f + h / 2, depth / 2 - 0.08f - d * 0.14f), w * 0.4f, h, Mat(col, 0.5f), t);
                        else Box(new Vector3(x + w / 2, y + 0.02f + h / 2, depth / 2 - 0.08f - d * 0.14f), new Vector3(w * 0.92f, h, 0.12f), Mat(col, 0.3f), 0, t);
                    }
                    x += w + 0.015f;
                }
            }
        }

        static void Cooler(Vector3 p, float rotY, int doors, string[] colors)
        {
            var t = new GameObject("Cooler").transform; t.position = p; t.rotation = Quaternion.Euler(0, rotY, 0);
            var w = doors * 0.9f;
            Box(new Vector3(0, 1.1f, -0.1f), new Vector3(w + 0.1f, 2.2f, 0.75f), Mat(Hex("#2B303B"), 0.4f), 0, t);
            Box(new Vector3(0, 1.1f, 0.0f), new Vector3(w - 0.1f, 1.9f, 0.6f), Glow(Hex("#D6F0FF"), 0.9f), 0, t);
            Box(new Vector3(0, 2.3f, 0.2f), new Vector3(w + 0.1f, 0.3f, 0.12f), Mat(Hex("#2F6FEB"), 0.3f, Hex("#2F6FEB"), 0.9f), 0, t);
            for (int s = 0; s < 4; s++)
            {
                var y = 0.3f + s * 0.48f;
                for (float x = -w / 2 + 0.1f; x < w / 2 - 0.08f; x += 0.11f)
                    Cyl(new Vector3(x, y + 0.13f, 0.22f), 0.04f, 0.26f, Mat(Hex(colors[rng.Next(colors.Length)]), 0.6f, Hex(colors[rng.Next(colors.Length)]), 0.15f), t);
            }
            for (int d = 0; d <= doors; d++) Box(new Vector3(-w / 2 + d * 0.9f, 1.1f, 0.33f), new Vector3(0.05f, 2.0f, 0.04f), Mat(Hex("#9AA0A8"), 0.6f), 0, t);
            Point(t.TransformPoint(new Vector3(0, 1.4f, 0.9f)), Hex("#CFEAFF"), 0.9f, 3.5f);
        }

        // Camera looks towards -z, so +x is on the LEFT of the picture.
        /// <summary>The shop interior. left = x of the left-hand wall: -7 for the small shop in the backgrounds, further
        /// out for the walkable supermarket (the extra wing is built by SupermarketWing).</summary>
        static void Shop(float left = -7f)
        {
            var w = 7f - left; var cx = (7f + left) / 2f;
            var floor = Mat(Color.white, 0.6f, null, 1, Checker(Hex("#E4DED0"), Hex("#C9C3B4")), new Vector2(w / 2f, 5));
            Room(new Vector3(left, 0, -5), new Vector3(7, 3.2f, 5.5f), floor, Mat(Hex("#F4E3C3"), 0.2f), Mat(Hex("#C9C7BF"), 0.1f));
            foreach (var z in new[] { -4.96f })
            {
                Box(new Vector3(cx, 0.45f, z), new Vector3(w, 0.9f, 0.04f), Mat(Hex("#B8322F"), 0.3f));
                Box(new Vector3(cx, 0.92f, z + 0.01f), new Vector3(w, 0.05f, 0.04f), Mat(Hex("#F2C230"), 0.3f));
            }
            foreach (var x in new[] { left + 0.04f, 6.96f }) Box(new Vector3(x, 0.45f, 0), new Vector3(0.04f, 0.9f, 10.5f), Mat(Hex("#B8322F"), 0.3f));
            // ceiling tubes (cool, a bit green, like a real night shop), on a 3 m grid over the whole floor
            for (int x = Mathf.RoundToInt(left) + 1; x <= 6; x += 3)
                for (float z = -3.5f; z <= 3.5f; z += 3.5f)
                {
                    Box(new Vector3(x, 3.17f, z), new Vector3(1.3f, 0.05f, 0.22f), Glow(Hex("#F6FFF4"), 3.4f));
                    Point(new Vector3(x, 2.9f, z), Hex("#FFF4E2"), 0.62f, 5.2f, x == 0 && z == 0);
                }
            // Back wall, centre: coffee bar + menu board
            var bar = Mat(Hex("#7A4E33"), 0.35f);
            Box(new Vector3(-0.2f, 0.5f, -4.55f), new Vector3(3.6f, 1.0f, 0.8f), bar);
            Box(new Vector3(-0.2f, 1.02f, -4.53f), new Vector3(3.7f, 0.05f, 0.86f), Mat(Hex("#2B2F38"), 0.75f));
            Model("Furniture/kitchenCoffeeMachine", new Vector3(0.4f, 1.05f, -4.65f), 0, 0.5f, 0.5f);
            for (int k = 0; k < 6; k++) Cyl(new Vector3(-0.6f - k * 0.13f, 1.1f, -4.4f), 0.04f, 0.1f, Mat(Hex("#F4F1EA"), 0.3f));
            Box(new Vector3(-1.6f, 1.25f, -4.6f), new Vector3(0.5f, 0.4f, 0.4f), Mat(Hex("#B9BEC6"), 0.6f));
            Anchor("coffee", new Vector3(0.4f, 1.3f, -4.5f));
            Box(new Vector3(-0.2f, 2.35f, -4.93f), new Vector3(2.6f, 0.8f, 0.04f), Mat(Hex("#2A1E17"), 0.3f));
            Text("CAFFE'   1,20", new Vector3(-0.2f, 2.5f, -4.9f), 0, 0.26f, Hex("#FFE3B0"));
            Text("CAPPUCCINO 1,60", new Vector3(-0.2f, 2.2f, -4.9f), 0, 0.2f, Hex("#FFFFFF"));
            Point(new Vector3(-0.2f, 1.9f, -3.6f), Hex("#FFD9A0"), 0.7f, 3.5f);
            // Back wall, left of the picture: emergency poster
            Box(new Vector3(2.4f, 1.95f, -4.94f), new Vector3(1.0f, 1.3f, 0.03f), Mat(Hex("#F7F7F2"), 0.2f));
            Box(new Vector3(2.4f, 2.45f, -4.92f), new Vector3(1.0f, 0.3f, 0.01f), Mat(Brand, 0.2f));
            Text("EMERGENZE", new Vector3(2.4f, 2.45f, -4.9f), 0, 0.17f, Color.white);
            Text("118", new Vector3(2.4f, 2.03f, -4.9f), 0, 0.42f, Brand);
            Text("GUARDIA MEDICA", new Vector3(2.4f, 1.66f, -4.9f), 0, 0.1f, Hex("#2A2F3A"));
            Text("116117", new Vector3(2.4f, 1.5f, -4.9f), 0, 0.14f, Hex("#2A2F3A"));
            Anchor("poster", new Vector3(2.4f, 1.95f, -4.9f));
            // Back wall, right: drink coolers at the end of the aisle
            Cooler(new Vector3(-5.0f, 0, -4.55f), 0, 3, new[] { "#D93A3A", "#F2C230", "#2F6FEB", "#4CC38A", "#F08A24", "#FFFFFF" });
            Anchor("fridges", new Vector3(-5.0f, 1.5f, -4.3f));
            // Gondola (two shelves back to back) and a wall shelf: the aisle is x -6.2..-3.8
            Shelf(new Vector3(-2.75f, 0, -1.3f), 90, 3.6f, 1.75f, 5, 0.5f);
            Shelf(new Vector3(-3.27f, 0, -1.3f), -90, 3.6f, 1.75f, 5, 0.5f, true, new[] { "#E8E4D8", "#2F6FEB", "#D93A3A", "#4CC38A", "#F5D6A0", "#8E5CF0" });
            Box(new Vector3(-3.02f, 1.85f, -1.3f), new Vector3(0.08f, 0.22f, 3.6f), Mat(Hex("#2B2F38"), 0.4f));
            Shelf(new Vector3(-6.7f, 0, -1.0f), 90, 6.0f, 2.1f, 6, 0.5f, true, new[] { "#F08A24", "#F2C230", "#D93A3A", "#22A6B3", "#E8E4D8" });
            foreach (var (txt, z) in new[] { ("BEVANDE", -3.2f), ("SNACK", 0.4f) })
            {
                Box(new Vector3(-5.0f, 2.75f, z), new Vector3(1.4f, 0.35f, 0.04f), Mat(Hex("#2F6FEB"), 0.3f, Hex("#2F6FEB"), 0.4f));
                Text(txt, new Vector3(-5.0f, 2.75f, z + 0.03f), 0, 0.2f, Color.white);
                Box(new Vector3(-5.0f, 3.0f, z), new Vector3(0.02f, 0.4f, 0.02f), Mat(Dark));
            }
            Anchor("aisle_end", new Vector3(-5.0f, 1.2f, -3.0f));
            // Energy-drink display, front right of the coffee view
            Shelf(new Vector3(-2.2f, 0, 2.1f), 90, 1.5f, 1.45f, 4, 0.6f, true, new[] { "#22E07A", "#F2C230", "#1ED6FF", "#FF3DA5", "#1A1D24" });
            Shelf(new Vector3(-2.82f, 0, 2.1f), -90, 1.5f, 1.45f, 4, 0.6f, true, new[] { "#E8E4D8", "#F08A24", "#2F6FEB" });
            Box(new Vector3(-2.5f, 1.6f, 2.1f), new Vector3(1.2f, 0.32f, 1.5f), Mat(Hex("#1A1D24"), 0.3f, Hex("#22E07A"), 0.35f));
            Text("ENERGY", new Vector3(-1.88f, 1.6f, 2.1f), 90, 0.2f, Hex("#5CFF9D"));
            Anchor("energy", new Vector3(-1.95f, 0.95f, 2.1f));
            // Till (left of the picture): counter, register, chamomile, cigarette/first-aid shelf, snack rack
            var ctr = Mat(Hex("#E3DED2"), 0.3f);
            Box(new Vector3(4.8f, 0.52f, -1.6f), new Vector3(3.2f, 1.04f, 0.8f), ctr);
            Box(new Vector3(4.8f, 1.06f, -1.6f), new Vector3(3.3f, 0.05f, 0.9f), Mat(Hex("#2B2F38"), 0.75f));
            Box(new Vector3(4.8f, 0.55f, -1.19f), new Vector3(3.2f, 0.25f, 0.02f), Mat(Brand, 0.3f, Brand, 0.3f));
            Model("Furniture/computerScreen", new Vector3(5.4f, 1.08f, -1.7f), 200, 0.12f, 0.5f);
            Box(new Vector3(4.3f, 1.13f, -1.5f), new Vector3(0.35f, 0.08f, 0.3f), Mat(Hex("#3A3F4A"), 0.5f));
            Box(new Vector3(3.7f, 1.2f, -1.4f), new Vector3(0.5f, 0.25f, 0.3f), Mat(Hex("#C9A574"), 0.3f));
            Text("CAMOMILLA", new Vector3(3.7f, 1.2f, -1.24f), 0, 0.07f, Hex("#3A2A20"));
            Anchor("counter", new Vector3(4.2f, 1.15f, -1.5f));
            Shelf(new Vector3(4.9f, 0, -4.6f), 0, 3.0f, 2.2f, 6, 0.4f, true, new[] { "#E8E4D8", "#C0392B", "#F2C230", "#2A2F3A", "#2F6FEB" });
            Box(new Vector3(4.0f, 1.62f, -4.35f), new Vector3(0.42f, 0.3f, 0.14f), Mat(Hex("#E23B3B"), 0.4f, Hex("#E23B3B"), 0.3f));
            Box(new Vector3(4.0f, 1.62f, -4.27f), new Vector3(0.18f, 0.05f, 0.01f), Mat(Color.white, 0.4f, Color.white, 0.6f));
            Box(new Vector3(4.0f, 1.62f, -4.27f), new Vector3(0.05f, 0.18f, 0.01f), Mat(Color.white, 0.4f, Color.white, 0.6f));
            Anchor("firstaid", new Vector3(4.0f, 1.62f, -4.35f));
            Shelf(new Vector3(6.6f, 0, 0.6f), -90, 2.4f, 1.6f, 4, 0.5f, true, new[] { "#F08A24", "#F2C230", "#D93A3A", "#8E5CF0" });
            Anchor("snacks", new Vector3(6.4f, 1.0f, 0.6f));
            Model("Furniture/pottedPlant", new Vector3(6.3f, 0, 4.6f), 20, 0.22f, 0.2f);
            Model("Furniture/trashcan", new Vector3(1.9f, 0, -4.4f), 0, 0.2f, 0.4f);
            // promo posters on the side walls
            Box(new Vector3(6.95f, 2.1f, -2.6f), new Vector3(0.02f, 0.8f, 1.2f), Mat(Hex("#F2C230"), 0.2f));
            Text("2 x 1", new Vector3(6.92f, 2.1f, -2.6f), -90, 0.3f, Brand);
        }

        // ---------------------------------------------------------------------
        static void AmbulanceInside()
        {
            var wall = Mat(Hex("#EEF2F5"), 0.35f);
            Room(new Vector3(-1.25f, 0, -2.4f), new Vector3(1.25f, 2.05f, 2.4f), Mat(Hex("#5A6170"), 0.6f), wall, Mat(Hex("#F4F6F8"), 0.3f));
            Box(new Vector3(-1.22f, 1.0f, 0), new Vector3(0.02f, 0.12f, 4.8f), Mat(Brand, 0.3f));
            Box(new Vector3(1.22f, 1.0f, 0), new Vector3(0.02f, 0.12f, 4.8f), Mat(Brand, 0.3f));
            // ceiling light strips
            foreach (var x in new[] { -0.55f, 0.55f })
            {
                Box(new Vector3(x, 2.02f, 0), new Vector3(0.18f, 0.03f, 3.6f), Glow(Hex("#F2F8FF"), 1.8f));
                Point(new Vector3(x, 1.85f, -0.8f), Cool, 0.8f, 4); Point(new Vector3(x, 1.85f, 1.0f), Cool, 0.6f, 4);
            }
            // stretcher (left)
            var frame = Mat(Hex("#B9BEC6"), 0.6f);
            Box(new Vector3(-0.55f, 0.55f, -0.3f), new Vector3(0.62f, 0.06f, 2.0f), frame);
            Box(new Vector3(-0.55f, 0.66f, -0.3f), new Vector3(0.58f, 0.14f, 1.95f), Mat(Hex("#2F6FEB"), 0.4f));
            Box(new Vector3(-0.55f, 0.75f, -1.05f), new Vector3(0.5f, 0.1f, 0.35f), Mat(Hex("#F4F6F8"), 0.3f));
            Box(new Vector3(-0.55f, 0.75f, 0.1f), new Vector3(0.56f, 0.06f, 1.1f), Mat(Hex("#E8EEF2"), 0.2f)); // blanket
            Box(new Vector3(-0.55f, 0.3f, -0.3f), new Vector3(0.1f, 0.5f, 1.6f), frame);
            Anchor("stretcher", new Vector3(-0.55f, 0.75f, -0.4f));
            // cabinets (right), monitor, oxygen
            for (int i = 0; i < 4; i++)
            {
                Box(new Vector3(1.0f, 1.55f, -1.8f + i * 0.75f), new Vector3(0.45f, 0.6f, 0.7f), Mat(Hex("#E2E8EE"), 0.4f));
                Box(new Vector3(0.77f, 1.55f, -1.8f + i * 0.75f), new Vector3(0.02f, 0.5f, 0.6f), Mat(Hex("#CCD5DE"), 0.6f));
                Box(new Vector3(0.76f, 1.32f, -1.8f + i * 0.75f), new Vector3(0.02f, 0.03f, 0.3f), Mat(Brand, 0.3f));
            }
            Box(new Vector3(1.05f, 0.45f, -0.6f), new Vector3(0.4f, 0.9f, 2.6f), Mat(Hex("#DDE3EA"), 0.4f));
            Box(new Vector3(0.95f, 1.05f, -1.1f), new Vector3(0.12f, 0.36f, 0.5f), Mat(Hex("#2A2F3A"), 0.5f));
            Box(new Vector3(0.885f, 1.07f, -1.1f), new Vector3(0.01f, 0.28f, 0.42f), Glow(Hex("#0E2A22"), 1f));
            Text("HR 112\nBP 182/110", new Vector3(0.87f, 1.07f, -1.1f), -90, 0.06f, Hex("#5CFF9D"), atkinson);
            Point(new Vector3(0.6f, 1.07f, -1.1f), Hex("#5CFF9D"), 0.4f, 1.5f);
            Anchor("monitor", new Vector3(0.9f, 1.07f, -1.1f));
            Cyl(new Vector3(-1.05f, 0.55f, 1.7f), 0.09f, 1.1f, Mat(Hex("#2E8B57"), 0.5f));
            Cyl(new Vector3(-1.05f, 1.12f, 1.7f), 0.03f, 0.1f, Mat(Hex("#B9BEC6"), 0.6f));
            // front divider window to the cab, red/blue glow
            Box(new Vector3(0, 1.45f, -2.38f), new Vector3(0.9f, 0.4f, 0.02f), Mat(Hex("#0B1022"), 0.9f, Hex("#1A2448"), 0.8f));
            Point(new Vector3(-0.8f, 1.6f, -2.9f), Hex("#FF2E2E"), 1.2f, 3);
            Point(new Vector3(0.8f, 1.6f, -2.9f), Hex("#3A6BFF"), 1.2f, 3);
            Box(new Vector3(-0.2f, 1.25f, -0.2f), new Vector3(0.02f, 0.5f, 0.02f), Mat(Hex("#B9BEC6"), 0.6f)); // IV hook
        }

        static void Corridor()
        {
            var floor = Mat(Hex("#C9D3D6"), 0.85f);
            var wallLow = Mat(Hex("#A6C8BC"), 0.3f); var wallHigh = Mat(Hex("#E3ECE8"), 0.25f);
            Room(new Vector3(-1.7f, 0, -32), new Vector3(1.7f, 2.9f, 6), floor, wallHigh, Mat(Hex("#EEF1F2"), 0.1f));
            foreach (var x in new[] { -1.66f, 1.66f })
            {
                Box(new Vector3(x, 0.5f, -13), new Vector3(0.04f, 1.0f, 38), wallLow);
                Box(new Vector3(x * 0.985f, 0.95f, -13), new Vector3(0.05f, 0.06f, 38), Mat(Hex("#8A6A4C"), 0.4f));
            }
            for (float z = 3; z > -30; z -= 6)
            {
                foreach (var s in new[] { -1, 1 })
                {
                    if (s > 0 && Mathf.Abs(z + 9) < 1) continue;
                    var x = 1.64f * s;
                    Box(new Vector3(x, 1.05f, z), new Vector3(0.06f, 2.1f, 1.2f), Mat(Hex("#6E9FB8"), 0.35f));
                    Box(new Vector3(x, 2.15f, z), new Vector3(0.08f, 0.1f, 1.3f), Mat(Hex("#E3ECE8"), 0.3f));
                    Box(new Vector3(x - 0.05f * s, 1.5f, z + 0.3f), new Vector3(0.02f, 0.35f, 0.25f), Mat(Hex("#BFD7E6"), 0.9f, Hex("#E6F2FF"), 0.4f));
                    Text((100 + (int)(-z) + (s > 0 ? 1 : 0)).ToString(), new Vector3(x - 0.06f * s, 2.35f, z), s > 0 ? -90 : 90, 0.12f, Hex("#2A2F3A"));
                }
            }
            for (float z = 4; z > -31; z -= 3)
            {
                Box(new Vector3(0, 2.87f, z), new Vector3(0.9f, 0.04f, 0.9f), Glow(Hex("#F4FAFF"), 2.2f));
                Point(new Vector3(0, 2.6f, z), Hex("#F2F8FF"), 0.55f, 4.5f);
            }
            // dawn window at the end
            Box(new Vector3(0, 1.5f, -31.9f), new Vector3(2.2f, 1.8f, 0.05f), Glow(Hex("#FFC98A"), 1.8f));
            Box(new Vector3(0, 1.5f, -31.85f), new Vector3(0.06f, 1.8f, 0.04f), Mat(Dark));
            Spot(new Vector3(0, 1.6f, -31.5f), Vector3.forward, Hex("#FFC98A"), 2.5f, 20, 60);
            // bench, plant, trolley, exit sign
            Box(new Vector3(-1.35f, 0.45f, -6), new Vector3(0.45f, 0.06f, 1.8f), Mat(Hex("#4A7DA8"), 0.4f));
            Box(new Vector3(-1.55f, 0.7f, -6), new Vector3(0.05f, 0.45f, 1.8f), Mat(Hex("#4A7DA8"), 0.4f));
            Model("Furniture/pottedPlant", new Vector3(-1.3f, 0, -8.2f), 0, 0.22f, 0.2f);
            Box(new Vector3(1.25f, 0.9f, -12), new Vector3(0.6f, 0.05f, 1.0f), Mat(Hex("#B9BEC6"), 0.6f));
            Box(new Vector3(1.25f, 0.45f, -12), new Vector3(0.6f, 0.05f, 1.0f), Mat(Hex("#B9BEC6"), 0.6f));
            Box(new Vector3(1.25f, 0.95f, -12), new Vector3(0.5f, 0.06f, 0.6f), Mat(Hex("#4CC38A"), 0.4f));
            Box(new Vector3(0, 2.65f, -20), new Vector3(0.7f, 0.22f, 0.06f), Glow(Hex("#1FAF5A"), 1.8f));
            Text("USCITA", new Vector3(0, 2.65f, -19.96f), 0, 0.13f, Color.white);
            Anchor("window", new Vector3(0, 1.5f, -31.9f));
        }

        static void Icu()
        {
            var floor = Mat(Hex("#B8C4C8"), 0.75f);
            Room(new Vector3(-3, 0, -3), new Vector3(3, 2.9f, 3.5f), floor, Mat(Hex("#D8E4E6"), 0.25f), Mat(Hex("#E6ECEE"), 0.1f));
            // bed
            var frame = Mat(Hex("#B9BEC6"), 0.6f);
            Box(new Vector3(0.3f, 0.5f, -0.9f), new Vector3(1.05f, 0.12f, 2.1f), frame);
            Box(new Vector3(0.3f, 0.62f, -0.9f), new Vector3(0.98f, 0.14f, 2.05f), Mat(Hex("#E9EEF2"), 0.3f));
            Box(new Vector3(0.3f, 0.75f, -1.75f), new Vector3(0.6f, 0.12f, 0.35f), Mat(Color.white, 0.2f));
            Box(new Vector3(0.3f, 0.72f, -0.6f), new Vector3(1.0f, 0.1f, 1.3f), Mat(Hex("#7FA7C9"), 0.2f));
            Box(new Vector3(0.3f, 0.75f, -2.0f), new Vector3(1.05f, 0.7f, 0.06f), frame);
            Box(new Vector3(0.3f, 0.25f, -0.9f), new Vector3(0.12f, 0.5f, 1.6f), frame);
            foreach (var x in new[] { -0.22f, 0.82f }) Box(new Vector3(x, 0.8f, -0.5f), new Vector3(0.04f, 0.25f, 0.9f), frame);
            Anchor("bed", new Vector3(0.3f, 0.8f, -1.0f));
            // monitor on stand + IV pole
            Cyl(new Vector3(-0.8f, 0.7f, -1.9f), 0.03f, 1.4f, frame);
            Box(new Vector3(-0.8f, 1.5f, -1.9f), new Vector3(0.55f, 0.42f, 0.12f), Mat(Hex("#2A2F3A"), 0.5f), 25);
            var scr = Box(new Vector3(-0.77f, 1.5f, -1.84f), new Vector3(0.46f, 0.33f, 0.01f), Glow(Hex("#06231A"), 1f), 25);
            Text("72\n128/84", new Vector3(-0.76f, 1.5f, -1.82f), 25, 0.07f, Hex("#5CFF9D"), atkinson);
            Point(new Vector3(-0.6f, 1.5f, -1.4f), Hex("#5CFF9D"), 0.6f, 2.2f);
            Anchor("monitor", new Vector3(-0.8f, 1.5f, -1.9f));
            Cyl(new Vector3(1.2f, 1.0f, -1.6f), 0.02f, 2.0f, frame);
            Box(new Vector3(1.2f, 1.85f, -1.6f), new Vector3(0.14f, 0.24f, 0.05f), Mat(Hex("#DDEFF7"), 0.9f, Hex("#BFE4FF"), 0.3f));
            // window (night city), curtain, cabinet, chair, lamp
            Box(new Vector3(0.3f, 1.6f, -2.97f), new Vector3(2.4f, 1.3f, 0.04f), Mat(Hex("#0A1228"), 0.9f, Hex("#0E1838"), 0.7f));
            for (int i = 0; i < 26; i++)
                Box(new Vector3(-0.8f + (float)rng.NextDouble() * 2.2f, 1.0f + (float)rng.NextDouble() * 0.5f, -2.94f), new Vector3(0.02f, 0.02f, 0.01f), Glow(rng.NextDouble() < 0.5 ? Sodium : Warm, 3f));
            Box(new Vector3(0.3f, 2.28f, -2.95f), new Vector3(2.6f, 0.06f, 0.06f), frame);
            Box(new Vector3(2.2f, 1.4f, -1.0f), new Vector3(0.06f, 2.4f, 2.6f), Mat(Hex("#5E8FB0"), 0.2f));
            Box(new Vector3(-2.6f, 0.45f, -2.4f), new Vector3(0.7f, 0.9f, 0.5f), Mat(Hex("#E2E8EE"), 0.4f));
            Model("Furniture/chair", new Vector3(-1.6f, 0, -0.2f), 60, 0.2f, 0.3f);
            Box(new Vector3(-2.5f, 2.2f, -2.95f), new Vector3(0.5f, 0.1f, 0.1f), Glow(Hex("#FFD9A0"), 1.5f));
            Point(new Vector3(-2.4f, 2.0f, -2.6f), Hex("#FFD9A0"), 0.8f, 3.5f);
            Point(new Vector3(0.3f, 2.6f, -0.9f), Hex("#9FC4E0"), 0.9f, 4f, true);
            Spot(new Vector3(-1.2f, 2.7f, 0.8f), new Vector3(0.6f, -1, -0.8f), Hex("#FFE7C4"), 1.6f, 6, 50, true);
            Box(new Vector3(0.3f, 2.87f, -0.9f), new Vector3(1.0f, 0.04f, 0.5f), Glow(Hex("#BCD6EC"), 1.0f));
        }
    }
}
