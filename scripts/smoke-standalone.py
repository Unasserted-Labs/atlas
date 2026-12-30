#!/usr/bin/env python3
"""Exercise the published executable without its publish directory, system Git, SDK or Node."""

import argparse
from contextlib import contextmanager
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
import tomllib
import urllib.error
import urllib.request


def free_port(*exclude):
    while True:
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
            if port not in exclude:
                return port


def request(base, path, *, data=None, method=None):
    headers = {}
    body = None
    if data is not None:
        body = json.dumps(data).encode("utf-8")
        headers["Content-Type"] = "application/json"
    with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(urllib.request.Request(base + path, body, headers, method=method), timeout=10) as response:
        return response.read(), response.headers.get("Content-Type", "")


def folders(base, route="", data=None):
    return json.loads(request(base, "/api/folders" + route, data=data)[0])


def check_folder(base, root, data_dir):
    """Exercise portable expertise before any project, credentials or agent listener exist."""
    root.mkdir()
    assert not folders(base)["folders"]
    assert folders(base, data={"root": str(root)})["needsInit"]
    assert not list(root.iterdir()) and not folders(base)["folders"], "A preview changed the folder or saved it"
    result = folders(base, data={"root": str(root), "initialize": True})
    assert not result["needsInit"]
    folder = result["folder"]
    assert Path(folder["root"]) == root and folder["name"] == root.name
    assert (root / "AGENTS.md").is_file() and (root / ".atlas" / "README.md").is_file()
    route = "/" + folder["id"]
    assert folders(base, route + "/open", {})["total"] == 0
    lesson = {"id": "seating", "kind": "procedure", "scope": "Bookings", "title": "Confirm capacity",
              "body": "Check the seating plan before confirming a booking.", "evidence": "Venue handbook",
              "origin": "desktop", "status": "proposed"}
    folders(base, route + "/propose", {"lesson": lesson})
    draft, = folders(base, route + "/open", {"search": "seating"})["records"]
    assert draft["version"] and all(draft["lesson"][key] == value for key, value in lesson.items())
    folders(base, route + "/review", {
        "id": lesson["id"], "status": "accepted", "version": draft["version"]})
    accepted, = folders(base, route + "/open", {})["records"]
    assert accepted["lesson"]["status"] == "accepted" and accepted["version"] != draft["version"]
    # The fresh Git history includes the initialization, leaving edits for the user to commit.
    initial, = folders(base, route + "/history", {})["commits"]
    assert initial["date"] and initial["summary"] and initial["revision"]
    assert folders(base, route + "/open", {"at": initial["revision"]})["total"] == 0
    assert folders(base, data={"root": str(root / ".atlas")})["folder"] == folder
    projects = json.loads(request(base, "/api/projects")[0])
    assert not projects["projects"] and not projects["enabled"]
    assert not (data_dir / "expertise/projects").exists() and not (root / ".codex").exists()
    return folder


def check_folder_restart(base, folder):
    """A saved folder survives restart. Forgetting it leaves the actual store intact."""
    assert folders(base)["folders"] == [folder]
    route = "/" + folder["id"]
    record, = folders(base, route + "/open", {})["records"]
    assert record["lesson"]["id"] == "seating" and record["lesson"]["status"] == "accepted"
    root = Path(folder["root"])
    path = root / ".atlas/records/seating.md"
    saved = path.read_bytes()
    assert record["lesson"]["body"].encode() in saved
    folders(base, route + "/remove", {})
    assert not folders(base)["folders"]
    assert path.read_bytes() == saved and (root / ".git/HEAD").is_file() and (root / "AGENTS.md").is_file()


def review_folder_lesson(base, root, lesson_id):
    """Review the connected project's actual Markdown through the normal folder UI."""
    bookmark = folders(base, data={"root": str(root)})
    assert not bookmark["needsInit"]
    route = "/" + bookmark["folder"]["id"]
    draft, = folders(base, route + "/open", {"id": lesson_id})["records"]
    assert draft["lesson"]["status"] == "proposed"
    path = root / ".atlas" / "records" / f"{lesson_id}.md"
    assert draft["lesson"]["body"] in path.read_text(encoding="utf-8")
    folders(base, route + "/review", {"id": lesson_id, "version": draft["version"], "status": "accepted"})
    accepted, = folders(base, route + "/open", {"id": lesson_id})["records"]
    assert accepted["version"] != draft["version"] and accepted["lesson"]["status"] == "accepted"
    assert '"status": "accepted"' in path.read_text(encoding="utf-8")
    folders(base, route + "/remove", {})
    assert path.exists(), "Removing the bookmark deleted the project's lesson"


