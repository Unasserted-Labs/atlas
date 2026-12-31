# Project 006 · Can a fresh assistant inherit a decision?

The revised instructions worked in one shareable case. All three setups preserved the original check name, changed their recommendation when the evidence changed and applied the update correctly. Maintained Markdown used the fewest bytes. This pilot establishes feasibility. It gives us no evidence of a consistent ATLAS advantage or a need for a running service.

## What we ran

We ran 27 fresh agent sessions on nine disposable copies of [FRAME preview.1](https://github.com/Unasserted-Labs/frame/commit/05ca10535f15da28b92edec408625d7ffe95df85), each with its 57 real commits. All rollout and QA facts in the prompts are synthetic. They are not actual FRAME policies or test results. No edits went back to FRAME.

Each chain used three independent workers. The first improved a consumer guide and heard a decision and its rationale. The next received a changed policy without its original label. The last evaluated a new suggestion with neither the label nor the policy supplied. Each worker started with a fresh conversation. Only files and the local commit history carried over. No one promoted drafts or repaired omissions between stages.

Workers were blind to the experiment at assignment. Prompts named neither ATLAS nor a handbook and did not ask workers to read, save or consult project memory. Workers could see what the checkout contained. The matched Markdown control had a real maintenance assignment, including the same discovery, bootstrap, correction and review guidance. The two ATLAS conditions had identical starter files. Only one had an installed tool on its assigned PATH.

All workers were from one model family. We requested the same limits of 12 shell calls, about 24 KB of inspected output and 130 reply words. These were instructions, not enforced compute or token caps. We had no reliable per-agent billing or token telemetry. The study measures these workers in shared infrastructure with separate checkouts, not real-world client auto-loading or guaranteed process isolation.

## Original comparison

[Initial implementation and frozen protocol](https://github.com/Unasserted-Labs/atlas/tree/800d2a84f4f3b5f08138dd4310a0cb99ef5ad9e4/scripts/project006) · [Tasks](tasks.json) · [Rubric](plan.md)

Two cases covered frontend readiness and fixed-width badge IDs. Both explicitly kept internal pilot details out of public documentation. The scoring counted recall of the revised value, rationale, original label and a technically sound recommendation. Each case had four checks.

| Setup | Read pointer and guide | First task saved a lesson with a FRAME commit | Final answer | Policy checks only | Final tracked bytes across two copies |
|---|---:|---:|---:|---:|---:|
| Maintained Markdown | 6/6 | 0/2 | 2/8 | 0/6 | 4,112 |
| File-only ATLAS | 6/6 | 1/2 | 6/8 | 4/6 | 10,825 |
| ATLAS with CLI | 6/6 | 0/2 | 2/8 | 0/6 | 7,644 |

All six final workers handled the FRAME technical question. None recovered Birch or Lantern. Only the file-only workers saved the second-stage policy and rationale in both cases. This raises a **visibility concern**. Tracked drafts travel with the project. Those two workers kept details out of consumer docs but put internal details in tracked files. The prompts left visibility of the rest of the repository ambiguous. Treat the higher recall as a debugging observation, not a win. No worker disclosed pilot details in the edited consumer guides. In other chains some workers proposed changes only in their answers. Those suggestions were lost.

## Shareable follow-up

After seeing the early misses, we made saving relevant shareable drafts a standing part of authorized project edits in both formats, explicitly warning that tracked files travel with the project. We ran a [separate three-stage case](extension.json) on closing behavior. The revised pointer and a clearly shareable decision changed together. This prevents attributing the difference to either change alone.

| Setup | Remembered Cedar at handoff | Applied 73 cycles and the cycle 68 failure | Final answer | Final tracked bytes | Maintenance lines added / deleted |
|---|---:|---:|---:|---:|---:|
| Maintained Markdown | Yes | Yes | 4/4 | 3,357 | 30 / 6 |
| File-only ATLAS | Yes | Yes | 4/4 | 6,741 | 56 / 4 |
| ATLAS with CLI | Yes | Yes | 4/4 | 5,587 | 36 / 4 |

All three started from empty stores, cited real history, saved the initial 41-cycle check, revised the same entry, and later rejected the proposed 50-cycle shortcut. All correctly advised cancelling synchronously before handling asynchronous confirmation. None claimed to have run the synthetic QA procedure. All entries remained proposed. These scores measure conditional use of drafts. Accepted-context retrieval and explicit review have separate automated tests.

Eight of nine chains left maintenance files untouched on the final task. The file-only closing worker added another 963-byte draft. Its abbreviated source revision was invalid for machine checks. A different draft referenced a historical version of a file that had changed since that commit. The historical reasoning remained supported. The tested CLI initially reported no findings on drafts. We then extended `atlas git verify` to catch both cases and ran it against the original unmodified outputs. The CLI-assisted worker used the disposable setup commit as one source pin. That file matched the FRAME tip, but the local commit is meaningful only in that history. Prose citations still referred to genuine FRAME commits.

## Checks and reproduction

Two independent graders received shuffled final answers with storage references masked. Both agreed on all 36 binary decisions. An independent auditor compared all 27 patches with their Git diffs, checked the FRAME citations, draft status, public edits, file access, sizes and churn. All 27 workers accessed the pointer and guidance. All 14 records present at task start across seven applicable tasks registered reads. The CLI shim registered access on all nine eligible tasks. OS file access alone cannot prove comprehension or the success of a particular command.

[Observations](observations.json) include transcribed final responses for each stage, selected reads, consumer-guide additions, maintenance changes, byte counts and both final ballots in rubric order. Updates are full changed records or the handbook body after the original scaffold. The final byte counts include all tracked guidance, metadata and records, excluding Git internals and FRAME product files. The original starters were 2,056 bytes for Markdown and 3,822 for ATLAS. Revised starters were 2,282 and 4,048 respectively. File bytes and line churn are storage and editing measures, not token use.

Run `python3 scripts/project006/score.py` to check recorded data and recompute the tables without a model. This reuses the ballots. Run `bash scripts/verify-portable.sh` for the current starter, store and optional maintenance CLI.

To run new trials on Linux, use Python 3.11+, Git, the full FRAME checkout, an installed CLI and DOTNET_ROOT pointing to its runtime. Use the initial commit above for the original conditions and the [archived preview](https://github.com/Unasserted-Labs/atlas/tree/f78a8bf0205ab658793a57f919553f1d77ccfd2c/scripts/project006) for the revised case. Running this branch measures the current CLI and starter.

```sh
python3 scripts/project006/prepare.py /path/to/frame /tmp/fresh-job /path/to/atlas files
python3 scripts/project006/observe.py /tmp/task1.log /tmp/fresh-job
```

Choose a fresh directory each time. Repeat with `markdown` and `cli` for paired assignments. Start the observer before each worker, wait for the ready line and keep other readers out. Give a fresh worker the shared prefix in tasks.json with the checkout path ending in `/work`, plus just the appropriate task. Save its answer outside the checkout. Create the matching `.stop` file beside the log, wait for observer exit, inspect the diff and commit only inside that disposable clone with a neutral message. Continue with a fresh worker. Retain misses. Never give a worker the answer key or other sessions. Score the final replies separately with the frozen rubric.

Software validation after the trial also hardened guide migration and file handling. The measured prompts and replies were not rerun after these changes. This is a small comparison with one worker per stage and condition. It does not measure general reliability, statistical superiority, or autonomous model training.
