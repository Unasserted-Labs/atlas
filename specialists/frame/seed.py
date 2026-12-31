#!/usr/bin/env python3
"""Convert FRAME.md into standalone Markdown lessons."""
import argparse
import json
from pathlib import Path
import re
import shutil

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
REVISION = "05ca10535f15da28b92edec408625d7ffe95df85"


def lessons():
    header, *parts = (HERE / "FRAME.md").read_text(encoding="utf-8").split("\n## ")
    if REVISION not in header or len(parts) != 24:
        raise ValueError("Check the source revision and number of FRAME decisions")
    for part in parts:
        title, blank, body, spacer, scope, why, check, source = part.strip().splitlines()
        if blank or spacer or not all(line.startswith(prefix) for line, prefix in zip(
                (scope, why, check, source), ("- When ", "- Why ", "- Check ", "- Source "))):
            raise ValueError(f"Invalid lesson format in {title}")
        decision, outcome = title.split(" / ")
        conditions = re.findall(r"`([a-z-]+)=([a-z|-]+)`", scope)
        if (not conditions or len(dict(conditions)) != len(conditions)
                or scope.count("`") != 2 * len(conditions)):
            raise ValueError(f"Malformed or duplicate condition in {title}")
        cite = source.removeprefix("- Source ")
        record = dict(schema=1, id="frame-" + outcome, kind="decision", scope="FRAME",
                      specialists=["frame"], origin="documentation", title=title,
                      key="frame." + decision.lower().replace(" ", "-"), choice=outcome,
                      when={key: values.split("|") for key, values in conditions},
                      appliesWhen=scope.removeprefix("- When ").replace("`", ""),
                      check=check.removeprefix("- Check "), evidence=why.removeprefix("- Why "),
                      sources=[f"https://github.com/Unasserted-Labs/frame/blob/{REVISION}/{cite}"])
        yield record["id"], f"---\n{json.dumps(record, indent=2)}\n---\n\n{body}\n"


def write(folder):
    records = list(lessons())
    folder.mkdir()
    shutil.copyfile(ROOT / "AGENTS.md", folder / "AGENTS.md")
    store = folder / ".atlas"
    store.mkdir()
    for name in ("README.md", ".gitignore", "atlas.json"):
        shutil.copyfile(ROOT / ".atlas" / name, store / name)
    (store / "specialists").mkdir()
    specialist = dict(id="frame", name="FRAME", description="Desktop decisions", aliases=[], paths=[])
    (store / "specialists/frame.json").write_text(json.dumps(specialist, indent=2) + "\n", encoding="utf-8")
    (store / "records").mkdir()
    for key, content in records:
        with (store / "records" / (key + ".md")).open("x", encoding="utf-8") as file:
            file.write(content)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True, help="New folder")
    write(parser.parse_args().output)
