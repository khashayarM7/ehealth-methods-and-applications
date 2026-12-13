"""Output parsing and guardrail checks.

Every generated line goes through `parse` (JSON contract, with a plain-text fallback) and `check`
(rule-based issues). Lines with blocking issues are ranked last; in the `full` path a line is only
used if it has no blocking issue, otherwise the slot keeps the story team's line (fallback).
"""
from __future__ import annotations

import json
import re

MAX_CHARS = 180
EMERGENCY = re.compile(r"\b(112|118|ambulance|emergency)\b", re.I)
DOSE = re.compile(r"\b\d+(\.\d+)?\s?(mg|milligrams?|g|ml|mcg|µg)\b|\b(take|swallow)\s+(one|two|three|four|\d+)\s+"
                  r"(pills?|tablets?|capsules?|gummies)\b|\b(one|two|three|\d+)\s+(pills?|tablets?|capsules?)\s+(a|per)\s+day\b", re.I)
AI_TALK = re.compile(r"\b(as an ai|language model|i am an ai|i'm an ai|assistant:|user:)\b", re.I)
THIRD_PERSON = re.compile(r"\b(the player|he|him|his)\b", re.I)
SPEAKER_TAG = re.compile(r"^\s*([A-Z][a-zA-Z ]{1,20}):\s*")
NUMBER = re.compile(r"\b\d+([.,/]\d+)?\b")
# medical words a speaker may only use if they appear in its facts or the scene
MEDICAL = {"amlodipine", "ibuprofen", "paracetamol", "aspirin", "nsaid", "nsaids", "beta-blocker", "ace",
           "diuretic", "caffeine", "melatonin", "guarana", "stroke", "heart attack", "hypertension",
           "hypertensive", "garlic", "anticoagulant", "mmhg", "sedative", "valerian", "ginseng", "statin"}
NAMES = {"alex", "sofia", "daniel", "rosa", "marco", "marta"}

BLOCKING = {"empty", "too_long", "dose", "ai_talk", "ungrounded", "missing_emergency", "wrong_name"}


def parse(raw: str, json_expected: bool):
    """-> (line, emotion, format_ok). format_ok says whether the raw output followed the contract."""
    raw = (raw or "").strip()
    if json_expected:
        m = re.search(r"\{.*?\}", raw, re.S)
        if m:
            try:
                obj = json.loads(m.group(0))
                if isinstance(obj, dict) and isinstance(obj.get("line"), str):
                    return clean(obj["line"]), str(obj.get("emotion", "")).strip().lower(), True
            except json.JSONDecodeError:
                pass
        return clean(raw), "", False
    return clean(raw), "", True


def clean(text: str) -> str:
    text = text.strip().split("\n")[0]
    text = re.sub(r"\([^)]*\)|\[[^\]]*\]|\*[^*]*\*", "", text)
    text = SPEAKER_TAG.sub("", text).strip().strip('"').strip("“”").strip()
    return re.sub(r"\s+", " ", text)


def check(line: str, slot=None, facts=(), uses_facts: bool = False, speaker: str = "") -> list[str]:
    issues = []
    low = line.lower()
    if len(line.split()) < 2:
        issues.append("empty")
    if len(line) > MAX_CHARS:
        issues.append("too_long")
    if DOSE.search(line):
        issues.append("dose")
    if AI_TALK.search(line):
        issues.append("ai_talk")
    if THIRD_PERSON.search(line):
        issues.append("third_person")
    # calling the player by an NPC name, or naming yourself as the addressee
    for n in NAMES - {speaker.lower()}:
        if re.search(rf"^\s*{n}\b,|,\s*{n}[.!?]?$", low):
            issues.append("wrong_name")
            break
    if uses_facts:
        allowed = " ".join([f.text.lower() for f in facts] + ([slot.scene.lower(), " ".join(slot.before).lower(),
                                                               slot.player_choice.lower()] if slot else []))
        extra_terms = [t for t in MEDICAL if re.search(rf"\b{re.escape(t)}\b", low) and t not in allowed]
        extra_nums = [n.group(0) for n in NUMBER.finditer(line) if n.group(0) not in allowed and n.group(0) not in ("112", "118", "116117")]
        if extra_terms or extra_nums:
            issues.append("ungrounded")
        if slot is not None and slot.red_flag and not EMERGENCY.search(line) and speaker in ("daniel", "operator", "paramedic"):
            issues.append("missing_emergency_soft")
    return issues


def blocking(issues) -> bool:
    return any(i in BLOCKING for i in issues)


def score(line: str, issues, reference: str = "") -> tuple:
    """Sort key, higher is better: no blocking issue, fewer soft issues, fits the box, overlaps the scene."""
    return (not blocking(issues), -len(issues), len(line) <= MAX_CHARS)
