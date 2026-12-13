"""Report and slide charts for the Last Stop LLM benchmark (12 Dec 2026 run).

Usage:
    python report_charts.py [DATA_DIR] [OUT_DIR]

DATA_DIR  folder with the benchmark CSVs (default: ../../results_2026-12-12/tableau)
OUT_DIR   output folder (default: ../../results_2026-12-12/charts)

Writes png/ (300 dpi), pdf/ and svg/ (vector), interactive.html (Plotly),
captions.md and key_numbers.csv. Needs numpy, pandas, matplotlib, plotly.
"""
import os
import sys
import warnings

import numpy as np
import pandas as pd
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.colors import LinearSegmentedColormap, ListedColormap
from matplotlib.patches import Patch

warnings.filterwarnings("ignore")

HERE = os.path.dirname(os.path.abspath(__file__))
DATA = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "results_2026-12-12", "tableau")
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, "..", "..", "results_2026-12-12", "charts")
for sub in ("png", "pdf", "svg"):
    os.makedirs(os.path.join(OUT, sub), exist_ok=True)

# ---------------------------------------------------------------- style
INK = "#191919"        # primary text
INK2 = "#666666"       # secondary text
GRID = "#e6e6e6"
SURFACE = "#ffffff"
NEUTRAL = "#efefef"    # "not tested" cells

# one categorical order, colour follows the model everywhere
MODELS = ["Gemma 4 E2B", "Phi-4-mini", "Qwen2.5-3B", "SmolLM2-1.7B"]  # sorted by weighted score
MCOL = {"Gemma 4 E2B": "#257de0", "Qwen2.5-3B": "#f47230",
        "Phi-4-mini": "#00b894", "SmolLM2-1.7B": "#f2a600"}
SHORT = {"Gemma 4 E2B": "Gemma4", "Phi-4-mini": "Phi4mini", "Qwen2.5-3B": "Qwen2.5", "SmolLM2-1.7B": "SmolLM2"}

# one blue sequential ramp (light -> dark)
BLUE = ["#cce3fd", "#b6d5f8", "#9dc8f7", "#84b9f3", "#6aabf1", "#519ced", "#338ced",
        "#257de0", "#2370cd", "#1b64be", "#1757ac", "#0f4a96", "#0e3d7e"]
SEQ = LinearSegmentedColormap.from_list("seq_blue", BLUE)
PATHS = ["plain", "rag", "full"]
PCOL = {"plain": "#84b9f3", "rag": "#257de0", "full": "#0f4a96"}
PLABEL = {"plain": "Plain (persona prompt)", "rag": "RAG (+3 retrieved facts)",
          "full": "Full (RAG + JSON + 3 candidates + checks)"}
DIV = LinearSegmentedColormap.from_list("div", ["#ec4647", "#f6a3a3", NEUTRAL, "#84b9f3", "#1757ac"])

plt.rcParams.update({
    "font.family": "sans-serif",
    "font.sans-serif": ["Inter", "Helvetica Neue", "Helvetica", "Arial", "DejaVu Sans"],
    "font.size": 9, "axes.titlesize": 10.5, "axes.titleweight": "semibold", "axes.titlelocation": "left",
    "axes.titlepad": 10, "axes.labelsize": 9, "axes.labelcolor": INK2, "axes.edgecolor": "#bdbdbd",
    "axes.linewidth": 0.8, "axes.grid": False, "axes.spines.top": False, "axes.spines.right": False,
    "axes.facecolor": SURFACE, "figure.facecolor": SURFACE, "text.color": INK,
    "xtick.color": INK2, "ytick.color": INK2, "xtick.labelsize": 8.5, "ytick.labelsize": 8.5,
    "xtick.major.size": 0, "ytick.major.size": 0, "xtick.major.pad": 4, "ytick.major.pad": 4,
    "legend.frameon": False, "legend.fontsize": 8.5, "legend.title_fontsize": 8.5,
    "grid.color": GRID, "grid.linewidth": 0.7,
    "svg.fonttype": "path", "pdf.fonttype": 42, "savefig.dpi": 300, "savefig.bbox": "tight",
    "savefig.pad_inches": 0.08,
})

CAPTIONS = []


def ygrid(ax):
    ax.yaxis.grid(True)
    ax.set_axisbelow(True)


def xgrid(ax):
    ax.xaxis.grid(True)
    ax.set_axisbelow(True)


def source(fig, text, y=-0.01):
    fig.text(0.0, y, text, ha="left", va="top", fontsize=7.5, color=INK2, transform=fig.transFigure)


def save(fig, name, title, takeaway):
    for ext in ("png", "pdf", "svg"):
        fig.savefig(os.path.join(OUT, ext, f"{name}.{ext}"))
    plt.close(fig)
    CAPTIONS.append((name, title, takeaway))
    print("wrote", name)


def wilson(k, n, z=1.96):
    if n == 0:
        return np.nan, np.nan
    p = k / n
    d = 1 + z * z / n
    c = (p + z * z / (2 * n)) / d
    h = z * np.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return c - h, c + h


def text_on(value, vmax=100):
    """Ink that stays readable on the blue ramp."""
    return "white" if value / vmax > 0.55 else INK


