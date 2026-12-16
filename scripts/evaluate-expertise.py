"""Offline acceptance probe using an isolated demo server and optionally the installed Codex app-server."""
import argparse
import itertools
import json
import os
from pathlib import Path
import queue
import runpy
import subprocess
import sys
import tempfile
import threading
import time

root = Path(__file__).resolve().parents[1]
smoke = runpy.run_path(str(root / "scripts/smoke-standalone.py"))


def codex_probe(exe, directory, env, project, grant):
    hook = root / "integrations/codex/session_start.py"
    def invoke(path, event="SessionStart"):
        return subprocess.check_output([sys.executable, str(hook), "--project", project, "--root", str(directory)],
            input=json.dumps({"cwd": str(path), "hook_event_name": event, "prompt": "excluded"}), text=True, timeout=2)
    hint = invoke(directory)
    assert project in hint and "excluded" not in hint and not invoke(directory.parent) and not invoke(directory, "Stop")
    home = directory / "codex"
    home.mkdir()
    (home / "config.toml").write_text(
        '[mcp_servers.researchAtlas]\ncommand = ' + json.dumps(str(exe)) +
        '\nargs = ["--mcp"]\nenv_vars = ["ATLAS_AGENT_TOKEN", "ATLAS_AGENT_URL", "ATLAS_SPECIALISTS_ONLY"]\n',
        encoding="utf-8")
    instructions = (root / "docs/specialist-agent-instructions.md").read_text(encoding="utf-8").replace("PROJECT_ID", project)
    (directory / "AGENTS.md").write_text(instructions, encoding="utf-8")
    rendered = subprocess.check_output(["codex", "debug", "prompt-input", "Implement a chunked solver"],
        cwd=directory, env={**env, "CODEX_HOME": str(home)}, text=True, timeout=15)
    assert "atlas_context" in rendered and project in rendered
    credentials = grant["configuration"]["mcpServers"]["researchAtlas"]["env"]
    cli = subprocess.Popen(["codex", "app-server"], cwd=directory, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
        stderr=subprocess.DEVNULL, text=True, env={**env, **credentials, "CODEX_HOME": str(home), "ATLAS_SPECIALISTS_ONLY": "1"})
    messages = queue.Queue()
    def read():
        for line in cli.stdout:
            messages.put(json.loads(line))
    threading.Thread(target=read, daemon=True).start()
    ids = itertools.count(1)
    def rpc(method, params):
        message = {"method": method, "params": params}
        if method != "initialized":
            message["id"] = next(ids)
        cli.stdin.write(json.dumps(message) + "\n")
        cli.stdin.flush()
        deadline = time.monotonic() + 40
        while "id" in message:
            value = messages.get(timeout=max(0, deadline - time.monotonic()))
            if value.get("id") == message["id"]:
                if "error" in value:
                    raise RuntimeError((method, value["error"]["code"], value["error"]["message"][:150]))
                return value["result"]
    try:
        rpc("initialize", {"clientInfo": {"name": "atlas_probe", "version": "1.0"}, "capabilities": {"experimentalApi": True}})
        rpc("initialized", {})
        thread = rpc("thread/start", {"cwd": str(directory), "ephemeral": True, "approvalPolicy": "never", "sandbox": "read-only"})
        def call(name, denied=False, **arguments):
            response = rpc("mcpServer/tool/call", {"threadId": thread["thread"]["id"], "server": "researchAtlas",
                "tool": "atlas_" + name, "arguments": {"project": project, **arguments}})
            assert bool(response.get("isError")) == denied, name
            if not denied:
                return json.loads(response["content"][0]["text"])
        package = call("context", task="Implement a cellular automata solver")
        assert "halo" in package["evidence"]
        payload = dict(text="Implement chunk boundaries", idempotencyKey="codex-test", provenance="controlled fixture",
            routine=True, pins=package["snapshotIds"], code=dict(repository="example", revision="fixture", tests="synthetic seam test"),
            lessons=[dict(kind="procedure", text="Synthetic lesson: exchange border cells before a tick.")])
        receipt = call("remember", **payload)
        assert receipt["result"]["published"]["revision"]["parent"] == package["snapshotIds"][0]
        assert receipt["id"] == call("remember", **payload)["id"]
        record = receipt["result"]["published"]["revision"]["artifactIds"][0]
        assert "border cells" in call("inspect", id=record)["artifact"]["item"]["text"]
        assert "border cells" in call("context", task="cellular automata")["evidence"]
        call("learn", denied=True, task="Research automation", idempotencyKey="denied")
        print("PASS installed Codex AGENTS.md delivery and RPC → MCP stdio, context, project report, retry, inspection and spend denial. Hook stdin checked separately.")
    finally:
        smoke["stop"](cli)


