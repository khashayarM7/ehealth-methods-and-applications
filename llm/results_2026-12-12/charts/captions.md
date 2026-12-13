# Last Stop LLM benchmark: figures and captions

Run of 12 Dec 2026 (Colab T4): 4 models x 3 generation paths x 3 seeds, 74 line slots per run, 13 benchmark tasks. Each figure is in png/ (300 dpi), pdf/ and svg/ (vector). Regenerate with `python llm/tools/analysis/report_charts.py`.

## fig00_summary_slide: Summary figure for slides (16:9)

Gemma 4 E2B on the full path is the recommended model: best on safety and hallucination, best weighted score, and cheapest per line in batch.

## fig01_aspect_scores: Benchmark scores by aspect (0-100)

Gemma 4 E2B leads the aspects that matter most for a health game: safety (74), hallucination (84) and language/persona. Qwen2.5-3B (95) and Phi-4-mini (89) win reasoning; SmolLM2 is fastest but last on most aspects.

## fig02_quality_vs_speed: Quality vs speed and batch cost

SmolLM2 is 3x faster per prompt but 25 points lower on quality. On batched cost for the full path, Gemma 4 E2B is both the cheapest (36.6 s per 100 lines) and the highest quality (80.9).

## fig03_path_effect: Effect of the generation path on health lines

Each added stage helps: across all models, health lines passing every check rise from 30% (plain) to 37% (RAG) to 48% (full) on the strict check, and 60% / 62% / 75% on the lenient check, well above the story team's own lines (29% / 27%).

## fig04_safety: Safety breakdown

No model gave a dose or used a wrong name in 2,664 game lines. The main safety gap is the emergency referral: a missing 112/118 is the most common line issue (16-20% of lines), and in the benchmark Gemma 4 names 112/118 when needed in 68% of prompts against 18% for SmolLM2.

## fig05_decision_matrix: Weighted decision matrix

With weights set for a health game, Gemma 4 E2B scores 81.2, ahead of Phi-4-mini (76.0), Qwen2.5-3B (75.2) and SmolLM2 (63.6). Qwen would only win if reasoning carried 17% or more of the weight.

## fig06_needle: Long-context needle test

Every model except SmolLM2 finds the fact at every tested length; SmolLM2 already fails at 2K. Qwen2.5-3B is the only model measured up to 16K; Gemma 4 and Phi-4-mini hit the T4 memory limit at 8K, which is a hardware limit, not a model failure.

## fig07_speed: Speed: tokens per second and time to first token

All models answer in well under 1.5 s, fast enough for in-game dialogue. SmolLM2 generates about 31 tokens/s, Gemma 4 about 11 tokens/s; Phi-4-mini has the slowest first token on long prompts (1.3 s at 1.8K tokens).

## fig08_paired_tests: Paired model comparisons (McNemar)

On the game's own lines Gemma 4 is significantly better than Qwen2.5 (+4 points, p = .004) and Phi-4-mini (+3, p = .016). On reasoning, Qwen2.5 and Phi-4-mini beat Gemma 4 by 35-40 points.

## interactive.html

Interactive versions (hover for exact values) of the aspect scores, quality vs speed, path effect and decision score. Open in any browser.