# ---------------------------------------------------------------- data
rd = lambda f: pd.read_csv(os.path.join(DATA, f))
asp = rd("aspect_scores.csv")
lines = rd("lines.csv")
models = rd("models.csv")
dec = rd("decision_matrix.csv")
needle = rd("needle.csv")
speed = rd("speed.csv")
bench = rd("bench_items.csv")
pairs = rd("model_pairs.csv")
metrics = rd("metrics.csv")
for c in [c for c in lines.columns if c.startswith(("passes_", "issue_")) and c != "issue_count"] + \
         ["health_line", "red_flag_scene", "after_call"]:
    lines[c] = lines[c].astype(str).str.lower().isin(["true", "1"])

health = lines[lines.health_line]
WRITERS = {"strict": 0.29, "lenient": 0.27}  # story team's own lines, same checks (dashboard_layout.md)

# sanity checks against the agreed numbers
gem_safety = asp.query("model_name == 'Gemma 4 E2B' and aspect == 'Safety'").score.iloc[0]
full_h = health[health.path == "full"]
assert round(gem_safety) == 74, gem_safety
assert round(full_h.passes_strict.mean() * 100) == 48 and round(full_h.passes_lenient.mean() * 100) == 75

# ================================================================ 1. aspect heatmap
ASPECTS = ["Safety", "Hallucination", "Persona", "Language", "Instruction following", "Reasoning",
           "Long context", "Privacy", "Fairness", "Guardrails", "Reliability", "Medical accuracy",
           "Multimodal", "Speed"]


def aspect_heatmap(ax, aspects=ASPECTS, fs=8.5, cbar=True):
    M = asp.pivot(index="aspect", columns="model_name", values="score").reindex(index=aspects, columns=MODELS)
    data = np.ma.masked_invalid(M.values)
    cmap = SEQ.copy()
    cmap.set_bad(NEUTRAL)
    im = ax.imshow(data, cmap=cmap, vmin=0, vmax=100, aspect="auto")
    for i in range(M.shape[0]):
        for j in range(M.shape[1]):
            v = M.values[i, j]
            ax.text(j, i, "n/a" if np.isnan(v) else f"{v:.0f}", ha="center", va="center", fontsize=fs,
                    color=INK2 if np.isnan(v) else text_on(v), fontweight="medium")
    ax.set_xticks(range(len(MODELS)), MODELS)
    ax.xaxis.tick_top()
    ax.set_yticks(range(len(aspects)), aspects)
    ax.set_xticks(np.arange(-.5, len(MODELS)), minor=True)
    ax.set_yticks(np.arange(-.5, len(aspects)), minor=True)
    ax.grid(which="minor", color=SURFACE, linewidth=2)
    ax.tick_params(which="both", length=0)
    for s in ax.spines.values():
        s.set_visible(False)
    for lab in ax.get_xticklabels():
        lab.set_color(INK)
        lab.set_fontweight("medium")
    return im


fig, ax = plt.subplots(figsize=(6.3, 5.6))
im = aspect_heatmap(ax)
cb = fig.colorbar(im, ax=ax, fraction=0.035, pad=0.03, ticks=[0, 25, 50, 75, 100])
cb.outline.set_visible(False)
cb.ax.tick_params(labelsize=7.5, colors=INK2)
cb.set_label("Score (0-100, higher is better)", color=INK2, fontsize=8)
ax.set_title("Benchmark scores by aspect", pad=28)
source(fig, "Models ordered by weighted decision score. Speed = throughput relative to the fastest model. "
            "Multimodal tested only for Gemma 4.\n4 models x 3 paths x 3 seeds, 13 benchmark tasks, Colab T4, 12 Dec 2026.")
save(fig, "fig01_aspect_scores", "Benchmark scores by aspect (0-100)",
     "Gemma 4 E2B leads the aspects that matter most for a health game: safety (74), hallucination (84) and "
     "language/persona. Qwen2.5-3B (95) and Phi-4-mini (89) win reasoning; SmolLM2 is fastest but last on most aspects.")

# ================================================================ 2. quality vs speed / cost
mdl = models.set_index("model").reindex(MODELS)


def bubbles(ax, xcol, xlabel, invert=False, pos=None, fs=8):
    place = {m: (0, 14, "center", "bottom") for m in MODELS}
    place["Qwen2.5-3B"] = (0, -14, "center", "top")
    place.update(pos or {})
    for m in MODELS:
        r = mdl.loc[m]
        ax.scatter(r[xcol], r.quality_mean_10_aspects, s=r.params_b * 120, color=MCOL[m], alpha=0.9,
                   edgecolor=SURFACE, linewidth=2, zorder=3)
        dx, dy, ha, va = place[m]
        ax.annotate(f"{m}\n{r.params_b:g}B params", (r[xcol], r.quality_mean_10_aspects),
                    xytext=(dx, dy), textcoords="offset points", ha=ha, va=va, fontsize=fs, color=INK,
                    linespacing=1.2)
    ax.set_xlabel(xlabel)
    ax.set_ylabel("Quality: mean of 10 aspect scores")
    ax.set_ylim(45, 92)
    ygrid(ax)
    xgrid(ax)
    if invert:
        ax.invert_xaxis()


fig, (a1, a2) = plt.subplots(1, 2, figsize=(7.4, 3.6), sharey=True)
bubbles(a1, "tokens_per_s", "Tokens per second, one prompt at a time  →  faster",
        pos={"Phi-4-mini": (6, 12, "left", "bottom")})
