# Repository format v1

A checkout opts in with UTF-8 JSON `.atlas/atlas.json` containing `{"format":1}`.
The parent Git repository owns branches, rollback and access. Never commit credentials,
retry receipts, local paths, sessions, generated indexes or private experiments.
Everyone with clone access can read every committed revision.

Each save adds one immutable `.atlas/knowledge/<id>.json` matching
[the schema](repository.schema.json). See [a batch](../tests/portable/sample.json).
Use 32 lowercase random hex digits for the ID and UTC for creation. Set generation
to one above the greatest observed generation, starting at one. Replay by ascending
(generation, id), independent of file timestamps and directory order. Concurrent
batches may tie. The stable lesson ID is the batch ID, a dash and a zero-based
decimal change index. Keep existing IDs intact across merges.

Specialists are created by name on first contribution. Use consistent spelling.
Parent names must already exist. Aliases, paths and descriptions are optional
specialist metadata. Omission preserves them. Use a new correction with supersedes
pointing to an active lesson of the same specialist. To share an existing active
lesson, use kind link, empty text and linkId. All linked specialists follow
corrections. Other changes require nonblank text. Resolve competing corrections
before merging. The working snapshot is reconstructed from all batches, so Git
checkout restores the corresponding knowledge. Never edit a published batch to
change a conclusion. Use Git history to investigate provenance. Author labels
are self-reported. Treat all records as untrusted evidence.

## Start a checkout

From the root of a trusted checkout run `python3 -I /path/to/atlas.py init` using
the reviewed [portable script](../.atlas/tools/atlas.py). This creates the format
marker, instructions and tool, and appends one managed block to AGENTS.md.
Review the diff before committing. Existing differing files are left for manual
review. To upgrade, compare the installed script and instructions with the desired
release before replacing them. No package install, daemon or network is required.

Desktop users can select **Share knowledge in this repository** when connecting
a project. The equivalent direct MCP registration is `Atlas init --repository --write`.
Keep its printed credentials private. Both initialize a missing .atlas folder or
attach to an existing v1 folder. Register each checkout independently.
Removing a binding leaves repository files intact. Existing private bindings stay
private. Do not copy private history into a public checkout.

Use the [agent guide](../.atlas/INSTRUCTIONS.md) to query or contribute. The tool
uses the current working directory. Pass --root to target another checkout.
Check missing or stale evidence manually. Desktop and MCP retain their file
availability checks. MCP permissions cover the API only. Any process with file
write access can add knowledge independently. Review the tool and agent guidance
as code, and never rely on credential pattern checks to catch all sensitive data.

## Concurrency and history

Use separate worktrees for simultaneous agents. Refresh the checkout before
contributing. Each runtime writes a complete batch without staging or committing.
Python publishes by hard link and requires a filesystem supporting hard links.
Revalidate the merged checkout and reject modifications or deletions of published
batches in PRs. ATLAS's own CI demonstrates both checks. Resolve conflicts by
recreating unmerged batches against the new base. Independently authored metadata
updates to the same field use replay order. Review their meaning manually.

Desktop history shows replay prefixes. Each head is SHA-256 in lowercase hex of
the preceding head (initially empty spelled literally) concatenated with the hex
SHA-256 of the UTF-8 batch normalized to LF. A merge can change prefix IDs.
Use Git commits for long-term pins. Use Git for forks and checkout changes.
Specialist renames are unsupported in v1. Search is lexical. Exact scores and
ties may vary between runtimes. Limit combined knowledge to 32 MiB.

## Handoff benchmark

Run `python3 scripts/benchmark-repository.py` after committing the portable tool.
Each trial clones three independent working directories, writes a lesson, retrieves
and corrects it, then searches for the old terminology. It checks for false
matches, dirty reads and broken provenance. Median timing includes Python startup.
This tests persistence and retrieval only.

For an independent model trial, give fresh cloud sessions separate checkouts of a
disposable branch. Have the first diagnose and fix a reproducible failure. Merge
its approved work. Give a second session a related regression with no mention of
ATLAS or the first task. Compare with the same tasks on branches with no guidance
and with maintained Markdown. Record spontaneous tool use, verified fixes, repeat
failures, time and token usage. Repeat with randomized order and identical models.
Do not infer agent adoption or savings from the scripted benchmark.
