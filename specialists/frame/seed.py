#!/usr/bin/env python3
"""Build a standalone, Git-backed FRAME specialist from maintained Markdown."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from contextlib import contextmanager

FRAME = Path(__file__).with_name("FRAME.md")
REVISION = "05ca10535f15da28b92edec408625d7ffe95df85"
SOURCE = f"https://github.com/Unasserted-Labs/frame/blob/{REVISION}/"


def lessons(path=FRAME, *, content=None):
    """Each Markdown section is one independently scoped lesson."""
    if content is None:
        content = path.read_bytes()
    header, *parts = content.decode("utf-8").replace("\r\n", "\n").split("\n## ")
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


def initialize(program, location, records, *, legacy=False, reviewed=False):
    """Always create a new, isolated fixture. Never edit or review an existing project."""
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
            if page["head"] != head or page["nextOffset"] is not None or len(stored) != len(changes):
                raise ValueError("Unexpected FRAME proposal batch")
            for change in changes:
                record = stored.get(change["outcome"], {})
                if record.get("reviewStatus") != "proposed" or any(
                        record.get(k) != value for k, value in change.items()):
                    raise ValueError(f"Could not verify seeded evidence for {change['outcome']}")
    if reviewed and not legacy:
        # Only the fresh, fully matched fixture is eligible for this explicit review.
        folder = project / ".atlas" / "records"
        paths = {path.stem: path for path in folder.glob("*.md")}
        if paths.keys() != {r["id"] for r in stored.values()}:
            raise ValueError("Unexpected files in the generated project")
        for path in paths.values():
            header, body = path.read_text(encoding="utf-8").split("\n---\n", 1)
            fields = json.loads(header.removeprefix("---\n"))
            if fields["status"] != "proposed" or fields["id"] != path.stem:
                raise ValueError("Expected a matching proposal in the generated project")
            fields["status"] = "accepted"
            metadata = json.dumps(fields, ensure_ascii=False, indent=2)
            path.write_text(f"---\n{metadata}\n---\n{body}", encoding="utf-8", newline="\n")
        head = command(program, project, data, "store")["head"]
    return project, data, config, head


def make_clone(program, location, destination, *, reviewed_sha256=None):
    """Publish a clean, ordinary checkout containing only the generated portable store."""
    if destination.exists() or destination.is_symlink():
        raise FileExistsError(f"Choose a new location for {destination}")
    content = FRAME.read_bytes()
    if reviewed_sha256 is not None and reviewed_sha256 != hashlib.sha256(content).hexdigest():
        raise ValueError("FRAME.md differs from the reviewed file")
    records = [record for record, _ in lessons(content=content)]
    project, _, _, _ = initialize(program, location, records, reviewed=reviewed_sha256 is not None)
    # Keep MCP registration, tokens and private checkpoint refs outside the published checkout.
    output = location / "publication"
    output.mkdir()
    shutil.copytree(project / ".atlas", output / ".atlas")
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith("GIT_")}
    env.update(GIT_CONFIG_NOSYSTEM="1", GIT_CONFIG_GLOBAL=os.devnull)

    def git(*args):
        return subprocess.check_output(
            ["git", "-c", "user.name=ATLAS", "-c", "user.email=atlas@localhost", *args],
            cwd=output, env=env, timeout=90, text=True).strip()

    git("init", "--quiet", "--template=", "--initial-branch=main")
    git("add", "--", ".atlas")
    git("commit", "--quiet", "-m", f"Publish FRAME lessons for {REVISION}")
    pin = git("rev-parse", "HEAD")
    shutil.copytree(output, destination)
    return pin


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--atlas", type=Path, required=True, help="ATLAS API apphost with folder support")
    p.add_argument("--output", type=Path, required=True, help="new local checkout path")
    p.add_argument("--reviewed-sha256", help="accept the exact FRAME.md you reviewed (default: proposals)")
    args = p.parse_args()
    digest = hashlib.sha256(FRAME.read_bytes()).hexdigest()
    with tempfile.TemporaryDirectory(prefix="frame-seed-") as tmp:
        pin = make_clone(args.atlas.resolve(), Path(tmp).resolve(), args.output.absolute(),
                         reviewed_sha256=args.reviewed_sha256)
    if digest != hashlib.sha256(FRAME.read_bytes()).hexdigest():
        raise ValueError("FRAME.md changed during generation. Discard this copy and repeat review.")
    print(json.dumps(dict(path=str(args.output.resolve()), pin=pin, frameRevision=REVISION,
                          status="accepted" if args.reviewed_sha256 else "proposed",
                          sha256=digest)))


if __name__ == "__main__":
    main()