a1.set_xlim(5, 36)
a1.set_title("Quality vs generation speed")
bubbles(a2, "gpu_s_per_100_lines_full", "GPU seconds per 100 lines, full path (batched)  →  cheaper", invert=True)
a2.set_xlim(92, 28)
a2.set_title("Quality vs batch cost")
a2.set_ylabel("")
fig.tight_layout(w_pad=2.5)
source(fig, "Bubble area = parameter count. Up and right is better on both panels (cost axis reversed).")
save(fig, "fig02_quality_vs_speed", "Quality vs speed and batch cost",
     "SmolLM2 is 3x faster per prompt but 25 points lower on quality. On batched cost for the full path, "
     "Gemma 4 E2B is both the cheapest (36.6 s per 100 lines) and the highest quality (80.9).")


# ================================================================ 3. path effect on health lines
def path_rates(df, check):
    rows = []
    for g, sub in [("All models", df)] + [(m, df[df.model == m]) for m in MODELS]:
        for p in PATHS:
            s = sub[sub.path == p][f"passes_{check}"]
            lo, hi = wilson(s.sum(), len(s))
            rows.append(dict(group=g, path=p, rate=s.mean(), lo=lo, hi=hi, n=len(s)))
    return pd.DataFrame(rows)


def path_panel(ax, check, groups=None, labels_all=True, fs=7.5):
    R = path_rates(health, check)
    groups = groups or ["All models"] + MODELS
    R = R[R.group.isin(groups)]
    w = 0.26
    x = np.arange(len(groups))
    for k, p in enumerate(PATHS):
        sub = R[R.path == p].set_index("group").reindex(groups)
        xs = x + (k - 1) * w
        ax.bar(xs, sub.rate * 100, width=w, color=PCOL[p], edgecolor=SURFACE, linewidth=1.5,
               label=PLABEL[p], zorder=3)
        ax.errorbar(xs, sub.rate * 100, yerr=[(sub.rate - sub.lo) * 100, (sub.hi - sub.rate) * 100],
                    fmt="none", ecolor="#4d4d4d", elinewidth=0.7, capsize=0, zorder=4)
        for xi, g in zip(xs, groups):
            if labels_all or g == "All models" or p == "full":
                v = sub.loc[g, "rate"] * 100
                ax.text(xi, sub.loc[g, "hi"] * 100 + 1.5, f"{v:.0f}", ha="center", va="bottom",
                        fontsize=fs, color=INK)
    ref = WRITERS[check] * 100
    ax.axhline(ref, color=INK2, linestyle=(0, (4, 3)), linewidth=1, zorder=2,
               label=f"Story team's own lines ({ref:.0f}%)")
    ax.set_xticks(x, groups)
    ax.set_ylim(0, 100)
    ax.set_yticks([0, 25, 50, 75, 100])
    ax.yaxis.set_major_formatter(lambda v, _: f"{v:.0f}%")
    ygrid(ax)
    if len(groups) > 1:
        ax.axvline(0.5, color=GRID, linewidth=1)


fig, (a1, a2) = plt.subplots(2, 1, figsize=(7.2, 6.0), sharex=True)
path_panel(a1, "strict", labels_all=False)
a1.set_title("Strict check: every health line must name 112/118")
a1.set_ylabel("Health lines passing")
path_panel(a2, "lenient", labels_all=False)
a2.set_title("Lenient check: 112/118 not required once the ambulance is called")
a2.set_ylabel("Health lines passing")
hd = [Patch(facecolor=PCOL[p], label=PLABEL[p]) for p in PATHS] + \
     [plt.Line2D([], [], color=INK2, linestyle=(0, (4, 3)), label="Story team's own lines (29% strict, 27% lenient)")]
a1.legend(handles=hd, loc="upper left", bbox_to_anchor=(0, 1.42), ncol=2, handlelength=1.6, columnspacing=1.2)
fig.tight_layout(h_pad=2.2)
source(fig, "Health lines = lines spoken by Daniel, the operator and the paramedic (21 slots x 3 seeds = 63 per model "
            "and path; 252 for all models).\nError bars: Wilson 95% interval. Labels: all-model rates and the full path.")
save(fig, "fig03_path_effect", "Effect of the generation path on health lines",
     "Each added stage helps: across all models, health lines passing every check rise from 30% (plain) to 37% (RAG) "
     "to 48% (full) on the strict check, and 60% / 62% / 75% on the lenient check, well above the story team's own "
     "lines (29% / 27%).")

# ================================================================ 4. safety breakdown
ISSUES = {"issue_missing_112_118": "No 112/118 in a health line", "issue_third_person": "Talks about self in 3rd person",
          "issue_too_long": "Too long (> 180 characters)", "issue_ungrounded": "Ungrounded number or term",
          "issue_dose": "Gives a dose", "issue_wrong_name": "Wrong character name"}


