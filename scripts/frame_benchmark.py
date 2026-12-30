#!/usr/bin/env python3
"""Compare equal-evidence retrieval on FRAME via two ATLAS MCP executables and maintained Markdown."""
import argparse
from collections import Counter
import hashlib
import json
import math
from pathlib import Path
import re
from statistics import median
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "specialists" / "frame"))
import seed

CASES = HERE / "frame_benchmark_cases.json"
POLICY = HERE / "frame_benchmark_policy.md"
BUDGET = 1500
LIMIT = 12
ARMS = ("baseline", "markdown", "candidate")


def tokens(text):
    """Tokenize prose, paths, camel-case names and exact field=value terms."""
    expanded = re.sub(r"([a-z])([A-Z])", r"\1 \2", text)
    stop = set("a an and are as at be by can did do does for from how i in is it of on or our should "
               "the this to we what when where which why with would you".split())
    parts = re.findall(r"[a-z0-9]+", expanded.lower())
    return [s for s in parts if s not in stop] + re.findall(r"[a-z]+=[a-z-]+", text.lower())


def markdown_index(lessons):
    """Standard BM25 over each complete Markdown section, computed once."""
    counts = [Counter(tokens(section)) for _, section in lessons]
    freq = Counter(term for doc in counts for term in doc)
    avg_len = sum(sum(doc.values()) for doc in counts) / len(counts)
    weights = []
    for doc in counts:
        norm = 1.2 * (0.25 + 0.75 * sum(doc.values()) / avg_len)
        weights.append({term: math.log((len(counts) + 1) / (freq[term] + 0.5)) * 2.2 * n / (n + norm)
                        for term, n in doc.items()})

    def query(task, facts=None):
        terms = sorted(set(tokens(task)))
        scores = [sum(doc.get(t, 0.0) for t in terms) for doc in weights]
        result = ""
        ranked = sorted(range(len(scores)), key=lambda i: -scores[i])
        if facts is not None:
            # Post-hoc control. Keep BM25 scores fixed. Eliminate only known mismatches.
            ranked = [i for i in ranked if all(k not in facts or facts[k] in values
                      for k, values in lessons[i][0]["when"].items())]
        for i in ranked[:LIMIT]:
            extended = result + ("\n" if result else "") + lessons[i][1]
            if scores[i] == 0 or len(extended.encode()) > BUDGET * 3:
                break
            result = extended
        return result

    return query


def measure(arm, case, search, by_text):
    facts = case["facts"]
    task = " ".join([case["question"], *(f"{k}={v}" for k, v in facts.items())])
    start = time.perf_counter_ns()
    if arm in ("markdown", "filtered_markdown"):
        output = search(task, facts if arm == "filtered_markdown" else None)
    else:
        metadata = {"facts": facts} if arm == "candidate" else {}
        output = search("atlas_context", task=task, budget=BUDGET, limit=LIMIT, **metadata)
    elapsed = (time.perf_counter_ns() - start) / 1e6
    if len(output.encode()) > BUDGET * 3:
        raise ValueError(f"Response exceeds budget for {case['id']} {arm}")
    if arm in ("markdown", "filtered_markdown"):
        ordered = re.findall(r"^## [^/]+ / ([a-z-]+)$", output, flags=re.M)
        statuses = {}
    else:
        recs = json.loads(output)["records"]
        ordered = [r.get("outcome") or by_text[r["text"]] for r in recs]
        statuses = {o: r.get("status") for o, r in zip(ordered, recs) if r.get("status")}
    return dict(id=case["id"], task=task, facts=facts, arm=arm, output=output, ordered=ordered,
                statuses=statuses, bytes=len(output.encode()), ms=round(elapsed, 4))


def summary(rows, cases, arms=ARMS):
    result = {}
    for arm in arms:
        runs = {r["id"]: r for r in rows if r["arm"] == arm}
        top, present, sibling, controls, pairs = {}, [], [], {}, []
        for case in cases:
            row = runs[case["id"]]
            found = row["ordered"]
            if "expected" in case:
                top[case["id"]] = found[:1] == [case["expected"]]
                present.append(case["expected"] in found)
                sibling.append(case["sibling"] in found)
            elif "both" in case:
                controls[case["id"]] = dict(
                    both_returned=set(case["both"]).issubset(found),
                    explicit_status=all(row["statuses"].get(o) == case["status"] for o in case["both"]))
            elif "empty" in case:
                controls[case["id"]] = dict(empty=not found)
            elif "required" in case:
                controls[case["id"]] = dict(
                    only_applicable=case["required"] in found and case["excluded"] not in found)
        for key in top:
            if key.endswith("a"):
                pairs.append(top[key] and top[key[:-1] + "b"])
        samples = [runs[c["id"]] for c in cases]
        result[arm] = dict(top1=sum(top.values()), queries=len(top), both_top1=sum(pairs), pairs=len(pairs),
                           target_present=sum(present), sibling_present=sum(sibling),
                           controls=controls, median_bytes=median(r["bytes"] for r in samples),
                           median_ms=median(r["ms"] for r in samples))
    return result


