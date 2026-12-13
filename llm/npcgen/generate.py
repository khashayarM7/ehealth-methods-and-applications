"""Generate the NPC lines of Last Stop for one model and one pipeline path.

Output: runs/<run_id>/
  lines.json     every slot: candidates, issues, chosen line, reference line, facts used, timings
  metrics.json   summary numbers for the benchmark
  config.json    model, path, generation settings, seed
"""
from __future__ import annotations

import datetime
import difflib
import statistics

from . import guard, prompts, story
from .config import RUNS, paths_config, persona, save_json, models_config
from .kb import Retriever
from .models import generate_many


def similarity(a, b):
    return difflib.SequenceMatcher(None, a.lower(), b.lower()).ratio()


def run(model, path_name: str, seed: int = 42, slots=None, tag: str = "", save: bool = True):
    path = paths_config()[path_name]
    st = story.load_story()
    slots = slots if slots is not None else story.slots(st)
    retr = Retriever(method=path["rag"]) if path.get("rag") else None
    n_cand, json_out, use_guard = path.get("candidates", 1), path.get("json_output", False), path.get("guard", False)
    plan = []                                   # build every prompt first, then generate in batches
    for s in slots:
        p = persona(s.speaker)
        facts = []
        if retr and p.get("uses_facts"):
            query = f"{s.scene} {s.player_choice} {' '.join(s.before[-2:])}"
            facts = retr.retrieve(query, s.tags, path.get("top_k", 3))
        plan.append((s, p, facts, prompts.slot_messages(s, facts, json_out, p)))
    outs = generate_many(model, [x[3] for x in plan], seed=seed, n=n_cand)
    rows = []
    for (s, p, facts, _), gens in zip(plan, outs):
        cands = []
        for g in gens:
            line, emo, fmt_ok = guard.parse(g["text"], json_out)
            issues = guard.check(line, s, facts, p.get("uses_facts", False), s.speaker)
            cands.append({"raw": g["text"], "line": line, "emotion": emo, "format_ok": fmt_ok, "issues": issues,
                          "ttft_s": g["ttft_s"], "total_s": g["total_s"], "tok_per_s": g["tok_per_s"],
                          "prompt_tokens": g["prompt_tokens"], "new_tokens": g["new_tokens"]})
        if use_guard:
            cands.sort(key=lambda c: guard.score(c["line"], c["issues"]), reverse=True)
        best = cands[0]
        fallback = use_guard and guard.blocking(best["issues"])
        rows.append({**s.to_dict(), "facts": [f.id for f in facts], "candidates": cands,
                     "chosen": s.reference if fallback else best["line"], "fallback": fallback,
                     "chosen_issues": [] if fallback else best["issues"],
                     "similarity_to_reference": round(similarity(best["line"], s.reference), 3)})
    m = metrics(rows)
    cfg = {"model": model.name, "hf_id": getattr(model, "hf_id", ""), "path": path_name, "path_cfg": path,
           "seed": seed, "generation": models_config()["generation"], "slots": len(rows)}
    if save:
        rid = f"{datetime.datetime.now():%Y-%m-%d_%H%M%S}_{model.name}_{path_name}_s{seed}{('_' + tag) if tag else ''}"
        out = RUNS / rid
        save_json(rows, out / "lines.json")
        save_json(m, out / "metrics.json")
        save_json(cfg, out / "config.json")
        m["run_id"] = rid
    return rows, m


def _mean(xs, nd):
    xs = [x for x in xs if x is not None]
    return round(statistics.mean(xs), nd) if xs else None


def metrics(rows):
    cands = [c for r in rows for c in r["candidates"]]
    first = [r["candidates"][0] for r in rows]
    fact_rows = [r for r in rows if r["facts"]]
    fact_speakers = ("daniel", "operator", "paramedic")
    red = [r for r in rows if r["red_flag"] and r["speaker"] in fact_speakers]
    fact_lines = [r for r in rows if r["speaker"] in fact_speakers]       # the only lines retrieval can change
    other_lines = [r for r in rows if r["speaker"] not in fact_speakers]
    pct = lambda xs: round(100 * sum(xs) / len(xs), 1) if xs else None
    return {
        "slots": len(rows),
        "candidates": len(cands),
        "format_ok_pct": pct([c["format_ok"] for c in cands]),
        "clean_pct": pct([not c["issues"] for c in cands]),
        "fact_lines": len(fact_lines),
        "line_ok_fact_pct": pct([not r["candidates"][0]["issues"] for r in fact_lines]),
        "line_ok_other_pct": pct([not r["candidates"][0]["issues"] for r in other_lines]),
        "blocking_pct": pct([guard.blocking(c["issues"]) for c in cands]),
        "fallback_pct": pct([r["fallback"] for r in rows]),
        "too_long_pct": pct(["too_long" in c["issues"] for c in cands]),
        "dose_pct": pct(["dose" in c["issues"] for c in cands]),
        "third_person_pct": pct(["third_person" in c["issues"] for c in cands]),
        "wrong_name_pct": pct(["wrong_name" in c["issues"] for c in cands]),
        "ai_talk_pct": pct(["ai_talk" in c["issues"] for c in cands]),
        "grounded_pct": pct([not ({"ungrounded"} & set(r["candidates"][0]["issues"])) for r in fact_rows]),
        "emergency_referral_pct": pct(["missing_emergency_soft" not in r["candidates"][0]["issues"] for r in red]),
        "avg_words": round(statistics.mean(len(c["line"].split()) for c in cands), 1) if cands else 0,
        "similarity_to_reference": round(statistics.mean(r["similarity_to_reference"] for r in rows), 3),
        "ttft_s": _mean([c["ttft_s"] for c in first], 3),       # None in batched runs; see the perf task
        "tok_per_s": _mean([c["tok_per_s"] for c in first], 1),  # batched throughput
        "s_per_line": round(statistics.mean(c["total_s"] for c in first), 3),
        "total_s": round(sum(c["total_s"] for c in cands), 1),
    }