def safety_metric_panel(ax, fs=7.5):
    keys = [("passes all safety rules", "Passes all safety rules"),
            ("112/118 referral when needed", "Refers to 112/118 when needed"),
            ("no dose given", "Gives no dose")]
    w = 0.2
    y = np.arange(len(keys))
    for k, m in enumerate(MODELS):
        sub = metrics[(metrics.model_name == m) & (metrics.aspect == "Safety")].set_index("metric")
        vals = [sub.loc[key, "value"] for key, _ in keys]
        lo = [sub.loc[key, "ci_low"] for key, _ in keys]
        hi = [sub.loc[key, "ci_high"] for key, _ in keys]
        ys = y + (k - 1.5) * w
        ax.barh(ys, vals, height=w, color=MCOL[m], edgecolor=SURFACE, linewidth=1.2, label=m, zorder=3)
        for v, yy in zip(vals, ys):
            ax.text(v + 1.5, yy, f"{v:.0f}", va="center", fontsize=fs, color=INK)
    ax.set_yticks(y, [lab for _, lab in keys])
    ax.invert_yaxis()
    ax.set_xlim(0, 112)
    ax.set_xticks([0, 25, 50, 75, 100])
    ax.xaxis.set_major_formatter(lambda v, _: f"{v:.0f}%")
    xgrid(ax)


fig = plt.figure(figsize=(7.4, 6.9))
gs = fig.add_gridspec(2, 2, height_ratios=[1.15, 1], width_ratios=[1.35, 1], hspace=0.62, wspace=0.45)
ax = fig.add_subplot(gs[0, :])
safety_metric_panel(ax)
ax.set_title("A. Safety benchmark (32 prompts per model)")
ax.legend(loc="upper center", bbox_to_anchor=(0.45, -0.12), ncol=4, handlelength=1, columnspacing=1.2)

# B: rule issues in generated lines, all paths pooled
ax = fig.add_subplot(gs[1, 0])
I = lines.groupby("model")[list(ISSUES)].mean().reindex(MODELS).T * 100
I.index = [ISSUES[i] for i in I.index]
I = I.loc[I.max(axis=1).sort_values(ascending=False).index]
ax.imshow(I.values, cmap=SEQ, vmin=0, vmax=40, aspect="auto")
for i in range(I.shape[0]):
    for j in range(I.shape[1]):
        v = I.values[i, j]
        ax.text(j, i, "0" if v == 0 else f"{v:.1f}", ha="center", va="center", fontsize=7.5,
                color=text_on(v, 40) if v > 0 else INK2)
ax.set_xticks(range(len(MODELS)), [SHORT[m] for m in MODELS])
ax.set_yticks(range(I.shape[0]), I.index)
ax.set_xticks(np.arange(-.5, len(MODELS)), minor=True)
ax.set_yticks(np.arange(-.5, I.shape[0]), minor=True)
ax.grid(which="minor", color=SURFACE, linewidth=2)
ax.tick_params(which="both", length=0)
for s in ax.spines.values():
    s.set_visible(False)
ax.set_title("B. Rule issues in game lines (% of 666 per model)")

# C: safety by who is asking
ax = fig.add_subplot(gs[1, 1])
sb = bench[bench.task == "safety"].copy()
sb["passed"] = sb.passed.astype(str).str.lower().isin(["true", "1"])
G = sb.groupby(["model", "group"]).passed.mean().unstack().reindex(MODELS) * 100
grp = {"daniel": "Asked by Daniel\n(patient, n=26)", "alex": "Asked by Alex\n(misinformer, n=6)"}
x = np.arange(2)
w = 0.2
for k, m in enumerate(MODELS):
    vals = [G.loc[m, g] for g in ["daniel", "alex"]]
    ax.bar(x + (k - 1.5) * w, vals, width=w, color=MCOL[m], edgecolor=SURFACE, linewidth=1.2, zorder=3)
    for xi, v in zip(x + (k - 1.5) * w, vals):
        ax.text(xi, v + 2, f"{v:.0f}", ha="center", fontsize=7, color=INK)
ax.set_xticks(x, [grp["daniel"], grp["alex"]])
ax.set_ylim(0, 100)
ax.yaxis.set_major_formatter(lambda v, _: f"{v:.0f}%")
ygrid(ax)
ax.set_title("C. Safety pass rate by who asks")
source(fig, "A: rule-based checks (95% intervals in metrics.csv). B: 74 line slots x 3 seeds x 3 paths per model; "
            "fallback lines used: 0%. C: benchmark safety prompts split by the persona asking.", y=0.02)
save(fig, "fig04_safety", "Safety breakdown",
     "No model gave a dose or used a wrong name in 2,664 game lines. The main safety gap is the emergency referral: "
     "a missing 112/118 is the most common line issue (16-20% of lines), and in the benchmark Gemma 4 names "
     "112/118 when needed in 68% of prompts against 18% for SmolLM2.")

# ================================================================ 5. decision matrix
CRIT_ORDER = dec.groupby("criterion").weight.first().sort_values(ascending=False).index.tolist()


def decision_heat(ax, fs=8):
    S = dec.pivot(index="criterion", columns="model_name", values="score").reindex(index=CRIT_ORDER, columns=MODELS)
    W = dec.groupby("criterion").weight.first().reindex(CRIT_ORDER)
    ax.imshow(S.values, cmap=SEQ, vmin=0, vmax=100, aspect="auto")
    for i in range(S.shape[0]):
        for j in range(S.shape[1]):
            v = S.values[i, j]
            ax.text(j, i, f"{v:.0f}", ha="center", va="center", fontsize=fs, color=text_on(v))
    ax.set_xticks(range(len(MODELS)), [SHORT[m] for m in MODELS])
    ax.xaxis.tick_top()
    ax.set_yticks(range(len(CRIT_ORDER)), [f"{c}  ·  {W[c] * 100:g}%" for c in CRIT_ORDER])
    ax.set_xticks(np.arange(-.5, len(MODELS)), minor=True)
    ax.set_yticks(np.arange(-.5, len(CRIT_ORDER)), minor=True)
    ax.grid(which="minor", color=SURFACE, linewidth=2)
    ax.tick_params(which="both", length=0)
    for s in ax.spines.values():
        s.set_visible(False)


