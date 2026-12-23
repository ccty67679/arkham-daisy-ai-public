"""Verify the V33 source digests, split boundaries, and paired whole-game outcomes offline."""
from collections import Counter
import csv
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent


def read(path):
    return json.loads((ROOT / path).read_text(encoding="utf-8-sig"))


def table(path):
    with (ROOT / path).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def check(ok, why):
    if not ok:
        raise ValueError(why)


def verify_inputs():
    manifest = read("manifest.json")
    sources = {"src/" + item["name"]: item["sha256"] for item in manifest["sourceFiles"]}
    check(len(sources) == 37, "source count")
    check(set(sources) == {p.relative_to(ROOT).as_posix() for p in (ROOT / "src").iterdir()},
          "source tree differs")
    for name, expected in {**sources, **manifest["files"]}.items():
        actual = hashlib.sha256((ROOT / name).read_bytes()).hexdigest()
        check(actual == expected.lower(), name)
    examples = read("model/输入33.json")
    seeds = {r["seed"] for r in examples}
    protected = {int(r["seed"]) for r in table("model/保护开局33.csv")}
    check(len(examples) == 626 and len(seeds) == 591, "training corpus")
    check(len({(r["seed"], r["split"], r["fold"]) for r in examples}) == len(seeds),
          "same seed crosses splits or folds")
    check(seeds.isdisjoint(protected), "protected seed in corpus")
    print("V33 source, model and result digests OK. 626 action pairs from 591 seeds.")
    return seeds | protected


def verify_results(known):
    rows = table("results/四组逐局.csv")
    seeds = {int(r["种子"]) for r in rows}
    check(len(rows) == len(seeds) == 512 and seeds.isdisjoint(known), "test seeds")
    batches = {f"{k}/留出{i}": 128 for k in "AB" for i in "一二"}
    check(Counter(r["批次"] for r in rows) == batches, "batch sizes")
    stats = read("results/四组统计.json")
    labels = {"获胜": "won", "被击败": "defeated", "撤退": "resigned"}
    for batch in ["合计", "A", "B", *batches]:
        subset = [r for r in rows if batch == "合计" or r["批次"].startswith(batch)]
        check(len(subset) == stats[batch]["n"], batch)
        for arm in ("v33", "off", "v32", "v31"):
            counts = Counter(labels[r[arm]] for r in subset)
            check(counts == stats[batch]["counts"][arm], f"{batch} {arm}")
            if batch == "合计":
                print(arm, " ".join(f"{k} {counts[k]}/512 ({counts[k]/512:.2%})"
                                   for k in labels.values()))
    for base, expected in (("off", (4, 7)), ("v32", (1, 0)), ("v31", (1, 2))):
        gains = sum(r["v33"] == "获胜" and r[base] != "获胜" for r in rows)
        losses = sum(r["v33"] != "获胜" and r[base] == "获胜" for r in rows)
        check((gains, losses) == expected, base + " paired outcomes")
        print(f"v33 vs {base}: +{gains} wins, -{losses} wins")
    arms = {r["key"]: r for r in read("results/实装统计.json")}
    check((arms["v33"]["modelChanges"], arms["v33"]["gamesWithChanges"]) == (24, 22)
          and arms["off"]["modelChanges"] == 0, "model selection records")


if __name__ == "__main__":
    verify_results(verify_inputs())
