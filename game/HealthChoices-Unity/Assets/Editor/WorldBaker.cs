using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HealthChoices.Hub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HealthChoices.EditorTools
{
    /// <summary>
    /// Bakes the playable 3D worlds from the same Kenney-kit builders as the backgrounds:
    ///   Resources/World/Hub.prefab   the gas station you walk around (forecourt, road edge, shop interior at x=100)
    ///   Resources/World/Drive.prefab the roads you drive (motorway, exit 24, pharmacy, hospital, home), from hub_layer.json
    /// Materials, textures and the wet-ground reflection are saved as assets next to them, colliders are added.
    ///   Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.SceneRenderer.BakeWorlds
    /// </summary>
    public static partial class SceneRenderer
    {
        const string WorldDir = "Assets/Resources/World";
        const string GenDir = "Assets/World/Generated";
        /// <summary>x of the supermarket's left-hand wall (the shop used to end at -7; HubDirector keeps the camera bounds in step).</summary>
        public const float ShopLeft = -19f;

        [MenuItem("Last Stop/Bake 3D worlds (hub + drive)")]
        public static void BakeWorlds()
        {
            bebas = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Fonts/BebasNeue-Regular.ttf");
            atkinson = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Fonts/AtkinsonHyperlegible-Bold.ttf");
            var layer = HubLayer.LoadJson<HubLayer>("hub_layer.json", out var err);
            if (layer == null) { Debug.LogError("[LastStop] " + err); return; }
            Directory.CreateDirectory(WorldDir);
            BakeHub(layer);
            BakeDrive(layer);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[LastStop] Worlds baked");
        }

        // =====================================================================
        // Hub
        // =====================================================================

        static void BakeHub(HubLayer layer)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            mats.Clear(); anchors = new Dictionary<string, Vector3>(); rng = new System.Random(24);
            var root = new GameObject("Hub").transform;

            // Exterior: station, the motorway behind the guard rail, the shop front
            var ext = Collect("Exterior", root, () =>
            {
                Exterior();
                Station(new Opt { cars = false, playerAtPump = true, bigShop = true });
                Highway(26, -200, 200, true);
                // the motorway's lamps stood on the rail line: move them behind it (the arms still reach over the road)
                foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                    if (go.name == "CityRoads/light-curved" && Mathf.Abs(go.transform.position.z - 21.7f) < 0.3f) go.transform.position += new Vector3(0, 0, -1.6f);
                // guard rail along the whole stretch you can see (it used to stop in mid-air at +-35 m)
                var railLine = new List<Vector3>();
                for (float x = -140; x <= 140; x += 2) railLine.Add(new Vector3(x, 0, 21.2f));
                GuardRail(railLine, new List<(List<Vector3> path, float half)>(), Mat(Hex("#9AA0A8"), 0.5f), Mat(Dark));
                // Area map board on the shop front
                Box(new Vector3(-4.5f, 1.45f, -10.85f), new Vector3(1.8f, 1.2f, 0.08f), Mat(Hex("#1F5FAF"), 0.3f, Hex("#1F5FAF"), 0.3f));
                Box(new Vector3(-4.5f, 1.4f, -10.8f), new Vector3(1.6f, 0.9f, 0.02f), Mat(Hex("#EDE9DC"), 0.2f));
                Text("MAPPA  -  AREA MAP", new Vector3(-4.5f, 1.95f, -10.79f), 0, 0.14f, Color.white);
                Cyl(new Vector3(-4.9f, 1.3f, -10.78f), 0.07f, 0.02f, Mat(Brand, 0.2f, Brand, 1f), null, new Vector3(90, 0, 0));
                Point(new Vector3(-4.5f, 2.4f, -10.1f), Warm, 0.8f, 4);
                // Parked cars that stay all night: Rosa's (by the shop) and Alex's
                Model("CarKit/suv", new Vector3(-7.0f, 0, -7.8f), 180, 1.35f, 0.55f);
                Model("CarKit/hatchback-sports", new Vector3(4.6f, 0, -7.8f), 170, 1.35f, 0.55f);
                Model("CarKit/delivery", new Vector3(16, 0, -6), 200, 1.35f, 0.55f);
            });

            // Cars that arrive during the night (the hub moves and shows them)
            Template(root, "Car_SOFIA", () => { var c = Model("CarKit/sedan-sports", Vector3.zero, 0, 1.35f, 0.55f); CarLights(c, true, true); Hazards(c); });
            Template(root, "Car_DANIEL", () => { var c = Model("CarKit/van", Vector3.zero, 0, 1.35f, 0.55f); CarLights(c, true, true, 3.7f); });
            Template(root, "Ambulance", () =>
            {
                var amb = Model("CarKit/ambulance", Vector3.zero, 0, 1.45f, 0.5f);
                CarLights(amb, true, true, 4.6f);
                SirenBar(amb, true);
            });

            // Interior: the shop, built at the origin like the backgrounds, then moved to x=100
            var inside = Collect("Interior", root, () =>
            {
                Shop(ShopLeft);
                SupermarketWing();
                // the shop floor lay exactly on the forecourt's wet asphalt plane (it is 800 m wide and runs under the
                // shop at x=100): the two z-fought into black mirror patches. Lift the tiles 1.5 cm above it.
                foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                    if (go.name == "Quad" && Mathf.Abs(go.transform.position.y) < 0.001f && go.transform.localScale.x > 10f) go.transform.position += Vector3.up * 0.015f;
                Model("Furniture/table", new Vector3(3.2f, 0, 3.0f), 90, 0.23f, 0.3f);
                Model("Furniture/chair", new Vector3(3.2f, 0, 4.35f), 180, 0.23f, 0.3f);   // pulled back past the table end (z 3.97): Alex's knees clear it
                Model("Furniture/chair", new Vector3(3.2f, 0, 2.15f), 0, 0.23f, 0.3f);
                Model("Furniture/laptop", new Vector3(3.15f, 0.76f, 3.3f), 180, 0.15f, 0.5f);
                // the way out: glass door with the rainy night behind it
                Box(new Vector3(1.7f, 1.2f, 5.45f), new Vector3(1.8f, 2.4f, 0.04f), Mat(Hex("#1B2740"), 0.9f, Hex("#24365C"), 0.4f));
                Box(new Vector3(1.7f, 1.2f, 5.42f), new Vector3(0.05f, 2.4f, 0.04f), Mat(Dark));
                Box(new Vector3(1.7f, 2.6f, 5.42f), new Vector3(0.9f, 0.22f, 0.04f), Mat(Hex("#2E8B57"), 0.3f, Hex("#2E8B57"), 1.2f));
                Text("USCITA", new Vector3(1.7f, 2.6f, 5.39f), 180, 0.14f, Color.white);
                // windows on the front wall
                foreach (var wx in new[] { -16.5f, -12.5f, -8.5f, -4.5f, -1.0f, 5.0f })
                    Box(new Vector3(wx, 1.65f, 5.45f), new Vector3(2.6f, 1.6f, 0.04f), Mat(Hex("#16213A"), 0.95f, Hex("#1E2E52"), 0.35f));
                // the front wall itself (the renderer's set was open on this side for its camera)
                Box(new Vector3((ShopLeft + 7f) / 2f, 1.6f, 5.56f), new Vector3(7f - ShopLeft, 3.3f, 0.1f), Mat(Hex("#BDB6A8"), 0.15f));
                var clockFace = Cyl(new Vector3(-0.2f, 2.75f, 5.42f), 0.22f, 0.04f, Mat(Hex("#F4F1EA"), 0.2f), null, new Vector3(90, 0, 0));
                clockFace.name = "WallClock";
            });
            inside.position = new Vector3(100, 0, 0);
            // the interior lights should not reach the forecourt and the other way round: they are 100 m apart, ranges < 16 m

            AddColliders(root);
            Bounds(root, new Vector3(0, 1.5f, -12.6f), new Vector3(52, 3, 0.5f));   // behind: the shop wall line
            Bounds(root, new Vector3(-26, 1.5f, 4), new Vector3(0.5f, 3, 34));
            Bounds(root, new Vector3(26, 1.5f, 4), new Vector3(0.5f, 3, 34));
            Bounds(root, new Vector3(0, 1.5f, 21.2f), new Vector3(52, 3, 0.4f));
            Ground(root, new Vector3(0, -0.05f, 0), new Vector3(400, 0.1f, 400));
            var shopCx = 100 + (ShopLeft + 7f) / 2f; var shopW = 7f - ShopLeft;
            Ground(root, new Vector3(shopCx, -0.05f, 0.25f), new Vector3(shopW, 0.1f, 10.5f));
            Ground(root, new Vector3(shopCx, 3.25f, 0.25f), new Vector3(shopW, 0.1f, 10.5f)); // shop ceiling (keeps the camera inside)

            // Reflections of the wet forecourt (saved cubemap)
            WetReflections(new Vector3(0, 2.2f, 12));
            var probe = Object.FindAnyObjectByType<ReflectionProbe>();
            var cube = probe ? probe.customBakedTexture as Cubemap : null;
            if (probe) Object.DestroyImmediate(probe.gameObject);
            Save(root, "Hub");
            if (cube) SaveAsset(cube, $"{WorldDir}/HubReflection.asset");
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Object.DestroyImmediate(cam.gameObject);
            SavePrefab(root.gameObject, $"{WorldDir}/Hub.prefab");
        }

        // =====================================================================
        // Drive
        // =====================================================================

        static void BakeDrive(HubLayer layer)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            mats.Clear(); anchors = new Dictionary<string, Vector3>(); rng = new System.Random(118);
            var root = new GameObject("Drive").transform;
            var d = layer.drive;
            var roadTex = RoadTexture();
            var shoulder = Mat(Hex("#262A33"), 0.7f);

            Collect("World", root, () =>
            {
                Exterior(0.006f);
                Object.DestroyImmediate(GameObject.Find("Plane")); // the hub ground: replaced by a bigger, darker field
                var field = GameObject.CreatePrimitive(PrimitiveType.Plane);
                Object.DestroyImmediate(field.GetComponent<Collider>());
                field.transform.position = new Vector3(600, -0.02f, 200); field.transform.localScale = new Vector3(260, 1, 200);
                field.GetComponent<Renderer>().sharedMaterial = Mat(Hex("#121A16"), 0.35f);
            });

            var y = 0.02f;
            foreach (var r in d.roads)
            {
                var path = RoadMath.Smooth(r.points, 2f);
                var m = new Material(Shader.Find("Standard")) { mainTexture = roadTex };
                m.SetFloat("_Glossiness", 0.82f); m.SetFloat("_Metallic", 0.25f);
                m.mainTextureScale = new Vector2(1, 1);
                mats["road" + r.id] = m;
                var go = RoadMesh("Road_" + r.id, path, r.width, m, y);
                go.transform.SetParent(root, true);
                var edge = RoadMesh("Shoulder_" + r.id, path, r.width + 3f, shoulder, y - 0.008f);
                edge.transform.SetParent(root, true);
                y += 0.004f;
                Collect("Side_" + r.id, root, () => Roadside(r, path));
            }

            // Every road as a corridor (smoothed centre line + half width): rails stop where another road joins,
            // and nothing (trees, houses, lamps, hills) may stand on a road.
            var corridors = d.roads.Select(r => (path: RoadMath.Smooth(r.points, 2f), half: r.width / 2f)).ToList();
            // the intro car leaves the motorway's right lane for the ramp a little before the ramp itself starts
            // (DriveMode.Intro): keep that taper free of rails too
            var mw = d.Road("motorway"); var rp = d.Road(d.intro.ramp.FirstOrDefault() ?? "ramp");
            if (mw != null && rp != null && rp.points.Count > 0)
            {
                var mwPath = new RoadMath.Path(new List<List<Vector3>> { RoadMath.Smooth(mw.points, 2f) });
                var exit = mwPath.At(d.intro.exitAt * mwPath.Length - 10f, out var dir);
                var from = exit + Vector3.Cross(Vector3.up, dir).normalized * mw.width * 0.22f;
                corridors.Add((path: new List<Vector3> { from, new Vector3(rp.points[0][0], 0, rp.points[0][1]) }, half: 1.6f));
            }

            // Motorway furniture: guard rails along the motorway and the exit ramp, gantry before exit 24
            Collect("Motorway", root, () =>
            {
                var rail = Mat(Hex("#9AA0A8"), 0.5f);
                foreach (var r in d.roads.Where(x => x.id == "motorway" || x.id == "ramp"))
                {
                    var path = RoadMath.Smooth(r.points, 2f);
                    if (r.id == "ramp") path = path.Take(Mathf.Max(2, path.Count - 6)).ToList(); // ends before the forecourt
                    foreach (var side in new[] { -1f, 1f }) GuardRail(Offset(path, side * (r.width / 2f + 0.7f)), corridors, rail, Mat(Dark));
                }
                DriveGantry(-330, "USCITA 24  -  1 km");
                DriveGantry(-150, "USCITA 24  -  500 m");
                Pylon(new Vector3(70, 0, 120), 205, 1.6f);
            });

            // The station at exit 24 (same builder as the hub)
            var st = Collect("Station", root, () => Station(new Opt { cars = true, bigShop = true }));
            st.position = new Vector3(d.station[0], 0, d.station[1]);

            // Destinations
            Collect("Pharmacy", root, () => Destination(d, "pharmacy"));
            Collect("Hospital", root, () => Destination(d, "hospital"));
            Collect("Home", root, () => Destination(d, "home"));

            // Templates the game places along the route
            Template(root, "PlayerCar", () => { var c = Model("CarKit/sedan", Vector3.zero, 0, 1.35f, 0.55f); CarLights(c, true, true); });
            Template(root, "Truck", () => { var c = Model("CarKit/truck", Vector3.zero, 0, 1.6f, 0.55f); CarLights(c, true, true, 4.7f); });
            Template(root, "Traffic", () => { var c = Model("CarKit/suv-luxury", Vector3.zero, 0, 1.35f, 0.55f); CarLights(c, true, true); });
            Template(root, "Cones", () =>
            {
                for (int i = 0; i < 7; i++) Model("CarKit/cone", new Vector3(-1.2f + i * 0.45f, 0, i * 3.2f), 0, 1.3f, 0.4f);
                Model("CityRoads/construction-barrier", new Vector3(0.6f, 0, -1.5f), 0, City, 0.4f);
                Point(new Vector3(0.6f, 1.5f, -1.4f), Hex("#FFA51F"), 2.5f, 8);
            });
            Template(root, "Puddle", () =>
            {
                var pd = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(pd.GetComponent<Collider>());
                pd.transform.localPosition = new Vector3(0, 0.05f, 0); pd.transform.localRotation = Quaternion.Euler(90, 0, 0); pd.transform.localScale = new Vector3(5, 9, 1);
                pd.GetComponent<Renderer>().sharedMaterial = Wet(Hex("#0E1116"), 0.99f, 0.8f);
            });

            ClearRoads(root, corridors);
            AddColliders(root, skipRoads: true);
            Ground(root, new Vector3(600, -0.05f, 200), new Vector3(3000, 0.1f, 3000));

            WetReflections(new Vector3(6, 1.6f, -200));
            var probe = Object.FindAnyObjectByType<ReflectionProbe>();
            var cube = probe ? probe.customBakedTexture as Cubemap : null;
            if (probe) Object.DestroyImmediate(probe.gameObject);
            Save(root, "Drive");
            if (cube) SaveAsset(cube, $"{WorldDir}/DriveReflection.asset");
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Object.DestroyImmediate(cam.gameObject);
            SavePrefab(root.gameObject, $"{WorldDir}/Drive.prefab");
        }

        static void Roadside(RoadDef r, List<Vector3> path)
        {
            float acc = 0, nextLamp = 20, nextTree = 6, nextHouse = 30;
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1]; var b = path[i]; var seg = Vector3.Distance(a, b);
                acc += seg;
                var dir = (b - a).normalized; var right = Vector3.Cross(Vector3.up, dir);
                var motorway = r.id == "motorway";
                if (acc > nextLamp)
                {
                    nextLamp += motorway ? 60 : 45;
                    var side = motorway ? -1 : (i % 2 == 0 ? 1 : -1);
                    var basePos = b + right * side * (r.width / 2 + 1.6f);
                    var yaw = Quaternion.LookRotation(-right * side).eulerAngles.y;
                    Model("CityRoads/light-curved", basePos, yaw + 90, City);
                    var l = Point(basePos + Vector3.up * 4.4f - right * side * 1.6f, Sodium, 1.5f, 16);
                    l.renderMode = LightRenderMode.Auto;
                }
                if (acc > nextTree)
                {
                    nextTree += 7 + (float)rng.NextDouble() * 12;
                    foreach (var s in new[] { -1, 1 })
                    {
                        if (rng.NextDouble() < 0.35) continue;
                        var off = r.width / 2 + 5 + (float)rng.NextDouble() * 18;
                        Model(rng.NextDouble() < 0.6 ? "CitySuburban/tree-large" : "CitySuburban/tree-small", b + right * s * off, (float)rng.NextDouble() * 360, City * (0.8f + (float)rng.NextDouble() * 0.5f),
                            recolor: m => { m.color = Hex("#6F8A88"); return m; });
                    }
                }
                if (!motorway && r.id != "ramp" && acc > nextHouse)
                {
                    nextHouse += 40 + (float)rng.NextDouble() * 40;
                    var s = rng.NextDouble() < 0.5 ? -1 : 1;
                    var town = r.id == "pharmacy";
                    var model = town ? $"CityCommercial/building-{"abcdefgh"[rng.Next(8)]}" : $"CitySuburban/building-type-{"abcdefghijklm"[rng.Next(13)]}";
                    var pos = b + right * s * (r.width / 2 + 9 + (float)rng.NextDouble() * 6);
                    Model(model, pos, Quaternion.LookRotation(-right * s).eulerAngles.y, City, 0.3f);
                    if (rng.NextDouble() < 0.6) Point(pos + Vector3.up * 2.2f - right * s * 3.5f, Warm, 1.0f, 7).renderMode = LightRenderMode.Auto;
                }
            }
        }

        /// <summary>The path moved sideways by off metres (positive = right of the direction of travel).</summary>
        static List<Vector3> Offset(List<Vector3> path, float off)
        {
            var o = new List<Vector3>(path.Count);
            for (int i = 0; i < path.Count; i++)
            {
                var dir = path[Mathf.Min(path.Count - 1, i + 1)] - path[Mathf.Max(0, i - 1)]; dir.y = 0; dir.Normalize();
                o.Add(path[i] + Vector3.Cross(Vector3.up, dir) * off);
            }
            return o;
        }

        /// <summary>Distance on the ground from p to the road's edge (negative = on the road).</summary>
        static float EdgeDistance(Vector3 p, List<(List<Vector3> path, float half)> roads)
        {
            var best = float.MaxValue; p.y = 0;
            foreach (var (path, half) in roads)
                for (int i = 0; i < path.Count - 1; i++)
                {
                    var a = path[i]; var b = path[i + 1]; a.y = b.y = 0;
                    var ab = b - a; var t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                    best = Mathf.Min(best, Vector3.Distance(p, a + ab * t) - half);
                }
            return best;
        }

        /// <summary>
        /// A W-beam rail on posts along a line. Where the line runs over another road (a slip road joining) the rail
        /// stops, so it never cuts across a lane; straight stretches become one long beam.
        /// </summary>
        static void GuardRail(List<Vector3> line, List<(List<Vector3> path, float half)> roads, Material rail, Material post)
        {
            var run = new List<Vector3>();
            void Flush()
            {
                if (run.Count >= 2)
                {
                    var start = run[0]; var beamDir = run[1] - run[0]; float acc = 0, nextPost = 0;
                    for (int k = 1; k < run.Count; k++)
                    {
                        var seg = Vector3.Distance(run[k - 1], run[k]);
                        for (; nextPost <= acc + seg; nextPost += 4f)
                        {
                            var q = Vector3.Lerp(run[k - 1], run[k], (nextPost - acc) / Mathf.Max(1e-4f, seg));
                            Box(new Vector3(q.x, 0.33f, q.z), new Vector3(0.1f, 0.66f, 0.1f), post);
                        }
                        acc += seg;
                        var last = k == run.Count - 1;
                        var bend = !last && Vector3.Angle(beamDir, run[k + 1] - run[k]) > 0.3f; // the line turns: start a new beam
                        if (last || bend)
                        {
                            var d = run[k] - start; d.y = 0;
                            var mid = (start + run[k]) / 2;
                            var yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                            var len = d.magnitude + 0.06f;
                            Box(new Vector3(mid.x, 0.62f, mid.z), new Vector3(0.07f, 0.16f, len), rail, yaw).name = "Rail";
                            Box(new Vector3(mid.x, 0.48f, mid.z), new Vector3(0.07f, 0.16f, len), rail, yaw).name = "Rail";
                            start = run[k];
                            if (!last) beamDir = run[k + 1] - run[k];
                        }
                    }
                }
                run.Clear();
            }
            foreach (var q in line)
            {
                if (EdgeDistance(q, roads) < 0.35f) Flush();
                else run.Add(q);
            }
            Flush();
        }

        /// <summary>Removes trees, houses, lamps and hills that ended up on a road (another road's side dressing,
        /// the station's tree line, the distant hills); flat ground patches are pushed under the asphalt.</summary>
        static void ClearRoads(Transform root, List<(List<Vector3> path, float half)> roads)
        {
            int removed = 0, lowered = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true).ToList())
            {
                if (!t || t == root) continue;
                var n = t.name;
                if (n.StartsWith("Road_") || n.StartsWith("Shoulder_") || n == "Rail") continue;
                if (t.parent && (t.parent.name == "PlayerCar" || t.parent.name == "Truck" || t.parent.name == "Traffic" || t.parent.name == "Cones" || t.parent.name == "Puddle")) continue;
                float margin = -1;
                if (n.Contains("tree")) margin = 3.4f;
                else if (n.Contains("building")) margin = 6f;
                else if (n.Contains("light-curved")) margin = 0.6f;
                if (margin >= 0)
                {
                    if (EdgeDistance(t.position, roads) < margin) { Object.DestroyImmediate(t.gameObject); removed++; }
                    continue;
                }
                if (n != "Cube" || !t.GetComponent<Renderer>()) continue;
                var b = t.GetComponent<Renderer>().bounds;
                if (b.size.x > 200 || b.size.z > 200) continue;
                // does any road run through this block's footprint?
                var c = b.center; c.y = 0;
                var r = new Vector2(b.extents.x, b.extents.z).magnitude;
                if (EdgeDistance(c, roads) > r) continue;
                bool hit = false;
                foreach (var (path, half) in roads)
                {
                    foreach (var p in path)
                        if (p.x > b.min.x - half && p.x < b.max.x + half && p.z > b.min.z - half && p.z < b.max.z + half) { hit = true; break; }
                    if (hit) break;
                }
                if (!hit) continue;
                if (b.size.y <= 0.08f) { var pos = t.position; pos.y = 0.004f - b.size.y / 2; t.position = pos; lowered++; }
                else if (b.size.y > 4f) { Object.DestroyImmediate(t.gameObject); removed++; }
            }
            Debug.Log($"[LastStop] Roads cleared: {removed} objects removed, {lowered} ground patches lowered");
        }

        /// <summary>Gantry over the northbound motorway (x -1..9), readable by a driver looking +z.</summary>
        static void DriveGantry(float z, string exitText)
        {
            var pole = Mat(Hex("#8B9099"), 0.3f);
            Box(new Vector3(-2.6f, 3.6f, z), new Vector3(0.35f, 7.2f, 0.35f), pole);
            Box(new Vector3(10.8f, 3.6f, z), new Vector3(0.35f, 7.2f, 0.35f), pole);
            Box(new Vector3(4.1f, 7.0f, z), new Vector3(13.8f, 0.3f, 0.3f), pole);
            var green = Mat(Hex("#1C6B3F"), 0.35f, Hex("#1C6B3F"), 0.25f);
            Box(new Vector3(7.0f, 5.6f, z - 0.25f), new Vector3(6.4f, 2.6f, 0.15f), green);
            Box(new Vector3(7.0f, 5.6f, z - 0.2f), new Vector3(6.6f, 2.8f, 0.1f), Mat(Hex("#E8EEF0"), 0.3f));
            Text("AREA DI SERVIZIO", new Vector3(7.0f, 6.2f, z - 0.34f), 180, 0.7f, Color.white);
            Text(exitText, new Vector3(7.0f, 5.1f, z - 0.34f), 180, 0.55f, Color.white);
            Box(new Vector3(1.2f, 5.6f, z - 0.25f), new Vector3(4.6f, 2.0f, 0.15f), green);
            Text("A1  MILANO", new Vector3(1.2f, 5.6f, z - 0.34f), 180, 0.6f, Color.white);
            Spot(new Vector3(4, 3.2f, z - 6), new Vector3(0, 0.5f, 1), Cool, 1.4f, 14, 60);
        }

        static void Destination(DriveDef d, string id)
        {
            if (!d.buildings.TryGetValue(id, out var b)) return;
            var p = new Vector3(b[0], 0, b[1]); var rot = b.Length > 2 ? b[2] : 0;
            var t = new GameObject("Dest_" + id).transform; t.position = p; t.rotation = Quaternion.Euler(0, rot, 0);
            Box(new Vector3(0, 0.03f, 6), new Vector3(16, 0.06f, 12), Mat(Hex("#2A2D35"), 0.8f), 0, t); // forecourt / parking
            if (id == "pharmacy")
            {
                Model("CityCommercial/building-c", t.TransformPoint(new Vector3(0, 0, -4)), rot, City * 1.1f, 0.3f);
                var sign = Box(new Vector3(-3, 3.6f, 0.4f), new Vector3(1.4f, 1.4f, 0.2f), Glow(Hex("#21C46B"), 3f), 0, t);
                Box(new Vector3(-3, 3.6f, 0.55f), new Vector3(1.0f, 0.3f, 0.05f), Glow(Color.white, 2f), 0, t);
                Box(new Vector3(-3, 3.6f, 0.55f), new Vector3(0.3f, 1.0f, 0.05f), Glow(Color.white, 2f), 0, t);
                Text("FARMACIA", t.TransformPoint(new Vector3(1.8f, 3.6f, 0.6f)), rot, 0.7f, Hex("#7CFFB0"));
                Point(t.TransformPoint(new Vector3(-3, 3.4f, 2)), Hex("#21C46B"), 3f, 12).renderMode = LightRenderMode.ForcePixel;
            }
            else if (id == "hospital")
            {
                // A hospital you can read at night: a long white block with rows of lit ward windows, a taller wing
                // behind, the A&E entrance under a drop-off canopy with sliding glass doors, red PRONTO SOCCORSO
                // lettering and a red cross, a blue H sign by the road, an ambulance bay, bollards and a wheelchair.
                var white = Mat(Hex("#E9ECEF"), 0.25f);
                var grey = Mat(Hex("#9AA3AD"), 0.3f);
                var ward = Glow(Hex("#DDEBFF"), 1.1f);
                Model("CityCommercial/building-skyscraper-a", t.TransformPoint(new Vector3(-6, 0, -22)), rot, City * 1.2f, 0.3f,
                    recolor: m => { m.color = Color.Lerp(m.color, Hex("#E9ECEF"), 0.6f); return m; });
                Box(new Vector3(0, 6f, -7f), new Vector3(34f, 12f, 12f), white, 0, t);                 // main block, 3 floors
                Box(new Vector3(0, 12.15f, -7f), new Vector3(34.4f, 0.3f, 12.4f), grey, 0, t);         // roof edge
                for (int f = 0; f < 3; f++)                                                            // ward windows
                    for (int k = -7; k <= 7; k++)
                    {
                        if (f == 0 && Mathf.Abs(k) <= 2) continue;                                     // the entrance
                        var lit = rng.NextDouble() < 0.8;
                        Box(new Vector3(k * 2.2f, 1.7f + f * 3.6f, -0.95f), new Vector3(1.5f, 1.4f, 0.06f), lit ? ward : Mat(Hex("#1B2533"), 0.9f), 0, t);
                    }
                // drop-off canopy on four pillars, lit from below
                Box(new Vector3(0, 3.9f, 3.2f), new Vector3(12f, 0.35f, 8.4f), white, 0, t);
                Box(new Vector3(0, 3.7f, 3.2f), new Vector3(12.1f, 0.06f, 8.5f), Glow(Hex("#F4F8FF"), 0.6f), 0, t);
                foreach (var px in new[] { -5.4f, 5.4f }) foreach (var pz in new[] { 1.2f, 6.8f })
                    Box(new Vector3(px, 1.85f, pz), new Vector3(0.35f, 3.7f, 0.35f), grey, 0, t);
                foreach (var lx in new[] { -3f, 3f }) foreach (var lz in new[] { 1.8f, 5.2f })
                    Point(t.TransformPoint(new Vector3(lx, 3.4f, lz)), Hex("#EEF5FF"), 2.2f, 10).renderMode = LightRenderMode.ForcePixel;
                // sliding glass doors, bright behind
                Box(new Vector3(0, 1.3f, -0.9f), new Vector3(4.2f, 2.6f, 0.1f), Glow(Hex("#BFE3FF"), 1.6f), 0, t);
                Box(new Vector3(0, 1.3f, -0.84f), new Vector3(0.06f, 2.6f, 0.04f), Mat(Hex("#5A6470")), 0, t);
                Box(new Vector3(0, 2.68f, -0.84f), new Vector3(4.3f, 0.12f, 0.06f), Mat(Hex("#5A6470")), 0, t);
                Point(t.TransformPoint(new Vector3(0, 1.8f, 0.6f)), Hex("#DFF1FF"), 2.5f, 8).renderMode = LightRenderMode.ForcePixel;
                // the lettering on the canopy front, and a red cross
                Box(new Vector3(0, 4.55f, 7.45f), new Vector3(10.5f, 0.95f, 0.2f), Mat(Hex("#B3261E"), 0.3f, Hex("#E53935"), 1.6f), 0, t);
                Text("PRONTO SOCCORSO", t.TransformPoint(new Vector3(0, 4.62f, 7.58f)), rot, 0.62f, Color.white);
                Text("EMERGENZA  -  EMERGENCY", t.TransformPoint(new Vector3(0, 4.22f, 7.58f)), rot, 0.24f, Hex("#FFE3E0"));
                Box(new Vector3(-8.5f, 9.5f, -0.85f), new Vector3(2.6f, 0.8f, 0.15f), Glow(Hex("#E53935"), 2.4f), 0, t);
                Box(new Vector3(-8.5f, 9.5f, -0.85f), new Vector3(0.8f, 2.6f, 0.15f), Glow(Hex("#E53935"), 2.4f), 0, t);
                Text("OSPEDALE SAN MARTINO", t.TransformPoint(new Vector3(5f, 9.5f, -0.75f)), rot, 0.9f, Hex("#1F3B5C"));
                // blue H on a pole by the entrance road, and a red direction sign
                Box(new Vector3(-10.5f, 1.6f, 10.5f), new Vector3(0.14f, 3.2f, 0.14f), grey, 0, t);
                Box(new Vector3(-10.5f, 3.6f, 10.5f), new Vector3(1.3f, 1.3f, 0.1f), Mat(Hex("#1F5FAF"), 0.3f, Hex("#2F7BFF"), 1.2f), 0, t);
                Text("H", t.TransformPoint(new Vector3(-10.5f, 3.6f, 10.58f)), rot, 0.9f, Color.white);
                Box(new Vector3(-10.5f, 2.4f, 10.5f), new Vector3(1.9f, 0.45f, 0.08f), Mat(Hex("#B3261E"), 0.3f, Hex("#E53935"), 1.0f), 0, t);
                Text("PRONTO SOCCORSO  >", t.TransformPoint(new Vector3(-10.5f, 2.4f, 10.56f)), rot, 0.16f, Color.white);
                // the ambulance bay: yellow lines and the words on the ground, bollards along the walkway
                var yellow = Mat(Hex("#E8ECF0"), 0.4f); // bay lines (white, was yellow)
                foreach (var bx in new[] { -4.4f, -0.8f }) Box(new Vector3(bx, 0.07f, 4.4f), new Vector3(0.12f, 0.02f, 7.2f), yellow, 0, t);
                Box(new Vector3(-2.6f, 0.07f, 8.0f), new Vector3(3.7f, 0.02f, 0.12f), yellow, 0, t);
                for (int k = 0; k < 6; k++) Box(new Vector3(-6.5f + k * 2.6f, 0.45f, 0.4f), new Vector3(0.18f, 0.9f, 0.18f), Mat(Hex("#D9D6CF"), 0.3f), 0, t);
                // a wheelchair and a bench by the doors
                var chair = new GameObject("Wheelchair").transform; chair.SetParent(t, false); chair.localPosition = new Vector3(3.2f, 0, 0.2f); chair.localRotation = Quaternion.Euler(0, 200, 0);
                Box(new Vector3(0, 0.5f, 0), new Vector3(0.5f, 0.06f, 0.5f), Mat(Hex("#2B5FA8"), 0.4f), 0, chair);
                Box(new Vector3(0, 0.8f, -0.24f), new Vector3(0.5f, 0.6f, 0.05f), Mat(Hex("#2B5FA8"), 0.4f), 0, chair);
                foreach (var wx in new[] { -0.3f, 0.3f }) Cyl(new Vector3(wx, 0.3f, -0.05f), 0.3f, 0.04f, Mat(Hex("#3A3F4A"), 0.5f), chair, new Vector3(0, 0, 90));
                Model("Furniture/bench", t.TransformPoint(new Vector3(4.8f, 0, -0.3f)), rot, 0.23f, 0.3f);
                // the second ambulance on its stand, left of the canopy: far from the arrival camera (which stands to the
                // right of the canopy) and clear of the arrival lane
                var amb = Model("CarKit/ambulance", t.TransformPoint(new Vector3(-9.5f, 0, 4.5f)), rot + 180, 1.45f, 0.5f);
                CarLights(amb, false, true, 4.6f);
                // flood lights over the car park so the white building reads as white at night
                foreach (var fx in new[] { -12f, 12f })
                {
                    Box(new Vector3(fx, 3.5f, 12f), new Vector3(0.16f, 7f, 0.16f), grey, 0, t);
                    Spot(t.TransformPoint(new Vector3(fx, 6.8f, 11.5f)), t.TransformDirection(new Vector3(-fx * 0.04f, -0.7f, -1f)), Hex("#F2F6FF"), 2.6f, 30, 70);
                }
            }
            else
            {
                Model("CitySuburban/building-type-c", t.TransformPoint(new Vector3(0, 0, -3)), rot, City, 0.3f);
                Point(t.TransformPoint(new Vector3(0, 2.5f, 2.5f)), Warm, 1.6f, 8).renderMode = LightRenderMode.ForcePixel;
                Text("CASA", t.TransformPoint(new Vector3(0, 0.6f, 6)), rot, 0.4f, Hex("#FFE3B0"));
            }
            Anchor("dest_" + id, p);
        }

        // =====================================================================
        // Supermarket wing (x -19 .. -7): aisles on a 3 m grid, freezers along the back wall, a wall shelf on the
        // left, fruit and vegetables under the front windows and a supplements end-cap (a red-flag display).
        // =====================================================================

        static void SupermarketWing()
        {
            // the old left wall shelf now stands free: give it a back-to-back twin facing the new aisles
            Shelf(new Vector3(-7.22f, 0, -1.0f), -90, 6.0f, 2.1f, 6, 0.5f, true, new[] { "#E8E4D8", "#C0392B", "#F5D6A0", "#2F6FEB" });
            // three gondolas (two shelves back to back), aisles 2 m wide between them
            var gondolaColors = new[]
            {
                new[] { "#F5D6A0", "#E8E4D8", "#C0392B", "#5FB8D9" },            // pasta, rice, sauces
                new[] { "#8E5CF0", "#F08A24", "#D93A3A", "#5FB8D9", "#5C3A21" }, // sweets and biscuits
                new[] { "#22A6B3", "#E8E4D8", "#2F6FEB", "#4CC38A" },            // home and hygiene
            };
            var aisleNames = new[] { "2  PASTA E RISO", "3  DOLCI E BISCOTTI", "4  CASA E IGIENE" };
            var xs = new[] { -10f, -13f, -16f };
            for (int i = 0; i < xs.Length; i++)
            {
                var x = xs[i];
                Shelf(new Vector3(x + 0.26f, 0, -0.6f), 90, 3.6f, 1.75f, 5, 0.5f, true, gondolaColors[i]);
                Shelf(new Vector3(x - 0.26f, 0, -0.6f), -90, 3.6f, 1.75f, 5, 0.5f, true, gondolaColors[(i + 1) % 3]);
                Box(new Vector3(x, 1.85f, -0.6f), new Vector3(0.08f, 0.22f, 3.6f), Mat(Hex("#2B2F38"), 0.4f));
            }
            // hanging aisle signs, one per aisle, all at the same height and on the same line (z = 0)
            var aisleX = new[] { -8.5f, -11.5f, -14.5f };
            for (int i = 0; i < aisleX.Length; i++)
            {
                Box(new Vector3(aisleX[i], 2.72f, 0f), new Vector3(1.7f, 0.36f, 0.04f), Mat(Hex("#2F6FEB"), 0.3f, Hex("#2F6FEB"), 0.4f));
                Text(aisleNames[i], new Vector3(aisleX[i], 2.72f, 0.03f), 0, 0.16f, Color.white);
                Text(aisleNames[i], new Vector3(aisleX[i], 2.72f, -0.03f), 180, 0.16f, Color.white);
                Box(new Vector3(aisleX[i], 3.0f, 0f), new Vector3(0.02f, 0.4f, 0.02f), Mat(Dark));
            }
            // wall shelf on the left wall, back half (the front half is the fruit corner)
            Shelf(new Vector3(-18.7f, 0, -1.4f), 90, 5.2f, 2.1f, 6, 0.5f, true, new[] { "#F5D6A0", "#C0392B", "#4CC38A", "#E8E4D8", "#5FB8D9" });
            Box(new Vector3(-18.92f, 2.5f, -1.4f), new Vector3(0.04f, 0.34f, 2.4f), Mat(Hex("#2E8B57"), 0.3f, Hex("#2E8B57"), 0.4f));
            Text("CONSERVE E OLIO", new Vector3(-18.89f, 2.5f, -1.4f), 90, 0.15f, Color.white);
            // freezers and dairy fridges along the back wall
            foreach (var x in new[] { -17.4f, -14.5f, -11.6f, -8.7f })
                Cooler(new Vector3(x, 0, -4.55f), 0, 3, x < -13 ? new[] { "#E8F4FF", "#2F6FEB", "#FFFFFF", "#9AD0FF" } : new[] { "#FFFFFF", "#5FB8D9", "#4CC38A", "#E8E4D8" });
            foreach (var (txt, x) in new[] { ("SURGELATI", -16.0f), ("LATTE E YOGURT", -10.2f) })
            {
                Box(new Vector3(x, 2.85f, -4.9f), new Vector3(2.4f, 0.36f, 0.04f), Mat(Hex("#1C6B9F"), 0.3f, Hex("#1C6B9F"), 0.4f));
                Text(txt, new Vector3(x, 2.85f, -4.87f), 0, 0.17f, Color.white);
            }
            // fruit and vegetables: four crate tables under the front windows
            var produce = new[] { "#D93A3A", "#5FB8D9", "#4CC38A", "#F08A24", "#8E5CF0", "#7DBE3A" };
            foreach (var x in new[] { -17.4f, -15.4f, -13.4f, -11.4f })
            {
                Box(new Vector3(x, 0.4f, 4.55f), new Vector3(1.6f, 0.8f, 0.9f), Mat(Hex("#8A5A3A"), 0.3f));
                for (int c = 0; c < 2; c++)
                {
                    var cx = x - 0.4f + c * 0.8f;
                    Box(new Vector3(cx, 0.86f, 4.55f), new Vector3(0.72f, 0.12f, 0.8f), Mat(Hex("#C79A62"), 0.2f));
                    var col = Mat(Hex(produce[rng.Next(produce.Length)]), 0.5f);
                    for (int k = 0; k < 9; k++)
                    {
                        var p = new Vector3(cx - 0.24f + (k % 3) * 0.24f, 0.98f, 4.3f + (k / 3) * 0.24f);
                        var b = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(b.GetComponent<Collider>());
                        b.transform.position = p; b.transform.localScale = Vector3.one * 0.17f; b.GetComponent<Renderer>().sharedMaterial = col;
                    }
                }
            }
            Box(new Vector3(-14.4f, 2.7f, 4.9f), new Vector3(3.2f, 0.4f, 0.04f), Mat(Hex("#4CC38A"), 0.3f, Hex("#4CC38A"), 0.5f));
            Text("FRUTTA E VERDURA", new Vector3(-14.4f, 2.7f, 4.87f), 180, 0.2f, Color.white);
            Anchor("produce", new Vector3(-15.4f, 1.0f, 4.4f));
            // supplements end-cap at the head of aisle 2: loud promises, no authorisation number (the lesson)
            Shelf(new Vector3(-10f, 0, 1.5f), 0, 1.0f, 1.5f, 4, 0.5f, true, new[] { "#22E07A", "#FF3DA5", "#5FB8D9", "#1ED6FF" });
            Box(new Vector3(-10f, 1.95f, 1.3f), new Vector3(1.3f, 0.7f, 0.05f), Mat(Hex("#FF3DA5"), 0.3f, Hex("#FF3DA5"), 0.6f));
            Text("PRESSIONE OK!", new Vector3(-10f, 2.08f, 1.34f), 0, 0.16f, Color.white);
            Text("naturale al 100%", new Vector3(-10f, 1.84f, 1.34f), 0, 0.1f, Color.white);
            Anchor("supplements", new Vector3(-10f, 1.2f, 1.6f));
            // baskets by the way in, a bin and a plant on the grid of the aisles
            for (int k = 0; k < 4; k++) Box(new Vector3(-6.2f, 0.12f + k * 0.16f, 4.6f), new Vector3(0.5f, 0.14f, 0.36f), Mat(Hex("#D93A3A"), 0.3f));
            Model("Furniture/pottedPlant", new Vector3(-18.4f, 0, 2.6f), 0, 0.22f, 0.2f);
            Model("Furniture/trashcan", new Vector3(-7.6f, 0, 4.6f), 0, 0.2f, 0.4f);
            // a strip of light over each aisle, so the far end of the shop is as bright as the till
            foreach (var x in aisleX) Point(new Vector3(x, 2.9f, -2.2f), Hex("#FFF4E2"), 0.5f, 4.5f);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        /// <summary>Runs a builder and moves every new scene root under a named child of parent.</summary>
        static Transform Collect(string name, Transform parent, Action build)
        {
            var before = new HashSet<GameObject>(EditorSceneManager.GetActiveScene().GetRootGameObjects());
            build();
            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (!before.Contains(go) && go.transform != holder && go != parent.gameObject && !go.GetComponent<Camera>()) go.transform.SetParent(holder, true);
            return holder;
        }

        static void Template(Transform root, string name, Action build)
        {
            var t = Collect(name, root, build);
            foreach (var l in t.GetComponentsInChildren<Light>(true)) { l.renderMode = LightRenderMode.Auto; l.shadows = LightShadows.None; }
            t.gameObject.SetActive(false);
        }

        static void AddColliders(Transform root, bool skipRoads = false)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var n = r.gameObject.name;
                if (r.GetComponent<TextMesh>() || r.GetComponent<Collider>()) continue;
                if (skipRoads && (n.StartsWith("Road_") || n.StartsWith("Shoulder_"))) continue;
                if (n == "Plane" || n == "Quad") continue;
                var b = r.bounds;
                if (b.min.y > 1.9f || b.size.y < 0.06f) continue;
                if (Mathf.Max(b.size.x, b.size.z) < 0.3f && b.size.y < 0.6f) continue;
                if (b.size.x > 300 || b.size.z > 300) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                var c = r.gameObject.AddComponent<BoxCollider>();
                c.center = mf.sharedMesh.bounds.center; c.size = mf.sharedMesh.bounds.size;
            }
            foreach (var l in root.GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Directional) { l.shadows = LightShadows.Soft; continue; }
                l.renderMode = l.renderMode == LightRenderMode.ForcePixel && l.shadows != LightShadows.None ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            }
        }

        static void Bounds(Transform root, Vector3 c, Vector3 s)
        {
            var go = new GameObject("Bound"); go.transform.SetParent(root, false); go.transform.position = c;
            go.AddComponent<BoxCollider>().size = s;
        }

        static void Ground(Transform root, Vector3 c, Vector3 s)
        {
            var go = new GameObject("GroundCollider"); go.transform.SetParent(root, false); go.transform.position = c;
            go.AddComponent<BoxCollider>().size = s;
        }

        static GameObject RoadMesh(string name, List<Vector3> path, float width, Material m, float y)
        {
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            float v = 0;
            for (int i = 0; i < path.Count; i++)
            {
                var a = path[Mathf.Max(0, i - 1)]; var b = path[Mathf.Min(path.Count - 1, i + 1)];
                var dir = (b - a); dir.y = 0; dir.Normalize();
                var right = Vector3.Cross(Vector3.up, dir) * (width / 2);
                if (i > 0) v += Vector3.Distance(path[i - 1], path[i]) / width;
                verts.Add(path[i] - right + Vector3.up * y); verts.Add(path[i] + right + Vector3.up * y);
                uvs.Add(new Vector2(0, v)); uvs.Add(new Vector2(1, v));
                if (i > 0) { var k = verts.Count - 4; tris.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            var mesh = new Mesh { name = name, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static Texture2D RoadTexture()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, name = "RoadTex" };
            var r = new System.Random(5);
            for (int yy = 0; yy < n; yy++)
                for (int x = 0; x < n; x++)
                {
                    var u = x / (float)n; var v = yy / (float)n;
                    var c = Asphalt * (0.9f + (float)r.NextDouble() * 0.2f); c.a = 1;
                    if (u < 0.035f || u > 0.965f) c = Hex("#D8DCE2");
                    else if (Mathf.Abs(u - 0.5f) < 0.012f && v < 0.5f) c = Hex("#E8E2C8");
                    t.SetPixel(x, yy, c);
                }
            t.Apply(true);
            return t;
        }

        /// <summary>Saves every in-memory material, texture and mesh used under root as assets (prefabs can't hold them).</summary>
        static void Save(Transform root, string tag)
        {
            var dir = $"{GenDir}/{tag}";
            if (Directory.Exists(dir)) AssetDatabase.DeleteAsset(dir);
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var done = new HashSet<Object>(); int i = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || done.Contains(m) || AssetDatabase.Contains(m)) continue;
                    done.Add(m);
                    foreach (var prop in m.GetTexturePropertyNames())
                    {
                        var tex = m.GetTexture(prop);
                        if (tex && !AssetDatabase.Contains(tex) && !done.Contains(tex)) { done.Add(tex); AssetDatabase.CreateAsset(tex, $"{dir}/t{i++}.asset"); }
                    }
                    AssetDatabase.CreateAsset(m, $"{dir}/m{i++}.mat");
                }
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh && !AssetDatabase.Contains(mf.sharedMesh) && !done.Contains(mf.sharedMesh))
                { done.Add(mf.sharedMesh); AssetDatabase.CreateAsset(mf.sharedMesh, $"{dir}/mesh{i++}.asset"); }
            }
        }

        static void SaveAsset(Object o, string path)
        {
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(o, path);
        }

        static void SavePrefab(GameObject go, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(go, path, out var ok);
            Debug.Log($"[LastStop] Saved {path}: {ok}, renderers {go.GetComponentsInChildren<Renderer>(true).Length}, lights {go.GetComponentsInChildren<Light>(true).Length}, colliders {go.GetComponentsInChildren<Collider>(true).Length}");
        }
    }
}
