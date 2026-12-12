#!/usr/bin/env python3
"""
Sound effects for Last Stop, generated with ElevenLabs text-to-sound (same key as the voices: .env, git-ignored).

    python3 Tools/voices/sfx.py            # make the missing ones
    python3 Tools/voices/sfx.py name ...   # (re)make these

Files go to Assets/Resources/Audio/{name}.mp3 (amb_* loop, sfx_* one-shots). Credits: ASSET_CREDITS.md.
"""
import os, sys, json, urllib.request, urllib.error, ssl, time

sys.path.insert(0, os.path.dirname(__file__))
import elevenlabs_voices as ev  # key(), API, CTX

OUT = os.path.join(ev.ROOT, "Assets", "Resources", "Audio")

SOUNDS = {
    # quiet beds (looped)
    "amb_motorway":      ("Distant motorway traffic at night heard from a gas station forecourt, steady low whoosh of tyres on a wet road, light rain, no horns, no voices", 20, True),
    "amb_shop_fridge":   ("Small convenience store at night: low electrical hum of drinks fridges and a soft compressor, very quiet room tone, no music, no voices", 16, True),
    "amb_hospital":      ("Quiet hospital emergency room at night, soft ventilation hum and a slow steady heart monitor beep every second, distant, calm", 16, True),
    # one-shots
    "sfx_truck_pass":    ("A single heavy truck passing by on a wet motorway at night, doppler, rain spray, from left to right, fades out", 6, False),
    "sfx_car_pass":      ("A single car passing quickly on a wet road at night, tyre hiss, doppler, fades out", 4, False),
    "sfx_step_wet_1":    ("One single footstep of a sneaker on wet asphalt, close, short", 0.5, False),
    "sfx_step_wet_2":    ("One single soft footstep of a sneaker on a wet concrete puddle, close, short", 0.5, False),
    "sfx_step_tile_1":   ("One single footstep of a sneaker on a shop tile floor, close, short", 0.5, False),
    "sfx_step_tile_2":   ("One single soft footstep of a rubber sole on linoleum, close, short", 0.5, False),
    "sfx_door_chime":    ("Shop entrance door opening with a small electronic two-tone door chime ding-dong", 2, False),
    "sfx_register":      ("Cash register at a gas station counter: receipt printer and a card payment beep", 2, False),
    "sfx_fuel_pump":     ("Fuel pump nozzle filling a car tank, pump motor whirr, then a click as it stops", 4, False),
    "sfx_coffee":        ("Espresso machine grinding and pouring a short coffee into a paper cup", 4, False),
    "sfx_can_open":      ("Opening a cold soda can, pssht", 1, False),
    "sfx_phone_buzz":    ("Smartphone vibrating twice on a table, short notification buzz", 1, False),
    "sfx_car_door":      ("A car door closing with a solid thud, outdoors", 1.2, False),
    "sfx_ambulance_doors": ("Ambulance rear doors closing, two heavy metal door slams, outdoors in rain", 2, False),
    "sfx_ambulance_leave": ("Ambulance driving away fast on a wet road with siren wailing, doppler, fading into the distance", 9, False),
    "sfx_ambulance_arrive": ("Ambulance arriving and braking at a hospital entrance, siren winding down and stopping, engine idling", 6, False),
}


def make(name, prompt, dur, loop):
    body = {"text": prompt, "model_id": "eleven_text_to_sound_v3", "duration_seconds": dur, "prompt_influence": 0.55, "loop": loop}
    req = urllib.request.Request(ev.API + "/v1/sound-generation?output_format=mp3_44100_128", data=json.dumps(body).encode(), method="POST")
    req.add_header("xi-api-key", ev.key()); req.add_header("Content-Type", "application/json")
    for attempt in range(4):
        try:
            with urllib.request.urlopen(req, timeout=180, context=ev.CTX) as r:
                data = r.read()
            break
        except urllib.error.HTTPError as e:
            msg = e.read().decode(errors="replace")[:300]
            if e.code in (429, 500, 502, 503) and attempt < 3: time.sleep(3 + attempt * 4); continue
            raise SystemExit(f"{name}: HTTP {e.code} {msg}")
    open(os.path.join(OUT, name + ".mp3"), "wb").write(data)
    print(f"{name:<22} {dur:>4}s {'loop' if loop else ''}  {len(data)//1024} KB")


def main():
    only = sys.argv[1:]
    for name, (prompt, dur, loop) in SOUNDS.items():
        if only and name not in only: continue
        if not only and os.path.exists(os.path.join(OUT, name + ".mp3")): continue
        make(name, prompt, dur, loop)


if __name__ == "__main__":
    main()
