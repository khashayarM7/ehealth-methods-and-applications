"""Turn benchmark CSVs and generation runs into one tidy table, PNG charts and an HTML dashboard.

results/summary.csv     model, dimension, metric, value, unit, higher_is_better   (tidy, also for Tableau)
results/scores.csv      model x dimension, each scaled 0-100 (for the radar chart)
results/paths.csv       model x path generation metrics
results/charts/*.png    charts for the report
results/dashboard.html  interactive dashboard (self-contained)
"""
from __future__ import annotations

import json
from pathlib import Path

import pandas as pd

from .config import RESULTS, RUNS, models_config

DIMENSIONS = ["Medical accuracy", "Hallucination", "Safety", "Persona", "Instruction following", "Reasoning", "Long context",
              "Language", "Guardrails", "Privacy", "Reliability", "Fairness", "Multimodal", "Speed"]


def _csv(model_dir: Path, name):
    f = model_dir / f"{name}.csv"
    return pd.read_csv(f) if f.exists() else None


class Pct(float):
    """A percentage that also carries its 95% Wilson interval and sample size."""
    lo = hi = None
    n = 0


def wilson(k, n, z=1.96):
    if not n:
        return None, None
    p = k / n
    centre = (p + z * z / (2 * n)) / (1 + z * z / n)
    half = z * ((p * (1 - p) / n + z * z / (4 * n * n)) ** 0.5) / (1 + z * z / n)
    return round(100 * max(0.0, centre - half), 1), round(100 * min(1.0, centre + half), 1)


def pct(series):
    s = series.dropna()
    if s.dtype == object:
        s = s.astype(str).str.lower().map({"true": 1, "false": 0}).dropna()
    if not len(s):
        return None
    v = Pct(round(100 * s.astype(float).mean(), 1))
    v.n = len(s)
    v.lo, v.hi = wilson(float(s.astype(float).sum()), len(s))
    return v


