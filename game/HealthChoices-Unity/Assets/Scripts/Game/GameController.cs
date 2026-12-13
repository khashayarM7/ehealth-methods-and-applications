using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HealthChoices.Story;
using HealthChoices.UI;
using HealthChoices.Visual;
using UnityEngine;
using P = HealthChoices.UI.UIFactory.Palette;

namespace HealthChoices.Game
{
    /// <summary>
    /// The reusable scene template. Reads stories.json at runtime and runs:
    /// consent -> onboarding quiz -> title card -> story nodes (scene / checkpoint / investigate / timed)
    /// -> ending + debrief (the last screen: Try again or Main menu).
    /// All UI is built from code with placeholder art; drop sprites/audio into Resources to replace it (see README).
    /// </summary>
    public partial class GameController : MonoBehaviour
    {
        [Tooltip("Scenario id in stories.json to play (V1 = Last Stop).")]
        public string scenarioId = "V1";
        [Tooltip("Editor testing: skip consent and onboarding and start the story directly.")]
        public bool skipIntro;
        [Tooltip("Subtitle typewriter speed. 0 = show the whole line at once.")]
        public float charsPerSecond = 55f;
        [Tooltip("When a voice clip exists, move to the next line automatically when it ends.")]
        public bool autoAdvanceWithVoice = true;

        public static GameController Instance { get; private set; }
        public StoryFile Story { get; private set; }
        public Scenario Scenario { get; private set; }
        public GameState State { get; private set; }
        public PlayerProfile Profile { get; private set; } = new PlayerProfile();
        public SessionLog Log { get; private set; }

        // Debug toggles (DebugMenu)
        public bool ShowEffects { get; set; }
        public bool PauseTimers { get; set; }
        public bool ShowCounters { get; set; } = true;

        VoicePlayer voice;
        SceneFX fx;
        CharacterStage cast;
        Overlays overlays;
        VisualConfig vis;
        string lastPhase, lastBg;
        Interactions play;
        bool dialled118;
        Look lastLook;
        Dictionary<string, Dictionary<string, float[]>> anchors;
        int lastHp = -1;

        // ---------- Autoplay smoke test: LastStop -autoplay [-seed N] ----------
        // Plays the whole session with random answers, saves screenshots and the session log, then quits.
        public static bool AutoPlay;
        System.Random rng = new System.Random();
        float autoStart;
        int snapCount;
        static float AutoClock => FrameRecorder.Recording ? Time.unscaledTime : Time.realtimeSinceStartup;
        void AutoReset() => autoStart = AutoClock;
        bool AutoReady(float delay = 0.8f) => AutoPlay && AutoClock - autoStart > (FrameRecorder.Recording ? delay * 1.6f : delay);

