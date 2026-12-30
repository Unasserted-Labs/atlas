#!/usr/bin/env python3
"""Independent FRAME retrieval checks.

These eight pairs were drafted against FRAME's own documentation before seeing
the specialist's text or the primary benchmark prompts. The area names and fact
vocabulary were shared. Count whether the answer packet mentions an expected API
and whether it also mentions the alternative. Both can be true for good advice.
These counts measure API coverage. They cannot establish correctness or task
success. The queries intentionally supply one fact each. When a policy needs
another value, it is absent even if the question mentions it in prose.

Use --write-cases audit.json before passing --extra-cases audit.json to
frame_benchmark.py. Then use --report retrieval.json to check the evidence and
scores. Optionally use --choices decisions.json and --frame /path/to/FRAME.
"""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import re

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent / "specialists" / "frame" / "FRAME.md"
POLICY = HERE / "frame_benchmark_policy.md"
CASES = HERE / "frame_benchmark_cases.json"
ARMS = ("baseline", "markdown", "candidate")

# Original questions and expressions. References are to FRAME's own documentation.
PAIRS = [
 # Source, original question stems, fact key, permitted values and literal identifiers.
 ('README.md','The icon must expose two actions on macOS while the main page stays hidden. Which tray flyout hook?', 'content',
  [('commands',r'(?<!On)\bFlyout\b|TrayFlyout'),('html',r'OnFlyoutClick')]),
 ('README.md','Which desktop session API should the owner service use to shut down the editor?', 'termination',
  [('orderly',r'RequestQuitAsync'),('forced',r'Dispose\b')]),
 ('DESIGN.md','An editor already uses adaptive retention. Which window method should a button use when it hides the editor?', 'intent',
  [('temporary',r'Dismiss\b'),('permanent',r'Close\b')]),
 ('docs/bridge.md','Our bridge needs to run an export. Which binding should the page use for this operation?', 'work',
  [('modal',r'\bBind\b|callDialog'),('background',r'BindAsync|\binvoke\b')]),
 ('README.md','A desktop user signs in. Which web storage lifetime controls whether the profile is still present tomorrow?', 'lifetime',
  [('session',r'Ephemeral'),('across-launches',r'Persistent')]),
 ('docs/distribution.md','After updating our NuGet package, how can we guarantee that the bridge script ships with the matching version?', 'delivery',
  [('files',r'FrameCopyBridge'),('aspnet',r'MapFrameScript')]),
 ('docs/frontend.md','Which signal or deadline should end the startup wait if the frontend application is slow?', 'milestone',
  [('loaded',r'(?:window\.)?\bReady\b|StartupTimeout'),('interactive',r'MarkFrontendReady|FrontendTimeout')]),
 ('docs/closing.md','Where should we register code that protects unsaved work during application shutdown?', 'phase',
  [('before-approval',r'Closing|Quitting'),('after-exit',r'OnShutdown')]),
]


def scenarios():
    for i, (source, question, key, options) in enumerate(PAIRS, 1):
        for j, (value, expected) in enumerate(options):
            task = dict(id=f"audit-{i:02d}{'ab'[j]}", question=question, facts={key: value})
            yield task, source, expected, options[1-j][1]


def check_sources(folder):
    for _, source, expected, _ in scenarios():
        if not re.search(expected, (folder / source).read_text(encoding="utf-8")):
            raise ValueError(f"Missing {expected!r} in {source}")


def require(valid, explanation):
    if not valid:
        raise ValueError(explanation)


def decode(row, names, report):
    """Read first-page recommendation prose, ignoring question labels, metadata and checks."""
    result = row["output"]
    require(len(result.encode()) == row["bytes"] <= 4500, row["id"] + " size")
    if row["arm"] in {"markdown", "filtered_markdown"}:
        texts = re.findall(r"^## .+\n\n(.+)$", result, re.M)
        outcomes = [names[t] for t in texts]
    else:
        records = json.loads(result)["records"]
        texts = [r["text"] for r in records]
        outcomes = []
        for r in records:
            if row["arm"] == "candidate":
                if r["store"] == "frame":
                    require(r["id"].startswith("frame@" + report["pin"] + "#"), "Wrong FRAME pin")
                # Missing information suppresses the lesson. Never count it as returned advice.
                if r["status"] == "needsFacts":
                    require(r["missingFacts"] and r["text"] not in names, "Unsafe missing-fact preview")
                    outcomes.append(None)
                    continue
                require(names[r["text"]] == r["outcome"], "Outcome/body mismatch")
            outcomes.append(names[r["text"]])
    require(len(texts) <= 12, "Too many results")
    return texts, outcomes


