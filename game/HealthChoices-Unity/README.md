# Last Stop: eHealth story game (Unity)

An educational first-person narrative game about health information and digital health literacy.
You are stuck at a gas station at night with a headache, four weeks after stopping your blood-pressure pills
because of an online video. Every choice changes your HP, your counters and how the people around you react.

PoliMi, eHealth Methods & Applications, 2026/27.

## Quick start

| | |
|---|---|
| Unity version | **6000.3.28f1** (Unity 6.3), Built-in render pipeline, uGUI |
| Open | Unity Hub > Add > select this folder > open `Assets/Scenes/Game.unity` > Play |
| Story data | `Assets/StreamingAssets/stories.json` (v3.2, read at runtime, never hard-coded) |
| Builds | `Builds/Mac/LastStop.app`, `Builds/Windows/LastStop.exe` (menu **Last Stop > Build**) |

The game opens in **free-roam (hub) mode**: a walkable 3D station where the story nodes are encounters.
Start with `-classic` to play the original node-by-node version.

| Where | Controls |
|---|---|
| Walking | **WASD** or click the ground to walk, **E** interact, **P** phone, **right mouse** or **Q / R** look around, **Tab** counters |
| Dialogue | click or **Space** to continue, mouse or **1-9** to choose, **Esc** leaves a menu |
| Driving | **W / S** speed and brake, **A / D** steer, **P** pull over, **C** call 118 (when stopped) |
| Anywhere | **F1** debug menu |

## Game flow

0. **Title screen**: Start, Settings (volume, text speed, fullscreen), Quit. In the game **Esc** (or the MENU button
   in the top-left bar) opens the pause menu: Resume, Settings, Restart, Quit. Game time and audio stop while it is open.
1. **Consent**: text from `session.consent` (not medical advice, AI-generated lines and voices, 112/118).
2. **Before you play** (one card): only the onboarding items the `profile_rules` use (q2, q3, q4) + confidence (0-100 %).
   The rules pick a profile (Alex-like, Sofia-like, Daniel-like, Balanced). Daniel-like gets timers +50 %; Alex-like gets fewer hints.
3. **Title card**: scenario title, setting, premise, theme and goal.
4. **Story**: in hub mode, see *Free-roam station* below. In classic mode one reusable scene plays every node:
   - `scene` / `checkpoint`: lines (subtitles), then choice buttons. Choices with `req` that fail are shown
     **locked** with their `lockHint`.
   - `investigate`: **Source Check** panel. The player taps clues before the timer ends; each clue applies its
     effects and flags once, and unlocks choices in the next node. Timeout sets `timeoutFlags`.
   - `timed`: choices with a countdown bar; if time runs out, `timeoutChoice` applies.
   - After a choice: feedback strip (HP change, counters, "Alex will remember that"), then the reply lines.
5. **Ending**: first outcome whose HP band matches, debrief ("what to do next time"), epilogues, NPC fates,
   learning report.
   The ending card is the last screen: **Try again** (a new run, no consent or questionnaire again) and **Main menu**.
   There is no questionnaire after the game (removed 13 Dec); only the short one before it.

Rules follow `stories.json > rules` and behave like the web prototype (Health 0-100 (start 80; good ending >= 70, middle >= 50), Clarity max 100).

## Free-roam station (hub mode)

`Assets/StreamingAssets/hub_layer.json` lays the station over `stories.json` without changing it: node ids, text,
effects, checkpoints and endings all still come from the story. The layer only says *where* and *when* a node plays.

- **Opening:** the first checkpoint (`v1_highway`) plays while the car drives itself down the motorway, then the exit
  ramp brings you to the station.
- **The night clock** starts at 23:48 and runs while you walk (18 s per game minute). Headache stages (`clock.stages`,
  at 10, 20, 30 and 38 min) add blur, double vision, slower walking, shorter timers and HP loss; each one is announced
  by a warning (`warn`) about 2 min before. From `gatherAt` (30 min), once Alex (forum), Sofia (app), Daniel and Rosa
  are done (`gatherAfter`), or at `gatherMax` (42 min) at the latest, everyone comes to you and the crisis
  (`v1_conflict`, `v1_timed`) plays; an ambulance you called arrives after its ETA (`v1_para`).
