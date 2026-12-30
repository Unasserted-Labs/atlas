"""Build one disposable FRAME checkout. Writes only inside a new directory."""
import argparse
import os
from pathlib import Path
import shlex
import shutil
import subprocess

TIP = "05ca10535f15da28b92edec408625d7ffe95df85"


def git(repo, *args):
    return subprocess.check_output(
        ["git", "-c", "core.hooksPath=" + os.devnull, "-c", "commit.gpgsign=false",
         "-c", "user.name=Pilot", "-c", "user.email=pilot@example.invalid",
         "-C", str(repo), *args], text=True).strip()


def prepare(frame, target, cli, arm):
    target.mkdir()
    tools = target / "bin"
    tools.mkdir()
    root = target / "work"
    git(target, "clone", "--quiet", "--no-local", "--no-checkout", str(frame), "work")
    git(root, "checkout", "--quiet", "--detach", TIP)
    if git(root, "rev-list", "--count", "HEAD") != "57":
        raise ValueError("Require complete FRAME history")
    git(root, "remote", "remove", "origin")
    subprocess.run([cli, "init"], cwd=root, check=True, stdout=subprocess.DEVNULL)
    if arm == "markdown":
        # Derive identical instructions from the product, changing only storage details.
        pointer = root / "AGENTS.md"
        text = pointer.read_text().split("## ATLAS expertise\n")[1].split("<!-- /atlas:1 -->")[0]
        text = text.replace(".atlas/README.md and relevant .atlas/records/*.md",
                            "HANDBOOK.md and its relevant entries")
        pointer.write_text("## Project handbook\n" + text, encoding="utf-8")
        guide = (root / ".atlas/README.md").read_text().split("Search the files directly.")[0]
        guide = guide.replace("# ATLAS lessons", "# Maintainer handbook")
        guide += """Search this document directly. Keep credentials, machine-specific paths,
raw logs and transcripts out of this handbook. Prefer short entries.
Under Entries, use ordinary Markdown with one heading per topic, a stable name,
scope, status (proposed until reviewed), decision, reason, evidence and limits.
Keep related details together, revising draft entries in place as needed.

## Entries
"""
        (root / "HANDBOOK.md").write_text(guide, encoding="utf-8")
        shutil.rmtree(root / ".atlas")
    if arm == "cli":
        launcher = tools / "atlas"
        launcher.write_text("#!/bin/sh\nexport DOTNET_ROOT=" + shlex.quote(os.environ["DOTNET_ROOT"]) +
                            "\nexec " + shlex.quote(str(cli)) + ' "$@"\n', encoding="utf-8")
        launcher.chmod(0o700)
    git(root, "add", "--all")
    git(root, "commit", "-qm", "Project guides")
    # Empty directories do not exist in a fresh checkout.
    if (root / ".atlas/records").exists():
        (root / ".atlas/records").rmdir()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("frame", type=Path)
    parser.add_argument("target", type=Path)
    parser.add_argument("cli", type=Path)
    parser.add_argument("arm", choices=["markdown", "files", "cli"])
    args = parser.parse_args()
    prepare(args.frame.resolve(), args.target.resolve(), args.cli.resolve(), args.arm)
