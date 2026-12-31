#!/usr/bin/env python3
"""Exercise the published browser app without its build tree, system Git, SDK or Node."""

import argparse
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import tempfile
import time
import urllib.error
import urllib.request


def free_port():
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        return listener.getsockname()[1]


def request(base, path, *, data=None):
    headers = {}
    body = None
    if data is not None:
        body = json.dumps(data).encode("utf-8")
        headers["Content-Type"] = "application/json"
    http = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with http.open(urllib.request.Request(base + path, body, headers), timeout=10) as response:
        return response.read(), response.headers.get("Content-Type", "")


def folders(base, route="", data=None):
    return json.loads(request(base, "/api/folders" + route, data=data)[0])


def check_folder(base, root):
    """Check initialization, direct saves and external edits against the same files."""
    root.mkdir()
    assert not folders(base)["folders"]
    assert folders(base, data={"root": str(root)})["needsInit"]
    assert not list(root.iterdir()) and not folders(base)["folders"], "Preview wrote files or saved a shortcut"
    notes = root / "notes.txt"
    notes.write_bytes(b"Private booking notes")
    result = folders(base, data={"root": str(root), "initialize": True})
    assert not result["needsInit"]
    folder = result["folder"]
    assert Path(folder["root"]) == root and folder["name"] == root.name
    assert (root / "AGENTS.md").is_file() and (root / ".atlas/README.md").is_file()
    assert (root / ".git/HEAD").is_file() and notes.read_bytes() == b"Private booking notes"
    route = "/" + folder["id"]
    assert folders(base, route + "/open", {})["total"] == 0
    lesson = {"id": "seating", "kind": "procedure", "scope": "Bookings", "title": "Confirm capacity",
              "body": "Check the seating plan before confirming a booking.", "evidence": "Venue handbook",
              "origin": "desktop"}
    created = folders(base, route + "/save", {"lesson": lesson})
    first, = folders(base, route + "/open", {"search": "seating"})["records"]
    assert first["version"] and first["lesson"] == created and "status" not in created
    assert lesson["body"] in folders(base, route + "/consult", {"task": "seating"})["context"]

    path = root / ".atlas/records/seating.md"
    text = path.read_text(encoding="utf-8")
    assert lesson["body"] in text
    revised = "Verify wheelchair access and the seating plan before confirming a booking."
    path.write_text(text.replace(lesson["body"], revised), encoding="utf-8")
    edited = path.read_bytes()
    try:
        folders(base, route + "/save", {"lesson": lesson, "version": first["version"]})
        raise AssertionError("Overwrote a version that had changed on disk")
    except urllib.error.HTTPError as error:
        assert error.code == 400
    assert path.read_bytes() == edited
    current, = folders(base, route + "/open", {"search": "wheelchair"})["records"]
    assert current["lesson"]["body"] == revised and current["version"] != first["version"]
    edit = {**current["lesson"], "body": revised + " Include reserved seats."}
    folders(base, route + "/save", {"lesson": edit, "version": current["version"]})
    saved, = folders(base, route + "/open", {})["records"]
    assert saved["lesson"] == edit and saved["version"] != current["version"]
    assert edit["body"] in folders(base, route + "/consult", {"task": "reserved"})["context"]
    assert '"status"' not in path.read_text(encoding="utf-8")
    # Only the initial commit should exist. Uncommitted lessons stay in the working tree.
    initial, = folders(base, route + "/history", {})["commits"]
    assert initial["date"] and initial["summary"] and initial["revision"]
    assert folders(base, route + "/open", {"at": initial["revision"]})["total"] == 0
    assert folders(base, data={"root": str(root / ".atlas")})["folder"] == folder
    return folder


def check_folder_restart(base, folder):
    """Reopen a saved folder, then forget the shortcut without removing the store."""
    assert folders(base)["folders"] == [folder]
    route = "/" + folder["id"]
    record, = folders(base, route + "/open", {})["records"]
    assert record["lesson"]["id"] == "seating" and "reserved seats" in record["lesson"]["body"]
    root = Path(folder["root"])
    path = root / ".atlas/records/seating.md"
    saved = path.read_bytes()
    assert record["lesson"]["body"].encode() in saved and b"wheelchair" in saved
    folders(base, route + "/remove", {})
    assert not folders(base)["folders"]
    assert path.read_bytes() == saved and (root / ".git/HEAD").is_file() and (root / "AGENTS.md").is_file()
    assert (root / "notes.txt").read_bytes() == b"Private booking notes"


