#!/usr/bin/env python3
"""
Voice-over generator for Last Stop (ElevenLabs).

Builds the list of every spoken line the game can show in the dialogue box (story lines from
stories.json + hub/drive/phone/persona lines), using the same line ids the game uses to find audio,
then asks ElevenLabs for each line and writes:

    Assets/Resources/Voice/{lineId}.mp3          the clip (VoicePlayer plays it)
    Assets/Resources/Voice/{lineId}_words.json   start time of each subtitle word (Karaoke uses it)

The API key is read from $ELEVENLABS_API_KEY, the project .env (git-ignored) or ~/.elevenlabs_key. It is never written anywhere.

    python3 Tools/voices/elevenlabs_voices.py lines            # write Docs/voice_lines_all.csv, print totals
    python3 Tools/voices/elevenlabs_voices.py voices           # list the voices on the account
    python3 Tools/voices/elevenlabs_voices.py gen [ids...]     # generate missing/changed lines (or only these ids)
    python3 Tools/voices/elevenlabs_voices.py gen --force ...  # regenerate even if unchanged

Casting (speaker -> voice id + settings) lives in Tools/voices/cast.json.
"""
import base64, csv, hashlib, json, os, re, ssl, sys, time, urllib.request, urllib.error

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SA = os.path.join(ROOT, "Assets", "StreamingAssets")
OUT = os.path.join(ROOT, "Assets", "Resources", "Voice")
CAST = os.path.join(os.path.dirname(__file__), "cast.json")
STATE = os.path.join(os.path.dirname(__file__), "state.json")
API = "https://api.elevenlabs.io"
# python.org builds on macOS ship without CA certs: use the system bundle when it exists
CTX = ssl.create_default_context(cafile="/etc/ssl/cert.pem") if os.path.exists("/etc/ssl/cert.pem") else None


def load(name):
    with open(os.path.join(SA, name), encoding="utf-8-sig") as f:
        return json.load(f)


# ---------------------------------------------------------------- line list (mirrors the game's ids)

def all_lines():
    rows = []

    def add(lid, speaker, emotion, text, say=None):
        if text and text.strip():
            rows.append(dict(id=lid, speaker=speaker, emotion=emotion or "neutral", text=text, say=say))

    # story (LineIds.Assign)
    for sc in load("stories.json")["scenarios"]:
        for n in sc.get("nodes", []):
            for i, l in enumerate(n.get("lines") or []):
                add(f"{n['id']}-L{i}", l.get("speaker"), l.get("emotion"), l.get("text"))
            for c, ch in enumerate(n.get("choices") or []):
                for r, l in enumerate(ch.get("reply") or []):
                    add(f"{n['id']}-C{c}-R{r}", l.get("speaker"), l.get("emotion"), l.get("text"))
            tc = n.get("timeoutChoice")
            if tc:
                for r, l in enumerate(tc.get("reply") or []):
                    add(f"{n['id']}-T-R{r}", l.get("speaker"), l.get("emotion"), l.get("text"))

    hub = load("hub_layer.json")
    # drive (DriveMode.cs)
    d = hub.get("drive", {})
    add("hub_nofuel", "NARRATOR", "tense", d.get("noFuelText"))
    add("hub_pullover", "NARRATOR", "tense", (d.get("pullOver") or {}).get("text") or "You pull over.")
    add("hub_drive_ambulance", "NARRATOR", "relieved",
        "You stay in the car, hazards on. Eight minutes later, blue lights fill the mirror.")
    for dest in d.get("destinations", []):
        a = (d.get("arrivals") or {}).get(dest.get("id"))
        if a: add("hub_arrive_" + dest["id"], "NARRATOR", "tense", a.get("text"))
    add("hub_crash", "NARRATOR", "alarmed", (d.get("crash") or {}).get("text") or "The car leaves the road.")
    add("hub_home_drift", "NARRATOR", "alarmed",
        "Back on the motorway, the lane markings double. You drift across the line and a truck horn blares, inches away.")

    # incoming phone calls (PhoneUI.cs): speaker = caller name upper-cased
    threads = hub.get("phone", {}).get("threads", {})
    for inc in hub.get("phone", {}).get("incoming", []):
        lines = threads.get(inc.get("thread") or "", [])
        spk = (inc.get("from") or "MUM").upper()
        for i, l in enumerate(lines):
            if l.get("options") or l.get("from") == "you": continue
            add(f"hub_call_{inc['thread']}_{i}", spk, "worried", l.get("text"))

    # hotspots (HubDirector.DoOption): shown as NARRATOR; a pure quote "Marco: \"...\"" is voiced by that person
    npc_names = {k: v.get("name", k) for k, v in load("personas.json").get("people", {}).items()}
    first_names = {v.split()[0]: k for k, v in npc_names.items()}
    for h in hub.get("hotspots", []):
        for i, o in enumerate(h.get("options", [])):
            t = o.get("text")
            if not t: continue
            m = re.match(r'^(\w+): "(.*)"$', t)
            if m and m.group(1) in first_names:
                add(f"hub_{h['id']}_{i}", first_names[m.group(1)], "neutral", t, say=m.group(2))
            else:
                add(f"hub_{h['id']}_{i}", "NARRATOR", "neutral", t)
        if h.get("notices"):
            add("hub_notices", "NARRATOR", "neutral", "The notice board: " + "  /  ".join(h["notices"]))

    # personas (HubDirector.ShowEvidence / AskHelp / Who)
    per = load("personas.json")
    kinds = list(per.get("kinds", {}).keys())
    for nid, p in per.get("people", {}).items():
        if nid not in hub.get("npcs", {}): continue
        reactions = p.get("reactions") or {}
        for k in kinds:
            r = reactions.get(k) or {"line": "Hm.", "delta": 0}
            delta = r.get("delta", 0)
            add(f"hub_{nid}_{k}", nid, "surprised" if delta > 0 else "angry" if delta < 0 else "neutral", r.get("line"))
        for h in p.get("help") or []:
            add(f"hub_{nid}_help_{h['id']}_yes", nid, "neutral", h.get("yes"))
            add(f"hub_{nid}_help_{h['id']}_no", nid, "angry", h.get("no") or "Sorry.")
        add(f"hub_{nid}_who", nid, "neutral", p.get("quote") or f"I'm {p.get('name')}.")

    seen, out = set(), []
    for r in rows:
        if r["id"] in seen: continue
        seen.add(r["id"]); out.append(r)
    return out


