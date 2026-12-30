#!/usr/bin/env python3
"""Run the packaged FRAME UI and the exact headless MCP command it installs."""

import argparse
import errno
from contextlib import contextmanager
import json
import os
from pathlib import Path
import runpy
import queue
import threading
import shutil
import socket
import subprocess
import tempfile
import time
import tomllib
import urllib.error
import urllib.parse
import urllib.request


standalone = runpy.run_path(str(Path(__file__).with_name("smoke-standalone.py")))


def api(base, route, data=None):
    return json.loads(standalone["request"](base, route, data=data)[0])


def check_security(base):
    http = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with http.open(base + "/", timeout=10) as response:
        csp = {directive.strip() for directive in response.headers["Content-Security-Policy"].split(";")}
        assert {"script-src 'self'", "frame-src 'none'", "frame-ancestors 'none'", "object-src 'none'"} <= csp
        assert response.headers["X-Content-Type-Options"] == "nosniff"
        html = response.read()
        assert html.index(b'src="/frame.js"') < html.index(b'src="/assets/')
    script, mime = standalone["request"](base, "/frame.js")
    assert "javascript" in mime and b"frameDesktop" in script
    for route in ("/api/folders", "/api/projects"):
        req = urllib.request.Request(base + route, b"{}", {
            "Origin": "https://invalid.example", "Content-Type": "application/json"})
        try:
            with http.open(req, timeout=10):
                raise AssertionError(f"Cross-origin mutation accepted on {route}")
        except urllib.error.HTTPError as error:
            assert error.code == 403


def isolated_environment(directory):
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith(
        ("ATLAS_", "ATLAS__", "GIT_", "ASPNETCORE_", "DOTNET_ROOT", "INTEGRATIONS__", "SECURITY__"))}
    empty = directory / "empty-bin"
    empty.mkdir()
    env.update(PATH=str(Path(os.environ["SystemRoot"]) / "System32" if os.name == "nt" else empty),
               HOME=str(directory), USERPROFILE=str(directory),
               XDG_CONFIG_HOME=str(directory / "config"), XDG_CACHE_HOME=str(directory / "cache"),
               XDG_DATA_HOME=str(directory / "share"), WEBVIEW2_USER_DATA_FOLDER=str(directory / "webview"),
               MESA_SHADER_CACHE_DISABLE="true", DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(directory / "bundles"), Integrations__AgentPort="0")
    if os.name == "nt":
        # FRAME resolves FOLDERID_LocalAppData before applying the WebView2 override.
        # Windows verifies that known folders exist under the isolated USERPROFILE.
        for variable, name in (("LOCALAPPDATA", "Local"), ("APPDATA", "Roaming")):
            path = directory / "AppData" / name
            path.mkdir(parents=True)
            env[variable] = str(path)
        env["FRAME_TRACE_STARTUP"] = "1"
    # Permit the system icon loader's sandbox helper without allowing system Git or dotnet.
    if os.name != 'nt' and Path('/usr/bin/bwrap').is_file():
        (empty / 'bwrap').symlink_to('/usr/bin/bwrap')
    assert not any(shutil.which(tool, path=env["PATH"]) for tool in ("git", "node", "dotnet"))
    return env


def check_released(port):
    deadline = time.monotonic() + 10
    address = ("127.0.0.1", port)
    while time.monotonic() < deadline:
        # Distinguish an active listener from a closed connection in TIME_WAIT.
        with socket.socket() as client:
            client.settimeout(.25)
            listening = client.connect_ex(address) == 0
        if not listening:
            with socket.socket() as probe:
                probe.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
                try:
                    probe.bind(address)
                    probe.listen(1)
                    return
                except OSError:
                    pass
        time.sleep(.1)
    raise AssertionError("ATLAS did not release its loopback port")


def check_portable(base, owner, root, head):
    """A folder edit and its review must reach the connected project on the next read."""
    portable = owner + "/portable"
    assert api(base, portable + "/open", {})["initialized"]
    proposal = {"id": "mulch", "scope": "Garden", "title": "Retain soil moisture",
                "body": "Mulch raised beds before the dry season.", "evidence": "Garden trial"}
    api(base, portable + "/propose", proposal)
    record, = api(base, portable + "/open", {"search": "mulch"})["records"]
    assert record["id"] == "mulch" and record["status"] == "proposed"
    assert proposal["body"] in (root / ".atlas/records/mulch.md").read_text(encoding="utf-8")
    unreviewed = api(base, owner + "/consult", {"task": "mulch"})
    draft, = unreviewed["records"]
    assert unreviewed["head"] != head and draft["reviewStatus"] == "proposed"
    assert draft["id"] == "mulch" and proposal["body"] not in json.dumps(unreviewed)
    standalone["review_folder_lesson"](base, root, "mulch")
    accepted = api(base, owner + "/consult", {"task": "mulch"})
    assert accepted["head"] != unreviewed["head"] and accepted["records"][0]["text"] == proposal["body"]
    return accepted["head"]


