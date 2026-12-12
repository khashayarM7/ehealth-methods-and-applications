using System;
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
    /// Renders the baked worlds (Resources/World/Hub, Drive) from fixed cameras with the game's runtime lighting,
    /// so the look of the shop, the roads and the rails can be checked without playing.
    ///   Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.VisualCheck.Run -out dir
    /// </summary>
    public static class VisualCheck
    {
        const int W = 1280, H = 720;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-out");
            var dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Docs/visualcheck";
            Directory.CreateDirectory(dir);
            var keep = (QualitySettings.pixelLightCount, QualitySettings.shadows, QualitySettings.shadowDistance);
            var pl = Array.IndexOf(args, "-pl"); QualitySettings.pixelLightCount = pl >= 0 ? int.Parse(args[pl + 1]) : 6; QualitySettings.shadows = ShadowQuality.All; QualitySettings.shadowDistance = 45;

            // ---- Hub
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var hub = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/World/Hub.prefab"));
            if (!args.Contains("-nofix")) HubWorld.FixWorldText(hub);
            var refl = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Resources/World/HubReflection.asset");
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.nearClipPlane = 0.08f; cam.farClipPlane = 1400; cam.fieldOfView = 55; cam.allowHDR = true; cam.clearFlags = CameraClearFlags.SolidColor;

            Inside(cam, refl);
            Shot(cam, dir, "in_follow_mid", new Vector3(100.8f, 2.8f, 4.9f), new Vector3(100.8f, 1.6f, 0f));
            Shot(cam, dir, "in_door", new Vector3(101.7f, 1.6f, 4.8f), new Vector3(100f, 1.2f, -4.5f));
            Shot(cam, dir, "in_counter", new Vector3(98f, 1.7f, 3.5f), new Vector3(105f, 1.1f, -2f));
            Shot(cam, dir, "in_aisle", new Vector3(95f, 1.7f, 4.5f), new Vector3(95f, 1.1f, -4.5f));
            Shot(cam, dir, "in_back", new Vector3(100f, 2.2f, -3.5f), new Vector3(101f, 1.2f, 5f));
            Shot(cam, dir, "in_low_door", new Vector3(101.2f, 1.7f, 4.2f), new Vector3(100.5f, 0.6f, 0f));
            Shot(cam, dir, "in_top", new Vector3(100f, 30f, 0.25f), new Vector3(100f, 0f, 0.26f), 28);

            // people in the shop in the poses that used to sink into the floor
            var people = new GameObject("People").transform;
            var poses = new (string model, string clip, Vector3 at, float rot)[]
            {
                ("character-female-b", "interact-right", new Vector3(100.9f, 0.015f, -3.0f), 180),
                ("character-male-e", "holding-right", new Vector3(99.4f, 0.015f, 1.2f), 90),
                ("character-male-g", "emote-yes", new Vector3(101.8f, 0.015f, 0.6f), 200),
                ("character-male-b", "sit", new Vector3(103.2f, 0.015f, 2.2f), 0),
                ("character-female-f", "walk", new Vector3(98.0f, 0.015f, -0.6f), 120),
                ("character-male-d", "idle", new Vector3(102.6f, 0.015f, -1.0f), 240),
            };
            foreach (var (model, clip, at, rot) in poses)
            {
                var holder = new GameObject(model).transform; holder.SetParent(people, false);
                holder.position = at; holder.rotation = Quaternion.Euler(0, rot, 0);
                var a = HubActor.Spawn(model, holder, 1.7f);
                a.PoseForCheck(clip, 0.35f);
            }
            Shot(cam, dir, "people_shop", new Vector3(100.4f, 1.0f, 4.6f), new Vector3(100.8f, 0.6f, -0.5f));
            Shot(cam, dir, "people_shop_low", new Vector3(97.2f, 0.35f, 3.6f), new Vector3(101f, 0.4f, -1f));
            foreach (Transform p in people)
            {
                var side = p.position + new Vector3(1.6f, 0.45f, 1.6f);
                Shot(cam, dir, "person_" + p.name, side, p.position + Vector3.up * 0.4f, 40);
            }
            Object.DestroyImmediate(people.gameObject);

            Outside(cam, refl, 0.012f);
            Shot(cam, dir, "out_rail", new Vector3(-6f, 1.7f, 14f), new Vector3(4f, 0.8f, 21f));
            Shot(cam, dir, "out_rail_far", new Vector3(-20f, 4f, 8f), new Vector3(10f, 0.6f, 21f));
            Shot(cam, dir, "out_forecourt", new Vector3(-7.8f, 2.8f, 7f), new Vector3(0f, 1.4f, -5f));
            Shot(cam, dir, "out_top", new Vector3(0f, 90f, 5f), new Vector3(0f, 0f, 5.01f), 60);

            // ---- Drive
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var drive = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/World/Drive.prefab"));
            if (!args.Contains("-nofix")) HubWorld.FixWorldText(drive);
            var drefl = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Resources/World/DriveReflection.asset");
            cam = new GameObject("Cam").AddComponent<Camera>();
            cam.nearClipPlane = 0.08f; cam.farClipPlane = 1400; cam.fieldOfView = 55; cam.allowHDR = true; cam.clearFlags = CameraClearFlags.SolidColor;
            Outside(cam, drefl, 0.0f);
            RenderSettings.ambientSkyColor = Color.gray; RenderSettings.ambientEquatorColor = Color.gray; RenderSettings.ambientGroundColor = Color.gray;
            Shot(cam, dir, "drive_top_ramp", new Vector3(40f, 160f, 30f), new Vector3(40f, 0f, 30.01f), 75);
            Shot(cam, dir, "drive_top_station", new Vector3(140f, 120f, 170f), new Vector3(140f, 0f, 170.01f), 60);
            Shot(cam, dir, "drive_top_local", new Vector3(420f, 400f, 300f), new Vector3(420f, 0f, 300.01f), 70);
            Shot(cam, dir, "drive_top_dest", new Vector3(900f, 700f, 450f), new Vector3(900f, 0f, 450.01f), 75);
            Shot(cam, dir, "drive_top_hills", new Vector3(4f, 160f, -170f), new Vector3(4f, 0f, -169.99f), 75);
            Outside(cam, drefl, 0.006f);
            Shot(cam, dir, "drive_driver_hills", new Vector3(4f, 1.6f, -260f), new Vector3(4f, 1.2f, -150f));
            Shot(cam, dir, "drive_driver_gore", new Vector3(8f, 1.6f, -95f), new Vector3(10f, 0.8f, -40f));
            Shot(cam, dir, "drive_driver_exit", new Vector3(4f, 1.6f, -120f), new Vector3(8f, 1.0f, -60f));
            Shot(cam, dir, "drive_driver_ramp", new Vector3(12f, 1.6f, -20f), new Vector3(30f, 1.0f, 60f));
            Shot(cam, dir, "drive_driver_local", new Vector3(200f, 1.6f, 185f), new Vector3(300f, 1.0f, 260f));
            // put the quality back, or Unity saves the check's values into ProjectSettings on quit
            (QualitySettings.pixelLightCount, QualitySettings.shadows, QualitySettings.shadowDistance) = keep;
            Debug.Log("[LastStop] VisualCheck done: " + dir);
        }

        static void Inside(Camera cam, Cubemap refl)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = HubWorld.Hex("#5E6B80"); RenderSettings.ambientEquatorColor = HubWorld.Hex("#3C4556"); RenderSettings.ambientGroundColor = HubWorld.Hex("#222632");
            RenderSettings.fog = false;
            cam.backgroundColor = HubWorld.Hex("#0A0E18");
            if (refl) { RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = refl; RenderSettings.reflectionIntensity = 0.35f; }
        }

        static void Outside(Camera cam, Cubemap refl, float fog)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = HubWorld.Hex("#2E3D6B"); RenderSettings.ambientEquatorColor = HubWorld.Hex("#1C2542"); RenderSettings.ambientGroundColor = HubWorld.Hex("#0E121C");
            RenderSettings.fog = fog > 0; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = fog; RenderSettings.fogColor = new Color(0.078f, 0.106f, 0.188f);
            if (refl) { RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = refl; RenderSettings.reflectionIntensity = 1f; }
            cam.backgroundColor = new Color(0.078f, 0.106f, 0.188f);
        }

        static void Shot(Camera cam, string dir, string name, Vector3 pos, Vector3 look, float fov = 55)
        {
            cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null; rt.Release();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        }
    }
}
