using System.IO;
using System.Linq;
using System.Text;
using HealthChoices.Game;
using HealthChoices.Story;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HealthChoices.EditorTools
{
    /// <summary>
    /// Menu "Last Stop/..." and batch-mode entry points:
    ///   Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.ProjectTools.SetupProject
    ///   Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.ProjectTools.BuildAll
    ///   Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.ProjectTools.ExportVoiceLines
    /// </summary>
    public static class ProjectTools
    {
        public const string ScenePath = "Assets/Scenes/Game.unity";
        public const string ProductName = "Last Stop";

        [MenuItem("Last Stop/Setup project (scene + settings)")]
        public static void SetupProject()
        {
            PlayerSettings.companyName = "PoliMi eHealth Group";
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "it.polimi.ehealth.laststop");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cam.tag = "MainCamera";
            var c = cam.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.055f, 0.08f, 0.125f);
            c.orthographic = true;
            new GameObject("Game", typeof(GameController));
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[LastStop] Project set up: " + ScenePath);
        }

        /// <summary>Re-applies the import settings of AssetImport.cs to every file in Resources (sprites, compression, audio streaming).</summary>
        [MenuItem("Last Stop/Reimport art and audio")]
        public static void ReimportArt()
        {
            foreach (var dir in new[] { "Assets/Resources/Backgrounds", "Assets/Resources/Portraits", "Assets/Resources/Icons", "Assets/Resources/Audio" })
                if (AssetDatabase.IsValidFolder(dir)) AssetDatabase.ImportAsset(dir, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive);
            Debug.Log("[LastStop] Reimported art and audio");
        }

        [MenuItem("Last Stop/Build/macOS")]
        public static void BuildMac() { KeepFogVariants(); Build(BuildTarget.StandaloneOSX, "Builds/Mac/LastStop.app"); }

        [MenuItem("Last Stop/Build/Windows")]
        public static void BuildWindows() { KeepFogVariants(); Build(BuildTarget.StandaloneWindows64, "Builds/Windows/LastStop.exe"); }

        [MenuItem("Last Stop/Build/All")]
        public static void BuildAll()
        {
            if (Application.isBatchMode) ReimportArt();
            KeepFogVariants();
            var ok = Build(BuildTarget.StandaloneOSX, "Builds/Mac/LastStop.app") & Build(BuildTarget.StandaloneWindows64, "Builds/Windows/LastStop.exe");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>The 3D worlds switch fog on at runtime: keep every fog shader variant in the build.</summary>
        static void KeepFogVariants()
        {
            var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            if (gs == null) return;
            var so = new SerializedObject(gs);
            void Set(string name, int v) { var p = so.FindProperty(name); if (p != null) p.intValue = v; }
            Set("m_FogStripping", 1); Set("m_FogKeepLinear", 1); Set("m_FogKeepExp", 1); Set("m_FogKeepExp2", 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Mac only, from the command line (quick iteration).</summary>
        public static void BuildMacBatch()
        {
            KeepFogVariants();
            var ok = Build(BuildTarget.StandaloneOSX, "Builds/Mac/LastStop.app");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Build(BuildTarget target, string path)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"[LastStop] Build {target}: {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors -> {path}");
            return s.result == BuildResult.Succeeded;
        }

        /// <summary>Writes Docs/voice_lines.csv: one row per spoken line, with the id the game uses to find its audio file.</summary>
        /// <summary>Checks that every line in Docs/voice_lines_all.csv has an imported clip and word timings.</summary>
        [MenuItem("Last Stop/Check voice clips")]
        public static void CheckVoices()
        {
            var rows = File.ReadAllLines("Docs/voice_lines_all.csv").Skip(1).Select(l => l.Split(',')[0]).Where(x => x.Length > 0).ToList();
            int missing = 0, noWords = 0; float total = 0;
            foreach (var id in rows)
            {
                var clip = Resources.Load<AudioClip>("Voice/" + id);
                if (clip == null) { missing++; Debug.LogWarning("[LastStop] no voice clip: " + id); continue; }
                total += clip.length;
                if (Resources.Load<TextAsset>("Voice/" + id + "_words") == null) noWords++;
            }
            Debug.Log($"[LastStop] Voice check: {rows.Count} lines, {missing} missing clips, {noWords} without word timings, {total / 60f:0.0} min");
            if (Application.isBatchMode) EditorApplication.Exit(missing == 0 ? 0 : 1);
        }

        [MenuItem("Last Stop/Export voice line list (CSV)")]
        public static void ExportVoiceLines()
        {
            var story = StoryLoader.Load(out var err);
            if (story == null) { Debug.LogError(err); return; }
            var sb = new StringBuilder("line_id,scenario,node,speaker,voice_name,voice_style,emotion,condition,text\n");
            foreach (var s in story.scenarios)
                foreach (var n in s.nodes)
                {
                    var lines = n.lines.Concat(n.choices.SelectMany(c => c.reply));
                    if (n.timeoutChoice != null) lines = lines.Concat(n.timeoutChoice.reply);
                    foreach (var l in lines)
                    {
                        Voice v = null;
                        s.voices?.TryGetValue(l.speaker ?? "", out v);
                        sb.AppendLine(string.Join(",", new[]
                        {
                            l.lineId, s.id, n.id, l.speaker, v?.name, v?.voice, l.emotion,
                            l.cond == null ? "" : l.cond.ToString(Newtonsoft.Json.Formatting.None), l.text,
                        }.Select(Csv)));
                    }
                }
            Directory.CreateDirectory("Docs");
            File.WriteAllText("Docs/voice_lines.csv", sb.ToString(), new UTF8Encoding(true));
            Debug.Log("[LastStop] Wrote Docs/voice_lines.csv");
        }

        static string Csv(string x) => "\"" + (x ?? "").Replace("\"", "\"\"") + "\"";
    }
}
