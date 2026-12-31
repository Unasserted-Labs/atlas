"""Run under Xvfb with openbox and the pinned FRAME benchmark helpers."""
import os
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
from time import sleep

from bench_apps import close_window, released, tree, wait_for, window
from tray_driver import TrayDriver


def renderers(host):
    result = []
    for pid, _ in tree(host.pid):
        if pid == host.pid:
            continue
        try:
            name = Path(f"/proc/{pid}/comm").read_text().strip()
            if name.startswith(("AtlasDesktop", "WebKit")):
                result.append(pid)
        except (FileNotFoundError, ProcessLookupError):
            continue
    return result


standalone = runpy.run_path(str(Path(__file__).with_name("smoke-standalone.py")))
port = standalone["free_port"]()
with tempfile.TemporaryDirectory() as profile, tempfile.TemporaryDirectory() as project:
    tray = TrayDriver()
    env = dict(os.environ, HOME=profile, XDG_CONFIG_HOME=profile + "/config",
               XDG_CACHE_HOME=profile + "/cache", XDG_DATA_HOME=profile + "/data")
    executable = Path(sys.argv[1]).resolve()
    command = [str(executable), "--port", str(port), "--data-dir", profile]
    host = subprocess.Popen([*command, "--background"], env=env, cwd=profile, start_new_session=True)
    try:
        base = f"http://127.0.0.1:{port}"
        standalone["wait_ready"](host, base)
        tray.wait_for_icon()
        folder = standalone["check_folder"](base, Path(project).resolve() / "Bookings")
        subprocess.run([*command, "--background"], env=env, cwd=profile, check=True, timeout=15)
        assert not renderers(host) and not window("atlas")
        tray.open()
        main = wait_for(lambda: window("atlas"), 30, "tray activation", host)
        sleep(2)
        subprocess.run(command, env=env, cwd=profile, check=True, timeout=15)
        assert window("atlas")[0] == main[0]
        close_window(main[0])
        wait_for(lambda: not window("atlas") and not renderers(host), 20, "WebView release", host)
        # Folder operations must work with the WebView closed and leave it closed.
        standalone["check_folder_restart"](base, folder)
        assert not renderers(host) and not window("atlas")
        subprocess.run(command, env=env, cwd=profile, check=True, timeout=15)
        wait_for(lambda: window("atlas"), 30, "reopen via second launch", host)
        sleep(2)
        tray.quit()
        assert host.wait(timeout=20) == 0
        wait_for(lambda: released(port) and not renderers(host) and not window("atlas"),
                 15, "shutdown")
        print("PASS background, tray open, activation, close, folder access, reopen and quit")
    finally:
        if host.poll() is None:
            host.terminate()
            host.wait(timeout=20)
        tray.close()
