# Last Stop: free-roam station, report (7 Dec 2026)

## What changed in the story flow

| Before (classic) | Now (hub mode, default for V1) |
|---|---|
| Nodes play one after another, in the order of `stories.json` | `v1_highway` plays while driving; then you walk the station and each node is an **encounter** you trigger (talk, get approached, use the phone, drive) |
| Time only moves on choices | A **night clock** (23:48 onwards) drives headache stages, NPC routines and the finale |
| Choices are the only input | Walking, hotspots, phone apps, mini-games and driving all set the same flags and counters the choices read |
| One route to the ending | Ignore, self-treat, ask a stranger, call 118 early or late, or drive off: all land in the story's own endings |

`stories.json` is untouched (ids, text, effects, checkpoints, endings). `hub_layer.json` only says where and when a node plays.
`-classic` still plays the old version.

## What you can explore

- **Forecourt:** pumps (prepaid pump 2), your car (glovebox: your empty amlodipine pack), map board, road edge, parked cars.
- **Shop:** fridges, energy drinks, coffee, table to sit, poster, notice board, Marco's counter (fuel, water, painkillers, charger, landline).
- **People:** Alex, Sofia, Daniel, Rosa, Marco, each with a clock routine, barks, reactions to what you do, approaches, and a "missed" note if you ignore them. Talk menu: their story node, "Show: evidence" (persona reaction), help, "Tell me about you".
- **Phone:** browser with 3 Source Check pages, 118, 116117, Mum's call, messages, HealthPal, health record (FSE), map.
- **Driving:** pharmacy (label game on arrival), hospital, home; truck, cones, standing water; pull over to call or rest.
- **Mini-games:** Source Check, HealthPal privacy, FSE sharing, 118 call under pressure, read the label, driving. All scored into EVID / PRIV / CLARITY / HP.
- **Personas:** `personas.json` table (in the README). Alex rewards transparency and rejects authority; Sofia rewards popularity and speed; Daniel rewards data and authority, distrusts views, and struggles with apps.

## Tested

Mac + Windows rebuilt (192 MB / 175 MB). Autoplay seeds covered: call early, gather + crisis + late call, Daniel's BP monitor, drive home (arrive), drive to the pharmacy (label game), hospital (collapse on the shoulder), pull over, crash. No exceptions in any log. Screenshots: `Docs/screens/h01-h14`.

Fixed in this round: the night clock only started after the first conversation; the car was hard to reach from the pumps; the bot could get stuck sitting; walk hints overlapped the sat-nav; a stale subtitle flashed before each new line; the autopilot now slows for junctions; shop camera, glow and HUD overlays.

## What remains

- Voices (all lines have ids; hub lines use `hub_*`).
- Hub mode covers V1 only; V2-V5 are classic.
- Not play-tested by a person yet: tuning of clock speed (7 s per minute), driving difficulty, mini-game timers.

## Risks

- **Pacing:** a real player may hit the gather finale before seeing much; raise `clock.secondsPerMinute` or `gatherAt` in `hub_layer.json` if so.
- **Driving is hard on purpose** (blur, drift); some players will crash every time. That is the message, but it can frustrate.
- **Build size** grew (world prefabs, 74 MB in the repo; ~190 MB app).
- **Kenney characters** have no sit or phone animations; poses are approximated.
- **Endings** still come from the story's HP bands, so a run that drove off can end "good" if HP stayed high.
