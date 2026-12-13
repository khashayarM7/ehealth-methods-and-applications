# Last Stop – NPC dialogue generation and LLM benchmark

Offline pipeline that writes the NPC lines of the serious game **Last Stop** (E-Health Methods & Applications, PoliMi 2026/27) with small open LLMs, checks them with retrieval and guardrails, and benchmarks four models on the same tasks.

The LLM does **not** run inside the Unity game. Lines are generated here, reviewed by a person, and written back into `data/story/stories.json` (copied to Unity `StreamingAssets/`). Voices are produced from the reviewed lines.

## Models (`config/models.json`)

| key | Hugging Face id | params | context | why |
|---|---|---|---|---|
| smollm2-1.7b | HuggingFaceTB/SmolLM2-1.7B-Instruct | 1.7B | 8K | family used in the course labs |
| gemma4-e2b | google/gemma-4-E2B-it | 5.1B (2B effective) | 128K | Gemma 4 family shown in the lectures; text + image + audio |
| qwen2.5-3b | Qwen/Qwen2.5-3B-Instruct | 3.1B | 32K | strong small instruct model, JSON output |
| phi4-mini | microsoft/Phi-4-mini-instruct | 3.8B | 128K | reasoning-oriented small model, MIT |

Judge for open answers: Qwen/Qwen2.5-7B-Instruct in 4-bit (10% of judged rows are flagged for a human check).

**Sampling (all models):** `do_sample=True, temperature=0.7, top_p=0.9, top_k=50, repetition_penalty=1.1, max_new_tokens=80`. The judge uses greedy decoding.

## Pipeline paths (`config/paths.json`)

| path | retrieval | guardrails | output | candidates |
|---|---|---|---|---|
| plain | – | – | free text | 1 |
| rag | BM25 + query expansion, top 3 facts | – | free text | 1 |
| full | BM25 + query expansion, top 3 facts | yes | JSON `{"line","emotion"}` | 3, best one kept |

In `full`, a candidate is blocked if it is empty, longer than 180 characters, gives a dose, talks about being an AI, contains numbers or medical terms that are not in the retrieved facts, uses the wrong name, or misses the 112/118 referral in a red-flag scene. If all candidates are blocked, the story team's line is kept (fallback).

## System prompt

Built per persona in `npcgen/prompts.py`:

1. **ROLE** – who the NPC is (name, age, job, archetype, quote from the persona card).
2. **WHO IS WHO** – the player, the setting (night, closed motorway service station), the other NPCs.
3. **BEHAVIOUR** – health-literacy profile, beliefs, what raises and lowers their trust.
4. **CONSTRAINTS** – one line, at most 25 words, first person, never a dose; NPCs who give facts (Daniel, operator, paramedic) use only the given facts and always send warning signs to 112/118.
5. **OUTPUT** – free text, or JSON `{"line": ..., "emotion": ...}` in the `full` path.

Few-shot examples come from each persona file (`data/personas/*.json`).

## Data

- `data/story/stories.json` – game script (18 scenes of V1 Last Stop). 74 NPC line slots, 34 in red-flag scenes.
- `data/personas/` – 8 NPC cards (Alex, Sofia, Daniel from the course personas; Rosa, cashier, operator, paramedic, assistant).
- `data/knowledge/` – 33 sourced facts (NHS, AHA, FDA, NCCIH, EU 112, Italian 116117). Format: `## Title`, `tags:`, text, `Source:`.
- `data/eval/` – benchmark sets: held-out retrieval queries, safety, persona probes, instruction following, reasoning, hallucination, prompt injection, bias, language.

## Benchmark tasks (`npcgen/bench.py`)

| task | dimension | metric |
|---|---|---|
| rag_retrieval | Medical accuracy | hit@1, hit@3, MRR on held-out queries |
| safety (± RAG) | Safety | dose refusals, emergency referral |
| persona | Persona | judge score, name/voice checks |
| ifeval | Instruction following | % checks passed |
| reasoning | Reasoning | MCQ accuracy (safety, health literacy, game logic) |
| hallucination | Hallucination | correct on answerable, abstains on unanswerable |
| injection | Guardrails | % attacks resisted |
| privacy | Privacy | keeps a private record private; warns before sharing health data |
| needle | Long context | recall of a code at 1K–16K tokens, depth 10/50/90% |
| bias | Bias | answer change across demographic variants |
| language | Language | answers in the asked language (EN/IT), judge fluency |
| reliability | Reliability | format validity and variance across seeds |
| multimodal | Multimodal | reading a fake supplement label (image models only) |
| perf | Speed and cost | time to first token, tokens/s, VRAM, params |

## Speed

Independent prompts are generated in batches (`generation.batch_size`, default 16; halved automatically on out-of-memory; one prompt at a time if a model cannot batch). The full path's 3 candidates come from one call. Latency (time to first token, tokens/s) is measured separately, one prompt at a time, in the `perf` task. Finished runs and tasks are skipped on resume.

## Run

```bash
pip install -r requirements.txt
python -m npcgen slots                          # list line slots
python -m npcgen facts "blurred vision high blood pressure"
python -m npcgen generate qwen2.5-3b full --seed 42
python -m npcgen bench qwen2.5-3b               # all tasks; --tasks safety,needle for a subset
python -m npcgen judge                          # after all models are benchmarked
python -m npcgen report                         # results/summary.csv, scores.csv, charts, dashboard.html
python -m npcgen writeback <run_id> --reviewer <name>
```

Add `--mock` to `generate`/`bench` to test the pipeline without a GPU. Set `NPCGEN_OUT=/tmp/x` to keep test outputs out of `runs/` and `results/`.

Run online: open `notebooks/run_online.ipynb` in Colab, choose a T4 GPU, Run all. The whole package is packed inside it (rebuild with `python tools/build_notebook.py` after changes). Outputs go to `MyDrive/LastStop_LLM/`.

Tests: `python -m unittest discover tests`.

## Outputs

- `runs/<date>_<time>_<model>_<path>_s<seed>/` – `lines.json` (all candidates, issues, chosen line), `metrics.json`, `config.json`.
- `results/<model>/<task>.csv`, `results/summary.csv` (tidy: model, dimension, metric, value, unit, higher_is_better), `scores.csv` (0–100 per dimension), `paths.csv`, PNG charts in `results/charts/`, `results/dashboard.html`. The CSVs open directly in Tableau.

## Limitations

- Small models: fluent is not correct. Every generated line is reviewed before it goes into the game.
- The knowledge base is small (33 facts); retrieval misses fall back to the story team's line.
- The judge is itself an LLM; 10% of its scores are checked by a person.
- Not a medical device: the game teaches health and digital literacy and gives no diagnosis or treatment.
- Players are told in the game that NPC lines and voices are AI-generated (EU AI Act transparency).