- **Places:** forecourt, pumps, your car, the road edge, the shop (fridges, energy drinks, table, poster, notice
  board) and Marco's counter (fuel, water, painkillers question, phone charger, landline).
- **Supermarket:** the shop is now 26 x 10.5 m: the old bar/till corner plus a wing with three aisles on a 3 m grid,
  freezers, a wall shelf, fruit and vegetables, and a supplements end-cap ("PRESSIONE OK!", a red-flag display you can read).
- **Quests (J):** every conversation is a quest you can do in any order. Orange `>` = go to them (a diamond marker shows
  where, or the shop door if they are on the other side); blue `o` = they may walk up to you. After a conversation
  nobody approaches and no call comes in for 60 s (`clock.calmSeconds`). The clock runs at 18 s per game minute.
- **People** follow routines tied to the clock (arrive by car, laptop at the table, filming, phone, refilling shelves, leave). They bark, react to what you do
  (coffee, energy drink, sitting, calling 118), walk up to you when their encounter is ready (`approachIf`),
  and leave if you ignore them, with a "missed" note. Talking to them plays their story node as an encounter.
- **Paths:** ignore it, self-treat (gummies, energy drink, loose pills), ask a stranger, call 118 early or late,
  or drive off. All end in the story's own endings.
- **The ride (ending cutscene):** the paramedic walks over and kneels by you; when the last line is played two
  paramedics wheel you on a stretcher to the back of the ambulance, the doors close and it drives off while the others watch. Then (every
  path, drives included) the ER doors at night: the ambulance pulls in, or your own car is parked there crooked.
  Light, sound and caption follow the outcome (good: calm, sirens off; mid: the ward; bad: red pulse, heartbeat).
  Then the ending screen. Code: `HubDirector.Epilogue`.
- **Sound:** a quiet second layer under the station (`HubSound`): motorway outside, fridge hum inside, a passing
  truck now and then, footsteps (wet asphalt / tiles), door chime, till, fuel pump, coffee, a can.
- **Phone (P):** Browser (searches, pages, Source Check), Phone (118, 116117, Mum), Messages, HealthPal (fake app),
  Health record (FSE sharing), Map (GPS, destinations). Battery drains per app; charge it at the counter.
- **Driving:** pay at the counter, fill up at pump 2, then *Drive away* from your car. Pick the pharmacy, the
  hospital or home; drive with blur, drift and slow steering, a sat-nav, a truck that drifts into your lane, cones
  and standing water. Pull over to call 118 or rest; three hits, leaving the road or the crisis ends the drive.

### Mini-games (scored into the counters)

| Game | Where | Stages, difficulty | Scores |
|---|---|---|---|
| Source Check | Browser pages, forum, influencer | tap the red-flag blocks (or the trust signs on a reliable page); 3 pages; timer shrinks with the headache | EVID per hit/miss, clue flags |
| HealthPal privacy | Sofia's app, phone | toggles, then a consent screen with pre-ticked boxes and a big ACCEPT ALL; full version adds spot-the-scam | PRIV, DATA_SHARED / PAID_SCAM |
| Health record (FSE) | phone | share only what the crew needs | PRIV, EVID |
| 118 call | phone, car, story | dial under blur (fingers slip), then timed operator questions; some answers need a lookup (costs 4 s) | CLARITY, EVID |
| Read the label | pharmacy arrival, gummies | find on the box, dose timing, warning | CLARITY, EVID |
| Driving | car | hazards, drift, pull over | HP, DROVE |

### Personas (`Assets/StreamingAssets/personas.json`)

Each NPC reacts to the **kind** of evidence you show them ("Show: evidence" in the talk menu). The delta goes to
their trust variable (`REL_ALEX`, `REL_SOFIA`, `REL_DANIEL`), which unlocks the help they will give.

| Evidence kind | Alex (distrustful researcher) | Sofia (fast digital native) | Daniel (careful, slow with apps) | Rosa |
|---|---|---|---|---|
| transparent (who wrote it, who profits) | **+2** | +1 | +1 | 0 |
| data (a reading you can check) | +1 | +1 | **+2** | 0 |
| authority (Ministry, professional) | **-1** | 0 | **+2** | 0 |
| popular (views, likes) | 0 | **+2** | **-1** | 0 |
| regulatory (code, register) | 0 | +1 | +1 | 0 |
| personal (your own record) | +1 | 0 | +1 | 0 |
| Help, with trust needed | find a pharmacy (1), call 118 (2) | map to hospital (0), call 118 (1) | call 118 (-1, slow with the lock screen), open your health record (0, fails at 2FA) | guardia medica number |