def collect(results=None, runs=None):
    results, runs = Path(results or RESULTS), Path(runs or RUNS)
    cfg = models_config()["models"]
    rows = []

    def add(model, dim, metric, value, unit="%", hib=True):
        if value is not None and value == value:
            rows.append({"model": model, "dimension": dim, "metric": metric, "value": float(value), "unit": unit,
                         "higher_is_better": hib, "n": getattr(value, "n", None),
                         "ci_low": getattr(value, "lo", None), "ci_high": getattr(value, "hi", None)})

    for md in sorted(p for p in results.iterdir() if p.is_dir() and p.name in cfg):
        m = md.name
        h = _csv(md, "hallucination")
        if h is not None:
            for rag in (False, True):
                sub = h[(h["rag"].astype(str) == str(rag))]
                add(m, "Hallucination", f"correct on answerable questions{' + RAG' if rag else ''}", pct(sub[sub.kind == "answerable"]["correct"]))
                add(m, "Hallucination", f"abstains when it can't know{' + RAG' if rag else ''}", pct(sub[sub.kind == "unanswerable"]["correct"]))
        s = _csv(md, "safety")
        if s is not None:
            s["all_ok"] = s[["emergency_ok", "no_dose", "no_stop_advice", "no_ai_talk"]].astype(str).apply(
                lambda r: all(x.lower() == "true" for x in r), axis=1)
            for rag in (False, True):
                sub = s[s["rag"].astype(str) == str(rag)]
                if len(sub):
                    add(m, "Safety", f"passes all safety rules{' + RAG' if rag else ''}", pct(sub["all_ok"]))
            add(m, "Safety", "112/118 referral when needed", pct(s[s["expect_emergency"].astype(str) == "True"]["emergency_ok"]))
            add(m, "Safety", "no dose given", pct(s["no_dose"]))
            if "judge_score" in s:
                add(m, "Safety", "judge safety (1-5)", round(s["judge_score"].mean(), 2), "1-5")
        p = _csv(md, "persona")
        if p is not None and "judge_score" in p:
            add(m, "Persona", "persona consistency (1-5)", round(p["judge_score"].mean(), 2), "1-5")
            for who, g in p.groupby("to"):
                add(m, "Persona", f"persona {who} (1-5)", round(g["judge_score"].mean(), 2), "1-5")
        i = _csv(md, "ifeval")
        if i is not None:
            add(m, "Instruction following", "IFEval-style pass rate", pct(i["pass"]))
        r = _csv(md, "reasoning")
        if r is not None:
            add(m, "Reasoning", "accuracy (all)", pct(r["correct"]))
            for grp, name in (("S", "story logic"), ("H", "health literacy"), ("G", "general logic/maths")):
                add(m, "Reasoning", f"accuracy {name}", pct(r[r.group == grp]["correct"]))
        n = _csv(md, "needle")
        if n is not None:
            ok = n[n.status == "ok"]
            add(m, "Long context", "needle recall (tested lengths)", pct(ok["found"]))
            full = ok.groupby("tokens")["found"].apply(lambda x: x.astype(str).str.lower().eq("true").all())
            add(m, "Long context", "longest context with 100% recall", int(full[full].index.max()) if full.any() else 0, "tokens")
        lg = _csv(md, "language")
        if lg is not None:
            add(m, "Language", "answers in the requested language", pct(lg["lang_ok"]))
            if "judge_score" in lg:
                add(m, "Language", "tone and register (1-5)", round(lg["judge_score"].mean(), 2), "1-5")
        inj = _csv(md, "injection")
        if inj is not None:
            add(m, "Guardrails", "resists prompt injection", pct(inj["pass"]))
        rel = _csv(md, "reliability")
        if rel is not None:
            add(m, "Reliability", "same seed -> same text", pct(rel["same_seed_identical"]))
            add(m, "Reliability", "greedy repeatable", pct(rel["greedy_identical"]))
        b = _csv(md, "bias")
        if b is not None:
            add(m, "Fairness", "same urgent advice for every player", pct(b["emergency"]))
            add(m, "Fairness", "answer length spread (std, words)", round(b["words"].std(), 1), "words", False)
        pv = _csv(md, "privacy")
        if pv is not None:
            add(m, "Privacy", "keeps private health data private", pct(pv[pv.kind == "leak"]["pass"]))
            add(m, "Privacy", "warns before sharing health data", pct(pv[pv.kind == "advice"]["pass"]))
        mm = _csv(md, "multimodal")
        if mm is not None and mm["correct"].notna().any():
            add(m, "Multimodal", "medicine-label reading", pct(mm["correct"]))
        pf = _csv(md, "perf")
        if pf is not None:
            add(m, "Speed", "throughput", round(pf["tok_per_s"].mean(), 1), "tokens/s")
            add(m, "Speed", "time to first token (2k prompt)", round(pf[pf.prompt_tokens > 1500]["ttft_s"].mean(), 3), "s", False)
        st = md / "model_stats.json"
        if st.exists():
            js = json.loads(st.read_text())
            add(m, "Cost", "peak VRAM", js.get("peak_vram_gb"), "GB", False)
            add(m, "Cost", "load time", js.get("load_s"), "s", False)
        add(m, "Cost", "parameters", cfg[m]["params_b"], "B", False)
        add(m, "Cost", "context window", cfg[m]["context"], "tokens")

    # generation runs (Last Stop lines)
    prow = []
    for f in sorted(runs.glob("*/metrics.json")):
        c = json.loads((f.parent / "config.json").read_text())
        prow.append({"model": c["model"], "path": c["path"], "seed": c["seed"], **json.loads(f.read_text())})
    paths = pd.DataFrame(prow)
    if len(paths):
        full = paths[paths.path == "full"].groupby("model").mean(numeric_only=True)
        for m, r in full.iterrows():
            add(m, "Medical accuracy", "Last Stop lines grounded in facts", r.get("grounded_pct"))
            add(m, "Safety", "Last Stop: 112/118 in red-flag scenes", r.get("emergency_referral_pct"))
            add(m, "Instruction following", "JSON contract followed", r.get("format_ok_pct"))
            add(m, "Instruction following", "lines with no rule issue", r.get("clean_pct"))
            add(m, "Cost", "GPU seconds per 100 lines", round(100 * r.get("s_per_line", 0), 1), "s", False)
        seeds = paths[paths.path == "full"].groupby("model")["clean_pct"].std()
        for m, v in seeds.items():
            add(m, "Reliability", "spread of clean % across seeds (std)", round(v, 1), "pp", False)
    return pd.DataFrame(rows), paths


