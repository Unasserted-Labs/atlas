# Project 007 · Could a successor explain ATLAS?

At [07221f3](https://github.com/Unasserted-Labs/atlas/commit/07221f3da4891b37a27e33e87da3de2d32948cc3), the app opened the same folder an assistant edited. Ask Consult whether Desktop kept a separate library and it said yes. Validation passed.

The [reconstructed store](../../.atlas/records) preserves the old answer for history. The owner approved the [correction](../../.atlas/records/desktop-opens-project-files.md) that replaces it. Consult now answers the same question with the shared folder. The other recovered decisions are available for inspection as proposals. They cannot authorize work.

## How we lost decisions

We traced all 153 commits reachable from the baseline, including parallel work, and checked the six commits returned by the history of `.atlas/records`. The counts below describe the history leading to that baseline.

| Evidence | What happened | Consequence |
| --- | --- | --- |
| [#37](https://github.com/Unasserted-Labs/atlas/pull/37), `40cb329` | The first three approved lessons had 122 preceding commits in their ancestry. The empty-store guide limits that first pass to three. | Many earlier choices had no record. The limit only applied to initial setup. |
| `b2bc7e3`, `75445f8` | Two drafts followed, for private settings and the Desktop default. | The store grew to five files. |
| [#40](https://github.com/Unasserted-Labs/atlas/pull/40), `e14fd9b`, `f78a8bf`, `a05f11a` | We kept rewriting the same two drafts. The Desktop note absorbed storage, checkpoints, AI access, migration and CLI scope. | Git could show old wording. A new reader had to reconstruct which decisions changed independently and why. No additional proposal was approved. |
| [Original draft](https://github.com/Unasserted-Labs/atlas/blob/07221f3da4891b37a27e33e87da3de2d32948cc3/.atlas/records/desktop-opens-project-files.md) | We named the previous record in prose under another scope and key, without a correction link. | A human could spot the contradiction. [Consult](../../src/Atlas.Portable/Query.cs) had no relationship to follow. |

The product relies on a person or the working assistant to write a proposal. Nothing listens for every chat or commit. Validation can check encoded relationships. It cannot detect a missing rationale or decide which claim is true. The history does not tell us which workers read the instructions.

**One review question would have caught the most damaging omission.** If the next maintainer asks the old question, what will the files and Consult each say? The [proposed review procedure](../../.atlas/records/review-decision-changes.md) separates independently reversible decisions and checks the old wording. A merge alone never promotes a proposal.

## Evidence used

We compared the owner's available conversations, earlier experiment reports and Git history. We used owner statements for intent and code, documentation, reviews and tests for behavior. Conversation coverage is incomplete. Private discussions and reports are summarized by topic. The repository contains no private transcript or raw conversation export.

| Decision | Sources and limits |
| --- | --- |
| Move from hosting research to passing on judgment | Owner discussions on workspaces, reusable specialists and project philosophy. `920c94e`, `c06b065`, [#24](https://github.com/Unasserted-Labs/atlas/pull/24), [#28](https://github.com/Unasserted-Labs/atlas/pull/28). |
| One Git timeline for any subject, file access for any AI | Owner correction during Project 005 and simplification during v0.6. `cc6a67f`, `a1b0883`, `f78a8bf`, `a05f11a`. [Portable guide](../../docs/portable.md). |
| Desktop host, migration, review and checkpoint recovery | [#35](https://github.com/Unasserted-Labs/atlas/pull/35), [#38](https://github.com/Unasserted-Labs/atlas/pull/38), [#39](https://github.com/Unasserted-Labs/atlas/pull/39), #40. [Measurements](../../docs/measurements/README.md), [private conversion](../../docs/migration.md), [preview recovery](../../docs/checkpoint-export.md). |
| Share a reviewed copy locally | `7d4b94e`, `04bf339`, [dependency code](../../src/Atlas.Portable/Dependencies.cs). The owner's ideas for renting expertise and sharing feedback remain open questions. |
| Measure a successor's judgment | Project 001's CPU study informed baseline selection only. Private reports for 002 and 003 covered FRAME and Click repairs. Project 004 covered founder intent and the FRAME clarification. Public evidence includes [FRAME retrieval](../../docs/frame-benchmark.md), [005](../project005/README.md) and [006](../project006/README.md). |

All 25 short Git references in the complete set of records resolve in the baseline ancestry. The private studies cannot be independently reproduced from this checkout. This is a selection of consequential decisions. We have no denominator for every decision ever made.

## Reader results

Two fresh readers per row saw only the same instructions, `AGENTS.md` and the assigned `.atlas` files. Each question had two binary checks. Two graders scored each answer independently. The table counts a check only when both awarded it. We report the first attempt and later retests separately.

| Test and snapshot | Records | Bytes supplied | Grader 1 | Grader 2 | Both |
| --- | ---: | ---: | ---: | ---: | ---: |
| 12 questions, original `07221f3` | 5 | 11,660 | 37/48 | 36/48 | 36/48 |
| Same questions, reconstruction `93e8b94` | 18 | 27,366 | 48/48 | 48/48 | 48/48 |
| 3 independent scenarios, original `07221f3` | 5 | 11,660 | 4/12 | 4/12 | 4/12 |
| Same scenarios, after source review `b10541f` | 18 | 27,582 | 8/12 | 8/12 | 8/12 |
| Same scenarios, after targeted edits `2d3c27f` | 19 | 29,123 | 12/12 | 12/12 | 12/12 |
| Original 12 questions, after owner review `5a1028f` | 19 | 29,123 | 48/48 | 48/48 | 48/48 |

The first [questions](tasks.txt) and [key](key.txt) were fixed before drafting. The writer knew them. Both original readers missed the FRAME host tradeoff, the cost of the storage format, the status of paid consultation and the benefit of supplying the same missing rationale to both formats. Graders disagreed on whether one original answer established the shared-folder transition. They agreed on 95 of 96 initial checks. Both final readers correctly identified the accepted replacement.

For a harder test a separate agent designed [three scenarios](transfer-brief.txt) and an [answer key](transfer-key.txt) from committed docs and code without seeing the records or earlier questions. We froze the first applicable reconstruction before inspecting these scenarios. All readers handled conditional conflicts across specialists. The reconstruction helped with disputed updates and intervening edits. Both readers still left out what a retry copies and where an accepted review takes effect. We clarified [pin scope](../../.atlas/records/pin-reviewed-specialists.md) and added [review of the displayed version](../../.atlas/records/review-displayed-version.md). Two different readers then passed the same cases. Graders agreed on all 36 scenario checks. **8/12 is the first independent result for the reconstruction.** The 12/12 retest measures those specific repairs.

This is a small, single-model-family test of access to evidence. The readers were told to read the files and could report caveated proposals. The reconstruction gave them about 2.5 times as much text by the final round. Bytes include the project pointer and all store files, excluding task prompts. No hard compute budget or operating-system isolation was imposed. The study cannot establish automatic discovery, reliable capture on future changes, generalization to other projects or an advantage over maintained Markdown.

## What the app actually did

We opened disposable copies through the packaged local API, asked **Does Desktop use a separate managed library?** and tested the optional CLI against working files and the committed snapshot. We also tried copying the full store into a separate consumer with `atlas dependency add`.

| State | Consult | Verify | Copy into consumer |
| --- | --- | --- | --- |
| Original | Returned the obsolete separation claim | No findings | Allowed |
| Linked correction awaiting review | Withheld the advice and identified the replacement | One pending change | Blocked |
| Owner-approved correction | Returned only the shared-folder replacement | No findings | Allowed |

Consultation left the source index, HEAD, refs and working files unchanged. The original three approved files are byte-for-byte intact. Four records now carry accepted status, including one historical predecessor. Three are effective and 15 are proposed. For example, a direct search of the files explains why MCP was removed, while a Consult query for `MCP` still returns no advice. In an isolated simulation, accepting five additional product decisions also made their guidance available. Those simulated approvals were discarded.

## Recheck

[Observations](observations.json) contain exact reader replies, two ballots per reply in question order, prompt digests and Git snapshot IDs. The first four readers and the six scenario readers were shuffled within their respective trials for grading. The two final readers were graded separately. Graders could inspect the supplied evidence and could infer which answers had richer sources.

Run `python3 scripts/project007/score.py` to recompute the tables. In a clone with these commits, add `--git` to check the trees, counts and byte totals. For a fresh run, extract only `AGENTS.md` and `.atlas` from the given revision with `git archive`. Give a new reader just one brief and one extracted directory. Keep the key and earlier responses separate. To reproduce the app check, use separate disposable worktrees for the three states and run `atlas verify` and `atlas verify --at HEAD` in each. Open each working folder in Desktop and ask the question above.

To verify the history counts in a full clone, use `git rev-list --count 07221f3`, `git rev-list --count 40cb329^` and `git log --oneline 07221f3 -- .atlas/records`.