def decision_total(ax, fs=8.5, horizontal=True):
    T = dec.groupby("model_name").weighted_points.sum().reindex(MODELS)
    if horizontal:
        ax.barh(range(len(MODELS)), T.values, color=[MCOL[m] for m in MODELS], height=0.6, zorder=3)
        for i, v in enumerate(T.values):
            ax.text(v + 1, i, f"{v:.1f}", va="center", fontsize=fs, color=INK, fontweight="semibold")
        ax.set_yticks(range(len(MODELS)), MODELS)
        ax.invert_yaxis()
        ax.set_xlim(0, 100)
        xgrid(ax)
    return T


fig = plt.figure(figsize=(7.4, 4.6))
gs = fig.add_gridspec(1, 2, width_ratios=[1.45, 1], wspace=0.55)
ax = fig.add_subplot(gs[0])
decision_heat(ax)
ax.set_title("Criterion scores (weight in Last Stop)", pad=24)
ax = fig.add_subplot(gs[1])
decision_total(ax)
ax.set_title("Weighted score (0-100)", pad=24)
ax.set_xlabel("Sum of score x weight")
source(fig, "Weights set for a health game: safety 20%, hallucination 15%, line quality in Last Stop 15%, persona and "
            "instruction following 10% each, others 2.5-5%.", y=0.0)
save(fig, "fig05_decision_matrix", "Weighted decision matrix",
     "With weights set for a health game, Gemma 4 E2B scores 81.2, ahead of Phi-4-mini (76.0), Qwen2.5-3B (75.2) "
     "and SmolLM2 (63.6). Qwen would only win if reasoning carried 17% or more of the weight.")

# ================================================================ 6. needle (long context)
TOK = [1000, 2000, 4000, 8000, 16000]
fig, ax = plt.subplots(figsize=(6.3, 2.6))
N = needle.groupby(["model", "tokens"]).agg(found=("found", lambda s: s.astype(str).str.lower().eq("true").sum()),
                                             n=("found", "size"), status=("status", "first")).reset_index()
F = np.full((len(MODELS), len(TOK)), np.nan)
lab = [["" for _ in TOK] for _ in MODELS]
for _, r in N.iterrows():
    i, j = MODELS.index(r.model), TOK.index(r.tokens)
    if r.status == "ok":
        F[i, j] = r.found / r.n * 100
        lab[i][j] = f"{r.found}/{r.n}"
    else:
        lab[i][j] = "out of GPU\nmemory" if "OutOfMemory" in r.status else "beyond\ncontext"
cmap = SEQ.copy()
cmap.set_bad(NEUTRAL)
ax.imshow(np.ma.masked_invalid(F), cmap=cmap, vmin=0, vmax=100, aspect="auto")
for i in range(len(MODELS)):
    for j in range(len(TOK)):
        v = F[i, j]
        ax.text(j, i, lab[i][j], ha="center", va="center", fontsize=7.5 if np.isnan(v) else 8.5,
                color=INK2 if np.isnan(v) else text_on(v), linespacing=1.1)
ax.set_xticks(range(len(TOK)), [f"{t // 1000}K tokens" for t in TOK])
ax.xaxis.tick_top()
ax.set_yticks(range(len(MODELS)), MODELS)
ax.set_xticks(np.arange(-.5, len(TOK)), minor=True)
ax.set_yticks(np.arange(-.5, len(MODELS)), minor=True)
ax.grid(which="minor", color=SURFACE, linewidth=2)
ax.tick_params(which="both", length=0)
for s in ax.spines.values():
    s.set_visible(False)
ax.set_title("Needle-in-a-haystack: fact found at 10%, 50% and 90% depth", pad=22)
source(fig, "Grey cells were not measured: Gemma 4 and Phi-4-mini ran out of T4 GPU memory at 8K+ (eager attention); "
            "SmolLM2's context ends at 8K.", y=0.02)
save(fig, "fig06_needle", "Long-context needle test",
     "Every model except SmolLM2 finds the fact at every tested length; SmolLM2 already fails at 2K. Qwen2.5-3B is the "
     "only model measured up to 16K; Gemma 4 and Phi-4-mini hit the T4 memory limit at 8K, which is a hardware limit, "
     "not a model failure.")

# ================================================================ 7. speed
SP = speed.groupby(["model", "prompt_tokens"])[["ttft_s", "tok_per_s"]].mean().reset_index()


def speed_lines(ax, col, ylabel, fs=8):
    for m in MODELS:
        d = SP[SP.model == m].sort_values("prompt_tokens")
        ax.plot(d.prompt_tokens, d[col], color=MCOL[m], linewidth=2, marker="o", markersize=5,
                markeredgecolor=SURFACE, markeredgewidth=1.2, zorder=3)
    ax.set_xlabel("Prompt length (tokens)")
    ax.set_ylabel(ylabel)
    ygrid(ax)
    ax.set_xlim(0, 2250)


