#!/usr/bin/env python3
"""Offline regression checks for project recall. No Codex, LLM, credentials or existing project required."""
import argparse
import json
import socket
import subprocess
import tempfile
import time
import urllib.request
from contextlib import contextmanager
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path, help="Published ATLAS executable or built Atlas.Api.dll")
    parser.add_argument("--distractors", type=int, default=500)
    args = parser.parse_args()
    if not __debug__ or not 0 <= args.distractors <= 5000:
        parser.error("Enable Python assertions and choose 0 to 5000 distractors.")
    exe = args.executable.resolve(strict=True)
    command = (["dotnet"] if exe.suffix == ".dll" else []) + [str(exe)]
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def request(url, body=None, token=None):
        headers = {"Content-Type": "application/json"}
        if token:
            headers["Authorization"] = "Bearer " + token
        payload = None if body is None else json.dumps(body).encode()
        with opener.open(urllib.request.Request(url, payload, headers), timeout=10) as response:
            return json.load(response)

    @contextmanager
    def launch():
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        base = f"http://127.0.0.1:{port}/api/projects"
        with subprocess.Popen(command + ["--service", "--port", str(port), "--data-dir", str(tmp / "data"),
                                         "--Integrations:AgentPort=0"], cwd=tmp, stdout=subprocess.DEVNULL) as app:
            try:
                for _ in range(150):
                    if app.poll() is not None:
                        raise RuntimeError("ATLAS failed to start.")
                    try:
                        config = request(base)
                        break
                    except OSError:
                        time.sleep(0.1)
                else:
                    raise TimeoutError("ATLAS did not become ready.")
                yield base, config["agentUrl"]
            finally:
                app.terminate()

    def event(kind, session, turn="1", **fields):
        return request(listener + "/agent/v1/project/event",
                       dict(kind=kind, cwd=str(root), sessionId=session, turnId=turn, **fields), token)

    def seed(session, prompt, turn="1"):
        event("UserPromptSubmit", session, turn, prompt=prompt)
        event("Stop", session, turn, answer="Understood.")

    def probe(label, prompt):
        start = time.monotonic()
        match = event("UserPromptSubmit", label, prompt=prompt)
        elapsed = (time.monotonic() - start) * 1000
        receipt = match["receipt"]
        items = request(listener + "/agent/v1/project/recall", {"receipt": receipt}, token)["evidence"] if receipt else []
        latest = request(base + "/" + project + "/timeline")["turns"][0]["recall"]
        assert [e["id"] for e in items] == latest["ids"] and latest["tokens"] <= 800
        print(f'{label}: {len(items)} excerpts, {latest["tokens"]} estimated tokens, hook API {elapsed:.1f} ms. {latest["reason"]}')
        return [e["prompt"] for e in items]

    with tempfile.TemporaryDirectory() as work:
        tmp = Path(work).resolve()
        root = tmp / "repo"
        (root / ".git" / "objects").mkdir(parents=True)
        (root / ".git" / "HEAD").write_text("ref: refs/heads/main\\n")
        original = "Keep Box3D for solid matter. We rejected writing a custom solver."
        paraphrase = "Optimize rigid body performance."
        with launch() as (base, listener):
            setup = request(base, {"name": "Fixture", "root": str(root), "captureText": True})
            token, project, listener = setup["token"], setup["project"]["id"], setup["agentUrl"]
            seed("original", original)
            seed("other", "Improve database performance.")
            seed("media", "Keep photo resizing.")
            for i in range(args.distractors):
                seed("distractors", f"Adjust the settings tab theme for profile {i}", str(i))
        with launch() as (base, listener):
            assert original in probe("exact-after-restart", "Optimize solid matter performance.")
            assert not probe("unrelated", "Explore motion blur shading.")
            single = probe("unlinked-domain-paraphrase", paraphrase)
            assert all(p == original for p in single)
            mode = request(base + "/" + project + "/specialists")["semantic"]
            print(mode)
            assert not probe("unlinked-image-paraphrase", "Improve image resize.")
            assert probe("exact-image-terms", "Improve photo resizing.") == ["Keep photo resizing."]
            # A later engineering session connects the terms. No fixture-specific aliases in product code.
            seed("solver", "Profile rigid body contacts in solid matter.")
            linked = probe("linked-domain-paraphrase", paraphrase)
            assert original in linked and not any("database" in p or "theme" in p for p in linked)
            assert not probe("negative-control", "Configure a mail server.")


if __name__ == "__main__":
    main()
