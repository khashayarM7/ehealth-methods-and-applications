using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace HealthChoices.Story
{
    /// <summary>Loads StreamingAssets/stories.json at runtime, so the story can be edited without rebuilding.</summary>
    public static class StoryLoader
    {
        public const string FileName = "stories.json";

        public static string StoryPath => Path.Combine(Application.streamingAssetsPath, FileName);

        public static StoryFile Load(out string error)
        {
            error = null;
            try
            {
                var json = File.ReadAllText(StoryPath);
                var story = JsonConvert.DeserializeObject<StoryFile>(json);
                foreach (var s in story.scenarios) LineIds.Assign(s);
                return story;
            }
            catch (System.Exception e)
            {
                error = $"Could not load {StoryPath}\n{e.Message}";
                Debug.LogError(error);
                return null;
            }
        }
    }

    /// <summary>
    /// Stable line ids for voice-over lookup. Index is the position in the JSON list (conditional lines keep their index).
    ///   node line          {nodeId}-L{i}        e.g. v1_highway-L0
    ///   choice reply line  {nodeId}-C{c}-R{r}   e.g. v1_highway-C2-R1
    ///   timeout reply line {nodeId}-T-R{r}      e.g. v1_timed-T-R0
    /// </summary>
    public static class LineIds
    {
        public static void Assign(Scenario s)
        {
            foreach (var n in s.nodes)
            {
                for (int i = 0; i < n.lines.Count; i++) n.lines[i].lineId = $"{n.id}-L{i}";
                for (int c = 0; c < n.choices.Count; c++)
                    for (int r = 0; r < n.choices[c].reply.Count; r++) n.choices[c].reply[r].lineId = $"{n.id}-C{c}-R{r}";
                if (n.timeoutChoice != null)
                    for (int r = 0; r < n.timeoutChoice.reply.Count; r++) n.timeoutChoice.reply[r].lineId = $"{n.id}-T-R{r}";
            }
        }
    }
}
