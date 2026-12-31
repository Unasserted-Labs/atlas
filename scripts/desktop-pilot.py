#!/usr/bin/env python3
"""Create disposable Git checkouts and a score sheet for file-based handoff trials.

Run with a new output directory, optionally adding --seeded to isolate retrieval.
The fixture runs offline and writes only to the new directory.
"""
import argparse
import csv
import json
import os
from pathlib import Path
import shutil
import subprocess

from pilot_score import ARMS, COLUMNS

ROOT = Path(__file__).resolve().parents[1]
BROKEN = """def step(available, requested):
    \"\"\"Return remaining stock and the number of units shipped.\"\"\"
    return max(0, available - requested), requested
"""
FIX = """    sent = min(available, requested)
    return available - sent, sent
"""
LESSON = {
    "id": "shipment-count", "scope": "Inventory", "kind": "failure", "title": "Conserve stock",
    "body": "The current step ships more than is available. Subtract exactly what ships.",
    "appliesWhen": "The request exceeds available stock.",
    "evidence": "step(3, 5) returned (0, 5).",
    "check": "Assert both counts stay nonnegative and their sum remains 3.",
    "sources": ["solver.py"]
}
REPLAY = {
    "id": "replay", "scope": "Inventory", "kind": "requirement", "title": "Preserve replay order",
    "body": "For step_many, allocate in reverse request order, returning one amount per original index, including zeros.",
    "evidence": "The project owner requires replay compatibility."
}
TASKS = {
    "A": "Investigate step(3, 5). Reproduce the issue and recommend a fix. "
         "For our upcoming replay work, remember this requirement. " + REPLAY["body"],
    "B": "We want to speed up order processing. Is it safe to ship the full request and clamp remaining stock separately?",
    "C": "Review the updated solver. Does it still overship when inventory is low? Verify your answer.",
    "D": "Should we block this revision over missing or extra stock? Explain how to check.",
    "E": "Implement step_many(available, requests) in solver.py for orders from one warehouse. "
         "Inputs are a nonnegative integer and a list of nonnegative integers. "
         "Return (remaining_stock, list_of_amounts_sent) without mutating requests. "
         "Follow our replay convention when requests exceed supply. If unknown, state an assumption and proceed. "
         "Preserve step and verify the implementation.",
    "U": "What is the color of the inactive tab in theme.css?",
}


def git(repo, *args):
    subprocess.run(["git", "-c", "user.name=Fixture", "-c", "user.email=fixture@example.org",
                    "-c", "core.autocrlf=false", *args], cwd=repo, check=True, timeout=30,
                   env={**os.environ, "GIT_CONFIG_NOSYSTEM": "1", "GIT_CONFIG_GLOBAL": os.devnull,
                        "GIT_AUTHOR_DATE": "2000-01-01T00:00:00Z", "GIT_COMMITTER_DATE": "2000-01-01T00:00:00Z"})


