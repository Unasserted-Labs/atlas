#!/usr/bin/env python3
"""Optional CPU decision probe on the saved three-way retrieval results. No network required."""
import argparse
import hashlib
import json
from pathlib import Path
import sys
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "specialists/frame"))
import seed

MODEL_SHA = "fdf756fa7fcbe7404d5c60e26bff1a0c8b8aa1f72ced49e7dd0210fe288fb7fe"


def prompts(report, count=2):
    # Same presentation across providers. Only reuse sentences visible in each first response.
    lessons = [r for f in (seed.FRAME, HERE / "frame_benchmark_policy.md") for r, _ in seed.lessons(f)]
    cases = {x["id"]: x for x in json.loads((HERE / "frame_benchmark_cases.json").read_text()) if "options" in x}
    for row in report["rows"] + report.get("control", {}).get("rows", []):
        if row["id"] not in cases:
            continue
        c = cases[row["id"]]
        output = row["output"]
        if row["arm"] in ("markdown", "filtered_markdown"):
            order = sorted((output.index(r["text"]), r) for r in lessons if r["text"] in output)
            evidence = [r["appliesWhen"] + " — " + r["text"] for _, r in order[:count]]
        else:
            evidence = [((r.get("appliesWhen") or "") + " — " + r["text"])
                        for r in json.loads(output)["records"][:count] if not r.get("truncated")]
        for reverse in (False, True):
            a, b = c["options"][::-1] if reverse else c["options"]
            body = ("Choose the correct FRAME implementation using the notes and task facts. "
                    "Respond with A or B only.\nNotes:\n" + "\n".join(evidence) +
                    "\nTask: " + row["task"] + "\nA. " + a + "\nB. " + b)
            yield dict(id=row["id"], arm=row["arm"], reverse=reverse, prompt=body,
                       gold="AB"[int(c["answer"]=="B") ^ int(reverse)])


def score(rows):
    summary = {}
    for arm in sorted({r["arm"] for r in rows}):
        tests = [r for r in rows if r["arm"] == arm]
        assert len(tests)==48 and len({(r["id"], r["reverse"]) for r in tests})==48
        trials = {}
        for r in tests:
            # Do not give credit for ties.
            a, b = r["logits"]
            correct = a > b if r["gold"] == "A" else b > a
            trials.setdefault(r["id"], []).append(correct)
        both = {k for k,v in trials.items() if all(v)}
        summary[arm] = dict(correct=sum(sum(v) for v in trials.values()), total=len(tests),
                            ties=sum(r["logits"][0] == r["logits"][1] for r in tests),
                            both_orders=len(both), pairs=sum(k.endswith("a") and k[:-1]+"b" in both for k in both),
                            positions=sum(r["positions"] for r in tests))
    return summary


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("retrieval", type=Path)
    p.add_argument("model", type=Path, help="Local Qwen2.5-0.5B-Instruct checkpoint")
    p.add_argument("output", type=Path)
    p.add_argument("--count", type=int, choices=(1, 2), default=2, help="Number of visible notes")
    args = p.parse_args()
    report = json.loads(args.retrieval.read_text(encoding="utf-8"))
    rows = list(prompts(report, args.count))
    assert len(rows) == (192 if "control" in report else 144)
    with (args.model/"model.safetensors").open("rb") as file:
        assert hashlib.file_digest(file,"sha256").hexdigest()==MODEL_SHA
    import torch
    from transformers import AutoTokenizer, AutoModelForCausalLM
    torch.set_num_threads(4)
    torch.set_num_interop_threads(1)
    tok=AutoTokenizer.from_pretrained(args.model,local_files_only=True)
    model=AutoModelForCausalLM.from_pretrained(args.model,torch_dtype=torch.bfloat16,
                                              attn_implementation="sdpa",local_files_only=True).eval()
    ids=[tok.encode(c,add_special_tokens=False) for c in "AB"]
    assert all(len(x)==1 for x in ids)
    start=time.monotonic()
    with torch.inference_mode():
        for i,row in enumerate(rows):
            x=tok.apply_chat_template([dict(role="user",content=row["prompt"])],add_generation_prompt=True,return_tensors="pt")
            z=model(x,use_cache=False,logits_to_keep=1).logits[0,0].float()
            row.update(logits=z[[v[0] for v in ids]].tolist(),positions=x.numel())
            if i % 24 == 23:
                print(i+1, "of",len(rows),flush=True)
    result=dict(weights=MODEL_SHA,count=args.count,torch=torch.__version__,summary=score(rows),rows=rows,seconds=time.monotonic()-start)
    args.output.write_text(json.dumps(result,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
    print(result["summary"])


if __name__=="__main__":
    main()
