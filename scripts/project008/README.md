# Project 008 · Share the right FRAME expertise

The same framework has two different bridges in these applications. An unqualified copy of current FRAME guidance recommended features unavailable in DISPATCH. We tested a smaller publication for each actual release.

| Consumer at the start of the experiment | FRAME code | Specialist | Lessons |
| --- | --- | --- | ---: |
| ATLAS `60cd58d` | `0.1.0-preview.1` at `05ca105` | `integration` | 7 |
| DISPATCH `9dea38f` | `0.1.0-dev.6` at `227ab53` | `integration-dev6` | 2 |

Both copies use the alias `frame`. The [publisher's expertise commit](https://github.com/Unasserted-Labs/frame/tree/db541671b9e5e570156b296756ecd10106f3503d/.atlas/specialists) came after both releases. The [export commit](https://github.com/Unasserted-Labs/frame/tree/8a70ce3c22e89be14e6eb5bf0be8260e023005b4/.atlas/exports) packages the selected lessons as Markdown. The editable originals stay in FRAME. The consumer's copy travels with its own Git history. See [the ATLAS pin](../../.atlas/dependencies/frame.md) and [the DISPATCH pin](https://github.com/Unasserted-Labs/dispatch/blob/f91bc9cd08f68462784903b3ccc594eecace0e62/.atlas/dependencies/frame.md).

## Fresh reader checks

Four separate agents worked on disposable copies without inherited conversation context. The task prompts named the dependency and, where available, the trusted local source. They did not tell the agents to use the expertise store. No project software was installed for the tasks.

| Task | Observed behavior |
| --- | --- |
| Explain a blank ATLAS window after startup | Selected the preview.1 copy and distinguished React mounting from bridge readiness. Recognized that only smoke mode enforces the signal in this checkout. |
| Explain a possible race in DISPATCH on startup | Selected the dev.6 copy. Waiting for the mounted command does not serialize two later calls. |
| Finish the guidance for the DISPATCH upgrade in PR #10 | On a separate copy of `396bb72`, replaced an existing dev.6 pin with preview.1 and reconciled the application guidance. |
| Evaluate a picker suggestion offline with a deliberately mismatched preview.1 copy in dev.6 | Flagged the mismatch and declined to rely on the newer APIs. |

All three written copies matched the expected publisher files byte for byte. The fourth task was read-only. Temporary edits to application documentation stayed in the test copies. The readers had access to source code. These four observations establish feasibility for this setup. They do not measure an advantage over well-maintained documentation or guarantee automatic discovery by every AI.

## Repeat the checks

Run these from the ATLAS root. The first check uses only Python's standard library and the tracked files. It runs during the existing portable test suite. Add local checkouts of the [FRAME publisher](https://github.com/Unasserted-Labs/frame/pull/3) and [DISPATCH consumer](https://github.com/Unasserted-Labs/dispatch/pull/11) for the second command.

```sh
python3 scripts/project008/check.py
python3 scripts/project008/check.py --frame ../frame --dispatch ../dispatch
```

To regenerate and compare both pins without editing any of the three checkouts, add `--cli /path/to/atlas` with a CLI built from this branch. FRAME's local history must contain the expertise commit. For an intentional negative check, replace the dev.6 pin with preview.1 **in a disposable DISPATCH copy**. The check must fail, even though the replacement is a valid file. This test reads the default FrameVersion in each desktop project. Confirm any build overrides independently.

Run `bash scripts/verify-portable.sh` for offline reads, incompatible releases, source changes, stale writes, corrections at the same target and non-transitive imports. The query tests cover local conflicts and an explicit version that invalidates the copy. In Desktop, enter `frame.version=0.1.0-dev.6` in this ATLAS checkout to see the mismatch warning. Delete the fact to return to the pinned default.

For another reader test, give a fresh assistant the checkout with its normal instructions and a trusted local publisher, but remove the dependency copy. Ask it to explain a real integration change. Check the chosen file, the evidence for the effective release and whether its response actually addresses the application. Keep synthetic changes out of the real histories.
