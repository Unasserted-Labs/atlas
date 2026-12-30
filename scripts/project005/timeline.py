"""Prepare private reader-independent replay packets. No model or network calls."""

import argparse
import datetime as dt
import json
from pathlib import Path
import subprocess


def git(root, *args):
    return subprocess.check_output(["git", "-C", root, "--no-pager", *args], text=True)


def instant(value):
    result = dt.datetime.fromisoformat(value)
    if result.tzinfo is None:
        raise ValueError("source times must include a timezone")
    return result.astimezone(dt.timezone.utc)


def timeline(repo, head, conversations):
    rows = []
    for item in conversations:
        if item["kind"] not in ("conversation", "review", "test"):
            raise ValueError("unknown event")
        rows.append(dict(item))
    # A commit subject records an implementation claim, never an inferred motive.
    log = git(
        repo,
        "log",
        "--reverse",
        "--topo-order",
        "--no-show-signature",
        "--format=%H%x09%cI%x09%s",
        "--end-of-options",
        head,
        "--",
    )
    for line in log.splitlines():
        sha, stamp, title = line.split("\t", 2)
        files = git(
            repo,
            "diff-tree",
            "--root",
            "-r",
            "--no-commit-id",
            "--no-renames",
            "--name-only",
            sha,
            "--",
        ).splitlines()
        tests = [name for name in files if name.startswith("tests/")]
        rows.append(
            dict(
                at=instant(stamp).isoformat().replace("+00:00", "Z"),
                kind="commit",
                sha=sha,
                text=title,
                changed=len(files),
                testsChanged=len(tests),
            )
        )
    return sorted(rows, key=lambda row: instant(row["at"]))


def prepare(rows, cuts, output):
    limits = [instant(x) for x in cuts]
    if limits != sorted(set(limits)):
        raise ValueError("cutoffs must increase")
    output.mkdir(parents=True, exist_ok=True)
    for n, item in enumerate(rows, 1):
        item["id"] = "e%03d" % n
    Path(output, "events.json").write_text(
        json.dumps(rows, indent=2, ensure_ascii=False) + "\n", encoding="utf8"
    )
    start = 0
    for n, end in enumerate(limits, 1):
        lines = []
        while start < len(rows) and instant(rows[start]["at"]) <= end:
            row = rows[start]
            cue = row.get("form", "")
            if "sha" in row:
                cue = f"{row['sha'][:12]} {row['changed']} files incl {row['testsChanged']} tests paths"
            lines.append(f"{row['id']} {row['at']} {row['kind']} {cue} | {row['text']}")
            start += 1
        if not lines:
            raise ValueError("empty period")
        Path(output, f"{n}.txt").write_text("\n".join(lines) + "\n", encoding="utf8")
    if start != len(rows):
        raise ValueError("cutoffs do not cover all material")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("repo", type=Path)
    parser.add_argument("head")
    parser.add_argument("events", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("cutoffs", nargs="+")
    args = parser.parse_args()
    prepare(
        timeline(
            args.repo, args.head, json.loads(args.events.read_text(encoding="utf8"))
        ),
        args.cutoffs,
        args.output,
    )