def run(args, tmp):
    cases = json.loads(CASES.read_text(encoding="utf-8"))
    extra = json.loads(args.extra_cases.read_text(encoding="utf-8")) if args.extra_cases else []
    ids = [c["id"] for c in cases + extra]
    if len(set(ids)) != len(ids):
        raise ValueError("Duplicate case ID")
    lessons = list(seed.lessons()) + list(seed.lessons(POLICY))
    by_text = {r["text"]: r["outcome"] for r, _ in lessons}
    if len(lessons) != len(by_text) or len(lessons) != len(set(by_text.values())):
        raise ValueError("Benchmark needs distinct outcome names and recommendation texts")
    policy = [r for r, _ in seed.lessons(POLICY)]
    # Only the fixed, inspected fixtures in this disposable comparison are accepted.
    clone = tmp / "frame"
    pin = seed.make_clone(args.candidate, tmp / "publisher", clone,
                          reviewed_sha256=hashlib.sha256(seed.FRAME.read_bytes()).hexdigest())
    _, _, old, _ = seed.initialize(args.baseline, tmp / "old", [r for r, _ in lessons], legacy=True)
    root, data, new, local_head = seed.initialize(args.candidate, tmp / "new", policy, reviewed=True)
    if args.cli:
        local = root / ".atlas" / "records"
        before = {p: p.read_bytes() for p in local.glob("*.md")}
        receipt = json.loads(subprocess.check_output(
            [args.cli, "dependency", "add", "frame", clone, pin], cwd=root, text=True, timeout=90))
        if receipt["revision"] != pin or before != {p: p.read_bytes() for p in local.glob("*.md")}:
            raise ValueError("Wrong FRAME pin or modified local records")
    else:
        # Keep the original two-apphost comparison reproducible without a separate CLI build.
        seed.command(args.candidate, root, data, "attach", "frame", "--from", str(clone), "--pin", pin)
        if seed.command(args.candidate, root, data, "store")["head"] != local_head:
            raise ValueError("Attaching FRAME mutated the project checkpoint")
    rows = []
    with seed.client(old) as baseline, seed.client(new) as candidate:
        lookup = dict(baseline=baseline, markdown=markdown_index(lessons), candidate=candidate)
        for arm in ARMS:
            measure(arm, dict(id="warmup", facts={}, question="FRAME"), lookup[arm], by_text)
        for i, case in enumerate(cases + extra):
            offset = i % len(ARMS)
            for arm in ARMS[offset:] + ARMS[:offset]:
                rows.append(measure(arm, case, lookup[arm], by_text))
    filtered = [measure("filtered_markdown", c, lookup["markdown"], by_text) for c in cases + extra]
    digests = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in (CASES, POLICY, seed.FRAME)}
    for key, exe in (("baseline", args.baseline), ("candidate", args.candidate)):
        dll = exe.with_name("Atlas.Api.dll")
        digests[key] = hashlib.sha256((dll if dll.exists() else exe).read_bytes()).hexdigest()
    return dict(frame=seed.REVISION, pin=pin, publication="dependency" if args.cli else "attachment",
                sha256=digests, max_bytes=BUDGET * 3, limit=LIMIT,
                summary=summary(rows, cases), rows=rows,
                control=dict(summary=summary(filtered, cases, ("filtered_markdown",)), rows=filtered))


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--baseline", type=Path, required=True, help="unmodified ATLAS executable")
    p.add_argument("--candidate", type=Path, required=True, help="ATLAS executable with composition")
    p.add_argument("--cli", type=Path, help="use portable atlas dependency add instead of private attach")
    p.add_argument("--output", type=Path, required=True, help="results JSON")
    p.add_argument("--extra-cases", type=Path, help="unscored array of {id,question,facts}")
    args = p.parse_args()
    args.baseline, args.candidate = args.baseline.resolve(), args.candidate.resolve()
    if args.cli:
        args.cli = args.cli.resolve()
    with tempfile.TemporaryDirectory(prefix="frame-comparison-") as tmp:
        report = run(args, Path(tmp))
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report["summary"], indent=2))
    print(json.dumps(report["control"]["summary"], indent=2))
