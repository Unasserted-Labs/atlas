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

## Historical harness

The [original scripts and instructions](https://github.com/Unasserted-Labs/atlas/tree/f78a8bf0205ab658793a57f919553f1d77ccfd2c/scripts/project005) require the CLI at that revision. The v0.6 maintenance CLI has no event queue or context commands. The measurements above describe the original trial.
