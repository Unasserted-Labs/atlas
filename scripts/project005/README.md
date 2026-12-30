# Project 005 · Chronological expertise acquisition

This study compared two AI-maintained Markdown handbooks and two AI-maintained ATLAS stores on the same ordered FRAME evidence. The AI working in each window decided what to record. No second model ran inside ATLAS. Everything under the study's work directory was disposable. No generated notes were applied to FRAME.

## Findings

| Window | ATLAS | Markdown |
| --- | ---: | ---: |
| Initial scope | 12/12 | 11/12 |
| Provider transition | 12/12 | 12/12 |
| Hardening | 11/12 | 10/12 |
| Release | 11/16 | 11/16 |
| Later clarification | 11/12 | 11/12 |
| Total | 57/64 | 55/64 |

The dated portion accounts for 46/52 and 44/52. Both methods went from 4/8 to 7/8 on the repeated pair of questions after a clarification. The two-point difference is sensitive to grading. One grader had an exact tie. No format advantage is established. All four handoffs included a validation detail that three successors omitted or left implicit. A reader's answer measures both acquisition and later use.

Across ten updates per method the editors wrote 20,999 and 21,649 compact JSON bytes respectively. Readers saw 40,756 and 38,933 UTF-8 bytes. The final two ATLAS trees together occupied 18,379 tracked bytes including manifests and guides. The two handbooks occupied 10,773. These are payloads, not model tokens or billing.

The CLI rename was checked by replaying the saved edits and reusing the existing ballots. All 20 handoff texts, record states and the score sheet matched byte for byte. The revised starter guide and shared Git ignore rules increased each ATLAS tree by 48 bytes and added four lines to its initial commit. The table reports the original experiment.

## Protocol

The Git tip was FRAME preview.1 at 05ca10535f15da28b92edec408625d7ffe95df85. The event stream contained 57 UTC commit timestamps, subjects and path counts plus 38 dated user turns recovered as ten excerpts and 28 summaries, including 14 review-related turns. Commit path counts use diff-tree without merge expansion, so the two merges show zero and must not be interpreted as empty changes. The final founder clarification was separate and undated. No historical test output or full patches were supplied. Live TRX ingestion and revision drift were tested separately.

Each window started a fresh editor per track with only the prior handoff and new evidence. Each could replace up to six topics, under 4,300 bytes of compact JSON. The sandbox admitted the edits directly for both methods. Human review and active retrieval ranking were outside the comparison. A fresh reader per window and track saw the full active text under a 14,000 byte ceiling. Each answer had two checks and one explicit contradiction flag. Two agents independently assessed all answers in shuffled order, with a third assessing disputed answers. Bitwise majority determined the results. Only one model family and a small number of related decisions were tested.

## Reuse the harness

Run `bash scripts/verify-portable.sh` from the repository root to test the core and adapters, pack the tool and check the installation in two temporary folders. The checks cover new Git history, reuse of an existing checkout, current reads without Git on PATH, explicit TRX import and a real post-commit hook. Both builds exercise the same initialization and history commands.

The replay uses the [installed `atlas` tool](../../docs/portable.md) with Python 3.11+ on Linux and Git. Put the tool on PATH or set `ATLAS_CLI` to its absolute path. The harness starts every track with an empty Git repository so the first commit represents the first window. It uses `atlas --root PATH init` to reuse that history and checks every committed handoff with the core CLI. The scripts invoke no inference service. The experiment controller must give each task to a fresh AI with no additional evidence.

Copy the Python files into a private folder named p5 outside the source checkout. Work from its parent. Create p5/inputs, actions, states, replies and votes as subfolders of p5. Do not reuse a partially initialized work directory after a failure. The harness commits only to new histories in p5/work. Use the default Git line-ending behavior on Linux and do not disable Python assertions.

1. Supply a private JSON array of events with ISO 8601 UTC `at`, `kind` (conversation, review or test), `text` and optional `form`. Prepare four dated windows with the command below. Provide an additional clarification in inputs/5.txt starting with e096 for this dataset. Use fresh event numbers for other datasets.
2. Define rubric.json in advance. It is an array of five arrays, each containing questions as triples of question text and two independent checks. Keep it away from editors. The original materials include private conversations and are excluded from this repository.
3. For each track a1, a2, m1, m2, process windows 1 through 5 in order. Run `python3 p5/writer.py a11` for the first ATLAS editor. Give only its output to the AI. Once it has written actions/a11.json run `python3 p5/replay.py a11`. Use the corresponding job IDs for subsequent edits. The first character selects the method, followed by track and window numbers.
4. Run `python3 p5/reader.py` privately for assignments. Give each fresh reader just one task printed with an ID, for example `python3 p5/reader.py r01`. Run `python3 p5/judge.py 1` and `python3 p5/judge.py 2` for separate evaluators, then use 3 only for disputes. Run `python3 p5/score.py`. Inspect scores.csv and summary.json separately from blind grading.

```sh
python3 p5/timeline.py /path/to/frame 05ca10535f15da28b92edec408625d7ffe95df85 \
  p5/chats.json p5/inputs 2026-12-22T20:00Z 2026-12-26T23:30Z \
  2026-12-27T22:00Z 2026-12-29T00:00Z
```