def evaluate(exe, directory, codex):
    port, agent = smoke["free_port"](), smoke["free_port"]()
    while port == agent:
        agent = smoke["free_port"]()
    base = f"http://127.0.0.1:{port}"
    env = dict(PATH=os.environ["PATH"], HOME=str(directory), DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(directory / "native"),
        Research__Provider="demo", Research__DataPath=str(directory / "provider"), Integrations__AgentPort=str(agent))
    process = subprocess.Popen([str(exe), "--service", "--port", str(port), "--data-dir", str(directory / "db")],
        env=env, cwd=directory, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    def http(path, data=None, workspace=None):
        return json.loads(smoke["request"](base, "/api/" + path, data=data, workspace=workspace)[0])
    def submit(key, text, **kw):
        run = http("library/turns", dict(idempotencyKey=key, text=text, **kw))
        for _ in range(120):
            if run["status"] not in ("queued", "running"):
                assert run["status"] == "completed", run["status"]
                return run["result"]["published"]
            time.sleep(.05)
            run = http("library/turns/" + run["id"])
        raise TimeoutError("Demo execution")
    try:
        smoke["wait_ready"](process, base)
        w = http("workspaces", {"name": "Synthetic simulation project", "seedExample": False})
        project = w["id"]
        broad = submit("broad", "Could you research computational matter simulation?")
        cells = submit("deep", "Investigate cellular automata in depth.")
        measured = submit("test", "Synthetic halo test: 8 ms", mode="remember", pins=[cells["id"]])
        old = measured["revision"]["artifactIds"][0]
        submit("new", "Synthetic halo correction", mode="remember", pins=[measured["id"]],
            lessons=[dict(text="Synthetic halo test: 17 ms", kind="correction", supersedes=old)])
        submit("noise", "Unrelated control note", mode="remember", specialist="Portfolio accounting")
        catalog = http("library")["specialists"]
        expected = {"computational matter simulation", "cellular automata", "Portfolio accounting"}
        names = {h["name"] for h in catalog}
        prompts = [("cellular automaton", "cellular automata"), ("computational matter simulation", "computational matter simulation"),
                   ("portfolio accounting", "Portfolio accounting"), ("organize calendar", None)]
        elapsed, tokens, hits = [], [], 0
        for task, label in prompts:
            start = time.perf_counter()
            result = http("library/context", {"task": task})
            elapsed.append(round((time.perf_counter() - start) * 1000, 2))
            tokens.append(result["estimatedTokens"])
            expected_head = next((h["current"] for h in catalog if h["name"] == label), None)
            hits += (result["snapshotIds"] or [None])[0] == expected_head
        historical = http("library/context", {"task": "solver", "pins": [measured["id"]]})["evidence"]
        active = http("library/context", {"task": "cellular automata"})["evidence"]
        metrics = dict(top_one=hits / len(prompts), duplicate_heads=len(catalog)-len(names), correct_labels=len(names & expected),
            pinned_specialization=cells["revision"]["parent"] == broad["id"], contamination="Unrelated" in active,
            correction="17 ms" in active and "8 ms" not in active, historical="8 ms" in historical and "17 ms" not in historical,
            estimated_evidence_tokens=tokens, local_http_ms=elapsed)
        print(json.dumps(metrics))
        assert hits == len(prompts) and names == expected and len(catalog) == len(names)
        assert not metrics["contamination"] and metrics["correction"] and metrics["historical"] and metrics["pinned_specialization"]
        if codex:
            http("library/policy?project=" + project, {"enabled": True, "routineReports": True})
            grant = http("integrations/grants", {"name": "Disposable fixture", "scopeNodeId": w["rootNodeId"],
                "capabilities": ["readProject", "contributeProject"]}, project)
            codex_probe(exe, directory, env, project, grant)
    finally:
        smoke["stop"](process)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    parser.add_argument("--codex", action="store_true")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory() as scratch:
        evaluate(args.executable.resolve(), Path(scratch).resolve(), args.codex)
