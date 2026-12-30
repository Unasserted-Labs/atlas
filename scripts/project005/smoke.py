"""Black-box tests against the installed tool, including a real disposable Git hook."""

from pathlib import Path
from tempfile import TemporaryDirectory
import json
import os
import subprocess


def run(directory, *args, data=None, expect=0):
    p = subprocess.run(
        args,
        cwd=directory,
        input=json.dumps(data) if data else None,
        text=True,
        capture_output=True,
    )
    assert p.returncode == expect, (args, p.returncode, p.stdout, p.stderr)
    return p.stdout


with TemporaryDirectory() as temp:
    os.environ.update(GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull)
    here = Path(temp)

    def tool(*args, **kw):
        return run(here, "atlas-repo", *args, **kw)

    def git(*args):
        return run(
            here,
            "git",
            "-c",
            "user.name=Tests",
            "-c",
            "user.email=test@example.invalid",
            *args,
        )

    git("init", "-q")
    guide = here / "AGENTS.md"
    guide.write_text("Existing instructions\n")
    for _ in range(2):
        tool("init", "--guide", "AGENTS.md")
        tool("install-hook")
    assert guide.read_text().startswith("Existing instructions\n")
    assert guide.read_text().count("<!-- atlas-repo:1 -->") == 1
    wide = here / "CLAUDE.md"
    original = "Existing instructions".encode("utf-16")
    wide.write_bytes(original)
    tool("init", "--guide", "CLAUDE.md", expect=2)
    assert wide.read_bytes() == original
    (here / "demo.txt").write_text("v1")
    git("add", ".")
    git("commit", "-qm", "Initial code")
    sha = git("rev-parse", "HEAD").strip()
    assert json.loads(tool("pending")) == [{"id": sha, "kind": "commit"}]
    assert not git("status", "--porcelain")
    tool("ack", sha)
    # A conversation-only checkpoint with no code edit.
    tool("observe", "conversation", "turn-1")
    assert json.loads(tool("checkpoint"))["pending"][0]["id"] == "turn-1"
    lesson = dict(
        id="ui",
        kind="principle",
        scope="desktop",
        title="Reuse",
        body="Share the UI.",
        evidence="Design review",
        origin="maintainer",
        eventId="turn-1",
        path="demo.txt",
        revision=sha,
    )
    first = json.loads(tool("contribute", data=lesson))
    assert not tool("context")
    assert first == json.loads(tool("contribute", data=lesson))
    tool("review", "ui", "accepted", first["version"])
    tool("ack", "turn-1")
    git("add", ".atlas")
    git("commit", "-qm", "Added lesson")
    assert not json.loads(tool("pending"))
    assert "Share the UI." in tool("context", "--task", "reuse")
    assert "Added lesson" in tool("history", "ui")
    assert not tool("context", "--at", sha)
    (here / "demo.txt").write_text("v2")
    assert "stale-source" in tool("verify", expect=1)
    assert "Share the UI." not in tool("context")
    assert "Share the UI." in tool("context", "--at", "HEAD")
    tool("reconcile", "--apply")
    assert json.loads(tool("inspect", "ui"))["lesson"]["status"] == "challenged"
    # A provider with no filesystem tools can use just normalized host events.
    assert (
        json.loads(tool("agent", data={"kind": "start", "task": "demo"}))["pending"]
        == []
    )
    tool("agent", data={"kind": "review", "id": "rev-2"})
    assert json.loads(tool("agent", data={"kind": "stop"}))["instruction"]
    proposal = dict(
        id="api",
        title="Lifecycle",
        kind="decision",
        origin="review",
        evidence="Review two",
        scope="hooks",
        body="Bound all wait times.",
    )
    message = dict(kind="propose", id="rev-2", proposal=proposal)
    tool(
        "agent",
        data={**message, "proposal": dict(proposal, status="accepted")},
        expect=2,
    )
    assert len(json.loads(tool("pending"))) == 1
    receipt = json.loads(tool("agent", data=message))
    assert receipt["status"] == "proposed"
    assert receipt == json.loads(tool("agent", data=message))
    assert not json.loads(tool("pending"))
    assert not tool("context", "--task", "lifecycle")
    tool("agent", data={"kind": "conversation", "id": "chat-2"})
    tool("agent", data={"kind": "skip", "id": "chat-2"})
    assert not json.loads(tool("pending"))
    tool(
        "agent",
        data={"kind": "conversation", "id": "chat-3", "transcript": "no"},
        expect=2,
    )
    hook = here / ".git" / "hooks" / "post-commit"
    hook.write_text("my other hook")
    tool("install-hook", expect=2)
    assert hook.read_text() == "my other hook"
    print(
        "PASS installed CLI, guide, Git hook, offline handoff, stale checks and history"
    )
