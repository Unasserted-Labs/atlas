"""Exercise the packaged ATLAS Windows owner and renderer in an isolated, local-only profile."""
import ctypes as c
from ctypes import wintypes as w
import os
from pathlib import Path
import socket
import struct
import subprocess
import sys
import tempfile
import time
import urllib.request

if sys.platform != "win32" or len(sys.argv) != 2:
    raise SystemExit("Usage on Windows: python scripts/windows-desktop.py artifacts/desktop/AtlasDesktop-win32-x64")

kernel = c.WinDLL("kernel32", use_last_error=True)
user = c.WinDLL("user32", use_last_error=True)
kernel.CreateToolhelp32Snapshot.argtypes = [w.DWORD, w.DWORD]
kernel.CreateToolhelp32Snapshot.restype = w.HANDLE
kernel.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
kernel.OpenProcess.restype = w.HANDLE
kernel.CloseHandle.argtypes = [w.HANDLE]
kernel.WaitForSingleObject.argtypes = [w.HANDLE, w.DWORD]
kernel.GetExitCodeProcess.argtypes = [w.HANDLE, c.POINTER(w.DWORD)]
user.FindWindowW.argtypes = [w.LPCWSTR, w.LPCWSTR]
user.FindWindowW.restype = w.HWND
user.GetWindowThreadProcessId.argtypes = [w.HWND, c.POINTER(w.DWORD)]
user.IsWindowVisible.argtypes = [w.HWND]
user.GetWindowTextW.argtypes = [w.HWND, w.LPWSTR, c.c_int]
user.GetClassNameW.argtypes = [w.HWND, w.LPWSTR, c.c_int]
user.PostMessageW.argtypes = [w.HWND, w.UINT, w.WPARAM, w.LPARAM]
enum_proc = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
user.EnumWindows.argtypes = [enum_proc, w.LPARAM]


def require(ok, message):
    if not ok:
        raise AssertionError(message)


def subsystem(executable):
    with executable.open("rb") as stream:
        stream.seek(0x3C)
        stream.seek(struct.unpack("<I", stream.read(4))[0])
        require(stream.read(4) == b"PE\0\0", "Expected a Windows executable")
        stream.seek(20 + 68, 1)  # COFF header, then optional header's Subsystem field
        return struct.unpack("<H", stream.read(2))[0]


def no_console(pid):
    # Detach a short-lived probe, leaving the test runner's own console intact.
    # AttachConsole must report ERROR_INVALID_HANDLE, not a missing PID or denied access.
    code = """
import ctypes, sys
api = ctypes.WinDLL("kernel32", use_last_error=True)
api.FreeConsole()
attached = api.AttachConsole(int(sys.argv[1]))
sys.exit(0 if not attached and ctypes.get_last_error() == 6 else 1)
"""
    result = subprocess.run([sys.executable, "-I", "-c", code, str(pid)], timeout=15)
    require(result.returncode == 0, "Expected a running process without a console")


class ProcessEntry(c.Structure):
    _fields_ = [("size", w.DWORD), ("usage", w.DWORD), ("pid", w.DWORD),
                ("heap", c.c_size_t), ("module", w.DWORD), ("threads", w.DWORD),
                ("parent", w.DWORD), ("priority", w.LONG), ("flags", w.DWORD),
                ("exe", w.WCHAR * 260)]


kernel.Process32FirstW.argtypes = [w.HANDLE, c.POINTER(ProcessEntry)]
kernel.Process32NextW.argtypes = [w.HANDLE, c.POINTER(ProcessEntry)]


def children(pid):
    # Read executable names and parentage only. Never inspect command lines.
    snapshot = kernel.CreateToolhelp32Snapshot(2, 0)  # TH32CS_SNAPPROCESS
    require(snapshot != w.HANDLE(-1).value, "Process snapshot failed")
    try:
        entry = ProcessEntry()
        entry.size = c.sizeof(entry)
        handle = w.HANDLE(snapshot)
        require(kernel.Process32FirstW(handle, c.byref(entry)), "Empty process snapshot")
        found = set()
        while True:
            if entry.parent == pid and entry.exe.lower() in ("atlasdesktop.exe",):
                found.add(entry.pid)
            if not kernel.Process32NextW(handle, c.byref(entry)):
                require(c.get_last_error() == 18, "Incomplete process snapshot")
                return found
    finally:
        kernel.CloseHandle(snapshot)


def windows(pids, *, tray=False):
    found = []

    @enum_proc
    def visit(hwnd, _):
        pid = w.DWORD()
        user.GetWindowThreadProcessId(hwnd, c.byref(pid))
        if pid.value in pids and bool(user.IsWindowVisible(hwnd)) != tray:
            title = c.create_unicode_buffer(128)
            kind = c.create_unicode_buffer(64)
            user.GetWindowTextW(hwnd, title, len(title))
            user.GetClassNameW(hwnd, kind, len(kind))
            if not tray or (title.value == "ATLAS" and kind.value.lower() == "static"):
                found.append((hwnd, pid.value, title.value))
        return True

    require(user.EnumWindows(visit, 0), "Window enumeration failed")
    return found