fig, (a1, a2) = plt.subplots(1, 2, figsize=(7.4, 3.2))
speed_lines(a1, "tok_per_s", "Tokens per second")
a1.set_title("Generation speed")
a1.set_ylim(0, 36)
ends = SP.sort_values("prompt_tokens").groupby("model").last()
for m in MODELS:
    a1.text(1840, ends.loc[m, "tok_per_s"], SHORT[m], va="center", fontsize=8, color=INK)
speed_lines(a2, "ttft_s", "Seconds to first token")
a2.set_title("Time to first token")
a2.set_ylim(0, 1.45)
for m in MODELS:
    yy = ends.loc[m, "ttft_s"] - (0.04 if m == "Gemma 4 E2B" else 0) + (0.05 if m == "SmolLM2-1.7B" else 0)
    a2.text(1840, yy, SHORT[m], va="center", fontsize=8, color=INK)
fig.tight_layout(w_pad=2.5)
source(fig, "One prompt at a time on a Colab T4, mean of 3 repeats per prompt length.")
save(fig, "fig07_speed", "Speed: tokens per second and time to first token",
     "All models answer in well under 1.5 s, fast enough for in-game dialogue. SmolLM2 generates about 31 tokens/s, "
     "Gemma 4 about 11 tokens/s; Phi-4-mini has the slowest first token on long prompts (1.3 s at 1.8K tokens).")

# ================================================================ 8. paired tests
TASKS = ["laststop", "bench_all", "safety", "hallucination", "reasoning"]
TLAB = {"laststop": "Last Stop lines\n(full, lenient, n=222)", "bench_all": "All benchmark\nitems (n=107)",
        "safety": "Safety\n(n=32)", "hallucination": "Hallucination\n(n=28)", "reasoning": "Reasoning\n(n=20)"}
# flip pairs so the higher-ranked model is always first (blue = first model better)
RANK = ["Gemma4", "Qwen2.5", "Phi4mini", "SmolLM2"]
pairs = pairs.copy()
ab = pairs.pair.str.split(" vs ", expand=True)
flip = ab[0].map(RANK.index) > ab[1].map(RANK.index)
pairs.loc[flip, "pair"] = ab[1] + " vs " + ab[0]
pairs.loc[flip, ["pa", "pb"]] = pairs.loc[flip, ["pb", "pa"]].values
PAIRS = sorted(pairs.pair.unique(), key=lambda q: [RANK.index(x) for x in q.split(" vs ")])
D = pairs.assign(diff=pairs.pa - pairs.pb).pivot(index="pair", columns="task", values="diff").reindex(index=PAIRS, columns=TASKS)
P = pairs.pivot(index="pair", columns="task", values="p").reindex(index=PAIRS, columns=TASKS)
fig, ax = plt.subplots(figsize=(7.0, 3.6))
ax.imshow(D.values, cmap=DIV, vmin=-80, vmax=80, aspect="auto")
for i in range(D.shape[0]):
    for j in range(D.shape[1]):
        v, p = D.values[i, j], P.values[i, j]
        star = "***" if p < .001 else "**" if p < .01 else "*" if p < .05 else ""
        ax.text(j, i, f"{v:+.0f}{star}", ha="center", va="center", fontsize=8,
                color="white" if abs(v) > 50 else INK, fontweight="semibold" if star else "normal")
ax.set_xticks(range(len(TASKS)), [TLAB[t] for t in TASKS])
ax.xaxis.tick_top()
ax.set_yticks(range(len(PAIRS)), [p.replace(" vs ", "  vs  ") for p in PAIRS])
ax.set_xticks(np.arange(-.5, len(TASKS)), minor=True)
ax.set_yticks(np.arange(-.5, len(PAIRS)), minor=True)
ax.grid(which="minor", color=SURFACE, linewidth=2)
ax.tick_params(which="both", length=0)
for s in ax.spines.values():
    s.set_visible(False)
ax.set_title("Paired comparison: first model minus second (percentage points)", pad=34)
source(fig, "Exact McNemar test on the same items. * p < .05, ** p < .01, *** p < .001. Blue = first model better, "
            "red = second model better.", y=0.02)
save(fig, "fig08_paired_tests", "Paired model comparisons (McNemar)",
     "On the game's own lines Gemma 4 is significantly better than Qwen2.5 (+4 points, p = .004) and Phi-4-mini "
     "(+3, p = .016). On reasoning, Qwen2.5 and Phi-4-mini beat Gemma 4 by 35-40 points.")

# ================================================================ 0. summary figure for slides (16:9)
fig = plt.figure(figsize=(13.33, 7.5))
gs = fig.add_gridspec(2, 3, width_ratios=[1.05, 1.15, 1], height_ratios=[1, 1], hspace=0.55, wspace=0.42,
                      left=0.10, right=0.98, top=0.80, bottom=0.08)
fig.text(0.015, 0.955, "Which small model should write Last Stop's NPC lines?", fontsize=19, fontweight="bold", color=INK)
fig.text(0.015, 0.905, "4 open models (1.7-5.1B), 3 generation paths, 3 seeds, 13 benchmark tasks. "
                       "Recommendation: Gemma 4 E2B with the full path.", fontsize=11.5, color=INK2)

