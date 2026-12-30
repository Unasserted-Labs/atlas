"""Linux only. Record first IN_ACCESS on selected pilot files, including the CLI shim."""
import ctypes
import os
from pathlib import Path
import select
import struct
import sys

lib = ctypes.CDLL(None, use_errno=True)
fd = lib.inotify_init1(os.O_NONBLOCK)
if fd < 0:
    raise OSError(ctypes.get_errno(), "inotify_init1")
log = Path(sys.argv[1])
watched = {}
for t in sys.argv[2:]:
    base = Path(t)
    work = base / "work"
    for file in [work / "AGENTS.md", work / "HANDBOOK.md", work / ".atlas/README.md",
                 base / "bin/atlas", *(work / ".atlas/records").glob("*.md")]:
        if file.is_file():
            wd = lib.inotify_add_watch(fd, os.fsencode(file), 1)
            if wd < 0:
                raise OSError(ctypes.get_errno(), str(file))
            watched[wd] = str(file.relative_to(base.parent))
seen = set()
with log.open("x") as output:
    print("ready", file=output, flush=True)
    while True:
        if not select.select([fd], [], [], 0.2)[0]:
            if log.with_suffix(".stop").exists():
                break
            continue
        buf = os.read(fd, 65536)
        pos = 0
        while pos < len(buf):
            wd, mask, _, n = struct.unpack_from("iIII", buf, pos)
            pos += 16 + n
            if mask & 0x4000:
                raise RuntimeError("inotify queue overflow")
            if mask & 1 and wd not in seen:
                seen.add(wd)
                print(watched[wd], file=output, flush=True)
