#!/usr/bin/env python3
"""Run the packaged FRAME UI and use its Git-backed folder API."""

import argparse
import errno
from contextlib import contextmanager
import os
from pathlib import Path
import runpy
import queue
import threading
import shutil
import subprocess
import tempfile
import time
import urllib.error
import urllib.request


standalone = runpy.run_path(str(Path(__file__).with_name("smoke-standalone.py")))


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
    req = urllib.request.Request(base + "/api/folders", b"{}", {
        "Origin": "https://invalid.example", "Content-Type": "application/json"})
    try:
        with http.open(req, timeout=10):
            raise AssertionError("Cross-origin folder mutation accepted")
    except urllib.error.HTTPError as error:
        assert error.code == 403


def isolated_environment(directory):
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith(
        ("ATLAS_", "ATLAS__", "GIT_", "ASPNETCORE_", "DOTNET_ROOT", "SECURITY__"))}
    empty = directory / "empty-bin"
    empty.mkdir()
    env.update(PATH=str(Path(os.environ["SystemRoot"]) / "System32" if os.name == "nt" else empty),
               HOME=str(directory), USERPROFILE=str(directory),
               XDG_CONFIG_HOME=str(directory / "config"), XDG_CACHE_HOME=str(directory / "cache"),
               XDG_DATA_HOME=str(directory / "share"), WEBVIEW2_USER_DATA_FOLDER=str(directory / "webview"),
               MESA_SHADER_CACHE_DISABLE="true", DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(directory / "bundles"))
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


def exercise(executable, directory):
    resources = executable.parent / "resources"
    git = resources / "atlas-git" / ("cmd/git.exe" if os.name == "nt" else "bin/git")
    assert git.is_file()
    assert not (resources / ("Atlas.exe" if os.name == "nt" else "Atlas")).exists(), "Unexpected second app"
    env = isolated_environment(directory)
    data = directory / "private data"
    port = standalone["free_port"]()
    base = f"http://127.0.0.1:{port}"
    command = [str(executable), "--smoke-test", "--port", str(port), "--data-dir", str(data)]
    options = dict(cwd=directory, env=env, stderr=None)

    @contextmanager
    def desktop():
        process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, **options)
        try:
            # Kestrel starts before the WebView. Test the actual document before driving
            # folder mutations or reactivating the window during native initialization.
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
            # The UI only reads this after React signals mounted through the real bridge.
            process.communicate(b"\n", timeout=90)
            assert process.returncode == 0, f"Desktop mount or close failed ({process.returncode})"
            standalone["check_released"](port)
        finally:
            standalone["stop"](process)

    with desktop():
        check_security(base)
        subprocess.run(command, stdin=subprocess.DEVNULL, timeout=20, check=True, **options)
        folder = standalone["check_folder"](base, directory / "Venue bookings")

    with desktop():
        standalone["check_folder_restart"](base, folder)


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
    print("PASS packaged FRAME mount, CSP, activation, folder review and refresh, local Git history, restart and port release")