# ---------------------------------------------------------------- pronunciation (per subtitle word, so timings still map)

SAY = {
    "116117": "one-one-six, one-one-seven", "118": "one-one-eight", "23:40": "Twenty-three forty",
    "22:00": "ten at night", "A1": "A-one", "mg": "milligrams", "km": "kilometres", "10-12": "ten to twelve",
    "24h": "twenty-four hours", "1,20": "one euro twenty", "1,60": "one euro sixty", "/": ",",
}
KEEP_CAPS = {"ID", "ER", "OK", "TV", "BP", "ECG"}


def tts_words(display):
    """Subtitle words, and what the voice should say for each (same count, so word timings map back)."""
    words = display.split()
    out = []
    for w in words:
        m = re.match(r'^([\"\'(\[]*)(.*?)([\"\')\].,!?:;]*)$', w)
        pre, core, post = m.groups() if m else ("", w, "")
        if core in SAY: core = SAY[core]
        elif len(core) >= 2 and core.isalpha() and core.isupper() and core not in KEEP_CAPS: core = core.capitalize()
        out.append(pre + core + post)
    return words, out


# ---------------------------------------------------------------- API

def key():
    k = os.environ.get("ELEVENLABS_API_KEY")
    env = os.path.join(ROOT, ".env")  # written by `elevenlabs onboard`, git-ignored, never in a build
    if not k and os.path.exists(env):
        for ln in open(env):
            if ln.strip().startswith("ELEVENLABS_API_KEY="):
                k = ln.split("=", 1)[1].strip().strip('"').strip("'")
    if not k:
        p = os.path.expanduser("~/.elevenlabs_key")
        if os.path.exists(p): k = open(p).read().strip()
    if not k: sys.exit("No API key: set ELEVENLABS_API_KEY or put it in ~/.elevenlabs_key")
    return k


def call(path, body=None, method=None):
    req = urllib.request.Request(API + path, data=json.dumps(body).encode() if body is not None else None,
                                 method=method or ("POST" if body is not None else "GET"))
    req.add_header("xi-api-key", key()); req.add_header("Content-Type", "application/json")
    for attempt in range(5):
        try:
            with urllib.request.urlopen(req, timeout=120, context=CTX) as r:
                return json.loads(r.read())
        except urllib.error.HTTPError as e:
            msg = e.read().decode(errors="replace")[:400]
            if e.code in (429, 500, 502, 503) and attempt < 4: time.sleep(2 + attempt * 3); continue
            raise SystemExit(f"HTTP {e.code} on {path}: {msg}")
        except urllib.error.URLError:
            if attempt < 4: time.sleep(2 + attempt * 3); continue
            raise


