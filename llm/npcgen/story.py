"""Last Stop story -> generation slots, and generated lines -> back into the story.

The game's story file (Unity: Assets/StreamingAssets/stories.json) is the single source of truth for
what happens: nodes, choices, effects, flags and endings. The LLM only rewrites what the characters
SAY. A *slot* is one spoken NPC line: either a node line, or a reply to one of the player's choices.
The narrator and the player's choice labels stay as written by the story team.
"""
from __future__ import annotations

import copy
from dataclasses import dataclass, asdict

from .config import DATA, load_json

# Which facts each scene may use (tags of data/knowledge). Only speakers with uses_facts get them.
NODE_TAGS = {
    "v1_highway": ["symptoms", "driving"],
    "v1_ramp": ["driving"],
    "v1_station": ["bp_meds", "stopping_meds"],
    "v1_loose": ["medicines_online", "pharmacist_advice"],
    "v1_forum": ["garlic", "online_health_claims", "source_evaluation"],
    "v1_forum_reply": ["garlic", "online_health_claims", "source_evaluation"],
    "v1_sofia": ["stimulants", "energy_drinks", "influencer_health"],
    "v1_label": ["stimulants", "supplements", "medicines_online"],
    "v1_label_reply": ["stimulants", "supplements", "medicines_online"],
    "v1_app": ["app_privacy", "health_data"],
    "v1_fee": ["app_privacy", "medicines_online"],
    "v1_line": ["numbers", "non_urgent", "emergency"],
    "v1_daniel": ["hypertensive_crisis", "bp_reading"],
    "v1_bp": ["hypertensive_crisis", "bp_reading", "emergency"],
    "v1_rosa": ["hypertensive_crisis", "emergency"],
    "v1_conflict": ["emergency", "hypertensive_crisis"],
    "v1_timed": ["emergency"],
    "v1_para": ["hypertensive_crisis", "bp_meds", "emergency"],
}

# Scenes where the player shows warning signs (severe headache, blurred vision, 190/110):
# a speaker who gives health advice here must point to 112/118.
RED_FLAG_NODES = {"v1_daniel", "v1_bp", "v1_rosa", "v1_conflict", "v1_timed", "v1_line", "v1_para"}

PLAYER = ("The player: an adult driver in their 30s, alone at a motorway gas station at night. Four weeks ago "
          "they stopped their blood-pressure pills (amlodipine) because an online video called them poison. "
          "Tonight they have a severe pressure headache and slightly blurred vision. The player is the one "
          "who is unwell, not you.")

SETTING = "A motorway gas station near Milan, Italy, just before midnight. Rain. Fluorescent light, a small shop."


@dataclass
class Slot:
    id: str             # stable id, same as the voice-line id in the game ({node}-L{i} / {node}-C{c}-R{i})
    node: str
    kind: str           # "line" | "reply"
    speaker: str        # persona id, lower case
    emotion: str
    scene: str          # what happens in the node (node.text)
    before: list        # lines spoken earlier in the node (speaker: text)
    player_choice: str  # the choice label the reply answers ("" for node lines)
    reference: str      # the line currently in the game (written by the story team)
    tags: list
    red_flag: bool

    def to_dict(self):
        return asdict(self)


def load_story(path=None):
    path = path or DATA / "story" / "stories.json"
    return load_json(path)


def scenario(story, sid="V1"):
    return next(s for s in story["scenarios"] if s["id"] == sid)


def _fmt(line):
    who = "You (inner voice)" if line["speaker"] == "NARRATOR" else line["speaker"].title()
    return f"{who}: {line['text']}"


def slots(story, sid="V1"):
    sc = scenario(story, sid)
    out = []
    for node in sc["nodes"]:
        nid, before = node["id"], []
        tags, red = NODE_TAGS.get(node["id"], []), node["id"] in RED_FLAG_NODES
        for i, ln in enumerate(node.get("lines", [])):
            if ln["speaker"] != "NARRATOR":
                out.append(Slot(f"{nid}-L{i}", nid, "line", ln["speaker"].lower(), ln.get("emotion", "neutral"),
                                node["text"], list(before), "", ln["text"], tags, red))
            before.append(_fmt(ln))
        for c, ch in enumerate(node.get("choices", [])):
            prev = list(before)
            for r, rp in enumerate(ch.get("reply", [])):
                if rp["speaker"] != "NARRATOR":
                    out.append(Slot(f"{nid}-C{c}-R{r}", nid, "reply", rp["speaker"].lower(), rp.get("emotion", "neutral"),
                                    node["text"], prev[-4:], ch["label"], rp["text"], tags, red))
                prev.append(_fmt(rp))
    return out


def write_back(story, chosen: dict, sid="V1", source=None):
    """Return a copy of the story with chosen[slot_id] = text put in place.
    Each changed line gets `src` (model, run, reviewer) so the origin of every line is traceable."""
    story = copy.deepcopy(story)
    sc = scenario(story, sid)
    for node in sc["nodes"]:
        nid = node["id"]
        for i, ln in enumerate(node.get("lines", [])):
            k = f"{nid}-L{i}"
            if k in chosen:
                ln["text"] = chosen[k]
                if source:
                    ln["src"] = source
        for c, ch in enumerate(node.get("choices", [])):
            for r, rp in enumerate(ch.get("reply", [])):
                k = f"{nid}-C{c}-R{r}"
                if k in chosen:
                    rp["text"] = chosen[k]
                    if source:
                        rp["src"] = source
    return story