        void Snap(string name)
        {
            FrameRecorder.Mark(name);
            if (!AutoPlay || snapCount >= 140) return;
            var dir = System.IO.Path.Combine(Application.persistentDataPath, "autoplay");
            System.IO.Directory.CreateDirectory(dir);
            var safe = new string((name ?? "").Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray());
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, $"{snapCount++:000}_{safe}.png"));
        }

        IEnumerator SnapNextFrame(string name) { if (!AutoPlay) yield break; yield return new WaitForSecondsRealtime(0.5f); yield return new WaitForEndOfFrame(); Snap(name); }

        // ---------- UI references ----------
        RectTransform stage, overlay;
        UnityEngine.UI.Text phaseText, typeText, sceneText;
        CanvasGroup sceneCardGroup;
        UnityEngine.UI.Image namePlate;
        UnityEngine.UI.Image hpFill;
        UnityEngine.UI.Text hpLabel, hpValue;
        RectTransform feedbackRoot;
        RectTransform dialogue;
        UnityEngine.UI.Image portrait, portraitArt;
        UnityEngine.UI.Text portraitInitials, portraitEmotion, speakerText, subtitleText, continueHint;
        RectTransform choicesRoot;
        RectTransform sourcePanel;
        RectTransform toastPanel;
        UnityEngine.UI.Text toastText;
        float toastUntil;

        static readonly Dictionary<string, string> SpeakerColor = new Dictionary<string, string>
        {
            { "ALEX", "#D9822B" }, { "SOFIA", "#D9488F" }, { "DANIEL", "#4A7BD0" }, { "ROSA", "#5FA35F" },
            { "OPERATOR", "#4C9A9A" }, { "ASSISTANT", "#8A6BD1" }, { "PARAMEDIC", "#D04A4A" },
        };

        static readonly Dictionary<string, string> VarName = new Dictionary<string, string>
        {
            { "EVID", "Evidence" }, { "PRIV", "Privacy" }, { "RESP", "Respect" }, { "ARRO", "Arrogance" }, { "CLARITY", "Clarity" },
        };

        // =====================================================================
        // Lifecycle
        // =====================================================================

        void Awake()
        {
            Instance = this;
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("-autoplay")) AutoPlay = true;
            var si = Array.IndexOf(args, "-seed");
            if (si >= 0 && si + 1 < args.Length && int.TryParse(args[si + 1], out var seed)) rng = new System.Random(seed);
            voice = gameObject.AddComponent<VoicePlayer>();
            vis = VisualConfig.Load();
            fx = gameObject.AddComponent<SceneFX>();
            cast = gameObject.AddComponent<CharacterStage>();
            cast.VoiceLevel = () => voice.Level;
            overlays = gameObject.AddComponent<Overlays>();
            play = gameObject.AddComponent<Interactions>();
            Interactions.AutoPlay = AutoPlay;
            SceneFX.Calm = AutoPlay && !Environment.GetCommandLineArgs().Contains("-record");
            if (GetComponent<DebugMenu>() == null) gameObject.AddComponent<DebugMenu>();
            BuildUI();
            pause = gameObject.AddComponent<PauseMenu>();
            pause.Build();
            PauseMenu.InGame = () => inGame && !AutoPlay;
            PauseMenu.CanOpenWithEsc = EscFree;
            TopBar.Visible = () => stage.gameObject.activeSelf && !openingActive && !overlay.gameObject.activeSelf && !sourcePanel.gameObject.activeSelf;
            TopBar.MenuEnabled = () => PauseMenu.InGame();
            TopBar.OpenMenu = () => pause.Open();
            TopBar.QuestCount = () => HealthChoices.Hub.HubUI.Live ? HealthChoices.Hub.HubUI.QuestRows : -1;
            TopBar.QuestsShown = () => !HealthChoices.Hub.HubUI.QuestsHidden;
            TopBar.ToggleQuests = () => HealthChoices.Hub.HubUI.QuestsHidden = !HealthChoices.Hub.HubUI.QuestsHidden;
            TopBar.StatsShown = () => ShowCounters;
            TopBar.ToggleStats = () => ShowCounters = !ShowCounters;
            Settings.Apply();
        }

        PauseMenu pause;
        bool inGame, openingActive;

        /// <summary>Esc opens the pause menu only when no menu, phone, mini-game or skippable intro is using it.</summary>
        bool EscFree()
        {
            if (openingActive || overlay.gameObject.activeSelf || sourcePanel.gameObject.activeSelf) return false;
            if (HubMode && Hub != null) return Hub.EscFree;
            return true;
        }

        void Start()
        {
            Story = StoryLoader.Load(out var error);
            if (Story == null) { ShowError(error); return; }
            if (!SelectScenario(scenarioId)) { ShowError($"Scenario '{scenarioId}' not found in stories.json"); return; }
            StartCoroutine(skipIntro ? StoryFlow(Scenario.start, true) : MainFlow());
        }

        void Update()
        {
            if (toastPanel.gameObject.activeSelf && Time.unscaledTime > toastUntil) toastPanel.gameObject.SetActive(false);
            if (Input.GetKeyDown(KeyCode.Tab)) ShowCounters = !ShowCounters;
            // feedback strips stay just under the stats panel (or at their old place when it is hidden)
            if (feedbackRoot)
            {
                var top = Mathf.Max(188, TopBar.StatsBottom + 16);
                feedbackRoot.offsetMax = new Vector2(-32, -top);
                feedbackRoot.offsetMin = new Vector2(-472, -top - 384);
            }
        }

        public bool SelectScenario(string id)
        {
            var s = Story?.scenarios.Find(x => x.id == id);
            if (s == null) return false;
            Scenario = s; scenarioId = id;
            return true;
        }

        void NewRun()
        {
            State = new GameState(Story);
            lastHp = -1; lastPhase = null; lastBg = null; dialled118 = false;
            var keepPre = Log?.preQuiz;
            Log = new SessionLog { storyVersion = Story.version, scenario = Scenario.id, profile = Profile.name };
            if (keepPre != null) Log.preQuiz = keepPre;
            UpdateHud();
        }

        // =====================================================================
        // Public API for the debug menu
        // =====================================================================

        public void JumpTo(string nodeId)
        {
            StopFlow();
            if (State == null) NewRun();
            Log.usedDebugJump = true;
            StartCoroutine(StoryFlow(nodeId, false));
        }

        public void JumpToEnding()
        {
            StopFlow();
            if (State == null) NewRun();
            Log.usedDebugJump = true;
            StartCoroutine(EndFlow());
        }

        public void Restart() { StopFlow(); Profile = new PlayerProfile(); Log = null; StartCoroutine(MainFlow()); }

        public void SkipIntro() { StopFlow(); StartCoroutine(StoryFlow(Scenario.start, true)); }

        public void AdjustVar(string key, int delta)
        {
            if (State == null) return;
            ShowFeedback(State.Apply(new Dictionary<string, int> { { key, delta } }, null), "Debug");
            UpdateHud();
        }

        public void ToggleFlag(string flag)
        {
            if (State == null) return;
            if (!State.flags.Remove(flag)) State.flags.Add(flag);
        }

        void StopFlow()
        {
            StopAllCoroutines();
            inGame = false; openingActive = false;
            StopHub();
            voice.Stop();
            CloseScreen();
            HideChoices();
            sourcePanel.gameObject.SetActive(false);
            sceneText.enabled = true;
            sceneCardGroup.alpha = 1;
            dialogue.gameObject.SetActive(false);
            overlays.Hide();
            cast.HideNow();
        }

        // =====================================================================
        // Flow
        // =====================================================================

        IEnumerator MainFlow()
        {
            inGame = false;
            NewRun();
            stage.gameObject.SetActive(false);
            fx.Apply(vis.menu, true);
            fx.FadeInAsync(1.2f);
            yield return TitleMenu();
            yield return Consent();
            yield return Onboarding();
            yield return HubAvailable() ? HubFlow() : StoryFlow(Scenario.start, true);
        }

        IEnumerator StoryFlow(string nodeId, bool fresh)
        {
            if (fresh || State == null) NewRun();
            if (fresh) yield return TitleCard();
            CloseScreen();
            inGame = true;
            fx.StopMusic();
            stage.gameObject.SetActive(true);
            fx.Letterbox(64);
            fx.FadeInAsync(0.9f);
            while (!string.IsNullOrEmpty(nodeId) && nodeId != "END")
            {
                var node = Scenario.GetNode(nodeId);
                if (node == null) { ShowError($"Node '{nodeId}' not found in {Scenario.id}"); yield break; }
                string next = null;
                yield return PlayNode(node, r => next = r);
                nodeId = next;
            }
            yield return EndFlow();
        }

        IEnumerator EndFlow()
        {
            inGame = false;
            yield return Ending();   // the last screen: no questionnaire after the game (only the one before it)
        }

        IEnumerator PlayNode(Node n, Action<string> setNext)
        {
            State.nodeId = n.id;
            var t0 = Time.realtimeSinceStartup;
            Log.Add(n.id, "enter", n.type);
            SetScene(n);
            UpdateHud();
            HideChoices();

            vis.interactions.TryGetValue(n.id, out var game);
            if (game != null && game.when == "before") yield return RunInteraction(n, game);

            foreach (var line in n.lines.Where(l => State.Check(l.cond)).ToList())
                yield return ShowLine(line);

            if (game != null && game.when != "before") yield return RunInteraction(n, game);

            string next;
            if (n.type == "investigate")
            {
                string r = null;
                dialogue.gameObject.SetActive(false);
                yield return SourceCheck(n, x => r = x);
                next = r;
            }
            else if (n.choices.Count == 0)
            {
                next = n.next;
            }
            else
            {
                Choice picked = null; var timedOut = false;
                yield return ChooseRoutine(n, (c, to) => { picked = c; timedOut = to; });
                HideChoices();
                Log.Add(n.id, timedOut ? "timeout" : "choice", picked.label);
                ShowFeedback(State.Apply(picked.effects, picked.flags), timedOut ? picked.label : null);
                UpdateHud();
                if (vis.dial118 != null && !timedOut && picked.label.Contains("118") && !(HubMode && State.flags.Contains("HUB_DIALLED")) && !vis.dial118.unless.Any(u => picked.label.Contains(u)) && !dialled118) { dialled118 = true; yield return RunInteraction(n, vis.dial118); }
                foreach (var line in picked.reply.Where(l => State.Check(l.cond)).ToList())
                    yield return ShowLine(line);
                next = picked.next;
            }

            dialogue.gameObject.SetActive(false);
            Log.AddTime(n.id, Time.realtimeSinceStartup - t0);
            setNext(next);
        }

        // =====================================================================
        // Dialogue (subtitles + per-line audio hook)
        // =====================================================================

        IEnumerator ShowLine(Line line)
        {
            dialogue.gameObject.SetActive(true);
            var narrator = line.speaker == "NARRATOR";
            var color = narrator ? P.Accent : SpeakerColor.TryGetValue(line.speaker ?? "", out var hex) ? UIFactory.Hex(hex) : HashColor(line.speaker ?? "x");
            speakerText.text = narrator ? "" : SpeakerName(line.speaker).ToUpperInvariant();
            namePlate.gameObject.SetActive(!narrator);
            namePlate.color = color * 0.85f + new Color(0, 0, 0, 0.15f);
            // Characters with art appear as a bust on the stage; voices without a face (operator, car) get an icon box.
            var onStage = !narrator && cast.Speak(line.speaker, line.emotion);
            if (narrator) cast.DimAll();
            vis.speakers.TryGetValue(line.speaker ?? "", out var sp);
            if (sp != null && sp.call && overlays.Kind != "call") overlays.Show("call", SpeakerName(line.speaker), null);
            overlays.Voice(sp != null);
            portrait.gameObject.SetActive(!narrator && !onStage);
            // Name plate sits on the side of the person talking and fits the name.
            var plateW = Mathf.Clamp(speakerText.preferredWidth + 46, 200, 900);
            if (onStage && cast.LastSlot == 1) namePlate.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40 - plateW, -8), new Vector2(-40, 48));
            else namePlate.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -8), new Vector2(40 + plateW, 48));
            subtitleText.rectTransform.offsetMin = new Vector2(portrait.gameObject.activeSelf ? 236 : 48, 40);
            if (!narrator && !onStage)
            {
                portrait.color = color;
                var art = !string.IsNullOrEmpty(sp?.icon) ? UIFactory.Icon(sp.icon) : LoadSprite("Portraits/" + line.speaker + "_" + line.emotion) ?? LoadSprite("Portraits/" + line.speaker);
                portraitArt.sprite = art; portraitArt.enabled = art != null;
                portraitInitials.text = art != null ? "" : Initials(SpeakerName(line.speaker));
                portraitEmotion.text = art != null && sp?.icon != null ? "" : line.emotion;
            }
            subtitleText.fontStyle = narrator ? FontStyle.Italic : FontStyle.Normal;
            subtitleText.color = narrator ? new Color(0.85f, 0.87f, 0.92f) : P.Text;
            continueHint.text = "";
            subtitleText.text = ""; // no stale line while the voice clip loads

            AudioClip clip = null;
            voice.Phone(sp != null && sp.call || line.speaker == "MUM");
            yield return voice.Play(line.lineId, c => clip = c);

            // Karaoke subtitles: the whole line is visible, each word lights up as it is said (timed to the voice clip
            // when there is one, else to an estimated speaking time). The speaker's mouth moves on the words.
            var full = line.text ?? "";
            var karaoke = new Karaoke(full, clip != null ? clip.length : 0, line.lineId, charsPerSecond > 0 ? charsPerSecond / 55f : 100f);
            var baseColor = subtitleText.color;
            var hi = narrator ? P.Accent : Color.Lerp(color, Color.white, 0.35f);
            var dim = new Color(baseColor.r, baseColor.g, baseColor.b, 0.32f);
            var complete = charsPerSecond <= 0;
            var t0 = Time.time;
            float autoAt = -1, snapHold = 0;
            var snapAt = AutoPlay && line.lineId != null && line.lineId.EndsWith("L0") ? Mathf.Min(karaoke.Duration * 0.45f, 1.4f) : -1f;
            AutoReset();
            subtitleText.text = complete ? full : karaoke.Render(0, baseColor, hi, dim);
            yield return null; // ignore the click that brought us here

            while (true)
            {
                var el = Time.time - t0;
                if (!complete)
                {
                    subtitleText.text = karaoke.Render(el, baseColor, hi, dim);
                    if (el >= karaoke.Duration) complete = true;
                }
                // with a voice clip the mouth follows the audio until it ends (even if the text was shown in full early)
                cast.SetTalking(onStage && (clip != null ? voice.IsPlaying : !complete && karaoke.Speaking(el)));
                if (snapAt >= 0 && el >= snapAt) { Snap(line.lineId); snapAt = -1; snapHold = Time.time + 0.35f; }
                if (complete)
                {
                    subtitleText.text = full;
                    continueHint.text = clip != null && autoAdvanceWithVoice ? "" : "Click or Space";
                    if (clip != null && autoAdvanceWithVoice && !voice.IsPlaying)
                    {
                        if (autoAt < 0) autoAt = Time.time + 0.35f;
                        if (Time.time >= autoAt) break;
                    }
                }
                if (snapAt < 0 && Time.time >= snapHold && AutoReady(0.15f)) break;
                if (AdvancePressed())
                {
                    if (!complete) complete = true;
                    else break;
                }
                yield return null;
            }
            cast.SetTalking(false);
            subtitleText.text = full;
            voice.Stop();
            overlays.Voice(false);
        }

        static bool AdvancePressed() =>
            !DebugMenu.InputBlocked && ((Input.GetMouseButtonDown(0) && !TopBar.Hovered) || Input.GetKeyDown(KeyCode.Space) ||
                                  Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter));

        string SpeakerName(string key)
        {
            if (Scenario.voices != null && Scenario.voices.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v.name))
                return v.name.Split(',')[0].Trim();
            return string.IsNullOrEmpty(key) ? "" : key.Substring(0, 1) + key.Substring(1).ToLowerInvariant();
        }

        static string Initials(string name)
        {
            var parts = name.Split(new[] { ' ', '(' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0].Substring(0, Mathf.Min(2, parts[0].Length)) : $"{parts[0][0]}{parts[1][0]}";
        }

        // =====================================================================
        // Choices (scene / checkpoint / timed)
        // =====================================================================

        IEnumerator ChooseRoutine(Node n, Action<Choice, bool> done)
        {
            Choice picked = null;
            UIFactory.Clear(choicesRoot);
            choicesRoot.gameObject.SetActive(true);
            var timed = n.type == "timed" && n.timer > 0;
            var total = n.timer * Profile.timerMultiplier;
            var remaining = total;
            UnityEngine.UI.Image fill = null;
            UnityEngine.UI.Text clock = null;

            if (timed)
            {
                clock = UIFactory.Shadow(UIFactory.Label("Clock", choicesRoot, "", 48, P.Danger, TextAnchor.MiddleCenter), 3, 0.9f);
                clock.font = UIFactory.TitleFont;
                fill = TimerBar(choicesRoot);
            }
            if (!string.IsNullOrEmpty(n.hint) && Profile.showHints)
                UIFactory.Label("Hint", choicesRoot, "Hint: " + n.hint, 24, P.Accent, TextAnchor.MiddleLeft, FontStyle.Italic);

            for (int i = 0; i < n.choices.Count; i++)
            {
                var c = n.choices[i];
                var ok = State.Check(c.req);
                var text = $"<b>{i + 1}.</b>  {c.label}";
                if (!ok) text = $"<color=#7D8799>{i + 1}.  {c.label}</color>\n<size=22><color=#F2B544>Locked: {c.lockHint ?? "not available yet"}</color></size>";
                else if (ShowEffects && c.effects.Count > 0) text += $"\n<size=20><color=#9AA4B5>{Fx(c.effects)}{(c.flags.Count > 0 ? "  [" + string.Join(", ", c.flags) + "]" : "")}</color></size>";
                UIFactory.Button("Choice" + i, choicesRoot, text, () =>
                {
                    if (ok) picked = c;
                    else Toast(c.lockHint ?? "Not available yet");
                }, 30, ok ? P.Button : P.Locked);
            }

            var timedOut = false;
            AutoReset();
            var autoWait = timed && rng.NextDouble() < 0.3; // autoplay sometimes lets the timer run out
            yield return SnapNextFrame(n.id + "_choices");
            while (picked == null)
            {
                if (AutoReady(0.4f) && !autoWait)
                {
                    var open = n.choices.Where(c => State.Check(c.req)).ToList();
                    if (open.Count > 0) picked = open[rng.Next(open.Count)];
                }
                if (!DebugMenu.InputBlocked)
                    for (int i = 0; i < n.choices.Count && i < 9; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                        {
                            if (State.Check(n.choices[i].req)) picked = n.choices[i];
                            else Toast(n.choices[i].lockHint ?? "Not available yet");
                        }

                if (timed && picked == null)
                {
                    if (!PauseTimers) remaining -= Time.deltaTime;
                    fill.fillAmount = Mathf.Clamp01(remaining / total);
                    clock.text = $"DECIDE NOW  {Mathf.CeilToInt(Mathf.Max(0, remaining))}s";
                    if (remaining <= 0)
                    {
                        picked = n.timeoutChoice ?? new Choice { label = "Time ran out.", next = n.timeoutNext ?? n.next };
                        timedOut = true;
                    }
                }
                yield return null;
            }
            done(picked, timedOut);
        }

        static string Fx(Dictionary<string, int> e) =>
            string.Join("  ", e.Select(kv => (VarName.TryGetValue(kv.Key, out var nm) ? nm : kv.Key.Replace("REL_", "")) + (kv.Value > 0 ? " +" : " ") + kv.Value));

        // =====================================================================
        // Source Check (investigate nodes)
        // =====================================================================

        IEnumerator SourceCheck(Node n, Action<string> done)
        {
            var root = sourcePanel;
            var holder = (RectTransform)root.Find("Content");
            UIFactory.Clear(holder);
            root.gameObject.SetActive(true);
            sceneText.enabled = false;
            sceneCardGroup.alpha = 0;

            // Styled as the thing you are actually checking: a phone browser, a product label, or a plain card.
            var look = vis.For(n.id, n.phase);
            RectTransform content;
            sourceLight = look.source == "phone" || look.source == "label";
            if (look.source == "phone") content = Overlays.PhoneFrame(holder, look.sourceTitle);
            else if (look.source == "label") content = Overlays.LabelFrame(holder, look.sourceTitle, look.sourceHeader);
            else
            {
                var bg = UIFactory.RoundPanel("Card", holder, P.Solid, 1.2f);
                bg.rectTransform.Fill();
                content = UIFactory.Scroll("Scroll", bg.transform, out _, 34, 14);
                ((RectTransform)content.parent.parent).Fill();
            }
            var ink = sourceLight ? UIFactory.Hex("#1A1D24") : P.Text;
            var muted = sourceLight ? UIFactory.Hex("#5A6070") : P.Muted;
            var accentInk = sourceLight ? UIFactory.Hex("#B4520F") : P.Accent;

            var head = UIFactory.Rect("Head", content);
            UIFactory.HLayout(head.gameObject, 10, 0, TextAnchor.MiddleLeft).childForceExpandWidth = false;
            UIFactory.IconImage("Icon", head, "search", accentInk, 34);
            var ttl = UIFactory.Label("Title", head, "SOURCE CHECK", 40, accentInk, TextAnchor.MiddleLeft);
            ttl.font = UIFactory.TitleFont;
            UIFactory.Size(head.gameObject, 44);
            UIFactory.Label("Sub", content, "Tap what you want to check before you answer. The clock is running.", 22, muted);
            var card = UIFactory.RoundPanel("Post", content, sourceLight ? Color.white : UIFactory.Hex("#F4F1E8"), 0.6f);
            UIFactory.VLayout(card.gameObject, 8, 22);
            if (!string.IsNullOrEmpty(look.sourceHeader) && look.source == "phone")
                UIFactory.Label("PostTitle", card.transform, look.sourceHeader, 30, UIFactory.Hex("#1A1D24"), TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Label("PostText", card.transform, TextOf(n), 26, UIFactory.Hex("#1A1D24"));
            if (!string.IsNullOrEmpty(n.hint) && Profile.showHints)
                UIFactory.Label("Hint", content, "Hint: " + n.hint, 22, accentInk, TextAnchor.UpperLeft, FontStyle.Italic);

            var total = Mathf.Max(1f, n.timer * Profile.timerMultiplier);
            var remaining = total;
            var clock = UIFactory.Label("Clock", content, "", 24, sourceLight ? UIFactory.Hex("#B3261E") : P.Muted, TextAnchor.MiddleLeft, FontStyle.Bold);
            var fill = n.timer > 0 ? TimerBar(content) : null;

            var finished = false;
            var buttons = new List<UnityEngine.UI.Button>();
            for (int i = 0; i < n.clues.Count; i++)
            {
                var clue = n.clues[i];
                UnityEngine.UI.Button b = null;
                b = UIFactory.Button("Clue" + i, content, $"<b>{i + 1}.</b>  {clue.label}", () => RevealClue(n, clue, b), 26,
                    sourceLight ? UIFactory.Hex("#E6E9F0") : (Color?)null, TextAnchor.MiddleLeft, 62);
                b.GetComponentInChildren<UnityEngine.UI.Text>().color = ink;
                buttons.Add(b);
            }
            var doneBtn = UIFactory.Button("Done", content, "Done looking", () => finished = true, 28, UIFactory.Hex("#2E6B45"), TextAnchor.MiddleCenter, 62);
            doneBtn.GetComponentInChildren<UnityEngine.UI.Text>().fontStyle = FontStyle.Bold;

            var timedOut = false;
            AutoReset();
            var autoLetTimeout = rng.NextDouble() < 0.25;
            var autoClues = rng.Next(0, n.clues.Count + 1);
            yield return SnapNextFrame(n.id + "_source");
            while (!finished)
            {
                if (AutoReady(0.3f) && !autoLetTimeout)
                {
                    var found = n.clues.Count(c => State.cluesFound.Contains(n.id + ":" + c.id));
                    if (found < autoClues) { var i = rng.Next(n.clues.Count); RevealClue(n, n.clues[i], buttons[i]); AutoReset(); }
                    else { yield return SnapNextFrame(n.id + "_found"); finished = true; }
                }
                if (!DebugMenu.InputBlocked)
                    for (int i = 0; i < n.clues.Count && i < 9; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) RevealClue(n, n.clues[i], buttons[i]);

                if (n.timer > 0)
                {
                    if (!PauseTimers) remaining -= Time.deltaTime;
                    fill.fillAmount = Mathf.Clamp01(remaining / total);
                    clock.text = $"{Mathf.CeilToInt(Mathf.Max(0, remaining))} seconds left";
                    if (remaining <= 0) { timedOut = true; finished = true; }
                }
                yield return null;
            }

            if (timedOut)
            {
                State.Apply(null, n.timeoutFlags);
                Log.Add(n.id, "timeout", "investigate");
                Toast("Time's up.");
                yield return new WaitForSeconds(0.9f);
            }
            Log.Add(n.id, "clues", string.Join(",", n.clues.Where(c => State.cluesFound.Contains(n.id + ":" + c.id)).Select(c => c.id)));
            root.gameObject.SetActive(false);
            sceneText.enabled = true;
            sceneCardGroup.alpha = 1;
            done(timedOut ? (n.timeoutNext ?? n.next) : n.next);
        }

        bool sourceLight;

        void RevealClue(Node n, Clue clue, UnityEngine.UI.Button b)
        {
            var key = n.id + ":" + clue.id;
            if (State.cluesFound.Contains(key)) return;
            State.cluesFound.Add(key);
            Log.Add(n.id, "clue", clue.id);
            ShowFeedback(State.Apply(clue.effects, clue.flags), "Clue found");
            UpdateHud();
            fx.Sfx("sfx_clue", 0.5f);
            b.GetComponent<UnityEngine.UI.Image>().color = UIFactory.Hex(sourceLight ? "#D7F0E1" : "#24463A");
            b.GetComponentInChildren<UnityEngine.UI.Text>().text = $"<b>{clue.label}</b>\n<color={(sourceLight ? "#1E6B45" : "#8FE3B8")}>{clue.find}</color>";
        }

        // =====================================================================
        // Consent, onboarding, title
        // =====================================================================

        IEnumerator Consent()
        {
            var c = Story.session?.consent;
            if (c == null) yield break;
            var content = OpenScreen(c.title);
            foreach (var p in c.text) Paragraph(content, p);
            var ok = false;
            UIFactory.Button("Accept", content, c.button, () => ok = true, 32, P.Accent * 0.75f, TextAnchor.MiddleCenter, 84);
            while (!ok) { if (AutoReady()) ok = true; yield return null; }
            Log.Add("consent", "accepted", c.button);
        }

        /// <summary>
        /// One short card before the game: only the items the profile rules need (q2-q4) plus the confidence
        /// slider. The other onboarding items stay in stories.json but are no longer asked.
        /// </summary>
        IEnumerator Onboarding()
        {
            var ob = Story.session?.onboarding;
            if (ob == null) yield break;
            var used = ob.profile_rules?.SelectMany(r => System.Text.RegularExpressions.Regex.Matches(r.when ?? "", @"\bq\d+\b").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value)).ToHashSet() ?? new HashSet<string>();
            var items = ob.items.Where(i => used.Contains(i.id)).ToList();
            if (items.Count == 0) items = ob.items.Take(3).ToList();
            var qs = items.Select(i => new FormQ { id = i.id, text = i.text, options = ob.scale, row = true }).ToList();
            if (ob.confidence != null) qs.Add(ConfidenceQ(ob.confidence));
            int[] picks = null;
            yield return AskForm("Before you play", "Four quick questions, no right answers. They tune the game to you.", qs, r => picks = r, "Start the game");
            var answers = new Dictionary<string, int>();
            for (int i = 0; i < qs.Count; i++) answers[qs[i].id] = qs[i].values != null ? qs[i].values[picks[i]] : picks[i] + 1;
            Profile = PlayerProfile.Evaluate(ob, answers);
            Log.preQuiz = answers;
            Log.profile = Profile.name;
        }

        static FormQ ConfidenceQ(Confidence c)
        {
            var step = Mathf.Max(1, (c.max - c.min) / 10);
            var vals = new List<int>();
            for (int v = c.min; v <= c.max; v += step) vals.Add(v);
            return new FormQ { id = "confidence", text = c.text, options = vals.Select(v => v + (c.unit ?? "")).ToList(), values = vals.ToArray(), row = true };
        }

        class FormQ { public string id, text; public List<string> options; public int[] values; public bool row; }

        /// <summary>All questions on one card; the button at the bottom unlocks when every question has an answer.</summary>
        IEnumerator AskForm(string title, string intro, List<FormQ> qs, Action<int[]> result, string submit = "Continue")
        {
            var content = OpenScreen(title);
            if (!string.IsNullOrEmpty(intro)) Paragraph(content, intro, 24, P.Muted);
            var picks = Enumerable.Repeat(-1, qs.Count).ToArray();
            var buttons = new List<List<UnityEngine.UI.Image>>();
            for (int q = 0; q < qs.Count; q++)
            {
                var qi = q; var fq = qs[q];
                UIFactory.Label("Q" + q, content, $"<b>{q + 1}.</b>  {fq.text}", 28, P.Text, TextAnchor.UpperLeft);
                var holder = UIFactory.Rect("Options" + q, content);
                if (fq.row) { UIFactory.HLayout(holder.gameObject, 8, 0); UIFactory.Size(holder.gameObject, 60); }
                else { var v = UIFactory.VLayout(holder.gameObject, 8, 0); v.childForceExpandHeight = false; UIFactory.FitHeight(holder.gameObject); }
                var list = new List<UnityEngine.UI.Image>();
                for (int o = 0; o < fq.options.Count; o++)
                {
                    var oi = o;
                    var b = UIFactory.Button("O" + o, holder, fq.options[o], () =>
                    {
                        picks[qi] = oi;
                        for (int k = 0; k < buttons[qi].Count; k++) buttons[qi][k].color = k == oi ? P.Accent * 0.75f : P.Button;
                    }, fq.row ? (fq.options.Count > 6 ? 20 : 21) : 24, P.Button, fq.row ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, fq.row ? 60 : 56);
                    if (fq.row) UIFactory.Tight(b);
                    list.Add(b.GetComponent<UnityEngine.UI.Image>());
                }
                buttons.Add(list);
            }
            var go = false;
            var status = UIFactory.Label("Status", content, "", 22, P.Muted, TextAnchor.MiddleCenter);
            var send = UIFactory.Button("Submit", content, submit, () => { if (picks.All(x => x >= 0)) go = true; else status.text = "Please answer every question."; }, 30, P.Accent * 0.75f, TextAnchor.MiddleCenter, 80);
            while (!go)
            {
                if (AutoReady()) { for (int q = 0; q < qs.Count; q++) if (picks[q] < 0) picks[q] = rng.Next(qs[q].options.Count); go = true; }
                send.GetComponent<UnityEngine.UI.Image>().color = picks.All(x => x >= 0) ? P.Accent * 0.75f : P.Locked;
                yield return null;
            }
            result(picks);
        }

        /// <summary>Title screen: start, settings, quit.</summary>
        IEnumerator TitleMenu()
        {
            var go = false;
            void Draw()
            {
                var content = OpenScreen(null, true, 0.25f);
                var big = BigTitle((Scenario.title ?? "Last Stop").ToUpperInvariant(), "An eHealth story game", P.Accent, 230);
                StartCoroutine(NeonFlicker(big));
                UIFactory.Button("Start", content, "Start", () => go = true, 34, P.Accent * 0.8f, TextAnchor.MiddleCenter, 84);
                UIFactory.Button("Settings", content, "Settings", DrawSettings, 30, P.Button, TextAnchor.MiddleCenter, 76);
                UIFactory.Button("Quit", content, "Quit", PauseMenu.QuitGame, 30, P.Button, TextAnchor.MiddleCenter, 76);
                Paragraph(content, "Educational game, PoliMi eHealth Methods and Applications. Not medical advice.", 20, P.Muted);
            }
            void DrawSettings()
            {
                var content = OpenScreen("Settings", true, 0.25f);
                PauseMenu.SettingsRows(content, DrawSettings);
                UIFactory.Button("Back", content, "Back", Draw, 30, P.Accent * 0.75f, TextAnchor.MiddleCenter, 76);
            }
            Draw();
            if (AutoPlay) { yield return SnapNextFrame("title_menu"); yield break; }
            while (!go) yield return null;
        }

        // =====================================================================
        // Playable moments (Interactions.cs): skippable, scored into the counters, logged
        // =====================================================================

        IEnumerator RunInteraction(Node n, InteractionDef d)
        {
            dialogue.gameObject.SetActive(false);
            HideChoices();
            if (HubMode && Hub != null)
            {
                var handled = false;
                yield return Hub.InteractionHook(n, d, h => handled = h);
                if (handled) yield break;
            }
            if (d.type == "hotspots") { cast.Clear(); ResolveAnchors(d); } else cast.DimAll();
            var overlayWasOn = overlays.Visible;
            overlays.Hide();
            sceneCardGroup.alpha = 0f;
            play.Rng = new System.Random(rng.Next());
            if (AutoPlay) StartCoroutine(SnapNextFrame(n.id + "_game_" + d.type));
            InteractionResult res = null;
            yield return play.Play(d, r => res = r);
            sceneCardGroup.alpha = 1;
            if (overlayWasOn && lastLook != null) overlays.Show(lastLook.overlay, lastLook.overlayTitle, TextOf(n));
            Log.Add(n.id, "minigame:" + d.type, res.summary);
            if (res.effects.Count > 0) { ShowFeedback(State.Apply(res.effects, null), d.title ?? "Well done"); UpdateHud(); }
        }

        /// <summary>Hotspots named by anchor sit on the object in the picture (Resources/anchors.json, written by the background renderer).</summary>
        void ResolveAnchors(InteractionDef d)
        {
            if (anchors == null)
            {
                var ta = Resources.Load<TextAsset>("anchors");
                try { anchors = ta ? Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, float[]>>>(ta.text) : null; } catch { anchors = null; }
                anchors ??= new Dictionary<string, Dictionary<string, float[]>>();
            }
            if (lastBg == null || !anchors.TryGetValue(lastBg, out var a)) return;
            foreach (var s in d.spots)
                if (s.anchor != null && a.TryGetValue(s.anchor, out var p) && p.Length == 2) { s.x = p[0]; s.y = p[1]; }
        }

        /// <summary>Cold open: the clock, the goal and the controls over black, then straight into the motorway intro. Click skips.</summary>
        IEnumerator Opening()
        {
            var layer = UIFactory.Rect("Opening", overlay.parent).Fill();
            layer.SetSiblingIndex(overlay.GetSiblingIndex());
            var black = UIFactory.Panel("Black", layer, Color.black); black.rectTransform.Fill();
            var clock = UIFactory.Label("Clock", layer, "", 170, P.Accent, TextAnchor.MiddleCenter);
            clock.font = UIFactory.TitleFont; clock.rectTransform.Fill();
            var sub = UIFactory.Shadow(UIFactory.Label("Sub", layer, "", 36, P.Text, TextAnchor.LowerCenter), 3, 0.95f);
            sub.rectTransform.Place(new Vector2(0.14f, 0), new Vector2(0.86f, 0.4f), new Vector2(0, 120), Vector2.zero);
            var hint = UIFactory.Label("Hint", layer, "Click to skip", 20, P.Muted, TextAnchor.LowerRight); hint.rectTransform.Fill(28);
            var skipped = false;
            bool Skip() => !AutoPlay && ((Input.GetMouseButtonDown(0) && !TopBar.Hovered) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Return));
            IEnumerator Wait(float sec)
            {
                var until = Time.unscaledTime + (AutoPlay ? Mathf.Min(sec, 0.3f) : sec);
                while (Time.unscaledTime < until && !skipped) { if (Skip()) skipped = true; yield return null; }
            }
            IEnumerator Type(UnityEngine.UI.Text t, string text, float cps)
            {
                for (int i = 1; i <= text.Length && !skipped; i++)
                {
                    t.text = text.Substring(0, i);
                    if (!char.IsWhiteSpace(text[i - 1]) && i % 2 == 0) fx.Sfx("sfx_click", 0.12f);
                    if (Skip()) skipped = true;
                    yield return AutoPlay ? null : new WaitForSecondsRealtime(1f / cps);
                }
                t.text = text;
            }

            openingActive = true;
            fx.StopMusic();
            if (vis.phases.TryGetValue("Highway", out var hw)) fx.Apply(hw, true);
            fx.Letterbox(110, true);
            fx.FadeInAsync(0.2f);
            var time = System.Text.RegularExpressions.Regex.Match(Scenario.setting ?? "", @"\d{1,2}:\d{2}").Value;
            if (time.Length > 0) { yield return Type(clock, time, 6); yield return Wait(1.0f); }
            // then the goal and how to play, still over black: the motorway intro that follows shows the car and the
            // narrator tells the premise, so neither is shown here (it used to be, and then again on a title card)
            clock.text = "";
            var s = Story.session;
            if (!skipped && s?.objectives != null) { yield return Type(sub, $"Goal: {s.objectives.@explicit}", 38); if (AutoPlay) Snap("opening"); yield return Wait(1.2f); }
            if (!skipped)
            {
                hint.text = "Click or Space: next line   ·   1-3 or mouse: choose   ·   Tab: your choices";
                hint.alignment = TextAnchor.LowerCenter; hint.fontSize = 24;
                yield return Wait(2.2f);
            }
            sub.text = ""; hint.text = "";
            yield return fx.FadeOut(0.05f);   // stay black under the layer: the first scene fades in from black
            Destroy(layer.gameObject);
            fx.Letterbox(0);
            openingActive = false;
        }

        /// <summary>From Start (after consent and the short questionnaire) straight into the night: the cold open, then
        /// the first scene. The title and Start are on the main menu, so there is no second title card or Begin button.</summary>
        IEnumerator TitleCard()
        {
            if (overlay.gameObject.activeSelf) yield return fx.FadeOut(0.5f);
            CloseScreen();
            yield return Opening();
        }

        /// <summary>Huge title on the left half of a full-screen card, with a subtitle under it.</summary>
        UnityEngine.UI.Text BigTitle(string title, string sub, Color color, int size)
        {
            var box = UIFactory.Rect("BigTitle", overlay).Place(new Vector2(0.04f, 0.18f), new Vector2(0.5f, 0.86f));
            var t = UIFactory.Label("Title", box, title, size, color, TextAnchor.MiddleLeft);
            t.font = UIFactory.TitleFont; t.lineSpacing = 0.85f;
            t.rectTransform.Place(new Vector2(0, 0.3f), Vector2.one);
            var o = t.gameObject.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = new Color(color.r, color.g * 0.6f, 0, 0.35f); o.effectDistance = new Vector2(4, -4);
            UIFactory.Shadow(t, 8, 0.85f);
            if (!string.IsNullOrEmpty(sub))
            {
                var st = UIFactory.Shadow(UIFactory.Label("Sub", box, sub, 40, P.Text, TextAnchor.UpperLeft), 3, 0.9f);
                st.rectTransform.Place(Vector2.zero, new Vector2(1, 0.3f), new Vector2(8, 0), Vector2.zero);
            }
            return t;
        }

        /// <summary>Gas-station-sign flicker on a title.</summary>
        IEnumerator NeonFlicker(UnityEngine.UI.Text t)
        {
            var c = t.color;
            while (t != null)
            {
                var off = UnityEngine.Random.value < 0.035f;
                t.color = off ? new Color(c.r * 0.35f, c.g * 0.3f, c.b * 0.3f, 1) : new Color(c.r, c.g, c.b, 0.92f + Mathf.PerlinNoise(Time.time * 4, 0) * 0.08f);
                yield return off ? new WaitForSeconds(UnityEngine.Random.Range(0.04f, 0.12f)) : null;
            }
        }

        // =====================================================================
        // Ending
        // =====================================================================

        IEnumerator Ending()
        {
            dialogue.gameObject.SetActive(false);
            HideChoices();
            overlays.Hide();
            yield return fx.FadeOut(0.8f);
            fx.Letterbox(0, true);
            cast.HideNow();
            stage.gameObject.SetActive(false);
            var o = Scenario.outcomes.FirstOrDefault(x => State.Check(x.cond)) ?? new Outcome { id = "none", title = "The end", text = "" };
            vis.outcomes.TryGetValue(o.id, out var endLook);
            fx.Apply(Look.Merge(new Look { rain = false, ambience = "amb_rain_soft" }, endLook), true);
            fx.SetHp(GameState.HpMax, GameState.HpMax, 0);
            fx.FadeInAsync(1.2f);
            Log.ending = o.id;
            Log.finalVars = new Dictionary<string, int>(State.vars);
            Log.finalFlags = State.flags.ToList();

            var content = OpenScreen("Chapter complete", true, 0.15f);
            var col = o.id == "good" ? P.Good : o.id == "mid" ? P.Accent : P.Danger;
            BigTitle(o.title.ToUpperInvariant(), $"{Scenario.hpLabel}: {State.Get("HP")} / {GameState.HpMax}", col, 160);
            var ot = UIFactory.Label("Outcome", content, o.title, 64, col, TextAnchor.UpperLeft);
            ot.font = UIFactory.TitleFont;
            Paragraph(content, o.text);
            Paragraph(content, $"{Scenario.hpLabel}: {State.Get("HP")} / {GameState.HpMax}", 24, P.Muted);

            var debrief = Scenario.debrief.Where(d => State.Check(d.cond)).ToList();
            if (debrief.Count > 0)
            {
                Heading(content, "What to do next time");
                foreach (var d in debrief) Paragraph(content, "-  " + d.text, 26);
            }

            var ep = Scenario.epilogues.Where(e => State.Check(e.cond)).ToList();
            if (ep.Count > 0)
            {
                Heading(content, "Epilogue");
                foreach (var e in ep) Paragraph(content, $"<b>{e.title}.</b>  {e.text}", 26);
            }

            if (Scenario.fates != null && Scenario.fates.Count > 0 && !State.flags.Contains("SKIPPED_STATION"))   // straight to the hard shoulder: you met nobody
            {
                Heading(content, "What happened to the people you met");
                foreach (var kv in Scenario.fates)
                {
                    var f = kv.Value.FirstOrDefault(x => State.Check(x.cond));
                    if (f != null) Paragraph(content, $"<b>{kv.Key}:</b>  {f.text}", 26);
                }
            }

            Heading(content, "Your learning report");
            var v = State;
            Paragraph(content, $"<b>Checking sources</b> (Evidence {v.Get("EVID")}): " + (v.Get("EVID") >= 5 ? "you questioned claims before acting." : "you often acted on unchecked claims."), 26);
            Paragraph(content, $"<b>Protecting data</b> (Privacy {v.Get("PRIV")}): " + (v.Get("PRIV") >= 2 ? "you shared only what was needed." : "your health data travelled further than it should."), 26);
            Paragraph(content, $"<b>Traditions</b> (Respect {v.Get("RESP")} vs arrogance {v.Get("ARRO")}): " + (v.Get("RESP") > v.Get("ARRO") ? "you listened, then checked." : "you dismissed people before hearing them."), 26);
            Paragraph(content, $"<b>Clues found:</b> {v.cluesFound.Count}   <b>Clarity:</b> {v.Get("CLARITY")}%", 26);
            if (!string.IsNullOrEmpty(Profile.debriefFocus)) Paragraph(content, $"<b>Your focus:</b> {Profile.debriefFocus}", 26, P.Accent);

            // the end of the story: try again straight away or back to the menu
            var again = false; var menu = false;
            // pinned under the big title on the left, outside the scrolling card, so they are seen without scrolling
            var row = UIFactory.Rect("EndButtons", overlay).Place(new Vector2(0.04f, 0.06f), new Vector2(0.5f, 0.14f));
            UIFactory.HLayout(row.gameObject, 20, 0);
            UIFactory.Button("Again", row, "Try again", () => again = true, 30, P.Accent * 0.75f, TextAnchor.MiddleCenter);
            UIFactory.Button("Menu", row, "Main menu", () => menu = true, 30, P.Button, TextAnchor.MiddleCenter);
            if (AutoPlay)
            {
                yield return SnapNextFrame("ending_buttons");
                yield return new WaitForSeconds(0.5f);
                Debug.Log("[Autoplay] ending=" + Log.ending + " log=" + Log.Save());
                Application.Quit();
                yield break;
            }
            while (!again && !menu) yield return null;
            if (again) { Log.Add("end", "choice", "try_again"); TryAgain(); yield break; }
            Log.Add("end", "choice", "menu"); Restart();
        }

        /// <summary>A new run of the story from the start (same player, so no consent or questionnaire again).</summary>
        void TryAgain()
        {
            StopFlow();
            StartCoroutine(HubAvailable() ? HubFlow() : StoryFlow(Scenario.start, true));
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // =====================================================================
        // Generic question screens
        // =====================================================================

        IEnumerator AskOption(string title, string intro, string question, List<string> options, Action<int> result)
        {
            var content = OpenScreen(title);
            if (!string.IsNullOrEmpty(intro)) Paragraph(content, intro, 24, P.Muted);
            UIFactory.Label("Question", content, question, 36, P.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            var pick = -1;
            for (int i = 0; i < options.Count; i++)
            {
                var k = i;
                UIFactory.Button("Option" + i, content, $"<b>{i + 1}.</b>  {options[i]}", () => pick = k, 28, P.Button, TextAnchor.MiddleLeft, 64);
            }
            yield return null;
            while (pick < 0)
            {
                if (AutoReady()) pick = rng.Next(options.Count);
                for (int i = 0; i < options.Count && i < 9; i++)
                    if (!DebugMenu.InputBlocked && (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))) pick = i;
                yield return null;
            }
            result(pick);
        }

        IEnumerator AskScale(string title, Confidence c, Action<int> result)
        {
            var content = OpenScreen(title);
            UIFactory.Label("Question", content, c.text, 36, P.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            var row = UIFactory.Rect("Scale", content);
            UIFactory.HLayout(row.gameObject, 8, 0);
            UIFactory.Size(row.gameObject, 84);
            var pick = -1;
            var step = Mathf.Max(1, (c.max - c.min) / 10);
            for (int v = c.min; v <= c.max; v += step)
            {
                var k = v;
                UIFactory.Tight(UIFactory.Button("V" + v, row, v + (c.unit ?? ""), () => pick = k, 24, P.Button, TextAnchor.MiddleCenter));
            }
            while (pick < 0) { if (AutoReady()) pick = c.min + step * rng.Next(0, (c.max - c.min) / step + 1); yield return null; }
            result(pick);
        }

        // =====================================================================
        // HUD, scene, feedback
        // =====================================================================

        void SetScene(Node n)
        {
            var look = vis.For(n.id, n.phase);
            if (SceneFX.Load(n.id) != null) look.bg = n.id; // a file named after the node wins
            else if (look.bg == null && SceneFX.Load((n.phase ?? "").Replace(' ', '_')) != null) look.bg = (n.phase ?? "").Replace(' ', '_');
            if (look.bg != lastBg) { cast.Clear(); lastBg = look.bg; }
            var newPhase = n.phase != lastPhase;
            if (newPhase && lastPhase != null) fx.Sfx("sfx_whoosh", 0.35f);
            lastPhase = n.phase;
            fx.Apply(look, AutoPlay);
            lastLook = look;
            if (look.crisis == true) cast.SetLight(new Color(1f, 0.78f, 0.76f), new Color(1f, 0.2f, 0.15f, 0.55f));
            else if (look.siren == true) cast.SetLight(new Color(0.86f, 0.9f, 1f), new Color(0.3f, 0.45f, 1f, 0.5f));
            else if (look.rain == false) cast.SetLight(new Color(1f, 0.99f, 0.96f), new Color(0.85f, 1f, 0.95f, 0.28f));
            else if (n.phase == "Highway") cast.SetLight(new Color(0.8f, 0.84f, 1f), new Color(0.4f, 0.5f, 1f, 0.35f));
            else cast.SetLight(new Color(0.96f, 0.93f, 0.94f), new Color(1f, 0.62f, 0.35f, 0.42f));
            if (look.crisis == true && newPhase) fx.CrisisCut();
            else { fx.PushIn(); fx.Letterbox(look.crisis == true ? 120 : 64); }

            phaseText.text = (n.phase ?? "").ToUpperInvariant();
            typeText.text = n.type == "checkpoint" ? "CHECKPOINT" : n.type == "investigate" ? "INVESTIGATE" : n.type == "timed" ? "TIMED DECISION" : "";
            sceneText.text = TextOf(n);
            overlays.Show(HubMode && look.overlay == "car" ? null : look.overlay, look.overlayTitle, TextOf(n));
            sceneText.gameObject.SetActive(!overlays.Visible);
            phaseText.gameObject.SetActive(!overlays.Visible || overlays.Kind == "car");
            if (newPhase || sceneCardGroup.alpha < 0.01f) StartCoroutine(CaptionIn());
        }

        IEnumerator CaptionIn()
        {
            for (float t = 0; t < 0.8f; t += Time.unscaledDeltaTime)
            {
                sceneCardGroup.alpha = t / 0.8f;
                phaseText.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, t / 0.8f);
                yield return null;
            }
            sceneCardGroup.alpha = 1; phaseText.rectTransform.localScale = Vector3.one;
        }

        string TextOf(Node n) => n.variants.FirstOrDefault(v => State.Check(v.cond))?.text ?? n.text;

        void UpdateHud()
        {
            if (State == null) return;
            var hp = State.Get("HP");
            if (stage.gameObject.activeSelf || lastHp < 0) fx.SetHp(hp, GameState.HpMax, lastHp < 0 ? 0 : hp - lastHp);
            lastHp = hp;
            TopBar.Instance?.SetHp(hp, GameState.HpMax, Scenario?.hpLabel ?? "Health");

            string Rel(int x) => x >= 2 ? "Trusting" : x >= 1 ? "Friendly" : x <= -2 ? "Hostile" : x < 0 ? "Cold" : "Neutral";
            TopBar.Instance?.SetStats(new List<TopBar.Stat>
            {
                new TopBar.Stat { key = "EVID", label = "Evidence", value = State.Get("EVID"), tip = "Evidence: checking facts and reliable sources" },
                new TopBar.Stat { key = "PRIV", label = "Privacy", value = State.Get("PRIV"), tip = "Privacy: protecting your health data" },
                new TopBar.Stat { key = "RESP", label = "Respect", value = State.Get("RESP"), tip = "Respect: listening to other people's ways" },
                new TopBar.Stat { key = "ARRO", label = "Arrogance", value = State.Get("ARRO"), invert = true, tip = "Arrogance: dismissing others (lower is better)" },
                new TopBar.Stat { key = "CLARITY", label = "Clarity", value = State.Get("CLARITY"), percent = true, tip = "Clarity: how well you understand what is happening" },
            }, State.vars.Keys.Where(k => k.StartsWith("REL_"))
                .Select(k => new TopBar.Rel { name = SpeakerName(k.Substring(4)), state = Rel(State.Get(k)), level = State.Get(k) }).ToList());
        }

        void ShowFeedback(Dictionary<string, int> deltas, string header)
        {
            if ((deltas == null || deltas.Count == 0) && string.IsNullOrEmpty(header)) return;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(header)) parts.Add($"<b>{header}</b>");
            if (deltas != null)
                foreach (var kv in deltas)
                {
                    if (kv.Key == "HP") parts.Add($"<color={(kv.Value > 0 ? "#4CC38A" : "#E5534B")}><b>{(kv.Value > 0 ? "+" : "")}{kv.Value} HP</b></color>");
                    else if (kv.Key.StartsWith("REL_")) parts.Add($"{SpeakerName(kv.Key.Substring(4))} will remember that {(kv.Value > 0 ? "(+)" : "(-)")}");
                    else parts.Add($"{(kv.Value > 0 ? "+" : "")}{kv.Value} {(VarName.TryGetValue(kv.Key, out var nm) ? nm : kv.Key)}");
                }
            var img = UIFactory.RoundPanel("Feedback", feedbackRoot, new Color(0.02f, 0.03f, 0.06f, 0.8f), 0.6f);
            UIFactory.VLayout(img.gameObject, 0, 14);
            UIFactory.Label("Text", img.transform, string.Join("    ", parts), 24, P.Text, TextAnchor.MiddleRight);
            Destroy(img.gameObject, 3.5f);
        }

        void Toast(string msg)
        {
            toastText.text = msg;
            toastPanel.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + 2.5f;
        }

        void HideChoices()
        {
            UIFactory.Clear(choicesRoot);
            choicesRoot.gameObject.SetActive(false);
        }

        UnityEngine.UI.Image TimerBar(Transform parent)
        {
            var bg = UIFactory.Panel("TimerBar", parent, new Color(1, 1, 1, 0.12f));
            UIFactory.Size(bg.gameObject, 14);
            var fill = UIFactory.Panel("Fill", bg.transform, P.Danger);
            fill.rectTransform.Fill();
            MakeFilled(fill);
            return fill;
        }

        static void MakeFilled(UnityEngine.UI.Image img)
        {
            img.sprite = WhiteSprite;
            img.type = UnityEngine.UI.Image.Type.Filled;
            img.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            img.fillOrigin = 0;
            img.fillAmount = 1;
        }

        static Sprite white;
        static Sprite WhiteSprite => white ? white : (white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f));

        static Sprite LoadSprite(string path)
        {
            var s = Resources.Load<Sprite>(path);
            if (s != null) return s;
            var t = Resources.Load<Texture2D>(path);
            return t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.one * 0.5f) : null;
        }

        static Color HashColor(string s)
        {
            var h = (Mathf.Abs(s.GetHashCode()) % 360) / 360f;
            return Color.HSVToRGB(h, 0.45f, 0.28f);
        }

        // =====================================================================
        // Full-screen cards (consent, quiz, ending, results)
        // =====================================================================

        RectTransform OpenScreen(string title, bool side = false, float dim = 0.55f)
        {
            UIFactory.Clear(overlay);
            UIFactory.Clear(feedbackRoot);
            overlay.gameObject.SetActive(true);
            overlay.GetComponent<UnityEngine.UI.Image>().color = new Color(0, 0, 0, dim);
            var card = UIFactory.RoundPanel("Card", overlay, new Color(0.04f, 0.06f, 0.1f, 0.9f), 1.6f);
            if (side) card.rectTransform.Place(new Vector2(0.54f, 0.07f), new Vector2(0.95f, 0.93f));
            else card.rectTransform.Place(new Vector2(0.2f, 0.06f), new Vector2(0.8f, 0.94f));
            UIFactory.Shadow(card, 10, 0.6f);
            var accent = UIFactory.Panel("Accent", card.transform, P.Accent);
            accent.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -4), new Vector2(-40, 0));
            var content = UIFactory.Scroll("Scroll", card.transform, out _, 56, 22);
            ((RectTransform)content.parent.parent).Fill();
            if (!string.IsNullOrEmpty(title))
            {
                var tl = UIFactory.Label("Title", content, title.ToUpperInvariant(), 60, P.Accent, TextAnchor.UpperLeft);
                tl.font = UIFactory.TitleFont;
            }
            AutoReset();
            if (AutoPlay) StartCoroutine(SnapNextFrame(title));
            return content;
        }

        void CloseScreen()
        {
            UIFactory.Clear(overlay);
            overlay.gameObject.SetActive(false);
        }

        static void Paragraph(Transform parent, string text, int size = 30, Color? color = null) =>
            UIFactory.Label("P", parent, text, size, color ?? P.Text);

        static void Heading(Transform parent, string text)
        {
            var h = UIFactory.Label("H", parent, "\n" + text.ToUpperInvariant(), 44, P.Accent, TextAnchor.UpperLeft);
            h.font = UIFactory.TitleFont;
        }

        void ShowError(string msg)
        {
            var content = OpenScreen("Something went wrong");
            Paragraph(content, msg);
        }

        // =====================================================================
        // UI construction (placeholder art: flat colours)
        // =====================================================================

        void BuildUI()
        {
            UIFactory.EnsureEventSystem();
            var canvas = UIFactory.CreateCanvas("GameCanvas", 0);
            canvas.transform.SetParent(transform, false);
            var root = canvas.transform;

            // Background photo layers, rain, light flicker, vignette (see SceneFX)
            fx.BuildBack(root);

            stage = UIFactory.Rect("Stage", root).Fill();

            // Character busts behind the HUD and dialogue
            cast.Build(stage, vis);
            overlays.Build(stage);

            // Location caption (top centre): phase, node type, scene description
            var sceneCard = UIFactory.Rect("SceneCard", stage).Place(new Vector2(0.36f, 0.62f), new Vector2(0.64f, 0.975f)); // between the top bars
            sceneCardGroup = sceneCard.gameObject.AddComponent<CanvasGroup>();
            sceneCardGroup.blocksRaycasts = false;
            UIFactory.VLayout(sceneCard.gameObject, 2, 0, TextAnchor.UpperCenter);
            phaseText = UIFactory.Shadow(UIFactory.Label("Phase", sceneCard, "", 54, P.Accent, TextAnchor.UpperCenter), 3, 0.9f);
            phaseText.font = UIFactory.TitleFont;
            typeText = UIFactory.Shadow(UIFactory.Label("Type", sceneCard, "", 20, new Color(1, 1, 1, 0.75f), TextAnchor.UpperCenter, FontStyle.Bold), 2, 0.9f);
            sceneText = UIFactory.Shadow(UIFactory.Label("SceneText", sceneCard, "", 26, new Color(0.9f, 0.92f, 0.96f, 0.92f), TextAnchor.UpperCenter, FontStyle.Italic), 2, 1f);

            // HP (top left) lives in the top bar, with quests, stats, sound and the menu button
            var bar = TopBar.Create(transform);
            hpLabel = bar.HpLabel; hpValue = bar.HpValue; hpFill = bar.HpFill;

            // Feedback strips (right, under the stats panel; moved in Update to follow its height)
            feedbackRoot = UIFactory.Rect("Feedback", stage).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-472, -572), new Vector2(-32, -188));
            UIFactory.VLayout(feedbackRoot.gameObject, 8, 0, TextAnchor.UpperRight);

            // Counters (top right) live in the top bar's stats bar (TopBar.SetStats)

            // Choices (centre)
            choicesRoot = UIFactory.Rect("Choices", stage).Place(new Vector2(0.24f, 0), new Vector2(0.76f, 0), new Vector2(0, 310), new Vector2(0, 720));
            var cv = UIFactory.VLayout(choicesRoot.gameObject, 12, 0, TextAnchor.LowerCenter);
            cv.childForceExpandHeight = false;
            choicesRoot.gameObject.SetActive(false);

            // Dialogue box (bottom)
            dialogue = UIFactory.RoundPanel("Dialogue", stage, new Color(0.02f, 0.03f, 0.06f, 0.86f), 1.4f).rectTransform;
            dialogue.Place(new Vector2(0.06f, 0), new Vector2(0.94f, 0), new Vector2(0, 26), new Vector2(0, 270));
            UIFactory.Shadow(dialogue.GetComponent<UnityEngine.UI.Image>(), 6, 0.5f);
            var accent = UIFactory.Panel("Accent", dialogue, P.Accent);
            accent.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -3), new Vector2(-30, 0));
            portrait = UIFactory.RoundPanel("Portrait", dialogue, Color.gray, 1.2f);
            portrait.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, -90), new Vector2(208, 90));
            portraitInitials = UIFactory.Label("Initials", portrait.transform, "", 64, new Color(1, 1, 1, 0.9f), TextAnchor.MiddleCenter);
            portraitInitials.font = UIFactory.TitleFont;
            portraitInitials.rectTransform.Fill();
            portraitArt = UIFactory.Panel("Art", portrait.transform, Color.white);
            portraitArt.rectTransform.Fill(22);
            portraitArt.preserveAspect = true;
            portraitArt.enabled = false;
            portraitEmotion = UIFactory.Label("Emotion", portrait.transform, "", 16, Color.white, TextAnchor.LowerCenter, FontStyle.Italic);
            portraitEmotion.rectTransform.Fill(6);
            namePlate = UIFactory.RoundPanel("NamePlate", dialogue, P.Accent, 0.5f);
            namePlate.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -8), new Vector2(380, 48));
            speakerText = UIFactory.Label("Speaker", namePlate.transform, "", 34, Color.white, TextAnchor.MiddleLeft);
            speakerText.font = UIFactory.TitleFont;
            speakerText.rectTransform.Fill(); speakerText.rectTransform.offsetMin = new Vector2(20, 0);
            UIFactory.Shadow(speakerText, 2, 0.6f);
            subtitleText = UIFactory.Shadow(UIFactory.Label("Subtitle", dialogue, "", 34, P.Text), 2, 0.7f);
            subtitleText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(48, 40), new Vector2(-48, -62));
            continueHint = UIFactory.Label("Continue", dialogue, "", 18, P.Muted, TextAnchor.LowerRight);
            continueHint.rectTransform.Fill(14);
            dialogue.gameObject.SetActive(false);

            // Source Check panel (content is built per node: phone, product label, or plain card)
            sourcePanel = UIFactory.Rect("SourceCheck", stage);
            sourcePanel.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(-330, 26), new Vector2(330, -26));
            var sc = UIFactory.Rect("Content", sourcePanel).Fill();
            sourcePanel.gameObject.SetActive(false);

            stage.gameObject.SetActive(false);

            overlay = UIFactory.Panel("Overlay", root, new Color(0, 0, 0, 0.55f)).rectTransform.Fill();
            overlay.gameObject.SetActive(false);

            play.Build(root, fx);
            fx.BuildFront(root, stage);

            toastPanel = UIFactory.RoundPanel("Toast", root, new Color(0.1f, 0.07f, 0.02f, 0.94f)).rectTransform;
            toastPanel.Place(new Vector2(0.3f, 1), new Vector2(0.7f, 1), new Vector2(0, -292), new Vector2(0, -212));
            toastText = UIFactory.Label("Text", toastPanel, "", 28, P.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            toastText.rectTransform.Fill(10);
            toastPanel.gameObject.SetActive(false);
        }
    }
}
