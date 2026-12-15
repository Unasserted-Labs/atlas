#!/usr/bin/env python3
"""Exercise the published executable without its publish directory, SDK, or Node."""

import argparse
import json
import os
from pathlib import Path
import re
import queue
import shutil
import socket
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.request


def free_port():
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        return listener.getsockname()[1]


def request(base, path, *, data=None, method=None):
    headers = {}
    body = None
    if data is not None:
        body = json.dumps(data).encode("utf-8")
        headers["Content-Type"] = "application/json"
    with urllib.request.urlopen(urllib.request.Request(base + path, body, headers, method=method), timeout=10) as response:
        return response.read(), response.headers.get("Content-Type", "")


def wait_ready(process, base):
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError(f"Standalone executable exited with code {process.returncode} before becoming ready.")
        try:
            payload, _ = request(base, "/api/library")
            json.loads(payload)
            return
        except (OSError, ValueError, urllib.error.URLError):
            time.sleep(0.2)
    raise RuntimeError("Standalone executable did not become ready within 60 seconds.")


def stop(process):
    if process.poll() is not None:
        return
    process.terminate()
    try:
        process.wait(timeout=10)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=10)


def check_mcp(executable, environment, grant, base, output):
    """Use the published stdio server and real loopback grant surface."""
    environment = {**environment, "ATLAS_AGENT_URL": grant["url"], "ATLAS_AGENT_TOKEN": grant["token"]}
    process = subprocess.Popen([str(executable), "--mcp"], env=environment,
                               stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=output,
                               text=True, encoding="utf-8", bufsize=1)
    lines = queue.Queue()

    def collect():
        for line in process.stdout:
            lines.put(line)
        lines.put(None)

    threading.Thread(target=collect, daemon=True).start()

    def send(message):
        process.stdin.write(json.dumps(message) + "\n")
        process.stdin.flush()

    def call(identifier, method, params):
        send({"jsonrpc": "2.0", "id": identifier, "method": method, "params": params})
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            try:
                line = lines.get(timeout=max(0.01, deadline - time.monotonic()))
            except queue.Empty as error:
                raise RuntimeError(f"MCP {method} timed out.") from error
            if line is None:
                raise RuntimeError(f"MCP exited while waiting for {method}.")
            message = json.loads(line)  # stdout must contain protocol messages only.
            if message.get("id") == identifier:
                assert "error" not in message, f"MCP {method} returned a protocol error."
                return message["result"]
        raise RuntimeError(f"MCP {method} timed out.")

    try:
        initialized = call(1, "initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
            "clientInfo": {"name": "atlas-packaged-smoke", "version": "1.0"}})
        assert initialized["serverInfo"]["name"] == "atlas"
        send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        tools = call(2, "tools/list", {})["tools"]
        names = {tool["name"] for tool in tools}
        assert names == {"atlas_consult", "atlas_context", "atlas_inspect", "atlas_learn", "atlas_remember", "atlas_execution"}
        context = {"name": "atlas_context", "arguments": {"task": "chunked solver"}}
        result = call(3, "tools/call", context)
        assert not result.get("isError") and "synthetic benchmark" in json.dumps(result)
        denied = call(4, "tools/call", {"name": "atlas_learn", "arguments": {
            "task": "Investigate chunk boundaries", "idempotencyKey": "read-only"}})
        assert denied.get("isError"), "A read-only connection started research."
        request(base, f'/api/connections/{grant["grant"]["id"]}/revoke', data={})
        assert call(5, "tools/call", context).get("isError"), "The MCP adapter used a revoked connection."
    finally:
        process.stdin.close()
        try:
            process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            stop(process)
        process.stdout.close()