def verify(report, choices=None):
    for file in (CASES, POLICY, SOURCE):
        require(sha256(file.read_bytes()).hexdigest() == report["sha256"][file.name], file.name)
    names = {}
    for path in (SOURCE, POLICY):
        for slug, text in re.findall(r"^## .+ / (.+)\n\n(.+)$", path.read_text(encoding="utf-8"), re.M):
            names[text] = slug
    require(len(names) == len(set(names.values())) == 26, "Ambiguous lesson identifiers")
    primary = [q for q in json.loads(CASES.read_text(encoding="utf-8")) if "expected" in q]
    probes = list(scenarios())
    results = {}
    arms = {arm: report for arm in ARMS}
    if "control" in report:
        arms["filtered_markdown"] = report["control"]
    for arm, group in arms.items():
        rows = [r for r in group["rows"] if r["arm"] == arm]
        packets = {r["id"]: decode(r, names, report) for r in rows}
        require(len(rows) == len(packets), "Duplicate trial")
        for q in primary + [p[0] for p in probes if p[0]["id"] in packets]:
            task = " ".join([q["question"], *(f"{k}={v}" for k, v in q["facts"].items())])
            require(any(r["id"] == q["id"] and r["task"] == task and r["facts"] == q["facts"]
                        for r in rows), f"{arm} task differs for {q['id']}")
        found = [packets[q["id"]][1] for q in primary]
        ok = {q["id"] for q, seq in zip(primary, found) if seq[:1] == [q["expected"]]}
        checked = dict(top1=len(ok), both_top1=sum(i.endswith("a") and i[:-1] + "b" in ok for i in ok),
                       target_present=sum(q["expected"] in seq for q, seq in zip(primary, found)),
                       sibling_present=sum(q["sibling"] in seq for q, seq in zip(primary, found)))
        for k, v in checked.items():
            require(group["summary"][arm][k] == v, f"Mismatch in {arm} {k}")
        results[arm] = {"primary": checked}
        if any(q["id"] in packets for q, *_ in probes):
            missed = []
            target = alternative = 0
            for q, _, expected, other in probes:
                texts = packets[q["id"]][0]
                if not texts or not re.search(expected, texts[0]):
                    missed.append(q["id"])
                target += any(re.search(expected, t) for t in texts)
                alternative += any(re.search(other, t) for t in texts)
            results[arm]["additional"] = dict(queries=len(probes), first=len(probes) - len(missed),
                                               present=target, alternative=alternative, missed_first=missed)
        if choices:
            trials = [r for r in choices["rows"] if r["arm"] == arm]
            scores = {(r["id"], r["reverse"]): r["logits"] for r in trials}
            require(len(scores) == len(trials) == len(primary) * 2, "Missing or duplicate choices")
            correct = {}
            for q in primary:
                trial = q["id"]
                index = "AB".index(q["answer"])
                correct[trial] = sum(scores[trial, flip][index ^ flip] > scores[trial, flip][1 - (index ^ flip)]
                                     for flip in (False, True))
            wins = {i for i, count in correct.items() if count == 2}
            metrics = dict(correct=sum(correct.values()), both_orders=len(wins),
                           pairs=sum(i.endswith("a") and i[:-1] + "b" in wins for i in wins))
            for k, v in metrics.items():
                require(choices["summary"][arm][k] == v, f"Mismatch in {arm} model {k}")
            results[arm]["choices"] = metrics
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write-cases", type=Path)
    parser.add_argument("--report", type=Path)
    parser.add_argument("--frame", type=Path)
    parser.add_argument("--choices", type=Path)
    args = parser.parse_args()
    if args.frame:
        check_sources(args.frame)
    if args.write_cases:
        args.write_cases.write_text(json.dumps([q for q, *_ in scenarios()], indent=2), encoding="utf-8")
    if args.report:
        model = json.loads(args.choices.read_text(encoding="utf-8")) if args.choices else None
        print(json.dumps(verify(json.loads(args.report.read_text(encoding="utf-8")), model), indent=2))
    elif args.choices or not (args.write_cases or args.frame):
        parser.error("Specify --report for verification or --write-cases to create additional queries.")
