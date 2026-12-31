---
{
  "schema": 1,
  "id": "baseline-before-claims",
  "kind": "experience",
  "scope": "ATLAS evaluation",
  "title": "Compare with the strongest simple alternative",
  "evidence": "Project 001 CPU inference report, independent rerun. ATLAS FRAME specialist benchmark in 7d4b94e and 07221f3 docs/frame-benchmark.md, Results and controls.",
  "origin": "history",
  "status": "proposed"
}
---

In Project 001, selective INT8 improved cached latency by 17% over PyTorch BF16 on a small CPU workload. Standard llama.cpp Q8_0 was faster and smaller. That was an inference experiment. The transferable lesson is how the choice of comparison changes the conclusion.

On 24 authored FRAME retrieval cases, ATLAS with supplied facts and maintained Markdown with exact filtering both ranked the expected lesson first 24 times. The filter was added later and the harness supplied the right facts. Ask separately whether a reader knows which facts matter, handles missing information and changes a decision for the right reason.
