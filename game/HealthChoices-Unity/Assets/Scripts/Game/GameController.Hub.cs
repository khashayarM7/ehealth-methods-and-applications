using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HealthChoices.Hub;
using HealthChoices.Story;
using HealthChoices.UI;
using HealthChoices.Visual;
using UnityEngine;

namespace HealthChoices.Game
{
    /// <summary>
    /// The bridge between the story player and the open world (Scripts/Hub). In hub mode the story nodes of
    /// stories.json are played as encounters: the director walks you round the station, and when you talk to
    /// someone it asks this class to play a chain of nodes with the usual dialogue, choices and mini-games.
    /// Run with -classic to play the original node-by-node version.
    /// </summary>
    public partial class GameController
    {
        public bool HubMode { get; private set; }
        public HubDirector Hub { get; private set; }
        public SceneFX SceneFx => fx;
        public System.Random Rng => rng;

        bool HubAvailable()
        {
            if (Environment.GetCommandLineArgs().Contains("-classic")) return false;
            return HubDirector.CanRun(Scenario?.id);
        }

        IEnumerator HubFlow()
        {
            NewRun();
            yield return TitleCard();
            CloseScreen();
            inGame = true;
            fx.StopMusic();
            Log.Add("hub", "mode", "free-roam");
            Hub = new GameObject("HubDirector").AddComponent<HubDirector>();
            HubMode = true;
            stage.gameObject.SetActive(true);
            SetRoam(true);
            var ok = false;
            yield return Hub.Run(this, r => ok = r);
            HubMode = false;
            if (!ok)
            {
                // the world could not load: fall back to the classic story
                StopHub();
                yield return StoryFlow(Scenario.start, false);
                yield break;
            }
            yield return fx.FadeOut(0.6f);
            StopHub();
            yield return EndFlow();
        }

        void StopHub()
        {
            HubMode = false;
            if (Hub) { Hub.Shutdown(); Destroy(Hub.gameObject); Hub = null; }
            fx.SetWorldMode(false);
        }

        /// <summary>Free roaming: no scene caption, no busts, no letterbox. The HP and counters stay on screen.</summary>
        public void SetRoam(bool on)
        {
            sceneCardGroup.alpha = on ? 0 : 1;
            if (on) { cast.HideNow(); overlays.Hide(); dialogue.gameObject.SetActive(false); HideChoices(); fx.Letterbox(0); }
        }

        /// <summary>
        /// Plays story nodes from nodeId until END, or until the next node is one of 'roots' (those wait for their own
        /// trigger in the world). before/after run around each node (camera moves, onNode flags).
        /// </summary>
        public IEnumerator RunChain(string nodeId, ICollection<string> roots, Action<string> stoppedAt,
            Func<string, IEnumerator> before = null, Action<string> after = null)
        {
            sceneCardGroup.alpha = 0; // the caption of the last node stays hidden until this node's scene is set
            var first = true;
            while (!string.IsNullOrEmpty(nodeId) && nodeId != "END")
            {
                if (!first && roots != null && roots.Contains(nodeId)) break;
                first = false;
                var node = Scenario.GetNode(nodeId);
                if (node == null) { Debug.LogWarning("[Hub] missing node " + nodeId); nodeId = "END"; break; }
                if (before != null) yield return before(nodeId);
                string next = null;
                yield return PlayNode(node, r => next = r);
                after?.Invoke(nodeId);
                nodeId = next;
            }
            SetRoam(true);
            stoppedAt(string.IsNullOrEmpty(nodeId) ? "END" : nodeId);
        }

        /// <summary>One line of dialogue or narration with the usual karaoke subtitles (used by the world).</summary>
        public IEnumerator Say(string speaker, string emotion, string text, string lineId = null)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            sceneCardGroup.alpha = 0;
            yield return ShowLine(new Line { speaker = speaker ?? "NARRATOR", emotion = emotion ?? "neutral", text = text, lineId = lineId });
            dialogue.gameObject.SetActive(false);
            if (speaker != null && speaker != "NARRATOR") cast.DimAll();
        }

        public void EndSay() { cast.HideNow(); dialogue.gameObject.SetActive(false); }

        public Dictionary<string, int> ApplyEffects(Dictionary<string, int> effects, IEnumerable<string> flags, string header, string logNode = "hub")
        {
            var d = State.Apply(effects, flags);
            if (d.Count > 0 || !string.IsNullOrEmpty(header)) ShowFeedback(d, header);
            UpdateHud();
            if (flags != null && flags.Any()) Log.Add(logNode, "flags", string.Join(",", flags));
            if (d.Count > 0) Log.Add(logNode, "effects", string.Join(",", d.Select(kv => kv.Key + kv.Value)));
            return d;
        }

        public void HubToast(string msg) => Toast(msg);
        public void HubLog(string node, string kind, string value) => Log.Add(node, kind, value);
        public void HubSnap(string name) => Snap(name);
        public string NameOf(string speaker) => SpeakerName(speaker);
        public bool DialogueBusy => dialogue.gameObject.activeSelf || choicesRoot.gameObject.activeSelf;
    }
}