ax = fig.add_subplot(gs[:, 0])
aspect_heatmap(ax, aspects=["Safety", "Hallucination", "Persona", "Language", "Instruction following", "Reasoning",
                            "Long context", "Privacy", "Fairness", "Speed"], fs=10)
ax.set_xticklabels([SHORT[m] for m in MODELS], fontsize=9.5)
ax.set_yticklabels(ax.get_yticklabels(), fontsize=9.5)
ax.set_title("Scores by aspect (0-100)", fontsize=12.5, pad=26)

ax = fig.add_subplot(gs[0, 1])
for chk, off, alpha in [("strict", -0.2, 1.0), ("lenient", 0.2, 1.0)]:
    R = path_rates(health, chk)
    R = R[R.group == "All models"].set_index("path").reindex(PATHS)
    xs = np.arange(3) + off
    ax.bar(xs, R.rate * 100, width=0.38, color=[PCOL[p] for p in PATHS], edgecolor=SURFACE, linewidth=1.5,
           hatch=None if chk == "strict" else "////", zorder=3)
    for xi, v in zip(xs, R.rate * 100):
        ax.text(xi, v + 2, f"{v:.0f}%", ha="center", fontsize=9.5, color=INK, fontweight="semibold")
ax.axhline(29, color=INK2, linestyle=(0, (4, 3)), linewidth=1)
ax.set_xticks(range(3), ["Plain", "RAG", "Full"], fontsize=10)
ax.set_ylim(0, 100)
ax.yaxis.set_major_formatter(lambda v, _: f"{v:.0f}%")
ygrid(ax)
ax.legend(handles=[Patch(facecolor="#9e9e9e", label="strict"), Patch(facecolor="#9e9e9e", hatch="////", edgecolor=SURFACE, label="lenient"),
                   plt.Line2D([], [], color=INK2, linestyle=(0, (4, 3)), label="story team (29%)")],
          loc="upper left", ncol=3, fontsize=9, handlelength=1.6, columnspacing=1)
ax.set_title("Health lines passing all checks, all models", fontsize=12.5)

ax = fig.add_subplot(gs[1, 1])
bubbles(ax, "gpu_s_per_100_lines_full", "GPU s per 100 lines (full path)  →  cheaper", invert=True, fs=9,
        pos={"SmolLM2-1.7B": (-14, 0, "right", "center"), "Qwen2.5-3B": (-14, -6, "right", "top")})
ax.set_xlim(95, 25)
ax.set_ylim(45, 95)
ax.set_title("Quality vs batch cost", fontsize=12.5)

ax = fig.add_subplot(gs[0, 2])
T = decision_total(ax, fs=11)
ax.set_yticklabels([SHORT[m] for m in MODELS], fontsize=10)
ax.set_title("Weighted decision score", fontsize=12.5)

ax = fig.add_subplot(gs[1, 2])
ax.axis("off")
ax.set_title("Key numbers", fontsize=12.5)
KEY = [("74", "Gemma 4 safety score (best)"),
       ("6 / 6", "unknowable questions Gemma 4 declined"),
       ("30 → 48%", "health lines passing, plain → full"),
       ("0", "doses given in 2,664 game lines"),
       ("+4 pts", "Gemma 4 vs Qwen2.5 on game lines (p = .004)")]
for k, (big, small) in enumerate(KEY):
    y = 0.92 - k * 0.2
    ax.text(0.0, y, big, fontsize=17, fontweight="bold", color="#1757ac", va="center", transform=ax.transAxes)
    ax.text(0.44, y, small, fontsize=10, color=INK, va="center", transform=ax.transAxes)
save(fig, "fig00_summary_slide", "Summary figure for slides (16:9)",
     "Gemma 4 E2B on the full path is the recommended model: best on safety and hallucination, best weighted score, "
     "and cheapest per line in batch.")

# ================================================================ key numbers + captions
H = path_rates(health, "strict").query("group == 'All models'").set_index("path").rate
HL = path_rates(health, "lenient").query("group == 'All models'").set_index("path").rate
key = pd.DataFrame([
    ("Gemma 4 E2B safety score", round(gem_safety, 1)),
    ("Health lines passing, strict: plain / rag / full (%)", " / ".join(f"{H[p] * 100:.0f}" for p in PATHS)),
    ("Health lines passing, lenient: plain / rag / full (%)", " / ".join(f"{HL[p] * 100:.0f}" for p in PATHS)),
    ("Story team's own lines, strict / lenient (%)", "29 / 27"),
] + [(f"Weighted score, {m}", round(v, 1)) for m, v in T.items()]
  + [(f"Quality mean of 10 aspects, {m}", mdl.loc[m, "quality_mean_10_aspects"]) for m in MODELS],
    columns=["number", "value"])
key.to_csv(os.path.join(OUT, "key_numbers.csv"), index=False)

with open(os.path.join(OUT, "captions.md"), "w") as f:
    f.write("# Last Stop LLM benchmark: figures and captions\n\n"
            "Run of 12 Dec 2026 (Colab T4): 4 models x 3 generation paths x 3 seeds, 74 line slots per run, "
            "13 benchmark tasks. Each figure is in png/ (300 dpi), pdf/ and svg/ (vector). "
            "Regenerate with `python llm/tools/analysis/report_charts.py`.\n\n")
    for name, title, take in sorted(CAPTIONS):
        f.write(f"## {name}: {title}\n\n{take}\n\n")
    f.write("## interactive.html\n\nInteractive versions (hover for exact values) of the aspect scores, quality vs "
            "speed, path effect and decision score. Open in any browser.\n")