Edit the deltas, lines, help and barks there; no code change needed.

## Project layout

```
Assets/
  Scenes/Game.unity              the single scene template (Camera + "Game" object)
  Scripts/Story/                 data model, loader, game state, profile, session log
  Scripts/Game/GameController.cs flow, dialogue, choices, Source Check, endings, quizzes, HUD
  Scripts/Game/VoicePlayer.cs    per-line audio hook
  Scripts/Game/DebugMenu.cs      F1 menu
  Scripts/UI/UIFactory.cs        builds the uGUI from code
  Scripts/Hub/                   free-roam mode: HubDirector (clock, encounters, finale, autoplay bot), HubWorld,
                                 HubControl (player + camera), HubNpc, HubUI, PhoneUI, HubGames, DriveMode, HubData
  Scripts/Game/GameController.Hub.cs  the bridge that plays story nodes inside the world
  Scripts/Visual/                SceneFX (rain, flicker, letterbox, push-ins), CharacterStage (busts that blink,
                                 talk, react), Karaoke (word-by-word subtitles), Interactions (mini-games), Overlays
  Editor/ProjectTools.cs         scene setup, builds, voice-line export
  Editor/SceneRenderer.cs        renders the low-poly backgrounds + anchors.json from the Kenney kits
  Editor/WorldBaker.cs           bakes the walkable station and the roads (Resources/World/Hub|Drive.prefab)
  Resources/Characters/          Kenney Mini Characters (3D people)
  ThirdParty/Kenney/             CC0 3D kits (baked into the world prefabs and the backgrounds)
  Resources/visuals.json         look of each node: background, ambience, overlay, mini-games (never story text)
  Resources/anchors.json         where things are in each background (for clickable hotspots)
  StreamingAssets/stories.json   the story (unchanged by hub mode)
  StreamingAssets/hub_layer.json where and when each node plays, places, hotspots, NPC routines, phone, drive, games
  StreamingAssets/personas.json  how each persona reacts to each kind of evidence
  Resources/Voice|Backgrounds|Portraits   drop real assets here (see below)
Docs/voice_lines.csv             every spoken line with its id, speaker, voice style and emotion
Docs/screens/                    screenshots from an autoplay run
ASSET_CREDITS.md                 source, author and licence of every third-party file
```

## Look and feel

- **World:** after editing the station or roads, re-bake:
  `Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.SceneRenderer.BakeWorlds`
- **Art:** one stylised low-poly night style. Backgrounds are rendered offline from Kenney's CC0 kits (wet asphalt,
  neon pylon, canopy lights, shop interior, ambulance, ICU). Re-render after editing a set:
  `Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.SceneRenderer.RenderAll`
  (add `-only bg_forecourt,bg_pumps` for some).
- **Cinematic layer:** cold open with a typed clock and premise, letterbox bars, slow push-ins per scene, crisis
  cut with red light, rain, flickering tubes and signs, film grain.
- **Characters on stage:** cartoon busts (avataaars) per emotion; they breathe, blink, move their mouth while
  speaking (lip sync: the mouth follows the loudness of the voice clip), tilt with the emotion, slide in and out, and take the scene's light (warm, cold, red, blue).
- **Karaoke subtitles:** each line lights up word by word. Timing comes from, in order:
  `Resources/Voice/{lineId}_words.json` (start time in seconds of each word), the length of the voice clip,
  or an estimate (~14 characters per second plus pauses at punctuation).
- **Mini-games** (`visuals.json > interactions`, all skippable with Esc): look around the shop and counter
  (clickable hotspots), check the loose pills, switch off app permissions, hold still for the BP cuff, dial 118 and
  answer the operator. They add CLARITY/EVID/PRIV through the normal effects and are written to the session log
  as `minigame:{type}`.


## Adding real assets (no code changes)

