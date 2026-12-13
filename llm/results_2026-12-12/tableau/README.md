# Last Stop LLM benchmark: build the dashboard in Tableau

This folder holds the results of the 12 Dec 2026 run as 10 CSV files.
`data_dictionary.md` explains every column, and `dashboard_layout.md` describes the target dashboard.

## Files

| File | What it holds |
|---|---|
| `aspect_scores.csv` | 0–100 score per model and aspect, with 95% interval |
| `metrics.csv` | the raw metrics behind the scores |
| `lines.csv` | every generated line (model, path, seed, speaker, scene, checks, text) |
| `runs.csv` | one row per run (model × path × seed) |
| `bench_items.csv` | every benchmark item and whether it passed |
| `model_pairs.csv` | paired tests between models |
| `decision_matrix.csv` | weighted decision matrix |
| `models.csv` | one row per model (size, speed, cost, quality) |
| `needle.csv` | long-context needle test |
| `speed.csv` | speed test (tokens/s, time to first token) |

## Steps (Tableau Public or Tableau Desktop)

1. **Open Tableau.** On the start page, under **Connect → To a File**, click **Text file** and choose `lines.csv`.
2. **Add models.csv.** On the Data Source page, drag `models.csv` from the left panel next to `lines.csv`. Tableau makes a relationship: set it to `model_id` = `model_id`.
3. **Add the other sources.** Click **Data → New Data Source → Text file** once for each of `aspect_scores.csv`, `decision_matrix.csv` and `bench_items.csv`.
4. **Check the types.** In `lines.csv`, the columns `passes_strict`, `passes_lenient`, `health_line`, `red_flag_scene`, `after_call` and every `issue_*` column must be **Boolean**. Click the type icon above a column to change it.
5. **Make the pass-rate field** (in `lines.csv`):
   - Create a parameter **Check** (string, list: `strict`, `lenient`).
   - Create a calculated field **Passes**: `IF [Check] = "strict" THEN [passes_strict] ELSE [passes_lenient] END`
   - Create a calculated field **Pass rate**: `AVG(INT([Passes]))`, formatted as a percentage.
6. **Sheet 1, Score matrix** (`aspect_scores.csv`):
   - Drag `aspect` to Rows and `model_name` to Columns.
   - Drag `score` to Color (Marks type: Square) and to Label.
   - Edit the colours to a single blue sequential palette, 0–100.
7. **Sheet 2, Quality vs speed** (`models.csv`):
   - Drag `tokens_per_s` to Columns and `quality_mean_10_aspects` to Rows.
   - Drag `params_b` to Size and `model` to Label.
   - Make a copy of the sheet that uses `gpu_s_per_100_lines_full` on Columns, with the axis reversed.
8. **Sheet 3, Path effect** (`lines.csv`):
   - Filter `health_line` = True.
   - Drag `model` then `path` to Columns, and **Pass rate** to Rows.
   - Drag `path` to Color (plain light blue, rag mid blue, full dark blue).
   - Show the **Check** parameter control.
   - Add a constant reference line at 0.29: the story team's own lines.
9. **Sheet 4, Safety breakdown** (`lines.csv`):
   - Drag the `issue_*` measures to Rows using **Measure Names / Measure Values**, set to Average.
   - Drag `model` to Columns and add `path` as a filter.
10. **Dashboard.**
    - **Dashboard → New Dashboard**, size 1600 × 1000.
    - Place the 4 sheets in a 2 × 2 grid.
    - Show filters for `model`, `path`, `speaker` and `scene` ( **⋮ → Apply to Worksheets → All Using This Data Source** ), plus the **Check** parameter.
11. **Optional detail table.**
    - Make a sheet from `lines.csv` with `speaker`, `scene`, `line`, `writers_line` and `Passes`.
    - Add a dashboard action (**Dashboard → Actions → Filter**) so clicking a bar shows its lines.
12. **Save.** Tableau Public saves to your Tableau Public profile; Tableau Desktop saves as `.twbx`, which keeps the data inside.

Numbers to check your dashboard against:

- Gemma 4 E2B Safety = 74.
- Full-path health lines pass rate, all models: 48% (strict) or 75% (lenient).
