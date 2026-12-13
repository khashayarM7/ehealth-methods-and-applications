"""Build notebooks/run_online.ipynb: a one-click Colab notebook with the whole llm/ package packed inside.

python tools/build_notebook.py      (run again after any change to the code or data)
"""
import base64, io, json, tarfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SKIP = {"__pycache__", "runs", "results", "notebooks", ".git"}


def bundle() -> str:
    buf = io.BytesIO()
    with tarfile.open(fileobj=buf, mode="w:gz") as tar:
        for p in sorted(ROOT.rglob("*")):
            rel = p.relative_to(ROOT)
            if p.is_file() and not (set(rel.parts) & SKIP):
                tar.add(p, arcname=str(rel))
    return base64.b64encode(buf.getvalue()).decode()


def md(s):
    return {"cell_type": "markdown", "metadata": {}, "source": s.strip()}


def code(s, hide=False):
    meta = {"cellView": "form"} if hide else {}
    return {"cell_type": "code", "metadata": meta, "execution_count": None, "outputs": [], "source": s.strip()}


CELLS = [
    md("""# Last Stop: NPC dialogue pipeline and 4-model benchmark

**How to run:** Runtime → Change runtime type → **T4 GPU**, then Runtime → **Run all**.

What it does, in order:
1. Unpacks the pipeline code and data (everything is inside this notebook).
2. Runs each of the 4 models through the 3 paths (plain, rag, full) on the 74 NPC lines of Last Stop, for each seed.
3. Runs the 14 benchmark tasks on each model.
4. Scores the open answers with the judge model.
5. Builds the comparison: tables, charts, an interactive dashboard and tidy CSVs (Tableau-ready).

Outputs are saved to Google Drive in `MyDrive/LastStop_LLM/`. If Colab disconnects, Run all again: finished steps are skipped.
Full run: about 1–1.5 hours on a T4 (prompts are generated in batches). Set `QUICK = True` for a 10-minute check first."""),
    code("""#@title Settings
QUICK = False                     #@param {type:"boolean"}
SAVE_TO_DRIVE = True              #@param {type:"boolean"}
MODELS = ['smollm2-1.7b', 'gemma4-e2b', 'qwen2.5-3b', 'phi4-mini']
PATHS  = ['plain', 'rag', 'full']
SEEDS  = [42] if QUICK else [42, 7, 1234]
RUN_JUDGE = True"""),
    code("""#@title 1 · Unpack code, install libraries, check GPU
import base64, io, os, sys, tarfile, subprocess
WORK = '/content/llm'
os.makedirs(WORK, exist_ok=True)
tarfile.open(fileobj=io.BytesIO(base64.b64decode(BUNDLE)), mode='r:gz').extractall(WORK)
subprocess.run('pip -q install -U transformers accelerate bitsandbytes pandas matplotlib plotly pillow', shell=True, check=True)

if SAVE_TO_DRIVE:
    from google.colab import drive
    drive.mount('/content/drive')
    OUT = '/content/drive/MyDrive/LastStop_LLM' + ('_quick' if QUICK else '')
else:
    OUT = '/content/LastStop_LLM'
os.makedirs(OUT, exist_ok=True)
os.environ['NPCGEN_OUT'] = OUT
sys.path.insert(0, WORK); os.chdir(WORK)

import torch
assert torch.cuda.is_available(), 'No GPU: Runtime > Change runtime type > T4 GPU'
print('GPU:', torch.cuda.get_device_name(0), '| outputs ->', OUT)""", hide=True),
    code("""#@title 2 · Hugging Face sign-in (only if a model asks for it)
# Add a read token as a Colab secret named HF_TOKEN (key icon on the left). Skipped if absent.
try:
    from google.colab import userdata
    from huggingface_hub import login
    login(userdata.get('HF_TOKEN'))
    print('Signed in to Hugging Face')
except Exception as e:
    print('No HF_TOKEN secret, continuing without sign-in')""", hide=True),
    code("""#@title 3 · Self-test (no model needed)
!python -m unittest discover tests -q
from npcgen import story, kb
print(len(story.slots(story.load_story())), 'NPC line slots |', len(kb.load_facts()), 'facts')""", hide=True),
    code("""#@title 4 · Generate lines and run the benchmark, model by model
import gc, json
from npcgen import models, generate, bench, story

DONE = os.path.join(OUT, 'done.json')
done = set(json.load(open(DONE))) if os.path.exists(DONE) else set()
def mark(tag):
    done.add(tag); json.dump(sorted(done), open(DONE, 'w'))

slots = story.slots(story.load_story())
if QUICK:
    slots = slots[::6]          # 13 lines spread over the story
tasks = ['safety', 'ifeval', 'reasoning', 'privacy', 'perf'] if QUICK else None   # full run: all 14 tasks
import time
t_all = time.time()

for key in MODELS:
    todo = [(p, s) for p in PATHS for s in SEEDS if f'{key}|{p}|{s}' not in done]
    if not todo and f'{key}|bench' in done:
        print(key, 'already done'); continue
    print(f'=== {key} ===')
    t_model = time.time()
    m = models.load(key)
    for p, s in todo:
        _, met = generate.run(m, p, seed=s, slots=slots)
        print(f'  {p:5} seed {s}: clean {met["clean_pct"]}%  fallback {met["fallback_pct"]}%  '
              f'grounded {met["grounded_pct"]}%  {met["tok_per_s"]} tok/s')
        mark(f'{key}|{p}|{s}')
    if f'{key}|bench' not in done:
        bench.run_all(m, tasks)
        mark(f'{key}|bench')
    m.unload(); del m; gc.collect(); torch.cuda.empty_cache()
    print(f'  {key} finished in {(time.time() - t_model) / 60:.1f} min')
print(f'All models: {(time.time() - t_all) / 60:.1f} min')"""),
    code("""#@title 5 · Judge open answers (Qwen2.5-7B, 4-bit)
from npcgen import judge
if RUN_JUDGE and 'judge' not in done:
    j = models.load('judge')
    judge.judge_folder(j)
    j.unload(); del j; gc.collect(); torch.cuda.empty_cache()
    mark('judge')
print('10% of judged rows are marked human_check = TODO in results/<model>/persona.csv, language.csv, safety.csv')"""),
    code("""#@title 6 · Comparison: scores, paths, charts
from npcgen import report
from IPython.display import Image, display
summary, scores, paths = report.build()
print('Score per aspect (0-100)')
display(scores.pivot(index='dimension', columns='model', values='score').round(1))
print('Paths on the Last Stop lines (mean over seeds)')
cols = ['clean_pct', 'fallback_pct', 'grounded_pct', 'emergency_referral_pct', 'avg_words', 'tok_per_s']
display(paths.groupby(['model', 'path'])[[c for c in cols if c in paths]].mean().round(1))
for f in ['radar.png', 'dimensions.png', 'quality_vs_speed.png', 'paths.png']:
    p = os.path.join(OUT, 'results', 'charts', f)
    if os.path.exists(p): display(Image(p, width=720))"""),
    code("""#@title 7 · Download everything as one zip
import shutil
from google.colab import files
z = shutil.make_archive('/content/LastStop_LLM_outputs', 'zip', OUT)
print('Saved in Drive:', OUT)
files.download(z)"""),
    md("""## Output files
| File | What |
|---|---|
| `results/summary.csv` | every metric: model, aspect, metric, value, unit, higher_is_better (open in Tableau or Excel) |
| `results/scores.csv` | one 0–100 score per model and aspect |
| `results/paths.csv` | plain / rag / full per model on the Last Stop lines |
| `results/<model>/<task>.csv` | raw answers and checks per benchmark task |
| `results/charts/*.png`, `results/dashboard.html` | charts and the interactive dashboard |
| `runs/<run>/lines.json` | every generated line with its candidates, issues and chosen line |"""),
    code("#@title Packed code (do not edit; rebuilt by tools/build_notebook.py)\nBUNDLE = '__BUNDLE__'", hide=True),
]


def main():
    cells = [dict(c) for c in CELLS]
    packed = cells.pop()                      # move the bundle cell to run first, but keep it out of sight
    packed["source"] = packed["source"].replace("__BUNDLE__", bundle())
    cells.insert(1, packed)
    nb = {"cells": cells, "metadata": {"accelerator": "GPU", "colab": {"gpuType": "T4", "provenance": []},
          "kernelspec": {"display_name": "Python 3", "name": "python3"}, "language_info": {"name": "python"}},
          "nbformat": 4, "nbformat_minor": 0}
    out = ROOT / "notebooks" / "run_online.ipynb"
    out.write_text(json.dumps(nb, indent=1))
    print(out, f"{out.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
