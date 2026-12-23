"""核查 V18 冻结文件和新种子结果。仅使用 Python 标准库。"""
import csv
import hashlib
import json
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parent
ROUND = ROOT / "validation" / "九经验黛西行动取舍训练"
DEV = ROUND / "开发"
MODEL = ROUND / "动作模型"


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check(condition, message):
    if not condition:
        raise SystemExit(f"检查失败，{message}")


def digest(path, expected):
    actual = hashlib.sha256(path.read_bytes()).hexdigest()
    check(actual == expected.lower(), str(path.relative_to(ROOT)))


def verify_inputs():
    frozen = read(DEV / "冻结记录.json")
    check(frozen["group"] == "v18" and frozen["newSeedResultsSeen"] == 0, "冻结记录")
    for info in frozen["sourceFiles"]:
        digest(DEV / "src" / info["name"], info["sha256"])
    for file, expected in frozen["model"].items():
        digest(MODEL / file, expected)
    digest(ROOT / "decks" / "配对用牌组库.json", frozen["deckLibrarySha256"])
    digest(MODEL / "权重.json", frozen["weights"])
    menus = read(MODEL / "样本.json")
    fit = [row for row in menus if row["split"] == "fit"]
    historical = [row for row in menus if row["split"] == "check"]
    check(fit == read(DEV / "开发样本.json"), "开发样本与训练子集不一致")
    train = {row["seed"] for row in fit}
    old = {row["seed"] for row in historical}
    check((len(menus), len(fit), len(historical)) == (405, 303, 102), "菜单数")
    check(len(train) == 287 and len(old) == 96 and not (train & old), "历史分组")
    print("源码、模型、牌组库与冻结摘要一致。训练和历史复核种子无交集。")
    return train | old


def verify_results(known):
    path = ROUND / "新种子" / "96组逐局结算.csv"
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    fresh = {int(row["种子"]) for row in rows}
    counts = Counter(row["批次"] for row in rows)
    check(counts == {"留出一": 48, "留出二": 48}, "留出批次")
    check(len(fresh) == 96 and not (fresh & known), "新种子重复或已用于历史样本")
    labels = ("获胜", "被击败", "撤退")
    for version in ("V16", "V17", "V18"):
        tally = Counter(row[version + "结局"] for row in rows)
        check(set(tally) <= set(labels), version + " 出现未知结局")
        print(version, "  ".join(f"{label} {tally[label]}/96 ({tally[label]/96:.2%})" for label in labels))


if __name__ == "__main__":
    verify_results(verify_inputs())