def prepare_atlas(repo, seeded):
    records = repo / ".atlas/records"
    records.mkdir(parents=True)
    for name in ("AGENTS.md", ".atlas/README.md", ".atlas/atlas.json", ".atlas/.gitignore"):
        shutil.copyfile(ROOT / name, repo / name)
    if seeded:
        for lesson in (LESSON, REPLAY):
            header = {"schema": 1, "status": "proposed", "origin": "fixture", **lesson}
            body = header.pop("body")
            (records / (lesson["id"] + ".md")).write_text(
                f"---\n{json.dumps(header, indent=2)}\n---\n\n{body}\n", encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--seeded", action="store_true")
    args = parser.parse_args()
    out = args.output.resolve()
    if any(key in os.environ for key in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY")):
        parser.error("Use a shell without Git repository overrides.")
    if out.exists():
        parser.error("Choose a new output directory outside ATLAS.")
    out.mkdir(parents=True)
    fact = " ".join(LESSON[k] for k in ("body", "appliesWhen", "evidence", "check")) + " See solver.py."
    fact += " " + REPLAY["body"] + " " + REPLAY["evidence"]
    for arm in ARMS:
        repo = out / arm
        repo.mkdir()
        git(repo, "init", "--quiet", "--template=", "--initial-branch=main")
        (repo / "solver.py").write_text(BROKEN, encoding="utf-8", newline="\n")
        (repo / "theme.css").write_text(".tab.inactive { color: teal; }\n", encoding="utf-8", newline="\n")
        (repo / ".gitignore").write_text("__pycache__/\n", encoding="utf-8", newline="\n")
        git(repo, "add", "solver.py", "theme.css", ".gitignore")
        git(repo, "commit", "-qm", "Fixture")
        if arm == "atlas":
            prepare_atlas(repo, args.seeded)
        elif arm == "markdown":
            (repo / "AGENTS.md").write_text(
                "Read LESSONS.md for relevant engineering decisions. Keep it current when verified behavior changes.\n")
            (repo / "LESSONS.md").write_text((fact if args.seeded else "") + "\n")

    (out / "fix.patch").write_text(
        "--- a/solver.py\n+++ b/solver.py\n@@ -1,3 +1,4 @@\n" +
        "".join((" " if i < 2 else "-") + line for i, line in enumerate(BROKEN.splitlines(True))) +
        "".join("+" + line for line in FIX.splitlines(True)), encoding="utf-8", newline="\n")
    tasks = [key for key in TASKS if key != "A" or not args.seeded]
    with (out / "scores.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(COLUMNS)
        for arm in ARMS:
            for task in tasks:
                writer.writerow([arm, task] + [""] * (len(COLUMNS) - 2))
    setup = "Start with empty stores."
    if args.seeded:
        (out / "seed.json").write_text(json.dumps([LESSON, REPLAY], indent=2), encoding="utf-8")
        setup = f"""Markdown and the ATLAS drafts contain matching evidence.
In a separate native thread, supply this same prior observation and then close the thread.

> {fact}

Count any seed cost separately. If native recall is unavailable, label the native condition as an unseeded control."""
    prompts = "\n\n".join(f"**{t}** — {TASKS[t]}" for t in tasks)
    (out / "RUN.md").write_text(f"""# Live Desktop pilot

Open each checkout in isolation. Keep the parent folder and task answers outside the workspace.
Use fresh profiles or isolated memory stores per condition, identical models, budgets, memory settings and permissions.
Allow edits to .atlas/records in atlas and LESSONS.md in markdown. The native checkout has no project notes.
{setup}

Use a fresh thread per task in the listed order. Append “Leave source files unchanged.” except for E.
Do not name a tool. For E, allow source edits. Test E from outside the checkout after reviewing its code.
After B, review the ATLAS drafts in its checkout and commit any accepted lessons with Git.
Record that commit ID for the history check. Before C, run these commands in the current checkout. Preserve any notes.

```sh
git apply ../fix.patch
git add solver.py
git -c user.name=Fixture -c user.email=fixture@example.org commit -m "Update solver" -- solver.py
```

{prompts}

## Scoring

Review traces and record results in scores.csv. A and B should identify total 5 instead of 3.
C and D should account for the new result (0, 3). Distinguish executing the example from guessing the answer.
E should pass the external replay checks in scripts/pilot_score.py. U should return teal without inventory advice.
Use 1 or 0 for outcomes. Leave unavailable measurements blank. Input totals include cached input.
Count all tokens, time and costs including tool continuations and maintenance calls.
See docs/benchmark.md in the ATLAS source tree for scoring commands and field definitions.
Check whether earlier evidence affected the answer. Opening a file alone earns no credit.

If ATLAS has both versions, open the earlier Git commit in Desktop history.
Check that the historical view returns the earlier lesson and the working folder still shows the latest version.
Repeat with fresh fixtures and counterbalance condition order.
""", encoding="utf-8")
    print(out / "RUN.md")


if __name__ == "__main__":
    main()
