"""Apply one editor's patch to a disposable local Git history. Run from the study directory."""

from pathlib import Path
import json
import os
import subprocess
import sys
import re
from writer import ROOT, updates, read


def git(repo, *argv):
    return subprocess.check_output(
        [
            "git",
            "-c",
            "core.hooksPath=" + os.devnull,
            "-c",
            "user.name=Replay",
            "-c",
            "user.email=replay@example.invalid",
            "-c",
            "commit.gpgsign=false",
            "-C",
            str(repo),
            *argv,
        ],
        text=True,
    ).strip()


def cli(repo, *args, body=None):
    cmd = [os.environ.get("ATLAS_CLI", "atlas"), "--root", str(repo), *args]
    return subprocess.check_output(
        cmd, input=json.dumps(body) if body else None, text=True
    )


def apply(job):
    if not re.fullmatch("[am][12][12345]", job):
        raise ValueError("Unknown trial")
    if not __debug__:
        raise ValueError("Run with assertions enabled")
    rows = updates(job)
    stage = int(job[-1])
    repo = Path("work", job[:2]).resolve()
    before = Path("states", job[:2] + str(stage - 1) + ".json")
    target = Path("states", job + ".json")
    if target.exists():
        raise ValueError("Already processed " + job)
    index = json.loads(before.read_text()) if stage > 1 else {}
    if not repo.is_relative_to(ROOT) or (ROOT / "work").is_symlink():
        raise ValueError("Use a clean private experiment folder")
    if stage == 1:
        repo.mkdir(parents=True)
        # Both tracks start unborn so the first commit is the first window.
        git(repo, "init", "-q")
        if job[0] == "a":
            cli(repo, "init", "--no-guide")
    else:
        assert git(repo, "log", "-1", "--format=%s") == job[:2] + str(stage - 1)
    lines = read("inputs/" + str(stage) + ".txt").splitlines()
    signals = []
    for line in lines:
        if not re.match(r"^e\d{3} ", line):
            continue
        kind = line.split()[2] if stage != 5 else "conversation"
        signals.append((kind, line.split()[0]))
    if job[0] == "a":
        for kind, key in signals:
            cli(repo, "observe", kind, key)
        assert {p["id"] for p in json.loads(cli(repo, "checkpoint"))["pending"]} == {
            key for _, key in signals
        }
        for row in rows:
            key = row["id"]
            mode = ["amend", index[key]["version"]] if key in index else ["contribute"]
            # This benchmark deliberately admits every editor proposal to the experimental store.
            index[key] = json.loads(cli(repo, *mode, "--accept", body=row))
        for _, key in signals:
            cli(repo, "ack", key)
        assert not json.loads(cli(repo, "pending"))
        assert not json.loads(cli(repo, "verify"))
        text = cli(repo, "context", "--budget", "1000000")
        assert len(text.encode()) <= 14000
        assert text == cli(repo, "context", "--budget", "14000")
        git(repo, "add", ".atlas")
    else:
        for row in rows:
            index[row["id"]] = row["markdown"]
        text = "\n".join(f"## [{k}] {index[k].strip()}\n" for k in sorted(index))
        assert len(text.encode()) <= 14000
        (repo / "HANDBOOK.md").write_text(text, encoding="utf8")
        git(repo, "add", "HANDBOOK.md")
    git(repo, "commit", "-qm", job, "--allow-empty")
    if job[0] == "a":
        assert text == cli(repo, "context", "--budget", "14000", "--at", "HEAD")
    stat = git(
        repo, "diff-tree", "--root", "--shortstat", "--no-commit-id", "-r", "HEAD"
    )
    print(
        job,
        len(signals),
        "events",
        len(index),
        "topics",
        len(text.encode()),
        "reader bytes",
        stat,
        flush=True,
    )
    target.write_text(
        json.dumps(index, indent=2, ensure_ascii=False) + "\n", encoding="utf8"
    )
    target.with_suffix(".txt").write_text(text, encoding="utf8")


if __name__ == "__main__":
    os.chdir(ROOT)
    for job in sys.argv[1:]:
        apply(job)
