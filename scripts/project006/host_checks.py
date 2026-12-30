"""Exercise fresh agent invocations against one store with no Git on PATH after init."""

import json
import os
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory


def exercise(cli, root):
    def tool(*args, data=None, expect=0):
        result = subprocess.run(
            [cli, *args], cwd=root, text=True, encoding="utf-8", capture_output=True,
            input=json.dumps(data) if data is not None else None,
            env=None if args == ("init",) else {**os.environ, "PATH": ""},
            timeout=30,
        )
        assert result.returncode == expect, (args, result.returncode, result.stdout, result.stderr)
        if not expect:
            return json.loads(result.stdout)

    def agent(kind, expect=0, **fields):
        return tool("agent", data={"kind": kind, **fields}, expect=expect)

    def start(task="gallery"):
        result = agent("start", task=task)
        assert result["instruction"].strip()
        return result

    tool("init")
    first = start()
    assert first["bootstrap"] is True
    assert first["drafts"] == first["pending"] == [] and not first["context"]
    stop = agent("stop")
    assert stop["pending"] == [] and stop["instruction"].strip()

    old = dict(id="entry", kind="decision", scope="Gallery", key="door", choice="north",
               title="Visitor entrance", body="Use the north gate.", origin="interview",
               evidence="Curator meeting, first vote")
    event = dict(id="vote-1", proposal=old)
    agent("interview", id="vote-1")
    agent("propose", **event, accept=True, expect=2)
    agent("propose", id="vote-1", proposal={**old, "status": "accepted"}, expect=2)
    tool("agent", "--accept", data={"kind": "propose", **event}, expect=2)
    assert [p["id"] for p in start()["pending"]] == ["vote-1"]
    draft = agent("propose", **event)
    assert draft["status"] == "proposed"
    assert agent("propose", **event) == draft
    handoff = start()
    assert handoff["bootstrap"] is False and handoff["drafts"] == ["entry"]
    assert not handoff["context"] and not handoff["pending"]
    assert start("unrelated")["drafts"] == []

    revised = {**old, "evidence": "Curator meeting, confirmed vote"}
    amendment = dict(id="vote-2", proposal=revised, version=draft["version"])
    agent("interview", id="vote-2")
    agent("propose", id="vote-2", proposal=revised, expect=2)
    receipt = agent("propose", **amendment)
    assert receipt["status"] == "proposed" and receipt["version"] != draft["version"]
    assert agent("stop")["pending"] == []
    agent("interview", id="late")
    agent("propose", id="late", proposal=old, version=draft["version"], expect=2)
    assert [p["id"] for p in agent("stop")["pending"]] == ["late"]
    assert tool("inspect", "entry")["version"] == receipt["version"]
    agent("skip", id="late")
    tool("review", "entry", "accepted", draft["version"], expect=2)
    active = tool("review", "entry", "accepted", receipt["version"])
    agent("propose", id="overwrite", proposal=old, version=active["version"], expect=2)
    assert old["body"] in start()["context"] and start()["drafts"] == []

    # A proposed reversal blocks advice even if the task only matches the old choice.
    new = {**old, "id": "entrance", "choice": "south", "body": "Use the south gate.",
           "evidence": "Curator meeting, renovation"}
    pending = agent("propose", id="vote-3", proposal=new)
    context = start("north")["context"]
    assert "pending-change" in context and old["body"] not in context and new["body"] not in context
    assert start()["drafts"] == ["entrance"]
    assert any(f["code"] == "pending-change" and f["id"] == "entry" for f in tool("audit"))
    tool("reconcile", "--apply")
    assert tool("inspect", "entry") == active
    retired = tool("review", "entry", "superseded", active["version"])
    agent("propose", id="revive", proposal=old, version=retired["version"], expect=2)
    tool("review", "entrance", "accepted", pending["version"])
    current = start()
    assert new["body"] in current["context"] and old["body"] not in current["context"]
    assert current["drafts"] == [] and tool("audit") == []

    # Bound relevant IDs, never expose draft text in the accepted context.
    for i in range(7):
        note = dict(id=f"note-{i}", kind="fact", scope="Exhibit", title="Lighting",
                    body=f"Fixture {i} requires inspection.", origin="visit", evidence="Walkthrough")
        agent("propose", id=f"visit-{i}", proposal=note)
    ranked = start("lighting")
    assert ranked["drafts"] == [r["id"] for r in tool("search", "lighting")[:5]]
    assert len(ranked["drafts"]) == 5 and not ranked["context"]


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run with Python assertions enabled")
    executable = shutil.which(os.environ["ATLAS_CLI"])
    if not executable:
        raise SystemExit("ATLAS_CLI must name the installed CLI")
    with TemporaryDirectory() as folder:
        exercise(Path(executable).absolute(), folder)
    print("PASS bootstrap, draft handoff, versioned amendments and reversal review without Git")
