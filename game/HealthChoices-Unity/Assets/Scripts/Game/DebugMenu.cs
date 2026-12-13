using System.Linq;
using UnityEngine;

namespace HealthChoices.Game
{
    /// <summary>
    /// Debug menu (F1 or the key left of 1). Jump to any scene of any scenario, skip to the ending,
    /// change HP, toggle flags, pause timers and show choice effects. Uses IMGUI so it needs no assets.
    /// Set Enabled = false (or remove this component) for a release build without it.
    /// </summary>
    public class DebugMenu : MonoBehaviour
    {
        public static bool Enabled = true;
        public static bool IsOpen { get; private set; }
        /// <summary>Keys and clicks are for a menu right now (debug or pause), not for the game.</summary>
        public static bool InputBlocked => IsOpen || PauseMenu.IsOpen;

        Vector2 scroll;
        Rect window = new Rect(20, 20, 470, 720);
        bool showFlags;

        void Update()
        {
            if (!Enabled) { IsOpen = false; return; }
            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.BackQuote)) IsOpen = !IsOpen;
        }

        void OnGUI()
        {
            if (!Enabled) return;
            var gc = GameController.Instance;
            if (!IsOpen)
            {
                GUI.Label(new Rect(8, Screen.height - 22, 300, 20), "<color=#ffffff55>F1: debug menu</color>", new GUIStyle(GUI.skin.label) { richText = true, fontSize = 11 });
                return;
            }
            if (gc == null || gc.Story == null) return;
            var scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            window = GUI.Window(4711, window, Draw, "Debug  (F1 to close)");
        }

        void Draw(int id)
        {
            var gc = GameController.Instance;
            GUILayout.BeginHorizontal();
            foreach (var s in gc.Story.scenarios)
                if (GUILayout.Toggle(gc.Scenario == s, s.id, "Button") && gc.Scenario != s) { gc.SelectScenario(s.id); gc.SkipIntro(); }
            GUILayout.EndHorizontal();
            GUILayout.Label($"{gc.Scenario.id} {gc.Scenario.title}   node: {gc.State?.nodeId ?? "-"}   profile: {gc.Profile.name}");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Restart (consent)")) gc.Restart();
            if (GUILayout.Button("Skip intro")) gc.SkipIntro();
            if (GUILayout.Button("Ending")) gc.JumpToEnding();
            GUILayout.EndHorizontal();

            if (gc.State != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"HP {gc.State.Get("HP")}", GUILayout.Width(60));
                if (GUILayout.Button("-5")) gc.AdjustVar("HP", -5);
                if (GUILayout.Button("+5")) gc.AdjustVar("HP", 5);
                if (GUILayout.Button("EVID+1")) gc.AdjustVar("EVID", 1);
                if (GUILayout.Button("PRIV+1")) gc.AdjustVar("PRIV", 1);
                GUILayout.EndHorizontal();
            }

            gc.ShowEffects = GUILayout.Toggle(gc.ShowEffects, " Show effects on choices");
            gc.PauseTimers = GUILayout.Toggle(gc.PauseTimers, " Pause timers");
            showFlags = GUILayout.Toggle(showFlags, " Show flags (click to toggle)");

            scroll = GUILayout.BeginScrollView(scroll);
            if (showFlags && gc.State != null)
            {
                var all = gc.Scenario.nodes
                    .SelectMany(n => n.choices.SelectMany(c => c.flags).Concat(n.clues.SelectMany(c => c.flags)).Concat(n.timeoutFlags))
                    .Distinct().OrderBy(f => f);
                foreach (var f in all)
                    if (GUILayout.Toggle(gc.State.flags.Contains(f), " " + f) != gc.State.flags.Contains(f)) gc.ToggleFlag(f);
                GUILayout.Space(10);
            }
            GUILayout.Label("Jump to scene:");
            foreach (var n in gc.Scenario.nodes)
            {
                var label = $"{n.id}   ({n.phase}, {n.type})";
                if (gc.State != null && gc.State.nodeId == n.id) label = "> " + label;
                if (GUILayout.Button(label)) gc.JumpTo(n.id);
            }
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }
    }
}
