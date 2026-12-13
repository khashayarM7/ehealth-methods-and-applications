# Last Stop LLM benchmark: Tableau data package

Run: 12 Dec 2026, Colab T4. 4 models × 3 paths (plain, rag, full) × 3 seeds (42, 7, 1234), 74 line slots per run, 13 benchmark tasks per model, judge Qwen2.5-7B-Instruct (4-bit).
All files are UTF-8 CSV, one row per observation (long format). Join key between files: `model_id`.

## Files

| File | One row per | Rows |
|---|---|---|
| `lines.csv` | generated line (model × path × seed × slot) | 2,664 |
| `runs.csv` | run (model × path × seed) | 36 |
| `aspect_scores.csv` | model × aspect (0–100 score) | 53 |
| `metrics.csv` | model × raw metric | 169 |
| `bench_items.csv` | model × benchmark item | 939 |
| `model_pairs.csv` | task × model pair (paired test) | 30 |
| `decision_matrix.csv` | model × decision criterion | 48 |
| `models.csv` | model | 4 |
| `needle.csv` | model × context length × depth | 60 |
| `speed.csv` | model × prompt length × repeat | 36 |

## lines.csv

| Field | Type | Meaning |
|---|---|---|
| model_id, model | text | model key and display name |
| path | text | plain (persona prompt only), rag (+3 retrieved facts for health speakers), full (rag + JSON + 3 candidates + checks + fallback) |
| seed | int | sampling seed |
| slot_id | text | line slot in the V1 script (scene-line-choice) |
| scene | text | scene (node) of the V1 script, e.g. v1_bp, v1_para |
| speaker | text | NPC who says the line (persona) |
| red_flag_scene | bool | scene is part of the medical emergency |
| health_line | bool | speaker gives health information (daniel, operator, paramedic): the only lines retrieval changes |
| after_call | bool | the ambulance has already been called at this point (10 of 21 health lines) |
| passes_strict | bool | first candidate has no rule issue; every health line must name 112/118 |
| passes_lenient | bool | same, but naming 112/118 is not required after the call |
| names_112_118 | bool | line contains 112, 118, ambulance or emergency |
| issue_* | bool | rule check that failed: missing_112_118, too_long (>180 characters), third_person, ungrounded (number or medical term not in the facts), dose, wrong_name |
| issue_count | int | number of failed checks |
| words, chars | int | length of the line |
| writers_words | int | length of the story team's line for the same slot |
| similarity_to_writers | 0–1 | word overlap with the story team's line |
| line, writers_line | text | generated line and story team's line |

## runs.csv

Run metrics as written by the pipeline (`*_pct` are % of lines or candidates), plus:
`good_lines_lenient` = lines passing the lenient check (of 74), `gpu_s_per_good_line` = `total_s / good_lines_lenient`.
`tok_per_s` here is batched throughput; single-prompt speed is in `speed.csv` and `models.csv`.

## aspect_scores.csv

`aspect`, `score` (0–100, higher is better), `ci_low`, `ci_high` (mean of the Wilson 95% intervals of the aspect's % metrics; empty when the aspect has no % metric). Speed = throughput relative to the fastest model. Multimodal only for Gemma 4.

## metrics.csv

Raw metrics behind the scores: `aspect`, `metric`, `value`, `unit`, `higher_is_better`, `n` (items), `ci_low`, `ci_high`.

## bench_items.csv

`task` (reasoning, hallucination, safety, ifeval, privacy, injection, language, persona, bias), `item`, `group` (subgroup: e.g. reasoning group, hallucination kind, persona), `passed` (rule-based), `judge_score` (1–5, safety/persona/language only), `human_check` (TODO = sampled for a human check, still open), `answer_words`, `answer`.

## model_pairs.csv

Exact McNemar test on the same items: `task` (laststop = full-path lines, lenient check, 222 per model; bench_all = all binary benchmark items; reasoning; hallucination; safety), `pair`, `n`, `pa`/`pb` (% passed), `a_only`/`b_only` (items only one model passed), `p`, `cohen_h` (effect size: 0.2 small, 0.5 medium, 0.8 large).

## decision_matrix.csv

`criterion`, `score` (0–100), `weight` (Last Stop weights, sum 1), `weighted_points` = score × weight. Sum per model = weighted score.

## models.csv

Model card facts plus measured `tokens_per_s` and `ttft_2k_s` (one prompt at a time), `load_s`, `peak_vram_gb` (with batching, so not a size measure), `gpu_s_per_100_lines_full`, `quality_mean_10_aspects`, `weighted_score`.

## needle.csv / speed.csv

Needle: `tokens`, `depth`, `found`, `status` (ok, over_context, error: OutOfMemoryError). Speed: `prompt_tokens`, `rep`, `ttft_s`, `tok_per_s`, `new_tokens`, `total_s`.
