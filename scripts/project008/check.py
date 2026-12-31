"""Project-specific regression check. Never run by the portable reader or a package restore."""

import argparse
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from xml.etree import ElementTree


ATLAS = Path(__file__).resolve().parents[2]
SOURCE = "https://github.com/Unasserted-Labs/frame"


def check(app, project, frame, cli):
    xml = ElementTree.parse(app / f"src/{project}.Desktop/{project}.Desktop.csproj")
    version = xml.findtext(".//FrameVersion")
    assert version, f"Check {project}'s FRAME version manually"
    refs = [e for e in xml.iter("PackageReference") if e.get("Include", "").startswith("UnassertedLabs.Frame.")]
    assert refs and all(e.get("Version") == "[$(FrameVersion)]" for e in refs)
    path = app / ".atlas/dependencies/frame.md"
    text = path.read_text(encoding="utf-8")
    header = json.loads(text.split("\n---\n", 1)[0][4:])
    pin = header["pin"]
    assert pin["target"] == version, f"{project} uses {version}, guidance targets {pin['target']}"
    topic, = header["specialists"]
    assert version in topic["compatibleWith"] and pin["source"] == topic["source"] == SOURCE
    assert pin["alias"] == "frame" and pin["specialistId"] == topic["id"] and header["lengths"]
    if frame:
        exported = frame / ".atlas/exports" / version / path.name
        assert text == exported.read_text(encoding="utf-8"), f"{project} differs from the FRAME export"
        if cli:
            with TemporaryDirectory() as temp:
                def run(*args):
                    subprocess.run([cli, "--root", temp, *args], check=True, stdout=subprocess.DEVNULL)
                run("init")
                run("dependency", "add", "frame", frame, pin["revision"], topic["id"], "--target", version)
                copy = Path(temp) / ".atlas/dependencies/frame.md"
                assert text == copy.read_text(encoding="utf-8"), "Pin differs from the committed specialist"
                run("verify")
    print(f"{project} | {version} | {topic['id']} | {len(header['lengths'])} lessons | {pin['revision']}")


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run with Python assertions enabled")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--frame", type=Path, help="Check a trusted local FRAME publisher")
    parser.add_argument("--dispatch", type=Path, help="Also check a DISPATCH checkout")
    parser.add_argument("--cli", type=Path, help="Rebuild the copies from FRAME history using this CLI")
    args = parser.parse_args()
    if args.cli and not args.frame:
        parser.error("--cli requires --frame")
    check(ATLAS, "Atlas", args.frame, args.cli)
    if args.dispatch:
        check(args.dispatch, "Dispatch", args.frame, args.cli)