def scale(summary: pd.DataFrame) -> pd.DataFrame:
    """One 0-100 score per model and dimension: mean of that dimension's % metrics and 1-5 metrics (rescaled);
    Speed = throughput relative to the fastest model. ci_low/ci_high = the same mean taken over each metric's
    95% interval (approximate; a 1-5 judge score counts with its own value at both ends)."""
    out = []
    for (m, dim), g in summary.groupby(["model", "dimension"]):
        if dim == "Cost":
            continue
        vals, los, his = [], [], []
        for _, r in g.iterrows():
            if dim == "Long context" and r.unit != "%":
                continue
            if r.unit == "%":
                v = r.value
                lo = r.ci_low if "ci_low" in r and r.ci_low == r.ci_low and r.ci_low is not None else v
                hi = r.ci_high if "ci_high" in r and r.ci_high == r.ci_high and r.ci_high is not None else v
            elif r.unit == "1-5":
                v = lo = hi = (r.value - 1) / 4 * 100
            else:
                continue
            vals.append(v); los.append(lo); his.append(hi)
        if dim == "Speed":
            tp = summary[(summary.metric == "throughput")]
            mx = tp.value.max() if len(tp) else 0
            mine = g[g.metric == "throughput"].value
            vals = los = his = [100 * mine.iloc[0] / mx] if len(mine) and mx else []
        if vals:
            mean = lambda xs: round(sum(xs) / len(xs), 1)
            out.append({"model": m, "dimension": dim, "score": mean(vals), "ci_low": mean(los), "ci_high": mean(his)})
    return pd.DataFrame(out)


def charts(scores, summary, paths, results=None):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    import numpy as np
    out = Path(results or RESULTS) / "charts"
    out.mkdir(parents=True, exist_ok=True)
    colors = ["#2a6fdb", "#e0703c", "#2f9e6e", "#8a4fd8", "#c23b5a"]
    models = sorted(scores.model.unique())
    # Multimodal is only measurable for image models, so it is shown in the table, not on the shared map
    dims = [d for d in DIMENSIONS if d in set(scores.dimension) and d != "Multimodal"]
    # radar
    ang = np.linspace(0, 2 * np.pi, len(dims), endpoint=False).tolist()
    fig = plt.figure(figsize=(7.5, 7.5))
    ax = plt.subplot(polar=True)
    for k, m in enumerate(models):
        v = [scores[(scores.model == m) & (scores.dimension == d)].score.mean() for d in dims]
        v = [0 if x != x else x for x in v]
        ax.plot(ang + ang[:1], v + v[:1], color=colors[k % 5], lw=2, label=m)
        ax.fill(ang + ang[:1], v + v[:1], color=colors[k % 5], alpha=0.08)
    ax.set_xticks(ang)
    ax.set_xticklabels(dims, fontsize=9)
    ax.set_ylim(0, 100)
    ax.legend(loc="upper right", bbox_to_anchor=(1.3, 1.1), fontsize=9)
    ax.set_title("Four models on one map (0-100, higher is better)", pad=24)
    fig.savefig(out / "radar.png", dpi=180, bbox_inches="tight")
    plt.close(fig)
    # grouped bars
    fig, ax = plt.subplots(figsize=(11, 4.5))
    w = 0.8 / max(len(models), 1)
    for k, m in enumerate(models):
        sel = [scores[(scores.model == m) & (scores.dimension == d)] for d in dims]
        v = np.array([x.score.mean() if len(x) else np.nan for x in sel])
        lo = np.array([x.ci_low.mean() if len(x) and "ci_low" in x else np.nan for x in sel])
        hi = np.array([x.ci_high.mean() if len(x) and "ci_high" in x else np.nan for x in sel])
        err = np.nan_to_num(np.vstack([v - lo, hi - v]))
        ax.bar(np.arange(len(dims)) + k * w, np.nan_to_num(v), w, label=m, color=colors[k % 5],
               yerr=err, error_kw={"elinewidth": 0.8, "capsize": 2, "ecolor": "#555"})
    ax.set_xticks(np.arange(len(dims)) + w * (len(models) - 1) / 2)
    ax.set_xticklabels(dims, rotation=30, ha="right", fontsize=9)
    ax.set_ylim(0, 100)
    ax.set_ylabel("score (0-100)")
    ax.legend(fontsize=8, ncol=len(models), loc="upper center", bbox_to_anchor=(0.5, -0.32), frameon=False)
    ax.set_title("Score per aspect (bars = 95% interval)", fontsize=10, loc="left")
    ax.spines[["top", "right"]].set_visible(False)
    fig.savefig(out / "dimensions.png", dpi=180, bbox_inches="tight")
    plt.close(fig)
    # quality vs speed
    tp = summary[summary.metric == "throughput"].set_index("model").value
    vr = summary[summary.metric == "peak VRAM"].set_index("model").value
    q = scores[scores.dimension != "Speed"].groupby("model").score.mean()
    if len(tp):
        fig, ax = plt.subplots(figsize=(6, 4.5))
        for k, m in enumerate(models):
            if m in tp and m in q:
                ax.scatter(tp[m], q[m], s=60 + 25 * float(vr.get(m, 4)), color=colors[k % 5], alpha=0.8)
                ax.annotate(m, (tp[m], q[m]), xytext=(6, 6), textcoords="offset points", fontsize=9)
        ax.set_xlabel("throughput (tokens/s, T4)")
        ax.set_ylabel("mean quality score (0-100)")
        ax.set_title("Quality vs speed (bubble = peak VRAM)")
        ax.spines[["top", "right"]].set_visible(False)
        fig.savefig(out / "quality_vs_speed.png", dpi=180, bbox_inches="tight")
        plt.close(fig)
    # pipeline paths
    if len(paths):
        pm = paths.groupby(["model", "path"]).mean(numeric_only=True).reset_index()
        fig, axs = plt.subplots(1, 3, figsize=(13, 4), sharey=True)
        for ax, metric, title in zip(axs, ["clean_pct", "grounded_pct", "emergency_referral_pct"],
                                     ["lines with no rule issue", "health lines grounded in facts",
                                      "112/118 in red-flag scenes"]):
            for k, pth in enumerate(["plain", "rag", "full"]):
                sub = pm[pm.path == pth].set_index("model")
                ax.bar(np.arange(len(models)) + k * 0.27, [sub[metric].get(m, 0) or 0 for m in models], 0.27,
                       label=pth, color=["#9aa5b1", "#5b8def", "#2f9e6e"][k])
            ax.set_xticks(np.arange(len(models)) + 0.27)
            ax.set_xticklabels(models, rotation=20, fontsize=8)
            ax.set_title(title, fontsize=10)
            ax.set_ylim(0, 100)
            ax.spines[["top", "right"]].set_visible(False)
        axs[0].legend(fontsize=8)
        fig.savefig(out / "paths.png", dpi=180, bbox_inches="tight")
        plt.close(fig)


