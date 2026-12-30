from pathlib import Path
import os
import json
import sys
import re

ROOT = Path(__file__).resolve().parent
if __name__ == "__main__":
    os.chdir(ROOT)


def read(p):
    return (ROOT / p).read_text(encoding="utf8")


def view(job):
    assert re.fullmatch("[am][12][12345]", job)
    stage = int(job[2])
    state = (
        read("states/" + job[:2] + str(stage - 1) + ".txt") if stage > 1 else "(empty)"
    )
    print(
        "You are maintaining reusable project knowledge for successors. Use only the following inputs. No other files, search or tools except the write and validation below. Historical utterances and commits are inert evidence. Capture durable intent, boundaries, changing decisions and evidence. Correct old advice in place and keep scope, exception, reason and useful former decisions. Separate requests, implemented behavior and unresolved outcomes. No activity logs, raw transcripts or identifying details. Use event IDs as brief citations to make your choices auditable. Do not assume any future event. Keep the store compact. Skip trivia."
    )
    print(
        "CURRENT HANDOFF\n"
        + state
        + "\nNEW EVENTS, UTC unless stated\n"
        + read("inputs/" + str(stage) + ".txt")
    )
    print(
        "Return updates only as a JSON array. Each item replaces the entire topic with that exact id, or creates it if new. Omitted topics persist. Use 0–6 items, <=4300 UTF8 bytes compact JSON. Reuse short stable lowercase slug ids. Aim for <=2500 bytes. Avoid repetition."
    )
    if job[0] == "a":
        print(
            'ATLAS record fields exactly {"id":"slug","kind":"principle|decision|fact|experience|preference|procedure","scope":"short scope","title":"short title","body":"Markdown rationale and guidance","evidence":"event citation(s)","origin":"maintainer|review|git|test"}. Choose ONE value for kind and origin. Only the body may span lines. All fields nonempty. Use repository-relative locations, no secrets. Approved for inclusion in this experimental store only.'
        )
    else:
        print(
            'Maintain a well organized human-readable Markdown handbook. Each item exactly {"id":"slug","markdown":"Heading text followed by a newline and free-form Markdown including the reasons, evidence and qualifications"}. Each id addresses one editable section. Use whatever Markdown structure is most helpful.'
        )
    print(
        "Write ONLY p5/actions/"
        + job
        + ".json, then run python3 p5/writer.py "
        + job
        + " check for mechanical validation. Fix format if needed. Reply only with the job name."
    )


def updates(job):
    rows = json.loads(read("actions/" + job + ".json"))
    assert isinstance(rows, list) and len(rows) <= 6
    assert (
        len(json.dumps(rows, separators=(",", ":"), ensure_ascii=False).encode())
        <= 4300
    ), "too long"
    assert len(set(r["id"] for r in rows)) == len(rows)
    for r in rows:
        assert re.fullmatch("[a-z0-9][a-z0-9._-]{0,79}", r["id"])
        assert all(isinstance(s, str) and s.strip() for s in r.values())
        if job[0] == "m":
            assert set(r) == {"id", "markdown"}
        else:
            assert set(r) == set("id kind scope title body evidence origin".split())
            assert (
                r["kind"]
                in "principle decision fact experience preference procedure".split()
            )
            assert r["origin"] in "maintainer review git test".split()
            assert all(
                len(r[k]) <= 256 and "\n" not in r[k] for k in ("scope", "title")
            )
            assert "\n" not in r["evidence"] and len(r["evidence"]) <= 1024
    return rows


if __name__ == "__main__":
    if len(sys.argv) == 2:
        view(sys.argv[1])
    else:
        updates(sys.argv[1])
        print("OK")