def check_checkout(base, root, bundled_git, environment):
    """Reuse an ordinary checkout with staged and unstaged work. Only the fixture commits."""
    root.mkdir()

    def git(*args):
        return subprocess.check_output(
            [bundled_git, "-c", "maintenance.auto=false", "-c", "user.name=Fixture",
             "-c", "user.email=fixture@example.org", *args],
            cwd=root, env=environment, text=True, timeout=20).strip()

    git("init", "--template=", "-q", "-b", "main")
    git("commit", "-qm", "Start", "--allow-empty")
    revision = git("rev-parse", "HEAD")
    (root / "untracked.txt").write_bytes(b"Leave this alone.")
    staged = root / "staged.txt"
    staged.write_bytes(b"Keep the staged version.")
    git("add", "staged.txt")
    staged.write_bytes(b"Keep the unstaged version too.")
    index = git("ls-files", "--stage")
    folder = folders(base, data={"root": str(root), "initialize": True})["folder"]
    route = "/" + folder["id"]
    assert not folders(base, route + "/history", {})["commits"]

    # Write Markdown outside the app, consult it immediately, then refine it in the app.
    header = {"schema": 1, "id": "stock", "kind": "procedure", "scope": "Inventory",
              "title": "Check shipment totals", "origin": "test",
              "evidence": "A request for five units shipped five with only three available."}
    path = root / ".atlas/records/stock.md"
    path.write_text(f"---\n{json.dumps(header)}\n---\n\nCap shipments at available stock.\n", encoding="utf-8")
    first, = folders(base, route + "/open", {"id": "stock"})["records"]
    assert first["lesson"]["body"] in folders(base, route + "/consult", {"task": "shipments"})["context"]
    assert git("rev-parse", "HEAD") == revision and git("ls-files", "--stage") == index
    git("add", "--", ".atlas")
    git("commit", "-qm", "Add shipment check", "--", ".atlas")
    pin = git("rev-parse", "HEAD")
    edit = {**first["lesson"], "body": "Cap shipments at available, unreserved stock."}
    folders(base, route + "/save", {"lesson": edit, "version": first["version"]})
    commit, = folders(base, route + "/history", {})["commits"]
    assert commit["revision"] == pin and commit["summary"] == "Add shipment check"
    prior, = folders(base, route + "/open", {"at": pin})["records"]
    assert prior == first
    current, = folders(base, route + "/open", {})["records"]
    assert current["lesson"] == edit and current["version"] != first["version"]
    folders(base, route + "/remove", {})
    assert git("rev-parse", "HEAD") == pin and git("rev-parse", "HEAD^") == revision
    assert git("diff", "--cached", "--name-only") == "staged.txt"
    assert git("diff", "--name-only") == ".atlas/records/stock.md\nstaged.txt"
    assert git("show", ":staged.txt") == "Keep the staged version."
    assert staged.read_bytes() == b"Keep the unstaged version too."
    assert (root / "untracked.txt").read_bytes() == b"Leave this alone."


def wait_ready(process, base):
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError(f"ATLAS exited with code {process.returncode} before becoming ready.")
        try:
            folders(base)
            return
        except (OSError, ValueError):
            time.sleep(0.2)
    raise RuntimeError("ATLAS did not become ready within 60 seconds.")


def stop(process):
    if process.poll() is not None:
        return
    process.terminate()
    try:
        process.wait(timeout=10)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=10)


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
        executable.chmod(executable.stat().st_mode | 0o100)
        shutil.copytree(source.parent / "atlas-git", install / "atlas-git", symlinks=True)
        bundled_git = install / "atlas-git" / ("cmd/git.exe" if os.name == "nt" else "bin/git")
        assert bundled_git.is_file()

        def installation_files():
            return {file: file.lstat().st_mtime_ns for file in install.rglob("*")}

        installed = installation_files()
        private_path = directory / "empty-path"
        private_path.mkdir()
        environment = {k: v for k, v in os.environ.items() if not k.upper().startswith(
            ("ATLAS_", "GIT_", "DOTNET_ROOT", "ASPNETCORE_", "SECURITY__"))}
        environment.update({
            "PATH": str(private_path if os.name != "nt" else Path(os.environ["SystemRoot"]) / "System32"),
            "HOME": str(directory),
            "GIT_CONFIG_NOSYSTEM": "1",
            "GIT_CONFIG_GLOBAL": os.devnull,
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_BUNDLE_EXTRACT_BASE_DIR": str(directory / "native-cache"),
        })
        assert not any(shutil.which(tool, path=environment["PATH"]) for tool in ("node", "dotnet", "git"))
        data_dir = directory / "data"
        data_dir.mkdir()
        original = data_dir / "atlas.db"
        original.write_bytes(b"untouched")
        old_registry = data_dir / "specialists-v2/projects/bindings.json"
        old_registry.parent.mkdir(parents=True)
        old_registry.write_bytes(b"invalid legacy data must stay untouched")
        # A user may launch the package from a project with unrelated app settings.
        (directory / "appsettings.json").write_text("not ATLAS JSON", encoding="utf-8")
        for old in ("--project-mcp", "--codex-hook", "store"):
            refused = subprocess.run([str(executable), old], stdin=subprocess.DEVNULL,
                                     cwd=directory, env=environment, timeout=30, capture_output=True)
            assert refused.returncode == 2, f"Unexpected launch behavior for {old}"
        log = directory / "host.log"
        port = free_port()
        base = f"http://127.0.0.1:{port}"

        @contextmanager
        def host():
            with log.open("ab") as output:
                process = subprocess.Popen(
                    [str(executable), "--service", "--port", str(port), "--data-dir", str(data_dir)],
                    cwd=directory, env=environment, stdout=output, stderr=subprocess.STDOUT)
                try:
                    wait_ready(process, base)
                    yield
                finally:
                    stop(process)
                check_released(port)

        try:
            with host():
                html, content_type = request(base, "/")
                assert "text/html" in content_type, f"Unexpected document content type: {content_type}"
                document = html.decode("utf-8")
                assert 'id="root"' in document and "/frame.js" not in document
                asset = re.search(r'(?:src|href)="(/assets/[^"]+\.js)"', document)
                assert asset, "The document does not reference an embedded JavaScript asset."
                javascript, asset_type = request(base, asset.group(1))
                assert javascript and "javascript" in asset_type, "The embedded JavaScript asset was not served."
                folder = check_folder(base, directory / "Venue bookings")
                check_checkout(base, directory / "source with spaces", bundled_git, environment)
            with host():
                check_folder_restart(base, folder)
            assert original.read_bytes() == b"untouched"
            assert old_registry.read_bytes() == b"invalid legacy data must stay untouched"
        except BaseException:
            if log.exists():
                print(log.read_text(encoding="utf-8", errors="replace")[-12000:])
            raise

        assert installation_files() == installed, "The app wrote runtime data beside its executable."
        print("PASS packaged UI, direct saves, Git history, restart and shutdown without system Git, SDK or Node")


if __name__ == "__main__":
    main()
