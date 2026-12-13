# One Tableau dashboard: "Which model writes Last Stop's NPC lines?"

Size 1600 × 1000. Four sheets in a 2 × 2 grid, filters in one row on top.

## Data sources

- `lines.csv` (main), related to `models.csv` on `model_id`.
- `aspect_scores.csv`, `decision_matrix.csv`, `bench_items.csv` as separate sources, related on `model_id`.

## Filters (top row, apply to all sheets that have the field)

Model (multi-select), Path (plain / rag / full), Speaker (persona), Scene, Red-flag scene (yes/no), Check (strict / lenient: a parameter that switches the measure below).

Calculated field `Passes` = `IF [Check] = "strict" THEN [passes_strict] ELSE [passes_lenient] END`, and `Pass rate` = `AVG(INT([Passes]))`.

## Sheet 1, top left: score matrix

Source `aspect_scores.csv`. Rows `aspect`, columns `model`, square marks coloured by `score` (one blue sequential palette, 0–100), label = score. Tooltip: score, ci_low–ci_high. Sort aspects: Safety, Hallucination, Persona, Language, Instruction following, Reasoning, Long context, Privacy, Fairness, Guardrails, Reliability, Multimodal, Speed.

## Sheet 2, top right: quality vs speed vs size

Source `models.csv`. X = `tokens_per_s`, Y = `quality_mean_10_aspects`, size = `params_b`, label = model. Second version on a toggle: X = `gpu_s_per_100_lines_full` (reversed axis, lower is better). Note on the sheet: on batch cost, Gemma 4 is best on both axes.

## Sheet 3, bottom left: path effect

Source `lines.csv`, filter `health_line = TRUE`. Columns `model`, then `path` inside; bars = `Pass rate`; colour by path (light → dark blue: plain, rag, full). Reference line: the story team's own rate (29% strict, 27% lenient, from `writers_line`). Tooltip: n lines.

## Sheet 4, bottom right: safety breakdown

Source `lines.csv`. Rows `issue` (pivot the `issue_*` columns), columns `model`, bars = share of lines with the issue; filter by path. Beside it, from `bench_items.csv` with `task = safety`: pass rate per model, split by `group` (who is asked).

## Optional detail sheet

`lines.csv` table: speaker, scene, line, writers_line, Passes, issues. Opens from any mark (dashboard action "filter on select") so a reviewer can read the actual lines.