def word_times(tts_list, alignment):
    """Start time of each word: find each spoken word, in order, in the alignment's characters."""
    chars = alignment["characters"]; starts = alignment["character_start_times_seconds"]
    joined = "".join(chars)
    times, cur = [], 0
    for w in tts_list:
        token = re.sub(r"^[^\w]+", "", w) or w
        i = joined.find(token[: max(1, min(len(token), 6))], cur)
        if i < 0: return None
        times.append(round(starts[i], 3)); cur = i + 1
    return times


def gen(only=None, force=False):
    cast = json.load(open(CAST))
    state = json.load(open(STATE)) if os.path.exists(STATE) else {}
    os.makedirs(OUT, exist_ok=True)
    model = cast.get("model", "eleven_multilingual_v2")
    done = chars = 0
    for r in all_lines():
        if only and r["id"] not in only: continue
        c = cast["speakers"].get(r["speaker"]) or cast["speakers"]["NARRATOR"]
        display = r["text"]
        words, spoken = tts_words(display)
        if r["say"]:  # voiced quote: subtitle shows "Marco: "...""; the first word is the name (time 0)
            qw, qs = tts_words(r["say"])
            spoken_text = " ".join(qs)
            prefix = len(words) - len(qw)
        else:
            spoken_text = " ".join(spoken); prefix = 0
        settings = {**cast.get("defaults", {}), **c.get("settings", {}), **cast.get("emotions", {}).get(r["emotion"], {})}
        h = hashlib.sha1(json.dumps([spoken_text, c["voice_id"], model, settings], sort_keys=True).encode()).hexdigest()[:12]
        mp3 = os.path.join(OUT, r["id"] + ".mp3")
        if not force and state.get(r["id"]) == h and os.path.exists(mp3): continue
        body = {"text": spoken_text, "model_id": model, "voice_settings": settings, "seed": 7}
        res = call(f"/v1/text-to-speech/{c['voice_id']}/with-timestamps?output_format=mp3_44100_64", body)
        open(mp3, "wb").write(base64.b64decode(res["audio_base64"]))
        al = res.get("alignment") or res.get("normalized_alignment")
        t = word_times(qs if r["say"] else spoken, al) if al else None
        wj = os.path.join(OUT, r["id"] + "_words.json")
        if t is not None:
            t = [0.0] * prefix + t
            json.dump(t, open(wj, "w"))
        elif os.path.exists(wj): os.remove(wj)
        state[r["id"]] = h; json.dump(state, open(STATE, "w"), indent=0, sort_keys=True)
        done += 1; chars += len(spoken_text)
        print(f"{r['id']:<32} {r['speaker']:<9} {'' if t else '(no word times) '}{spoken_text[:60]}")
    print(f"generated {done} lines, {chars} characters")


def main():
    cmd = sys.argv[1] if len(sys.argv) > 1 else "lines"
    if cmd == "lines":
        rows = all_lines()
        path = os.path.join(ROOT, "Docs", "voice_lines_all.csv")
        with open(path, "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f); w.writerow(["line_id", "speaker", "emotion", "text"])
            for r in rows: w.writerow([r["id"], r["speaker"], r["emotion"], r["text"]])
        by = {}
        for r in rows: by.setdefault(r["speaker"], [0, 0]); by[r["speaker"]][0] += 1; by[r["speaker"]][1] += len(r["say"] or r["text"])
        for k, v in sorted(by.items(), key=lambda x: -x[1][1]): print(f"{k:<10} {v[0]:>4} lines {v[1]:>6} chars")
        print(f"total {len(rows)} lines, {sum(v[1] for v in by.values())} chars -> {path}")
    elif cmd == "voices":
        for v in call("/v1/voices")["voices"]:
            print(v["voice_id"], "|", v["name"], "|", v.get("category"), "|", json.dumps(v.get("labels")))
    elif cmd == "models":
        for m in call("/v1/models"): print(m["model_id"], m.get("can_do_text_to_speech"), m.get("name"))
    elif cmd == "user":
        s = call("/v1/user/subscription"); print(s.get("tier"), s.get("character_count"), "/", s.get("character_limit"))
    elif cmd == "gen":
        args = [a for a in sys.argv[2:] if not a.startswith("--")]
        gen(set(args) if args else None, "--force" in sys.argv)
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main()
