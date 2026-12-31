"""Recalculate Project 007 results from the frozen reader responses and two ballots."""
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
data = json.loads((ROOT / "observations.json").read_text(encoding="utf-8"))


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT.parents[1]).decode().strip()


def check_snapshots():
    for snapshot in data["snapshots"].values():
        rev = snapshot["commit"]
        assert git("rev-parse", rev + ":.atlas") == snapshot["tree"]
        files = git("ls-tree", "-rl", rev, "--", ".atlas", "AGENTS.md").splitlines()
        assert sum(int(row.split()[3]) for row in files) == snapshot["bytes"]
        assert sum("\t.atlas/records/" in row for row in files) == snapshot["records"]
    print("Verified all snapshot trees, record counts and file sizes.")


if "--git" in sys.argv:
    check_snapshots()

for name, trial in data["trials"].items():
    for filename, expected in trial["sha256"].items():
        content = (ROOT / filename).read_bytes().replace(b"\r\n", b"\n")
        assert hashlib.sha256(content).hexdigest() == expected
    count = 3 if name == "transfer" else 12
    totals = {}
    disagreements = 0
    for row in trial["readers"]:
        assert len(row["answers"]) == count
        for i, answer in enumerate(row["answers"], 1):
            assert answer.startswith(f"{i}. ") and len(answer.split()) <= 46
        a, b = row["ballots"]
        assert len(a) == len(b) == count * 2 and re.fullmatch("[01]+", a + b)
        disagreements += sum(x != y for x, y in zip(a, b))
        scores = totals.setdefault(row["snapshot"], [0, 0, 0, 0])
        scores[0] += a.count("1")
        scores[1] += b.count("1")
        scores[2] += sum(x == y == "1" for x, y in zip(a, b))
        scores[3] += len(a)
    print(name, "disagreements", disagreements)
    for label, (a, b, both, possible) in totals.items():
        print(f"  {label:10} graders {a}, {b}   credited by both {both}/{possible}")