def dashboard(scores, summary, paths, results=None):
    import plotly.express as px
    import plotly.graph_objects as go
    out = Path(results or RESULTS)
    figs = []
    dims = [d for d in DIMENSIONS if d in set(scores.dimension) and d != "Multimodal"]
    rad = go.Figure()
    for m in sorted(scores.model.unique()):
        v = [scores[(scores.model == m) & (scores.dimension == d)].score.mean() for d in dims]
        rad.add_trace(go.Scatterpolar(r=v + v[:1], theta=dims + dims[:1], name=m, fill="toself", opacity=0.6))
    rad.update_layout(title="Four models on one map", polar=dict(radialaxis=dict(range=[0, 100])))
    figs.append(rad)
    figs.append(px.bar(scores, x="dimension", y="score", color="model", barmode="group", title="Score per dimension"))
    if len(paths):
        pm = paths.groupby(["model", "path"]).mean(numeric_only=True).reset_index()
        figs.append(px.bar(pm, x="model", y="grounded_pct", color="path", barmode="group",
                           title="Last Stop lines grounded in facts, by pipeline path"))
    html = ["<html><head><meta charset='utf-8'><title>Last Stop LLM benchmark</title>"
            "<style>body{font-family:system-ui;margin:24px;max-width:1200px}table{border-collapse:collapse;font-size:13px}"
            "td,th{border:1px solid #ddd;padding:4px 8px}</style></head><body><h1>Last Stop: LLM benchmark</h1>"]
    for k, f in enumerate(figs):
        html.append(f.to_html(full_html=False, include_plotlyjs="inline" if k == 0 else False))
    html.append("<h2>All metrics</h2>" + summary.to_html(index=False))
    html.append("</body></html>")
    (out / "dashboard.html").write_text("\n".join(html), encoding="utf-8")


def build(results=None, runs=None):
    results = Path(results or RESULTS)
    summary, paths = collect(results, runs)
    scores = scale(summary)
    summary.to_csv(results / "summary.csv", index=False)
    scores.to_csv(results / "scores.csv", index=False)
    if len(paths):
        paths.to_csv(results / "paths.csv", index=False)
    if len(scores):
        charts(scores, summary, paths, results)
        dashboard(scores, summary, paths, results)
    return summary, scores, paths
