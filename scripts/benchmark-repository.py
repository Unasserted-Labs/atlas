"""Reproduce a cloud-style handoff without shared working directories or model calls."""
import json
from pathlib import Path
import statistics
import subprocess
import sys
import tempfile
import time

SOURCE = Path(__file__).resolve().parents[1]
TOOL = ".atlas/tools/atlas.py"


def run(root, *cmd, data=None):
    return subprocess.run(cmd, cwd=root, input=data, text=True, check=True, capture_output=True).stdout


def agent(root, *args, data=None):
    return json.loads(run(root, sys.executable, "-I", TOOL, *args, data=json.dumps(data)))


def publish(root, change):
    saved = agent(root, "contribute", "--stdin", data=change)
    run(root, "git", "add", ".atlas/knowledge")
    run(root, "git", "-c", "user.name=Fixture", "-c", "user.email=test@example.invalid",
        "commit", "-qm", "Record verified result")
    return saved["batch"] + "-0"


def trial(folder):
    first, second, third = [folder / name for name in ("writer", "editor", "reader")]
    run(folder, "git", "clone", "-q", "--no-local", str(SOURCE), str(first))
    old = publish(first, dict(specialist="Fixture", kind="procedure", text="Use NimbusPagination for batch imports."))
    run(folder, "git", "clone", "-q", "--no-local", str(first), str(second))
    hit = agent(second, "context", "NimbusPagination")["records"][0]
    if hit["id"] != old:
        raise RuntimeError("Writer finding was lost")
    new = publish(second, dict(specialist="Fixture", kind="correction", text="Use cursor iteration instead.",
                               supersedes=hit["id"]))
    run(folder, "git", "clone", "-q", "--no-local", str(second), str(third))
    start = time.perf_counter()
    result = agent(third, "context", "NimbusPagination")
    elapsed = time.perf_counter() - start
    if [r["id"] for r in result["records"]] != [new] or agent(third, "inspect", new)["supersedes"] != old:
        raise RuntimeError("Did not resolve the active correction")
    if agent(third, "context", "UnrelatedZeppelin")["records"] or run(third, "git", "status", "--porcelain"):
        raise RuntimeError("Unexpected fallback or modified files")
    return elapsed * 1000


if __name__ == "__main__":
    timings = []
    for _ in range(5):
        with tempfile.TemporaryDirectory() as temp:
            timings.append(trial(Path(temp)))
    print(json.dumps(dict(passed=len(timings), median_context_ms=round(statistics.median(timings), 2))))
