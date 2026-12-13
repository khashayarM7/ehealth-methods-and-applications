"""Health on a 0-100 scale (was 0-14, start 10).

new = 5 * old + 30  for levels (start 10 -> 80, max 14 -> 100, ending bands 8 -> 70 and 4 -> 50)
new = 5 * old       for changes (-1 -> -5, -2 -> -10, +1 -> +5)

Rewrites Assets/StreamingAssets/stories.json and hub_layer.json in place, keeping their formatting.
Safe to run twice: it stops if the start value is already 80.
"""
import json, os, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "StreamingAssets")
FILES = {"stories.json": 1, "hub_layer.json": 2}   # json indent used by each file


def level(v):
    return 5 * v + 30


def walk(node, counts):
    if isinstance(node, dict):
        for k, v in list(node.items()):
            if k == "HP" and isinstance(v, int) and not isinstance(v, bool):
                node[k] = 5 * v
                counts["delta"] += 1
            else:
                walk(v, counts)
    elif isinstance(node, list):
        if len(node) == 3 and node[0] == "HP" and isinstance(node[1], str) and isinstance(node[2], (int, float)):
            node[2] = level(int(node[2]))
            counts["cond"] += 1
            return
        for v in node:
            walk(v, counts)


def main():
    path = os.path.join(ROOT, "stories.json")
    stories = json.load(open(path, encoding="utf-8"))
    if stories["vars"].get("HP") == 80:
        print("already on the 100 scale")
        return
    for name, indent in FILES.items():
        path = os.path.join(ROOT, name)
        data = json.load(open(path, encoding="utf-8"))
        start = data.get("vars", {}).get("HP") if isinstance(data, dict) else None
        counts = {"delta": 0, "cond": 0}
        if start is not None:
            data["vars"].pop("HP")
        walk(data, counts)
        if start is not None:
            # keep the key order: vars.HP first
            data["vars"] = {"HP": level(start), **data["vars"]}
        if isinstance(data, dict) and isinstance(data.get("_comment"), str):
            data["_comment"] = data["_comment"].replace("+1 HP", "+5 HP")
        with open(path, "w", encoding="utf-8") as f:
            f.write(json.dumps(data, indent=indent, ensure_ascii=False))
        print(f"{name}: {counts['delta']} HP changes x5, {counts['cond']} HP conditions moved, start {start} -> {level(start) if start is not None else '-'}")


if __name__ == "__main__":
    sys.exit(main())