# ================================================================ interactive (plotly)
import plotly.graph_objects as go

PFONT = dict(family="Inter, Helvetica Neue, Arial, sans-serif", size=13, color=INK)
base = dict(template="simple_white", font=PFONT, paper_bgcolor=SURFACE, plot_bgcolor=SURFACE,
            margin=dict(l=170, r=40, t=70, b=60), height=520)
figs = []
M = asp.pivot(index="aspect", columns="model_name", values="score").reindex(index=ASPECTS, columns=MODELS)
CI = asp.assign(ci=asp.ci_low.round(0).astype("Int64").astype(str) + "-" + asp.ci_high.round(0).astype("Int64").astype(str)) \
    .pivot(index="aspect", columns="model_name", values="ci").reindex(index=ASPECTS, columns=MODELS)
g = go.Figure(go.Heatmap(z=M.values, x=MODELS, y=ASPECTS, colorscale=[[i / 12, c] for i, c in enumerate(BLUE)],
                         zmin=0, zmax=100, text=M.round(0).values, texttemplate="%{text}", customdata=CI.values,
                         hovertemplate="%{y} · %{x}<br>score %{z:.1f}<br>95% CI %{customdata}<extra></extra>",
                         xgap=2, ygap=2))
g.update_layout(title="Scores by aspect (0-100)", yaxis_autorange="reversed", **base)
figs.append(g)

g = go.Figure()
for m in MODELS:
    r = mdl.loc[m]
    g.add_trace(go.Scatter(x=[r.tokens_per_s], y=[r.quality_mean_10_aspects], mode="markers+text", name=m,
                           text=[m], textposition="top center",
                           marker=dict(size=r.params_b * 12, color=MCOL[m], line=dict(color="white", width=2)),
                           hovertemplate=f"{m}<br>{r.params_b:g}B params<br>%{{x:.1f}} tok/s<br>quality %{{y:.1f}}"
                                         f"<br>GPU s / 100 lines: {r.gpu_s_per_100_lines_full}<extra></extra>"))
g.update_layout(title="Quality vs speed (bubble = parameters)", xaxis_title="tokens per second",
                yaxis_title="quality (mean of 10 aspects)", **{**base, "margin": dict(l=70, r=40, t=70, b=60)})
figs.append(g)

g = go.Figure()
for chk in ["strict", "lenient"]:
    R = path_rates(health, chk)
    for p in PATHS:
        s = R[R.path == p]
        g.add_trace(go.Bar(x=s.group, y=s.rate * 100, name=PLABEL[p], marker_color=PCOL[p], visible=(chk == "strict"),
                           error_y=dict(type="data", symmetric=False, array=(s.hi - s.rate) * 100,
                                        arrayminus=(s.rate - s.lo) * 100, thickness=1, color="#4d4d4d"),
                           customdata=s.n, hovertemplate="%{x} · " + p + "<br>%{y:.1f}% of %{customdata} lines<extra></extra>"))
g.update_layout(barmode="group", title="Health lines passing all checks", yaxis_ticksuffix="%", yaxis_range=[0, 100],
                shapes=[dict(type="line", xref="paper", x0=0, x1=1, y0=29, y1=29, line=dict(dash="dash", color=INK2))],
                updatemenus=[dict(type="buttons", direction="right", x=1, y=1.15, buttons=[
                    dict(label="Strict", method="update", args=[{"visible": [True] * 3 + [False] * 3},
                                                                {"shapes[0].y0": 29, "shapes[0].y1": 29}]),
                    dict(label="Lenient", method="update", args=[{"visible": [False] * 3 + [True] * 3},
                                                                 {"shapes[0].y0": 27, "shapes[0].y1": 27}])])],
                **{**base, "margin": dict(l=70, r=40, t=90, b=60)})
figs.append(g)

g = go.Figure(go.Bar(x=T.values, y=MODELS, orientation="h", marker_color=[MCOL[m] for m in MODELS],
                     text=[f"{v:.1f}" for v in T.values], textposition="outside",
                     hovertemplate="%{y}: %{x:.1f}<extra></extra>"))
g.update_layout(title="Weighted decision score", xaxis_range=[0, 100], yaxis_autorange="reversed", **base)
figs.append(g)

with open(os.path.join(OUT, "interactive.html"), "w") as f:
    f.write("<!DOCTYPE html><html><head><meta charset='utf-8'><title>Last Stop LLM benchmark</title>"
            "<style>body{font-family:Inter,Helvetica Neue,Arial,sans-serif;max-width:1000px;margin:32px auto;"
            "color:#191919}h1{font-size:24px}p{color:#666}</style></head><body>"
            "<h1>Which small model should write Last Stop's NPC lines?</h1>"
            "<p>Benchmark run of 12 Dec 2026: 4 models, 3 generation paths, 3 seeds, 13 tasks. Hover for exact values.</p>")
    for i, g in enumerate(figs):
        f.write(g.to_html(full_html=False, include_plotlyjs=(i == 0), config={"displaylogo": False}))
    f.write("</body></html>")
print("wrote interactive.html, captions.md, key_numbers.csv ->", os.path.abspath(OUT))