def exercise(executable, directory):
    resources = executable.parent / "resources"
    adapter = resources / ("Atlas.exe" if os.name == "nt" else "Atlas")
    assert adapter.is_file() and (resources / "atlas-git").is_dir()
    env = isolated_environment(directory)
    data = directory / "private data"
    root = directory / "Garden Planner"
    root.mkdir()
    port = standalone["free_port"]()
    base = f"http://127.0.0.1:{port}"
    command = [str(executable), "--smoke-test", "--port", str(port), "--data-dir", str(data)]
    options = dict(cwd=directory, env=env, stderr=None)

    @contextmanager
    def desktop():
        process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, **options)
        try:
            # Kestrel starts before the WebView. Test the actual document before driving
            # project mutations or reactivating the window during native initialization.
            ready = queue.Queue()
            def read_ready():
                for line in process.stdout:
                    if line.strip() == b"ATLAS_MOUNTED":
                        ready.put(True)
                        return
                ready.put(False)
            threading.Thread(target=read_ready, daemon=True).start()
            if not ready.get(timeout=80):
                raise AssertionError(f"Application exited before React mounted ({process.wait(timeout=10)})")
            standalone["wait_ready"](process, base)
            yield
            url = urllib.parse.urlsplit(api(base, "/api/projects")["agentUrl"])
            assert url.hostname == "127.0.0.1" and url.port and url.port != port
            # The UI only reads this after React signals mounted through the real bridge.
            process.communicate(b"\n", timeout=90)
            assert process.returncode == 0, f"Desktop mount or close failed ({process.returncode})"
            check_released(port)
            check_released(url.port)
        finally:
            standalone["stop"](process)

    with desktop():
        check_security(base)
        subprocess.run(command, stdin=subprocess.DEVNULL, timeout=20, check=True, **options)
        folder = standalone["check_folder"](base, directory / "Venue bookings", data)
        setup = api(base, "/api/projects", {"name": "Garden Planner", "root": str(root)})
        owner = "/api/projects/" + setup["project"]["id"]
        assert api(base, owner + "/open", {})["head"] == "empty"
        assert not list(root.iterdir()), "Registration or preview initialized the store"
        # Install first to exercise local Codex exclusions when ATLAS subsequently creates Git.
        assert api(base, owner + "/codex/install", {})["configured"]
        assert set(root.iterdir()) == {root / ".codex"}
        change = {"specialist": "Watering", "kind": "decision", "text": "Skip watering after rainfall.",
                  "decision": "irrigation", "outcome": "skip", "when": {"soil": ["wet"]}}
        head = api(base, owner + "/save", {
            "expectedHead": "empty", "retryKey": "desktop-test", "changes": [change]})["head"]
        assert head.startswith("working-")
        assert Path(api(base, owner + "/open", {})["repositoryPath"]) == root
        assert (root / ".git" / "HEAD").is_file() and (root / ".atlas" / "README.md").is_file()
        assert not list(data.rglob("expertise.git"))
        lesson, = (root / ".atlas" / "records").glob("*.md")
        markdown = lesson.read_text(encoding="utf-8")
        assert change["text"] in markdown and '"status": "accepted"' in markdown
        pending, = api(base, owner + "/consult", {"task": "rainfall"})["records"]
        assert pending["status"] == "needsFacts" and pending["missingFacts"] == ["soil"]
        assert api(base, owner + "/codex")["configured"], "Initializing Git exposed the Codex settings"
        raw = (root / ".codex" / "config.toml").read_text(encoding="utf-8")
        assert "ATLAS_PROJECT_TOKEN" not in raw and "atlas_project_" not in raw
        config = tomllib.loads(raw)
        codex = config["mcp_servers"]["atlas_project"]
        assert Path(codex["command"]) == adapter and codex["args"][:2] == ["--project-mcp", "--session"]
        session = Path(codex["args"][2])
        assert session.is_relative_to(data) and session.is_file()
        assert all(str(adapter) in h["hooks"][0]["command"] for hooks in config["hooks"].values() for h in hooks)
    assert not session.exists(), "Desktop left a live session file after shutdown"

    with desktop():
        standalone["check_folder_restart"](base, folder)
        project, = api(base, "/api/projects")["projects"]
        assert project["id"] == setup["project"]["id"]
        assert api(base, owner + "/open", {})["head"] == head
        assert api(base, owner + "/codex")["configured"]
        # The generated adapter must read the new running session, without any manual token.
        try:
            with standalone["mcp"](adapter, env, setup, subprocess.DEVNULL, codex=codex) as tool:
                assert tool("atlas_context")["head"] == head
                record, = tool("atlas_search", query="rainfall", facts={"soil": "wet"})["records"]
                assert record["status"] == "applicable" and record["text"] == change["text"]
                assert not tool("atlas_search", query="rainfall", facts={"soil": "dry"})["records"]
        except Exception:
            raise AssertionError("Generated MCP command failed after desktop restart") from None
        latest = check_portable(base, owner, root, head)
        with standalone["mcp"](adapter, env, setup, subprocess.DEVNULL, codex=codex) as tool:
            current = tool("atlas_context", task="mulch")
            assert current["head"] == latest and current["records"][0]["id"] == "mulch"
        assert api(base, owner + "/codex")["configured"]
        assert not api(base, owner + "/codex/remove", {})["configured"]
        assert not (root / ".codex").exists(), "Unexpected Codex files left in the selected project"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    args = parser.parse_args()
    if not __debug__:
        parser.error("Enable Python assertions for desktop smoke tests")
    temporary = tempfile.TemporaryDirectory(prefix="atlas-desktop-")
    try:
        exercise(args.executable.resolve(strict=True), Path(temporary.name).resolve())
    finally:
        # WebView2 can hold profile files and Mesa can finish writing its cache after exit.
        for attempt in range(51):
            try:
                temporary.cleanup()
                break
            except OSError as error:
                if attempt == 50 or error.errno not in (errno.ENOTEMPTY, errno.EACCES, errno.EPERM):
                    raise
                time.sleep(.2)
    print("PASS packaged FRAME mount, CSP, activation, folder review and refresh, local Git history, restart, MCP and port release")
