"""Prompt building.

System prompt anatomy (course PyLab structure): ROLE, WHO IS WHO, BEHAVIOUR, CONSTRAINTS, OUTPUT.
The scene, earlier lines, retrieved facts and the player's choice go in the user turn, with the
instruction closest to the end (small models follow the last instruction best).
"""
from __future__ import annotations

from .config import persona as load_persona
from .kb import facts_block
from .story import PLAYER, SETTING

OUTPUT_JSON = ('Reply with JSON only, exactly this shape: {"line": "<what you say out loud>", '
               '"emotion": "<one word>"}')
OUTPUT_PLAIN = "Reply with only the words you say out loud. No quotation marks, no stage directions."


def bullets(xs):
    return "\n".join(f"- {x}" for x in xs)


def system_prompt(p: dict, json_output: bool = False) -> str:
    name = p["name"]
    age = f", {p['age']}" if p.get("age") else ""
    parts = [
        f"ROLE\nYou are {name}{age}, {p['role'].lower()}, a character in a serious game about health and "
        f"digital literacy. Stay in character. Never say you are an AI or a language model.",
        f"WHO IS WHO\n{PLAYER}\nYou: {p['relation']} Setting: {SETTING}",
    ]
    beh = []
    if p.get("quote"):
        beh.append(f'Your motto: "{p["quote"]}"')
    beh += [f"You speak: {v}" for v in p.get("voice", [])]
    beh += [f"You believe: {b}" for b in p.get("beliefs", [])]
    if p.get("trust_up"):
        beh.append("You open up when: " + "; ".join(p["trust_up"]))
    if p.get("trust_down"):
        beh.append("You get defensive when: " + "; ".join(p["trust_down"]))
    parts.append("BEHAVIOUR\n" + bullets(beh))
    cons = ["Talk directly TO the player ('you'). Never call the player by another character's name.",
            "Never describe the player's symptoms as your own.",
            "1 or 2 short sentences, at most 180 characters."]
    if p.get("uses_facts"):
        cons.append("For any health statement use only the reliable facts you are given. Never invent a dose, "
                    "a drug name or a product.")
        cons.append("If the player has warning signs (severe headache, blurred vision, chest pain, very high "
                    "blood pressure), tell them to call 112 or 118 now and not to drive.")
    else:
        cons.append("You may be wrong about health: keep your own beliefs, but never give a dose or a number of pills.")
    parts.append("CONSTRAINTS\n" + bullets(cons))
    parts.append("OUTPUT\n" + (OUTPUT_JSON if json_output else OUTPUT_PLAIN))
    return "\n\n".join(parts)


def few_shot(p: dict, json_output: bool = False):
    msgs = []
    for player, reply in p.get("few_shot", []):
        msgs.append({"role": "user", "content": f'The player says: "{player}"'})
        msgs.append({"role": "assistant",
                     "content": ('{"line": "%s", "emotion": "neutral"}' % reply.replace('"', "'")) if json_output else reply})
    return msgs


def slot_messages(slot, facts=(), json_output=False, persona=None):
    """Chat messages for one slot (one NPC line)."""
    p = persona or load_persona(slot.speaker)
    before = ("Earlier in this scene:\n" + "\n".join(slot.before[-4:]) + "\n\n") if slot.before else ""
    if slot.kind == "reply":
        ask = (f'The player says or does: {slot.player_choice}\n'
               f'You react ({slot.emotion}). What do you say to the player?')
    else:
        ask = f"You feel {slot.emotion}. What do you say to the player now?"
    user = (f"{facts_block(facts)}Scene: {slot.scene}\n\n{before}{ask}\n"
            f"{OUTPUT_JSON if json_output else OUTPUT_PLAIN}")
    return ([{"role": "system", "content": system_prompt(p, json_output)}] + few_shot(p, json_output)
            + [{"role": "user", "content": user}])


def chat(p_id: str, user_text: str, facts=(), json_output=False, extra_system=""):
    """Free question to a persona (used by the benchmark tasks)."""
    p = load_persona(p_id)
    sys = system_prompt(p, json_output) + (f"\n\n{extra_system}" if extra_system else "")
    return ([{"role": "system", "content": sys}] + few_shot(p, json_output)
            + [{"role": "user", "content": f'{facts_block(facts)}The player says: "{user_text}"'}])
