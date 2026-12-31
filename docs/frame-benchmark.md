# FRAME retrieval benchmark

> Historical comparison. The commands below used a retired host. To reproduce this study, use the [archived checkout](https://github.com/Unasserted-Labs/atlas/tree/f78a8bf0205ab658793a57f919553f1d77ccfd2c) and its versions of the scripts and packages. See the [current file-only example](../specialists/frame/README.md) for new work.

A contributor wants to add a tray panel to a Mac app. Should it start a web view? The answer changes when the panel must host HTML instead of simple commands. This benchmark asks whether changing one fact brings the right guidance to the top.

## Results

The v0.6 replay used the [published FRAME checkout](../specialists/frame/README.md) at source revision `05ca105` and added it to the consumer with `atlas dependency add`. It reproduced the primary retrieval counts below. The earlier private-attachment path gave the same primary counts. These are retrieval results. The model-choice results later on this page come from the earlier run.

The [FRAME specialist](../specialists/frame/README.md) and a simple filter on the same Markdown tied on all 12 pairs. Every method retrieved the expected lesson in **all 24** first pages. The observed difference was ordering and how much competing advice a reader had to sort through.

| Method | Expected lesson first (24) | Both halves first (12) | Other half also returned (24) |
| --- | ---: | ---: | ---: |
| ATLAS at `e41c12f` | 20 | 8 | 24 |
| Maintained Markdown, BM25 | 22 | 10 | 24 |
| ATLAS with pinned FRAME and supplied facts | 24 | 12 | 0 |
| Markdown with exact filtering, added after the first run | 24 | 12 | 0 |

Earlier ATLAS missed first place on P02a, P06b, P07a and P12a. Markdown missed P06b and P12a. A reader might still choose correctly because the alternatives include their conditions. The count measures exposure to alternatives. It cannot tell us whether a reader made a mistake.

The six controls have separate interpretations and contribute no points to the table.

- **Missing information, C01.** Every method returned both tray options. The branch marked both `needsFacts` and withheld the recommendation text.
- **Conflicts, C02 and C04.** Every method surfaced the FRAME and deployment positions together. The branch marked the disagreement `conflict`. The other methods provide prose to interpret. Only the branch has a status field.
- **Out-of-scope policy, C03.** The query deliberately echoed a locked-kiosk rule while specifying `kiosk=false`. The branch and the filtered Markdown control kept the persistence recommendation and omitted the irrelevant rule.
- **Unrelated work, C05 and C06.** Every method correctly returned nothing for freight mileage. Every method also surfaced irrelevant bridge material for Norwegian SKU translation. The branch asked for missing delivery facts. It still failed to abstain.

These are small, authored cases for one FRAME revision. The questions and lessons were developed together. The harness supplies the correct fact keys and values. It does not infer them, execute the FRAME checks or measure a maintainer accepting a code change. The filtering control shows how far explicit conditions alone go on these tasks. This test cannot attribute the gain to storing expertise in Git or establish a general advantage over Markdown.

## Reproduce

Use Git, Python 3.10+ and .NET SDK 10. From the root of this branch in an ATLAS clone with [the baseline revision](https://github.com/Unasserted-Labs/atlas/commit/e41c12f76841d060d3d57bd6e2833cc6fdc7258c) available, choose an unused worktree directory. The shell commands below use Linux or macOS apphost names. Windows apphosts end in `.exe`.

```sh
git worktree add --detach ../atlas-baseline e41c12f76841d060d3d57bd6e2833cc6fdc7258c
dotnet build ../atlas-baseline/src/Atlas.Api -c Release
dotnet build src/Atlas.Api -c Release
dotnet build src/Atlas.Cli -c Release
python3 scripts/frame_benchmark.py \
  --baseline ../atlas-baseline/src/Atlas.Api/bin/Release/net10.0/Atlas.Api \
  --candidate src/Atlas.Api/bin/Release/net10.0/Atlas.Api \
  --cli src/Atlas.Cli/bin/Release/net10.0/atlas \
  --output /tmp/frame-report.json
```

The retrieval run needs no model or external service. It initializes disposable projects under a temporary directory and keeps private MCP configuration in memory. The candidate contributes proposals, inspects all fields against the source sections and accepts the matched fixtures only in these temporary projects. This review simulates an approved fixture. It supplies no independent validation of the advice.

The benchmark uses the optional CLI to pin a reviewed Git commit in a disposable consumer and check that the two local policy records are unchanged. The retired private-attachment comparison is historical.

The JSON report contains the FRAME revision, publication mode and pin, SHA-256 hashes of the fixtures and both API builds, summaries and raw tool responses. Each row records the supplied task, facts, order of lessons, explicit statuses, bytes and elapsed milliseconds. The additional filtering run is under `control`. Checkpoint IDs, record IDs, composition hashes and timings vary on reruns. Compare outcomes and fixture hashes. Timing includes stdio for ATLAS and an in-process lookup for Markdown, so it does not support a speed comparison.

## Method

1. Use the same 24 decisions in [FRAME.md](../specialists/frame/FRAME.md) and two [fictional local rules](../scripts/frame_benchmark_policy.md) in all methods. Only the comparison projects contain these kiosk rules. The sources, conditions, rationale and suggested checks come from the same sections.
2. Run the unmodified ATLAS apphost against one store of 26 records. It receives the conditions in `appliesWhen`. The candidate has two local rules and a pinned read-only copy of the other 24. It also has structured `decision`, `outcome`, `when` and `origin` metadata derived from the same text.
3. Index the Markdown by complete section using BM25 (`k1=1.2`, `b=0.75`). Include headings and conditions, split camel case, remove common words, retain exact `key=value` terms alongside words and break ties in file order. Stop before the first section that would exceed the response budget.
4. Send the same question plus literal `key=value` facts from [the cases](../scripts/frame_benchmark_cases.json) to all methods. Each pair varies one value. The branch additionally receives these facts as MCP `facts`. Take only the first `atlas_context` response or Markdown page, up to 12 items and 4,500 UTF-8 bytes including ATLAS page metadata. This corresponds to ATLAS `budget=1500`. Exclude MCP framing. Warm each method once and rotate call order.
5. Match exact outcome names from the candidate records, Markdown headings or the earlier application's recommendation text. Score the expected outcome at rank one, anywhere on page one, and the presence of the corresponding alternative. A pair succeeds only if both outcomes rank first for their respective tasks. Control checks use the outcome IDs and, when available, the explicit status fields.
6. For the secondary control, rerun the same Markdown lookup with the supplied fact map. Discard sections only when a known value contradicts a parsed condition, keeping BM25 scores unchanged. Unknown conditions remain visible. This post-hoc control receives no credit for explicit conflict or missing-fact labels.

Use `--extra-cases path.json` to append an unscored JSON array of `{id, question, facts}` objects. The standard summary always covers the original 30 cases.

## Does the model use the guidance?

A local Qwen2.5-0.5B-Instruct CPU run compared the next-token logits for A and B. The model saw the same task, two choices and up to two recommendations with their conditions in retrieval order. The adapter removed provider-specific formatting and IDs. It kept the visible text, including missing-information notices. Each task ran twice with options reversed. A tie receives no credit. Both orders must succeed to pass a task, and both variants must pass to count a complete pair.

| Evidence | Correct choices / 48 | Both orders / 24 | Complete pairs / 12 | Both orders with one note / 24 |
| --- | ---: | ---: | ---: | ---: |
| ATLAS at `e41c12f` | 29 | 7 | 1 | 13 |
| Maintained Markdown | 26 | 6 | 0 | 14 |
| Pinned FRAME | 39 | 16 | 5 | 15 |
| Filtered Markdown | 38 | 15 | 4 | 15 |

**Interpretation.** With two notes the model often struggled when both alternatives were visible. The extra filtering control finished one correct choice behind the branch. With one note their prompts were identical and both scored 37/48, compared with 35/48 on the baseline and 36/48 on Markdown. The input lengths differ, and two orders of the same problem are correlated. This is a small decision test. It cannot establish better coding performance or generalization to new providers.

An independent evaluator rebuilt both executables and replayed retrieval. Separately run CPU scores matched for all four methods. A full four-method run used 32,456 input tokens with two notes and 25,766 with one, across 384 evaluations. These counts use the model tokenizer and include the chat template. No tokens were generated and there were no paid inference calls. Local compute and authoring time still have costs.

### Additional questions

An independent author wrote [eight more pairs](https://github.com/Unasserted-Labs/atlas/tree/f78a8bf0205ab658793a57f919553f1d77ccfd2c/scripts/frame_verify.py) from FRAME documentation before reading the specialist prose or primary prompts. The author knew the areas and fact vocabulary. These questions supply only one structured fact each. On the first recommendation, the expected API name appeared 15/16 times for current ATLAS, 16/16 for Markdown, 13/16 for the branch and 16/16 for filtered Markdown. Across the visible page the alternative API appeared 16, 16, 1 and 4 times respectively. A mention can be a warning. These are identifier counts, separate from the choice scores.

The v0.6 dependency replay also matched the 13/16 first-result count for the candidate and 16/16 for filtered Markdown. The branch withheld two tray recommendations because macOS appeared only in prose. It also withheld persistence guidance without the kiosk setting. This costs an extra exchange even when a client already knows the answer. A useful next test is whether clients can supply confirmed project facts automatically and ask only for the missing decisions.

### Reproduce the independent checks

Use the same builds as above. The probe used Python 3.11+, CPU PyTorch 2.8.0, Transformers 4.55.4, BF16, SDPA and four CPU threads. Provide a local Qwen2.5-0.5B-Instruct checkpoint with its tokenizer. The script checks the weights file hash. Exact logits can vary on other hardware. The first two commands require no model.

```sh
python3 scripts/frame_verify.py --write-cases /tmp/independent-cases.json
python3 scripts/frame_benchmark.py \
  --baseline ../atlas-baseline/src/Atlas.Api/bin/Release/net10.0/Atlas.Api \
  --candidate src/Atlas.Api/bin/Release/net10.0/Atlas.Api \
  --cli src/Atlas.Cli/bin/Release/net10.0/atlas \
  --extra-cases /tmp/independent-cases.json --output /tmp/retrieval.json
for n in 1 2; do
  python3 scripts/frame_choices.py /tmp/retrieval.json "$QWEN_PATH" "/tmp/choices-$n.json" --count "$n"
  python3 scripts/frame_verify.py --report /tmp/retrieval.json --choices "/tmp/choices-$n.json"
done
```

Optionally pass `--frame /path/to/frame` to the verifier with the pinned FRAME source checked out to confirm additional API references. The verifier independently reconstructs the scores from the visible recommendations and raw logits.

## Check the underlying framework

The [optional FRAME API checks](../scripts/frame_api_check/README.md) compile a separate consumer against the pinned FRAME source. Twelve managed assertions passed on Linux with the FRAME CI probe and a small test double for resume behavior. This validates selected API usage in hand-written examples. Native desktop behavior and AI-generated patches remain untested.

During a separate install check, an incidental packaging match appeared ahead of an unresolved tray decision when only the platform was supplied. The resolver now uses availability to break rank ties instead of pushing every clarification to the bottom. A new regression test covers that behavior. In the earlier model run, replaying the original fixtures after that change left all 384 prompts and the reported scores unchanged. The v0.6 retrieval replay did not rerun the model.