def check_local_embeddings(base, directory):
    # Exercise both packaged weights and the MCP evidence boundary without a provider, SDK or Git executable.
    root = (directory / "project").resolve()
    (root / ".git" / "objects").mkdir(parents=True)
    (root / ".git" / "HEAD").write_text("ref: refs/heads/main\n")
    setup = json.loads(request(base, "/api/projects", data={"name": "Local test", "root": str(root)})[0])
    owner = "/api/projects/" + setup["project"]["id"]

    def call(action, body):
        url = setup["agentUrl"] + "/agent/v1/project/" + action
        headers = {"Authorization": "Bearer " + setup["token"], "Content-Type": "application/json"}
        req = urllib.request.Request(url, json.dumps(body).encode(), headers)
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req, timeout=10) as response:
            return json.load(response)

    def send(session, kind, **args):
        return call("event", dict(cwd=str(root), sessionId=session, turnId="1", kind=kind, **args))

    try:
        send("prior", "UserPromptSubmit", prompt="Keep photo resizing.")
        send("prior", "Stop", answer="Agreed.")
        assert "potion-base" in json.loads(request(base, owner + "/specialists")[0])["semantic"]
        selected = send("new", "UserPromptSubmit", prompt="Improve image resize.")
        assert selected["count"] == 1 and selected["receipt"]
        evidence = call("recall", {"receipt": selected["receipt"]})["evidence"]
        assert len(evidence) == 1 and evidence[0]["prompt"] == "Keep photo resizing."
        assert not send("other", "UserPromptSubmit", prompt="Check server patches.")["count"]
    finally:
        request(base, owner + "/delete", data={})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    args = parser.parse_args()
    source = args.executable.resolve(strict=True)

    with tempfile.TemporaryDirectory(prefix="atlas-standalone-smoke-") as temporary:
        directory = Path(temporary)
        install = directory / "install"
        install.mkdir()
        executable = install / source.name
        shutil.copy2(source, executable)
        executable.chmod(executable.stat().st_mode | 0o100)
        data_dir = directory / "data"
        data_dir.mkdir()
        original = data_dir / "atlas.db"
        original.write_bytes(b"untouched")
        older = data_dir / "specialists-v1"
        older.mkdir()
        (older / "keep.json").write_text("{}")
        log = directory / "host.log"
        port = free_port()
        agent_port = free_port()
        while agent_port == port:
            agent_port = free_port()
        base = f"http://127.0.0.1:{port}"
        environment = dict(os.environ)
        for key in list(environment):
            if key.upper().startswith(("DOTNET_ROOT", "ASPNETCORE_URLS", "ASPNETCORE_HTTP_PORTS", "ASPNETCORE_HTTPS_PORTS")):
                environment.pop(key)
        environment.update({
            "PATH": str(install),
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_BUNDLE_EXTRACT_BASE_DIR": str(directory / "native-cache"),
            "Research__Provider": "demo",
            "Research__DataPath": str(data_dir / "provider"),
            "OpenAI__ApiKey": "",
            "OPENAI_API_KEY": "",
            "Integrations__AgentPort": str(agent_port),
        })

        def start(output):
            return subprocess.Popen(
                [str(executable), "--service", "--port", str(port), "--data-dir", str(data_dir)],
                cwd=install, env=environment, stdout=output, stderr=subprocess.STDOUT,
            )

        try:
            with log.open("wb") as output:
                process = start(output)
                try:
                    wait_ready(process, base)
                    html, content_type = request(base, "/")
                    assert "text/html" in content_type, f"Unexpected document content type: {content_type}"
                    document = html.decode("utf-8")
                    assert 'id="root"' in document, "The embedded React document is missing."
                    asset = re.search(r'(?:src|href)="(/assets/[^\"]+\.js)"', document)
                    assert asset, "The document does not reference an embedded JavaScript asset."
                    javascript, asset_type = request(base, asset.group(1))
                    assert javascript and "javascript" in asset_type, "The embedded JavaScript asset was not served."
                    report = {"text": "synthetic benchmark for a chunked solver", "mode": "remember",
                              "specialist": "Chunked solver", "idempotencyKey": "packaged-report"}
                    saved, _ = request(base, "/api/library/turns", data=report)
                    snapshot = json.loads(saved)["result"]["published"]["id"]
                    owner = json.loads(saved)["result"]["published"]["revision"]["specialistId"]
                    payload, _ = request(base, "/api/connections", data={
                        "name": "Packaged MCP verification", "specialists": [owner]})
                    check_mcp(executable, environment, json.loads(payload), base, output)
                    check_local_embeddings(base, directory)
                    assert json.loads(request(base, "/api/connections")[0])["connections"] == []
                    for retired in ("/api/workspaces", "/research"):
                        try:
                            request(base, retired)
                            raise AssertionError(f"Unexpected route {retired}")
                        except urllib.error.HTTPError as e:
                            assert e.code == 404
                finally:
                    stop(process)

            # A second start with the same data directory must retain the original snapshot.
            with log.open("ab") as output:
                process = start(output)
                try:
                    wait_ready(process, base)
                    assert original.read_bytes() == b"untouched" and (older / "keep.json").read_text() == "{}"
                    assert (data_dir / "specialists-v2" / "library").is_dir()
                    assert list(data_dir.rglob("*.db")) == [original]
                    repeated, _ = request(base, "/api/library/turns", data=report)
                    assert json.loads(repeated)["result"]["published"]["id"] == snapshot
                    history, _ = request(base, "/api/library/snapshot/" + snapshot)
                    assert json.loads(history)["history"] == [snapshot]
                finally:
                    stop(process)
        except BaseException:
            if log.exists():
                print(log.read_text(encoding="utf-8", errors="replace")[-12000:])
            raise

        assert list(install.iterdir()) == [executable], "The app wrote runtime data beside its executable."
        print("PASS: isolated executable serves embedded UI/API, preserves old files and specialist history across restarts, and runs MCP stdio with enforced read-only and revocation checks, without SDK or Node on PATH.")


if __name__ == "__main__":
    main()
