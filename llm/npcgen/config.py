"""Paths and config loading."""
import json
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "data"
CONFIG = ROOT / "config"
# NPCGEN_OUT redirects runs/ and results/ (used for mock checks, so they never mix with real results)
_OUT = Path(os.environ["NPCGEN_OUT"]) if os.environ.get("NPCGEN_OUT") else ROOT
RUNS = _OUT / "runs"
RESULTS = _OUT / "results"


def load_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def save_json(obj, path):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(obj, indent=2, ensure_ascii=False), encoding="utf-8")


def models_config():
    return load_json(CONFIG / "models.json")


def paths_config():
    return load_json(CONFIG / "paths.json")


def persona(pid):
    return load_json(DATA / "personas" / f"{pid.lower()}.json")
