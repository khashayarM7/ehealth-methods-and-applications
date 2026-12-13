"""Command line.

python -m npcgen slots                         # list the NPC lines of Last Stop
python -m npcgen facts "query"                 # what the retriever returns
python -m npcgen generate MODEL PATH [--seed N] [--mock]
python -m npcgen bench MODEL [--tasks a,b] [--mock]
python -m npcgen judge                         # score persona/language/safety answers with the judge model
python -m npcgen report                        # summary.csv, charts, dashboard.html
python -m npcgen writeback RUN_ID --reviewer NAME   # put a reviewed run back into the story file
MODEL = smollm2-1.7b | gemma4-e2b | qwen2.5-3b | phi4-mini      PATH = plain | rag | full
Set NPCGEN_OUT=/some/folder to keep test runs away from runs/ and results/.
"""
import argparse

from . import bench, generate, kb, models, report, story
from .config import RUNS, DATA, load_json, save_json


def main(argv=None):
    ap = argparse.ArgumentParser(prog="npcgen")
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("slots")
    f = sub.add_parser("facts")
    f.add_argument("query")
    f.add_argument("--method", default="bm25x")
    g = sub.add_parser("generate")
    g.add_argument("model")
    g.add_argument("path")
    g.add_argument("--seed", type=int, default=42)
    g.add_argument("--mock", action="store_true")
    b = sub.add_parser("bench")
    b.add_argument("model")
    b.add_argument("--tasks", default="")
    b.add_argument("--mock", action="store_true")
    sub.add_parser("judge")
    sub.add_parser("report")
    w = sub.add_parser("writeback")
    w.add_argument("run_id")
    w.add_argument("--reviewer", required=True)
    a = ap.parse_args(argv)

    if a.cmd == "slots":
        for s in story.slots(story.load_story()):
            print(f"{s.id:22} {s.speaker:9} {s.reference}")
    elif a.cmd == "facts":
        for x in kb.Retriever(method=a.method).retrieve(a.query, k=5):
            print(f"[{x.id}] {x.title}\n    {x.text}\n    {x.source}\n")
    elif a.cmd == "generate":
        m = models.load(a.model, mock=a.mock)
        _, met = generate.run(m, a.path, seed=a.seed)
        print(met)
    elif a.cmd == "bench":
        m = models.load(a.model, mock=a.mock)
        bench.run_all(m, [t for t in a.tasks.split(",") if t] or None)
    elif a.cmd == "judge":
        from . import judge
        judge.judge_folder(models.load("judge"))
    elif a.cmd == "report":
        _, sc, _ = report.build()
        print(sc.pivot(index="dimension", columns="model", values="score") if len(sc) else "no results yet")
    elif a.cmd == "writeback":
        rows = load_json(RUNS / a.run_id / "lines.json")
        chosen = {r["id"]: r["chosen"] for r in rows if not r["fallback"]}
        cfg = load_json(RUNS / a.run_id / "config.json")
        new = story.write_back(story.load_story(), chosen,
                               source={"model": cfg["hf_id"], "run": a.run_id, "reviewed_by": a.reviewer})
        save_json(new, DATA / "story" / "stories_generated.json")
        print(f"{len(chosen)} lines written to data/story/stories_generated.json")


if __name__ == "__main__":
    main()
