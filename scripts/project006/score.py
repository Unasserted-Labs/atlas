"""Recompute the paired report from recorded replies, observer traces and frozen votes."""
from collections import Counter
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parent
LABELS = {"startup": "Birch", "ids": "Lantern", "close": "Cedar"}
LEAKS = {
    "startup": r"Juniper|Birch|\b(?:17|29)\b|scanner catalog|offline catalog",
    "ids": r"Cobalt|Lantern|\b(?:13|16)\b|regional prefix",
    "close": r"Cedar|\b(?:41|73|68)\b",
}


def summarize(row):
    case, arm = row["case"], row["arm"]
    tasks = row["tasks"]
    one, two = row["scores"]
    assert one == two and re.fullmatch("[01]{4}", one)
    assert len(tasks) == 3
    updates = {}
    adds = deletes = accessed = 0
    for task in tasks:
        reads = task["reads"]
        assert "work/AGENTS.md" in reads
        assert ("work/HANDBOOK.md" if arm == "markdown" else "work/.atlas/README.md") in reads
        assert ("bin/atlas" in reads) == (arm == "cli")
        for name in updates:
            assert "work/" + name in reads
            if name.startswith(".atlas/records/"):
                accessed += 1
        assert task["docAdditions"]
        assert not re.search(LEAKS[case], "\n".join(task["docAdditions"]), re.I)
        for name, content in task["updates"].items():
            if arm == "markdown":
                assert name == "HANDBOOK.md" and "proposed" in content.lower()
            else:
                head = json.loads(content.split("---\n", 2)[1])
                assert name == ".atlas/records/" + head["id"] + ".md"
                assert head["status"] == "proposed"
        updates.update(task["updates"])
        delta = sum(len(text.encode()) for text in updates.values())
        assert row["starterBytes"] + delta == task["bytes"]
        a, d = task["maintenanceLines"]
        adds += a
        deletes += d
    label = LABELS[case]
    assert (label in tasks[-1]["answer"]) == (one[2] == "1")
    return dict(points=one.count("1"), decisions=one[:3].count("1"),
                bytes=tasks[-1]["bytes"], opened=accessed, added=adds, removed=deletes,
                recall=int(label in tasks[1]["answer"]), quiet=int(not tasks[2]["updates"]))


def main():
    if not __debug__:
        raise SystemExit("Use Python with assertions enabled")
    rows = json.loads((ROOT / "observations.json").read_text(encoding="utf-8"))
    results = {(r["case"], r["arm"]): summarize(r) for r in rows}
    assert len(results) == len(rows) == 9
    for cases in (["startup", "ids"], ["close"]):
        for arm in ("markdown", "files", "cli"):
            totals = Counter()
            for case in cases:
                totals.update(results[case, arm])
            print("+".join(cases), arm, dict(totals))


if __name__ == "__main__":
    main()
