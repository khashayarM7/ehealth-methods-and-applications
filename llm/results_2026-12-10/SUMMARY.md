# LLM part: final results

Made by `notebooks/03_final_report.ipynb` on 2026-12-10 15:45 (GPU: Tesla T4).

## Setup
- Main model: `Qwen/Qwen2.5-3B-Instruct`; seed 42; 3 candidates per line; generation {'max_new_tokens': 70, 'do_sample': True, 'temperature': 0.8, 'top_p': 0.9, 'top_k': 50, 'repetition_penalty': 1.2}.
- RAG: {'enabled': True, 'method': 'bm25', 'expand_query': True, 'top_k': 3, 'embedding_model': 'sentence-transformers/all-MiniLM-L6-v2'}.
- Quests: alex_magic_drug, sofia_fake_news, daniel_research.

## Quests
| quest | npc | title | steps | choices | endings | choices with a delayed event | mini-games |
|---|---|---|---|---|---|---|---|
| alex_magic_drug | alex | The magic drug | 12 | 14 | 5 | 2 | 0 |
| sofia_fake_news | sofia | Fake news | 9 | 11 | 4 | 7 | 0 |
| daniel_research | daniel | A bit of research | 10 | 12 | 2 | 0 | 1 |

## Approved dialogue (goes to Unity)
| quest | nodes | lines | paths | endings reached | unreachable nodes | longest line (chars) | reviewed by | made with |
|---|---|---|---|---|---|---|---|---|
| alex_magic_drug | 12 | 38 | 28 | 5 | none | 175 | LLM team (Amirhossein, Kashayar) | Qwen/Qwen2.5-3B-Instruct |
| sofia_fake_news | 9 | 30 | 26 | 4 | none | 175 | LLM team (Amirhossein) | Qwen/Qwen2.5-3B-Instruct |
| daniel_research | 10 | 31 | 7 | 2 | none | 176 | LLM team (Amirhossein) | Qwen/Qwen2.5-3B-Instruct |

## RAG retrieval evaluation
| method | hit@1 | hit@3 | MRR |
|---|---|---|---|
| bm25 (plain) | 0.70 | 0.96 | 0.84 |
| bm25 + query expansion | 0.87 | 1.00 | 0.94 |
| embeddings | 0.78 | 1.00 | 0.89 |
| hybrid (bm25 + expansion + embeddings) | 0.87 | 1.00 | 0.94 |

## Generation experiments (mean over the 3 quests)
| setup | kept_pct | fallback_lines | avg_words | too_long | he_him_his | facts_used | ungrounded_lines | grounded_pct | similarity_to_approved | duration_s |
|---|---|---|---|---|---|---|---|---|---|---|
| smollm2_1.7b | 97.00 | 0.00 | 19.73 | 1.33 | 0.33 | 4.67 | 0.00 | 100.00 | 0.30 | 169.73 |
| qwen2.5_1.5b | 97.00 | 0.00 | 18.13 | 1.33 | 0.33 | 4.67 | 0.00 | 100.00 | 0.30 | 168.63 |
| qwen2.5_3b | 89.67 | 0.00 | 19.50 | 2.33 | 1.67 | 4.67 | 0.00 | 100.00 | 0.41 | 210.47 |
| qwen2.5_3b_seed7 | 87.00 | 0.00 | 19.87 | 3.00 | 1.33 | 4.67 | 0.33 | 94.33 | 0.38 | 211.57 |
| qwen2.5_3b_no_rag | 89.33 | 0.00 | 18.53 | 1.67 | 1.00 | 0.00 | 0.00 | nan | 0.41 | 192.23 |

## Approved lines compared with the main model's candidates
| quest | lines | as generated | edited | rewritten |
|---|---|---|---|---|
| alex_magic_drug | 38 | 13 | 1 | 24 |
| sofia_fake_news | 30 | 0 | 6 | 24 |
| daniel_research | 31 | 2 | 9 | 20 |

## Files
- `08_runs.csv`: every run and its metrics; runs are in `runs/<run_id>/`
- `plots/models.png`, `plots/rag_vs_no_rag.png`
- `09_lines_<quest>.csv`: the same lines side by side
- `05_all_paths.csv`: every path of every quest with its final stats
- `06_persona_tests.csv`, `04_rag_eval.md`, `11_PROMPTS.md`
