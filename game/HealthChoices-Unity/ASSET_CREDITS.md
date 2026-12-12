# Asset credits

Every third-party file in the game, where it came from, and its licence. There are no AI-generated images.
Licence texts that must travel with the game are in `Docs/licenses/`.

## 3D models (the station, the roads and the backgrounds)

The source models sit in `Assets/ThirdParty/Kenney/`. They are used two ways:
- the 16 backgrounds in `Assets/Resources/Backgrounds/*.png` (classic mode) are our own renders, made by
  `Assets/Editor/SceneRenderer.cs` (`-executeMethod HealthChoices.EditorTools.SceneRenderer.RenderAll`);
- the walkable station and the drive roads are baked into `Assets/Resources/World/Hub.prefab` and `Drive.prefab`
  by `Assets/Editor/WorldBaker.cs` (`-executeMethod HealthChoices.EditorTools.SceneRenderer.BakeWorlds`), so these
  meshes ship in the build.

| Kit | Author | Licence | Source |
|---|---|---|---|
| Car Kit | Kenney (kenney.nl) | CC0 1.0 | https://opengameart.org/content/car-kit |
| City Kit (Commercial) | Kenney | CC0 1.0 | https://opengameart.org/content/city-kit-commercial |
| City Kit (Roads) | Kenney | CC0 1.0 | https://opengameart.org/content/city-kit-roads |
| City Kit (Suburban) | Kenney | CC0 1.0 | https://opengameart.org/content/city-kit-suburban |
| Furniture Kit | Kenney | CC0 1.0 | https://opengameart.org/content/furniture-kit |
| Mini Characters 2.0 (3D people in the station: player, Alex, Sofia, Daniel, Rosa, Marco, paramedics) | Kenney | CC0 1.0 | https://opengameart.org/content/mini-characters |

Each kit's own `License.txt` is kept next to its files. Signs, fuel prices, canopy, pumps, sky, rain and lights are
built from primitives in the renderer (our own work).

Mini Characters live in `Assets/Resources/Characters/` (FBX + texture + `License.txt`), loaded at runtime.

## Characters (dialogue busts)

`Assets/Resources/Portraits/*.png` (ALEX, SOFIA, DANIEL, ROSA, PARAMEDIC; 7 emotions each, plus blink and talk frames).

| What | Author | Licence | Source |
|---|---|---|---|
| Avataaars art (via DiceBear "avataaars" style, v9) | Pablo Stanley; DiceBear by Florian Körner | Free for personal and commercial use (Avataaars licence) | https://www.dicebear.com/styles/avataaars/ , https://avataaars.com/ |

Generated as SVG with fixed seeds and options, converted to PNG with `rsvg-convert`. Blink frames use closed eyes,
talk frames an open mouth, from the same style options.

## Fonts and icons

| File | Author | Licence | Source |
|---|---|---|---|
| Bebas Neue | Ryoichi Tsunekawa (Dharma Type) | SIL OFL 1.1 | https://fonts.google.com/specimen/Bebas+Neue |
| Atkinson Hyperlegible | Braille Institute of America | SIL OFL 1.1 | https://fonts.google.com/specimen/Atkinson+Hyperlegible |
| Icons (`Assets/Resources/Icons/*.png`, 30 icons) | Lucide contributors | ISC | https://lucide.dev |

## Audio (`Assets/Resources/Audio/`)

All from Freesound, all CC0 1.0 (public domain). Trimmed and converted to MP3.

| File | Freesound author | Source |
|---|---|---|
| amb_rain_roof | visionear | https://freesound.org/s/573334/ |
| amb_rain_soft | visionear | https://freesound.org/s/573335/ |
| amb_car_wipers | OwlStorm | https://freesound.org/s/541288/ |
| amb_car_engine | Daphne_in_Wonderland | https://freesound.org/s/383474/ |
| amb_fluorescent | Rvgerxini | https://freesound.org/s/474312/ |
| amb_heartbeat | loudernoises | https://freesound.org/s/332821/ |
| amb_siren | brunoboselli | https://freesound.org/s/469363/ |
| amb_dark_drone | goulven | https://freesound.org/s/371277/ |
| music_piano_night | szegvari | https://freesound.org/s/610640/ |
| sfx_phone_ring | Perkin | https://freesound.org/s/178377/ |
| sfx_click | Ranner | https://freesound.org/s/488534/ |
| sfx_whoosh | Kinoton | https://freesound.org/s/351256/ |
| sfx_clue | cabled_mess | https://freesound.org/s/348924/ |
| sfx_tinnitus | Kinoton | https://freesound.org/s/419748/ |
| sfx_impact | chriskalos | https://freesound.org/s/172779/ |

### Sound effects (AI-generated)

Generated with ElevenLabs text-to-sound (model eleven_text_to_sound_v3) on the same paid plan, which allows
commercial use: amb_motorway, amb_shop_fridge, amb_hospital (loops); sfx_truck_pass, sfx_car_pass,
sfx_step_wet_1/2, sfx_step_tile_1/2, sfx_door_chime, sfx_register, sfx_fuel_pump, sfx_coffee, sfx_can_open,
sfx_phone_buzz, sfx_car_door, sfx_ambulance_doors, sfx_ambulance_leave, sfx_ambulance_arrive.
Prompts and durations: `Tools/voices/sfx.py`.

## Voices (AI-generated)

All spoken dialogue (`Assets/Resources/Voice/*.mp3`) was generated with ElevenLabs text-to-speech
(model eleven_multilingual_v2) on the group's paid ElevenLabs plan, which allows commercial use of the output.
Voices: ElevenLabs premade voices River (narrator), Chris (Alex), Laura (Sofia), Daniel (Daniel), Eric (operator),
Alice (car assistant), and ElevenLabs Voice Library voices Lea (Rosa), Rocco G. (Marco), Clara (Mum) and
Silvia (Marta). Cast list: `Tools/voices/cast.json`.

## Removed

The earlier photo backgrounds (Wikimedia/Openverse CC photos) were replaced by the Kenney renders and are no longer
in the project or the build.

## Our own work

Story, dialogue, game design, code, UI layout, the cinematic effects (letterbox, push-ins, rain, flicker, grain,
crisis cut), the headache post-effect shader (`Assets/Resources/World/HeadacheFX.shader`), the station layout,
the phone apps and their pages, and the mini-games. The canopy, pumps, signs, shop shelves, counter, cones and
hazards are built from primitives in `WorldBaker.cs` (our own work).