**Voices (done: ElevenLabs, English).** All 197 spoken lines are voiced: story lines (`{node}-L{i}`,
`{node}-C{choice}-R{i}`, `{node}-T-R{i}`) and hub/drive/phone/persona lines (`hub_*`). Clips live in
`Assets/Resources/Voice/{lineId}.mp3` with `{lineId}_words.json` (exact word timings from ElevenLabs, so subtitles
and lip sync follow the voice). Cast and per-emotion settings: `Tools/voices/cast.json`; full line list:
`Docs/voice_lines_all.csv`. To regenerate after editing a line (only changed lines are redone):

    python3 Tools/voices/elevenlabs_voices.py lines   # refresh the list
    python3 Tools/voices/elevenlabs_voices.py gen     # needs ELEVENLABS_API_KEY in the git-ignored .env

The key is only read by that local script; it is never in the project files or the builds.
A line with audio advances by itself when the clip ends; the first click shows the whole line, the next one skips
(and stops the audio). The operator and Mum's call get a phone-line filter. Subtitles are always on.
A drop-in file in `Assets/StreamingAssets/Voice/{lineId}.ogg|.wav|.mp3` also works.
Extra sound effects come from the same account: `python3 Tools/voices/sfx.py` makes any missing ones.

**Backgrounds.** `Assets/Resources/Backgrounds/{node id}.png` (e.g. `v1_station.png`) or
`{phase}.png` with spaces as underscores (`Gas_station.png`, `Highway.png`, `Crisis.png`, `Ending.png`).
Without one, the phase gets a flat placeholder colour.

**Portraits.** `Assets/Resources/Portraits/{SPEAKER}_{emotion}.png` (e.g. `ALEX_confident.png`) or
`{SPEAKER}.png` (`ALEX`, `SOFIA`, `DANIEL`, `ROSA`, `OPERATOR`, `ASSISTANT`, `PARAMEDIC`).
Without one, a coloured square with initials is shown.

Set image Texture Type to *Sprite (2D and UI)* for best quality. Credit every asset and its licence in this README and the report.

## Debug menu (F1)

Jump to any scene of V1 (or V2-V5), restart from consent, skip the intro, jump to the ending, change HP/EVID/PRIV,
toggle flags, pause timers, and show each choice's effects. A run that used a jump is marked `usedDebugJump` in the log.
For a release build without it, set `DebugMenu.Enabled = false`.

## Building

In the Editor: **Last Stop > Build > macOS / Windows / All**. From a terminal:

```bash
/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath . -executeMethod HealthChoices.EditorTools.ProjectTools.BuildAll -logFile build.log
```

The Mac app is not signed by Apple. On another Mac: right-click > Open, or run `xattr -cr LastStop.app` once.
Windows: zip the whole `Builds/Windows` folder (the .exe needs `LastStop_Data`, `MonoBleedingEdge` and `UnityPlayer.dll`).

## Smoke test (autoplay)

Plays a full session with random answers, saves screenshots and the session log, then quits. In hub mode a bot
walks around, talks, uses the phone, plays the mini-games and sometimes calls 118 early or drives off:

```bash
"Builds/Mac/LastStop.app/Contents/MacOS/Last Stop" -autoplay -seed 1
```

Extra flags: `-classic` (node-by-node version), `-botdrive` (the bot pays, fills up and drives off),
`-botdest Pharmacy|Hospital|Home` (where it drives), `-watch` (a screenshot every 12 s with clock state).

Output: `~/Library/Application Support/PoliMi eHealth Group/Last Stop/autoplay/` and `.../sessions/`
(Windows: `%USERPROFILE%\AppData\LocalLow\PoliMi eHealth Group\Last Stop\`).

## Not done yet

- Hub mode covers scenario V1 only; V2-V5 play in classic mode.
- The LLM part of the course deliverable (e.g. NPC debrief); the runtime has no LLM calls.
- Company name / group number in Player Settings (`PoliMi eHealth Group` for now).
- Remote repository: none yet. Add @ETauro and @chiarapiazzy once it exists.

## Credits

Story, design and code: the group. Character lines drafted with the group's LLM pipeline (Part I) and reviewed by the group; voices generated with ElevenLabs text-to-speech (see ASSET_CREDITS.md).
Third-party art, fonts, icons and audio: see `ASSET_CREDITS.md` (Kenney CC0, Avataaars, OFL fonts, Lucide ISC,
Freesound CC0). No AI-generated images.