def check_draft(tool, item, text):
    assert item["reviewStatus"] == "proposed"
    context = tool("atlas_context", task="uncapped")
    draft, = context["records"]
    assert draft["id"] == item["id"] and draft["reviewStatus"] == "proposed"
    assert not draft["active"] and text not in json.dumps(context)


def wait_ready(process, base):
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError(f"Standalone executable exited with code {process.returncode} before becoming ready.")
        try:
            folders(base)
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


@contextmanager
def mcp(executable, environment, grant, output, local=False, codex=None):
    """Talk to the packaged project MCP server from the matching source checkout."""
    if codex is not None:
        assert Path(codex["command"]) == executable and codex["args"][0] == "--project-mcp"
        assert not {"cwd", "env", "env_vars"}.intersection(codex)
        command, cwd = [codex["command"], *codex["args"]], grant["project"]["root"]
    elif local:
        assert Path(grant["command"]).resolve() == executable.resolve()
        assert grant["args"][0] == "--local-mcp"
        command, cwd = [grant["command"], *grant["args"]], grant["cwd"]
        environment = {**environment, **grant["env"]}
    else:
        command, cwd = [str(executable), "--project-mcp"], grant["project"]["root"]
        environment = {**environment, "ATLAS_AGENT_URL": grant["agentUrl"], "ATLAS_PROJECT_TOKEN": grant["token"]}
    process = subprocess.Popen(command, env=environment, cwd=cwd,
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
        assert initialized["serverInfo"]["name"] == "atlas-project"
        send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        names = {tool["name"] for tool in call(2, "tools/list", {})["tools"]}
        assert names == {"atlas_context", "atlas_search", "atlas_inspect", "atlas_contribute", "atlas_history"}
        identifier = 2

        def tool(name, denied=False, **arguments):
            nonlocal identifier
            identifier += 1
            result = call(identifier, "tools/call", {"name": name, "arguments": arguments})
            if denied:
                assert result.get("isError"), f"Expected the project server to deny {name}."
                return
            assert not result.get("isError"), result["content"][0]["text"]
            return json.loads(result["content"][0]["text"])

        yield tool
    finally:
        process.stdin.close()
        try:
            process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            stop(process)
        process.stdout.close()


def check_codex(base, owner, executable, environment, grant, output, head):
    """Run the actual generated commands after ATLAS restarts on a different port."""
    root = Path(grant["project"]["root"])
    path = root / ".codex" / "config.toml"
    raw = path.read_text(encoding="utf-8")
    assert "atlas_project_" not in raw and "ATLAS_PROJECT_TOKEN" not in raw
    config = tomllib.loads(raw)
    assert json.loads(request(base, owner + "/codex")[0])["configured"]
    assert set(config["hooks"]) == {"SessionStart", "UserPromptSubmit", "PostToolUse", "Stop", "Interrupt"}
    hook, = config["hooks"]["UserPromptSubmit"]
    handler, = hook["hooks"]
    shell = [shutil.which("pwsh"), "-NoProfile", "-NonInteractive", "-Command"] if os.name == "nt" else ["/bin/sh", "-c"]
    event = {"hook_event_name": "UserPromptSubmit", "cwd": str(root), "session_id": "smoke", "turn_id": "first"}
    result = json.loads(subprocess.check_output([*shell, handler["command"]], input=json.dumps(event).encode(),
                                                cwd=root, env=environment, timeout=20))
    hint = result["hookSpecificOutput"]["additionalContext"]
    handle = re.search(r'ATLAS handle "([0-9a-f]{32})"', hint)
    assert handle and "atlas_context" in hint
    with mcp(executable, environment, grant, output, codex=config["mcp_servers"]["atlas_project"]) as tool:
        assert tool("atlas_context", handle=handle[1])["head"] == head
    health = json.loads(request(base, owner + "/open", data={})[0])["health"]
    assert health["lastEvent"] and health["lastHint"] and health["lastOpen"]
    assert not json.loads(request(base, owner + "/codex/remove", data={})[0])["configured"]
    assert not path.exists()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    args = parser.parse_args()
    if not __debug__:
        parser.error("Enable Python assertions to run the smoke test.")
    source = args.executable.resolve(strict=True)

    with tempfile.TemporaryDirectory(prefix="atlas-standalone-smoke-") as temporary:
        directory = Path(temporary).resolve()
        install = directory / "ATLAS install"
        install.mkdir()
        executable = install / source.name
        shutil.copy2(source, executable)
        shutil.copytree(source.parent / "atlas-git", install / "atlas-git", symlinks=True)
        # Even fixture setup and inspection must work without a machine-wide Git install.
        bundled_git = install / "atlas-git" / ("cmd/git.exe" if os.name == "nt" else "bin/git")
        assert bundled_git.is_file()
        private_path = directory / "empty-path"
        private_path.mkdir()
        executable.chmod(executable.stat().st_mode | 0o100)
        def installation_files():
            return {file: file.lstat().st_mtime_ns for file in install.rglob("*")}

        installed = installation_files()
        data_dir = directory / "data"
        data_dir.mkdir()
        original = data_dir / "atlas.db"
        original.write_bytes(b"untouched")
        older = data_dir / "specialists-v2"
        older.mkdir()
        (older / "projects").mkdir()
        old_registry = older / "projects" / "bindings.json"
        old_registry.write_text("invalid legacy data must stay untouched")
        log = directory / "host.log"
        port = free_port()
        agent_port = free_port(port)
        base = f"http://127.0.0.1:{port}"
        environment = dict(os.environ)
        for key in list(environment):
            if key.upper().startswith(("ATLAS_", "GIT_", "DOTNET_ROOT", "ASPNETCORE_URLS", "ASPNETCORE_HTTP_PORTS", "ASPNETCORE_HTTPS_PORTS")):
                environment.pop(key)
        environment.update({
            "PATH": str(private_path if os.name != "nt" else Path(os.environ["SystemRoot"]) / "System32"),
            "GIT_CONFIG_NOSYSTEM": "1",
            "GIT_CONFIG_GLOBAL": os.devnull,
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_BUNDLE_EXTRACT_BASE_DIR": str(directory / "native-cache"),
            "Integrations__AgentPort": str(agent_port),
        })

        if os.name == "nt":
            environment["PATH"] += os.pathsep + str(Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0")
        assert not any(shutil.which(tool, path=environment["PATH"]) for tool in ("node", "dotnet", "git"))

        def git(cwd, *args):
            # Fixture commits run on an empty PATH, without any background maintenance helpers.
            return subprocess.check_output([bundled_git, "-c", "maintenance.auto=false", *args],
                                           cwd=cwd, env=environment, text=True, timeout=20).strip()

        root = directory / "source with spaces"
        git(directory, "init", "--template=", "-q", "-b", "main", str(root))
        git(root, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.org", "commit", "-qm", "start", "--allow-empty")
        revision = git(root, "rev-parse", "HEAD")
        (root / "untracked.txt").write_text("Leave this alone.")
        staged = root / "staged.txt"
        staged.write_text("Keep the staged version.")
        git(root, "add", "staged.txt")
        staged.write_text("Keep the unstaged version too.")

        def source_state():
            return (git(root, "ls-files", "--stage", "--", ".", ":(exclude).atlas"),
                    git(root, "status", "--porcelain", "--", ".", ":(exclude).atlas"))

        def commit_lessons(subject):
            # Act as the user. Keep their unrelated staged and unstaged edits intact.
            git(root, "add", "--", ".atlas")
            git(root, "-c", "user.name=Fixture", "-c", "user.email=fixture@example.org",
                "commit", "-qm", subject, "--", ".atlas")
            return git(root, "rev-parse", "HEAD")

        before = source_state()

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
                    folder = check_folder(base, directory / "Venue bookings", data_dir)
                    setup = json.loads(request(base, "/api/projects", data={"name": "Fixture", "root": str(root)})[0])
                    owner = "/api/projects/" + setup["project"]["id"]
                    failure = dict(expectedHead="empty", retryKey="initial", changes=[{
                        "specialist": "Inventory", "kind": "failure", "text": "Uncapped demand inflates stock.",
                        "basis": "Transferring 5 from 3 left 0 and credited 5.", "appliesWhen": "Demand exceeds supply",
                        "check": "Assert total after transfer is 3."}])
                    with mcp(executable, environment, setup, output) as tool:
                        assert not tool("atlas_context")["writable"]
                        tool("atlas_contribute", denied=True, **failure)
                        assert not (root / ".atlas").exists() and not git(root, "for-each-ref", "refs/atlas/")
                        request(base, owner + "/options", data={"writable": True})
                        first = tool("atlas_contribute", **failure)["head"]
                        item, = tool("atlas_search", query="uncapped")["records"]
                        check_draft(tool, item, failure["changes"][0]["text"])
                        detail, = tool("atlas_inspect", id=item["id"])["records"]
                        assert detail["reviewStatus"] == "proposed" and detail["check"] == failure["changes"][0]["check"]
                        assert detail["text"] == failure["changes"][0]["text"]
                        assert (root / ".atlas" / "records" / (item["id"] + ".md")).is_file()
                        assert first.startswith("working-") and not tool("atlas_history")["commits"]
                        assert git(root, "rev-parse", "HEAD") == revision and source_state() == before
                        assert not git(root, "for-each-ref", "refs/atlas/")
                        first_commit = commit_lessons("Describe transfer failure")
                        correction = dict(expectedHead=first, retryKey="revision", changes=[{
                            "specialist": "Inventory", "kind": "correction", "text": "Cap the shared transfer.",
                            "supersedes": item["id"], "basis": "This case now totals 3."}])
                        second = tool("atlas_contribute", **correction)["head"]
                        assert second != first
                        replacement, = tool("atlas_search", query="uncapped")["records"]
                        assert replacement["kind"] == "correction" and replacement["id"] != item["id"]
                        check_draft(tool, replacement, correction["changes"][0]["text"])
                        assert not tool("atlas_search", query="typography")["records"]
                        tool("atlas_inspect", specialist="Inventory", pin=first, denied=True)
                        assert tool("atlas_inspect", specialist="Inventory", pin=first_commit)["records"][0]["kind"] == "failure"
                    expertise = Path(json.loads(request(base, owner + "/open", data={})[0])["repositoryPath"])
                    assert expertise == root and not list(data_dir.rglob("expertise.git"))
                    assert not git(root, "for-each-ref", "refs/atlas/")
                    assert git(root, "rev-parse", "main") == first_commit
                    assert not git(root, "diff", "--cached", "--name-only", "--", ".atlas")
                    second_commit = commit_lessons("Correct transfer rule")
                    assert git(root, "rev-parse", "HEAD^") == first_commit
                    assert '"status": "proposed"' in git(root, "show", f"HEAD:.atlas/records/{replacement['id']}.md")
                    status = json.loads(request(base, owner + "/codex/install", data={})[0])
                    assert status["managed"] and status["configured"]
                    assert git(root, "check-ignore", ".codex/config.toml") == ".codex/config.toml"
                    assert source_state() == before
                finally:
                    stop(process)

            with log.open("ab") as output:
                environment["Integrations__AgentPort"] = str(free_port(port, agent_port))
                process = start(output)
                try:
                    wait_ready(process, base)
                    check_folder_restart(base, folder)
                    setup["agentUrl"] = json.loads(request(base, "/api/projects")[0])["agentUrl"]
                    assert setup["agentUrl"] != f"http://127.0.0.1:{agent_port}"
                    with mcp(executable, environment, setup, output) as tool:
                        assert tool("atlas_contribute", **correction)["head"] == second
                        assert tool("atlas_context")["head"] == second
                        assert [row["id"] for row in tool("atlas_history")["commits"]] == [second_commit, first_commit]
                        review_folder_lesson(base, root, replacement["id"])
                        refreshed = tool("atlas_context", task="uncapped")
                        reviewed = refreshed["head"]
                        assert reviewed != second and git(root, "rev-parse", "HEAD") == second_commit
                        assert not git(root, "for-each-ref", "refs/atlas/")
                        assert refreshed["records"][0]["text"] == correction["changes"][0]["text"]
                        old, = tool("atlas_inspect", id=replacement["id"], pin=second_commit)["records"]
                        assert old["reviewStatus"] == "proposed"
                        assert tool("atlas_contribute", **correction)["head"] == second
                        assert tool("atlas_context")["head"] == reviewed
                        request(base, owner + "/rotate", data={})
                        tool("atlas_context", denied=True)
                    check_codex(base, owner, executable, environment, setup, output, reviewed)
                    codex_file = root / ".codex" / "config.toml"
                    codex_file.parent.mkdir(exist_ok=True)
                    shared = b"# Shared team settings"
                    codex_file.write_bytes(shared)
                    git(root, "add", ".codex/config.toml")
                    status = json.loads(request(base, owner + "/codex/install", data={})[0])
                    assert status["tracked"] and not status["configured"]
                    assert codex_file.read_bytes() == shared
                    assert git(root, "show", ":.codex/config.toml") == shared.decode()
                    git(root, "restore", "--staged", ".codex/config.toml")
                    codex_file.unlink()
                    assert original.read_bytes() == b"untouched"
                    assert old_registry.read_text() == "invalid legacy data must stay untouched"
                    assert git(root, "rev-parse", "HEAD") == second_commit
                    assert source_state() == before
                    assert (root / "untracked.txt").read_text() == "Leave this alone."
                    assert git(root, "show", ":staged.txt") == "Keep the staged version."
                    assert staged.read_text() == "Keep the unstaged version too."
                    for retired in ("/api/library", "/api/connections", owner + "/timeline"):
                        try:
                            request(base, retired)
                            raise AssertionError(f"Unexpected route {retired}")
                        except urllib.error.HTTPError as e:
                            assert e.code == 404
                finally:
                    stop(process)
            plain = directory / "Plain project"
            plain.mkdir()
            direct = json.loads(subprocess.check_output(
                [str(executable), "init", "--write", "--data-dir", str(directory / "plain-data")],
                cwd=plain, env=environment, timeout=30))
            assert not list(plain.iterdir()), "Registration initialized the selected folder before any write"
            with log.open("ab") as output, mcp(executable, environment, direct, output, local=True) as tool:
                initial = tool("atlas_contribute", **failure)["head"]
                assert tool("atlas_context")["head"] == initial
                proposed, = tool("atlas_search", query="uncapped")["records"]
                check_draft(tool, proposed, failure["changes"][0]["text"])
            assert (plain / ".atlas" / "records" / (proposed["id"] + ".md")).is_file()
            assert initial.startswith("working-") and not git(plain, "for-each-ref", "refs/atlas/")
            assert git(plain, "rev-list", "--count", "HEAD") == "1"
            assert set(git(plain, "ls-tree", "-r", "--name-only", "HEAD").splitlines()) == {
                ".atlas/.gitignore", ".atlas/README.md", ".atlas/atlas.json"}
            # Exercise the generated direct configuration with both listeners stopped.
            local = json.loads(subprocess.check_output(
                [str(executable), "init", "--data-dir", str(directory / "direct")],
                cwd=root, env=environment, timeout=30))
            with log.open("ab") as output, mcp(executable, environment, local, output, local=True) as tool:
                brief = tool("atlas_context", task="How do we avoid uncapped demand?", budget=256)
                assert brief["head"] == reviewed and not brief["writable"]
                assert brief["records"][0]["kind"] == "correction"
                assert brief["records"][0]["text"] == correction["changes"][0]["text"]
                tool("atlas_contribute", denied=True, **correction)
            assert source_state() == before
            assert not git(root, "for-each-ref", "refs/atlas/")
            assert git(root, "rev-parse", "HEAD") == second_commit
            assert not git(root, "diff", "--cached", "--name-only", "--", ".atlas")
        except BaseException:
            if log.exists():
                print(log.read_text(encoding="utf-8", errors="replace")[-12000:])
            raise

        assert installation_files() == installed, "The app wrote runtime data beside its executable."
        print("PASS: packaged UI, portable folder review and removal, Codex hook and project MCP, Git history, pinned reads, corrections, restart, "
              "retry, permissions and token rotation without system Git, SDK or Node.")


if __name__ == "__main__":
    main()
