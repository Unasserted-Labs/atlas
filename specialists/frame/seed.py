#!/usr/bin/env python3
"""Build a private, standalone FRAME expertise clone via the public ATLAS stdio API."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from contextlib import contextmanager

FRAME = Path(__file__).with_name("FRAME.md")
REVISION = "05ca10535f15da28b92edec408625d7ffe95df85"
SOURCE = f"https://github.com/Unasserted-Labs/frame/blob/{REVISION}/"


def lessons(path=FRAME):
    """Each Markdown section is one independently scoped lesson."""
    header, *parts = path.read_text(encoding="utf-8").split("\n## ")
    official = path == FRAME
    if not parts or (official and REVISION not in header):
        raise ValueError(f"Missing sections or mismatched FRAME source revision in {path}")
    for part in parts:
        title, blank, text, spacer, scope, why, check, source = part.strip().splitlines()
        if blank or spacer or not all(line.startswith(prefix) for line, prefix in zip(
                (scope, why, check, source), ("- When ", "- Why ", "- Check ", "- Source "))):
            raise ValueError(f"Invalid lesson format in {title}")
        decision, outcome = title.split(" / ")
        conditions = re.findall(r"`([a-z-]+)=([a-z|-]+)`", scope)
        if (not conditions or len(dict(conditions)) != len(conditions)
                or scope.count("`") != 2 * len(conditions)):
            raise ValueError(f"Missing, malformed or duplicate condition in {title}")
        cite = source.removeprefix("- Source ")
        record = dict(
            specialist="FRAME" if official else "Kiosk policy",
            kind="decision" if official else "requirement",
            text=text, basis=why.removeprefix("- Why "), check=check.removeprefix("- Check "),
            appliesWhen=scope.removeprefix("- When ").replace("`", ""),
            sources=[SOURCE + cite if official else cite],
            origin=("frame@" + REVISION if official else "local") + "/" + cite,
            decision="frame." + decision.lower().replace(" ", "-"), outcome=outcome,
            when={key: values.split("|") for key, values in conditions})
        yield record, "## " + part.strip() + "\n"


def command(program, root, data, *args):
    out = subprocess.run([str(program), *args, "--data-dir", str(data)],
                         cwd=root, stdout=subprocess.PIPE, text=True, timeout=90, check=True)
    return json.loads(out.stdout)


@contextmanager
def client(config):
    """Local stdio only. Keep the generated token out of logs and reports."""
    with subprocess.Popen([config["command"], *config["args"]], cwd=config["cwd"],
                          env={**os.environ, **config["env"]}, stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, text=True, encoding="utf-8") as proc:
        counter = 0

        def request(method, params, notify=False):
            nonlocal counter
            counter += 1
            msg = dict(jsonrpc="2.0", method=method, params=params)
            if not notify:
                msg["id"] = counter
            proc.stdin.write(json.dumps(msg) + "\n")
            proc.stdin.flush()
            if notify:
                return
            for line in proc.stdout:
                answer = json.loads(line)
                if answer.get("id") != counter:
                    continue
                if "error" in answer:
                    raise RuntimeError(answer["error"]["message"])
                return answer["result"]
            raise RuntimeError("ATLAS closed stdio unexpectedly")

        def call(name, **arguments):
            result = request("tools/call", dict(name=name, arguments=arguments))
            body = result["content"][0]["text"]
            if result.get("isError"):
                raise RuntimeError(body)
            return body

        try:
            request("initialize", dict(protocolVersion="2025-06-18", capabilities={},
                                       clientInfo=dict(name="frame-specialist", version="1")))
            request("notifications/initialized", {}, notify=True)
            yield call
        finally:
            proc.stdin.close()
            try:
                proc.wait(timeout=10)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()


def initialize(program, location, records, *, legacy=False):
    project, data = location / "project", location / "data"
    project.mkdir(parents=True)
    config = command(program, project, data, "init", "--write")
    changes = [{k: v for k, v in record.items()
                if not legacy or k not in {"decision", "outcome", "origin", "when"}} for record in records]
    with client(config) as call:
        result = call("atlas_contribute", expectedHead="empty", retryKey="frame-seed",
                      summary="FRAME desktop decisions", changes=changes)
        head = json.loads(result)["head"]
        if not legacy:
            # Check the complete seed batch, including scopes, before exporting a clone.
            page = json.loads(call("atlas_inspect", specialist=changes[0]["specialist"],
                                   limit=len(changes), budget=16000))
            stored = {r.get("outcome"): r for r in page["records"]}
            for change in changes:
                record = stored.get(change["outcome"], {})
                if any(record.get(k) != value for k, value in change.items()):
                    raise ValueError(f"Could not verify seeded evidence for {change['outcome']}")
    return project, data, config, head


def make_clone(program, location, destination):
    if destination.exists():
        raise FileExistsError(f"Choose a new location for {destination}")
    records = [record for record, _ in lessons()]
    project, data, _, pin = initialize(program, location, records)
    source = command(program, project, data, "store")
    if source["head"] != pin:
        raise RuntimeError("Seeded head changed")
    subprocess.run(["git", "clone", "--quiet", "--bare", "--no-local", source["repositoryPath"], destination],
                   timeout=90, check=True)
    subprocess.run(["git", "-C", destination, "remote", "remove", "origin"], check=True)
    if subprocess.check_output(["git", "-C", destination, "rev-parse", "main"], text=True).strip() != pin:
        raise RuntimeError("Clone does not match the contributed checkpoint")
    return pin


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--atlas", type=Path, required=True, help="ATLAS executable with attachment support")
    p.add_argument("--output", type=Path, required=True, help="new, trusted bare repository path")
    args = p.parse_args()
    with tempfile.TemporaryDirectory(prefix="frame-seed-") as tmp:
        pin = make_clone(args.atlas.resolve(), Path(tmp), args.output.resolve())
    print(json.dumps(dict(path=str(args.output.resolve()), pin=pin, frameRevision=REVISION)))


if __name__ == "__main__":
    main()
