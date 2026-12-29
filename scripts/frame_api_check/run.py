#!/usr/bin/env python3
"""Build the pinned FRAME probe packages and run the disposable consumer on Linux."""
import argparse
import hashlib
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
REVISION = "05ca10535f15da28b92edec408625d7ffe95df85"
INPUT_SHA256 = "b6324507d561904dbce9765279115b34084bae498cb77f9387dbc49cbc37a647"


def stage(frame, dest):
    # Only the build inputs for the four managed packages. Ignore previous build products.
    paths = ["Directory.Build.props", "Directory.Build.targets", "global.json", "LICENSE",
             "eng/README.md", "eng/packages.py", "eng/pack.py", "src/Directory.Build.props", "tests/Probe.cs"]
    for project in ("Frame", "Frame.Desktop", "Frame.Tray", "Frame.AspNetCore"):
        paths.extend(p.relative_to(frame).as_posix() for p in (frame / "src" / project).iterdir()
                     if p.suffix in {".cs", ".csproj", ".js", ".targets"})
    inputs = hashlib.sha256()
    for path in sorted(paths):
        file = dest / path
        file.parent.mkdir(exist_ok=True, parents=True)
        data = (frame / path).read_bytes().replace(b"\r\n", b"\n")
        inputs.update(path.encode() + b"\0" + hashlib.sha256(data).digest())
        file.write_bytes(data)
    if inputs.hexdigest() != INPUT_SHA256:
        raise ValueError(f"Use FRAME {REVISION}. Unrecognized build inputs {inputs.hexdigest()}")


def run(frame, tmp):
    source = tmp / "frame"
    stage(frame, source)
    consumer = tmp / "consumer"
    consumer.mkdir()
    for name in ("Consumer.csproj", "Program.cs", "ResumeProbe.cs"):
        shutil.copyfile(HERE / name, consumer / name)
    (tmp / "NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
    print(f"Building FRAME {REVISION} and the API consumer", flush=True)
    for cwd, cmd in ((source, [sys.executable, "eng/pack.py", "../feed", "--probe"]),
                     (tmp, ["dotnet", "publish", "consumer", "-c", "Release", "-o", "out"])):
        result = subprocess.run(cmd, cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        if result.returncode:
            raise SystemExit(result.stdout.replace(str(tmp), "<temporary>"))
    subprocess.run(["dotnet", "out/Consumer.dll"], cwd=tmp, timeout=30, check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("frame", type=Path, help="path to a trusted FRAME checkout")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="frame-api-") as tmp:
        run(args.frame.resolve(), Path(tmp))
