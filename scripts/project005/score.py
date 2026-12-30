from judge import ballots, decide
from reader import seats, jobs
from writer import ROOT, updates, read
from pathlib import Path
import csv
import json
import subprocess
import os


def compute():
    a, b = ballots(1), ballots(2)
    pending = decide()
    print(
        "votes",
        len(a),
        "disagreements",
        len(pending),
        "agreements",
        sum(x == y for k in a for x, y in zip(a[k], b[k])),
    )
    c = ballots(3) if pending else {}
    final = {
        k: "".join(u if u == v else w for u, v, w in zip(a[k], b[k], c.get(k, a[k])))
        for k in a
    }
    totals = {}
    rows = []
    for job in jobs:
        t = next(t for t, j in seats.items() if j == job)
        stage = int(job[-1])
        rep = json.loads(read("replies/" + t + ".json"))
        values = [final[t, i] for i in range(len(rep))]
        for i, z in enumerate(values):
            rows.append([job, t, i + 1, a[t, i], b[t, i], c.get((t, i), ""), z])
        upd = updates(job)
        index = json.loads(read("states/" + job + ".json"))
        if stage > 1:
            old = json.loads(read("states/" + job[:2] + str(stage - 1) + ".json"))
        else:
            old = {}
        edits = sum(x["id"] in old for x in upd)
        path = "work/" + job[:2]

        def git(*args):
            return subprocess.check_output(["git", "-C", path, *args])

        revision = git("rev-list", "--reverse", "HEAD").decode().splitlines()[stage - 1]
        tracked = git("ls-tree", "-l", "-r", revision).decode().splitlines()
        byte_count = sum(int(line.split()[3]) for line in tracked)
        churn = (
            git("diff-tree", "-r", "--root", "--no-commit-id", "--numstat", revision)
            .decode()
            .splitlines()
        )
        totals[job] = dict(
            points=sum(z[:2].count("1") for z in values),
            max=len(values) * 2,
            errors=sum(int(z[-1]) for z in values),
            items=values,
            reader=t,
            context=len(Path("states", job + ".txt").read_bytes()),
            totalStored=byte_count,
            entries=len(index),
            writes=len(upd),
            edits=edits,
            changedLines=sum(int(x) for line in churn for x in line.split()[:2]),
            jsonBytes=len(
                json.dumps(upd, separators=(",", ":"), ensure_ascii=False).encode()
            ),
        )
    with open("scores.csv", "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["job", "reader", "item", "vote1", "vote2", "tie", "result"])
        w.writerows(rows)
    Path("summary.json").write_text(json.dumps(totals, indent=2) + "\n")
    for k in ["a1", "a2", "m1", "m2", "a", "m"]:
        data = [v for j, v in totals.items() if j.startswith(k)]
        print(
            k,
            [(v["points"], v["max"], v["errors"]) for v in data],
            {
                n: sum(v[n] for v in data)
                for n in (
                    "points",
                    "max",
                    "errors",
                    "writes",
                    "edits",
                    "context",
                    "jsonBytes",
                )
            },
        )


if __name__ == "__main__":
    os.chdir(ROOT)
    compute()