def until(host, check, description, timeout=45):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        require(host.poll() is None, "ATLAS exited while waiting for " + description)
        result = check()
        if result:
            return result
        time.sleep(.15)
    raise AssertionError("Timed out waiting for " + description)


def close_renderer(host):
    def renderer():
        return next(((hwnd, pid) for hwnd, pid, title in windows(children(host.pid))
                     if title.lower() == "atlas"), None)

    hwnd, pid = until(host, renderer, "a visible ATLAS child window")
    process = kernel.OpenProcess(0x101000, False, pid)  # SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION
    require(process, "Cannot monitor renderer lifetime")
    try:
        no_console(pid)
        time.sleep(2)  # Allow asynchronous WebView2 attachment before requesting a user close.
        require(renderer() == (hwnd, pid), "Renderer closed during startup")
        require(user.PostMessageW(hwnd, 0x10, 0, 0), "WM_CLOSE failed")
        require(kernel.WaitForSingleObject(process, 20000) == 0, "Closed renderer stayed alive")
        code = w.DWORD()
        require(kernel.GetExitCodeProcess(process, c.byref(code)) and code.value == 0, "Renderer crashed")
    finally:
        kernel.CloseHandle(process)


def exercise(executable, root, background):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    http = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def healthy():
        try:
            with http.open(f"http://127.0.0.1:{port}/health", timeout=1) as response:
                return response.status == 200
        except (OSError, ValueError):
            return False

    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(
        ("ATLAS_", "INTEGRATIONS__", "GIT_", "ASPNETCORE_", "WEBVIEW2_", "DOTNET_"))}
    env.update(Integrations__AgentPort="0",
               WEBVIEW2_USER_DATA_FOLDER=str(root / "webview"), DOTNET_ENVIRONMENT="Production")
    launch = [str(executable), "--data-dir", str(root), "--port", str(port)]
    args = launch + (["--background"] if background else [])
    # Do not hide the window or pass CREATE_NO_WINDOW. Test the actual launcher.
    with subprocess.Popen(args, cwd=root, env=env, stdin=subprocess.DEVNULL,
                          stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as host:
        try:
            until(host, healthy, "the local owner host")
            no_console(host.pid)
            def launch_again(*flags):
                subprocess.run([*launch, *flags], cwd=root, env=env, check=True, timeout=15)

            if background:
                launch_again("--background")
                tray = until(host, lambda: windows({host.pid}, tray=True), "the tray callback window")
                for _ in range(15):
                    require(not windows({host.pid}) and not children(host.pid),
                            "Background launch opened a window or renderer")
                    time.sleep(.2)
                # Deliver the Shell_NotifyIcon left-click callback to this host only.
                require(user.PostMessageW(tray[0][0], 0x8001, 1, 0x202), "Tray activation failed")
            before = until(host, lambda: children(host.pid), "first renderer")
            launch_again()
            require(children(host.pid) == before, "Second launch duplicated the renderer")
            panel = windows({host.pid}, tray=True)
            close_renderer(host)
            if not panel:
                require(host.wait(timeout=20) == 0, "Owner stranded without a tray")
                return
            until(host, healthy, "API health after window close")
            until(host, lambda: not children(host.pid), "renderer cleanup", timeout=5)
            no_console(host.pid)
            launch_again()
            close_renderer(host)
            until(host, healthy, "health after reopening")
        finally:
            if host.poll() is None:
                host.terminate()
            host.wait(timeout=15)


directory = Path(sys.argv[1]).resolve(strict=True)
desktop = directory / "AtlasDesktop.exe"
require(subsystem(directory / "resources/Atlas.exe") == 3, "MCP must use the console subsystem")
require(subsystem(desktop) == 2, "Desktop must use the GUI subsystem")
for background in (False, True):
    if background and not user.FindWindowW("Shell_TrayWnd", None):
        print("SKIP tray-only launch because this Windows session has no Explorer taskbar")
        continue
    profile = tempfile.TemporaryDirectory(prefix="atlas-desktop-")
    try:
        exercise(desktop, Path(profile.name), background)
    finally:
        # WebView2 helpers can briefly hold profile files after their controller exits.
        for attempt in range(51):
            try:
                profile.cleanup()
                break
            except PermissionError:
                if attempt == 50:
                    raise
                time.sleep(.2)
    print("PASS", "background + tray" if background else "desktop",
          "no console, renderer closed cleanly, API stayed healthy")
