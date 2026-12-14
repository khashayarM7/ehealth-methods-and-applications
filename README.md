# E-Health Methods and Applications: group project (PoliMi 2026/27)

**Last Stop**, an educational story game about health information and digital health literacy,
built for the course project (Section I: LLM development, Section II: game design).

Personas: Alex Moretti, Sofia Romano, Daniel Conti. Main scenario: V1 "Last Stop" (gas station, night, hypertensive crisis).

## What is where

| Folder | Contents |
|---|---|
| `game/HealthChoices-Unity/` | Unity 6000.3.28f1 project (hub mode + classic mode). Open it in Unity Hub. See its own `README.md` and `ASSET_CREDITS.md`. |
| `game/HealthChoices-Unity/Docs/` | Hub report, voice line lists, licences, gameplay screenshots (incl. `screens/walkthrough_2026-12-14`, the current colours; `walkthrough_2026-12-09` is the older set used by the report). |
| `design/v3/` | Story data v3.2 (`stories.json`), build script, V1 script, design spec, FigJam drawing script. |
| `design/flows/` | Scenario flow charts (V5 Night Train). |
| `design/ideas/` | Early game idea sheets (v1, v2). |
| `design/figma/` | PNG exports of the FigJam board (flows V1-V5, course audit, roadmap, checklist, script, report material) and the board link. |
| `report/final/` | **Final report** (`Final_Report.docx` + `.pdf`), its build script and figures. |
| `report/` | Section I (LLM development, with and without appendix) and Section II (game design), `.docx` + `.pdf`, build scripts and figures. |
| `llm/` | NPC dialogue pipeline and benchmark (`npcgen` package, config, personas, knowledge base, story, eval sets, tests, notebooks, analysis tools). See `llm/README.md`. |
| `llm/results_2026-12-12/` | Benchmark of four small models: scores, per-task results, 36 generation runs, charts (PNG/PDF/SVG + interactive HTML), Tableau tables. |
| `llm/results_2026-12-10/` | Earlier pipeline results: quests, knowledge base, RAG evaluation, generation experiments, persona tests, prompts, plots. |

## Not in this repository

- **Builds** (`Builds/Mac`, `Builds/Windows`, share zips, 130-190 MB each). Build from Unity (menu **Last Stop > Build**) or use the shared zips.
- **Unity caches** (`Library/`, `Temp/`, `Logs/`, `UserSettings/`): Unity regenerates them on first open.
- **Secrets**: the ElevenLabs API key lives in a local `.env` that is git-ignored. The voice scripts in `game/HealthChoices-Unity/Tools/voices/` read it from `$ELEVENLABS_API_KEY` or `.env`.
- Model weights and Hugging Face tokens: the notebooks download the models and read the token from the environment.

## Quick start

1. Install Unity Hub and Unity **6000.3.28f1**.
2. Unity Hub > Add > `game/HealthChoices-Unity` > open `Assets/Scenes/Game.unity` > Play.
3. First open takes a few minutes while Unity rebuilds `Library/`.
4. LLM pipeline: `cd llm && pip install -r requirements.txt && python -m pytest tests`, then see `llm/README.md` (or run `llm/notebooks/run_online.ipynb` on Colab).
