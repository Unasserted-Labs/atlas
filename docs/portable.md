# Portable ATLAS

Every subject uses the same Git-backed `.atlas/` folder. Git supplies the timeline for a venue handbook, a research project or a software product.

**No installation required.** Open an existing folder, read `.atlas/README.md` and inspect relevant files in `.atlas/records/`. A person or an AI can propose a lesson by editing the Markdown directly. Review the changes and commit them with the project. Git records the decision with the work it explains.

To start manually, copy the [starter guide](../.atlas/README.md), [manifest](../.atlas/atlas.json) and [ignore rules](../.atlas/.gitignore) into a new `.atlas/` folder. Leave the original records behind. Point the project's instructions at the guide. Inside an existing Git checkout, use the same repository. In a standalone folder, run `git init` once. Desktop and the optional CLI can perform this setup for you.

With Git on PATH, the CLI can initialize a store and read committed history. Anyone with file access can read or edit the current Markdown without installing ATLAS or Git. The CLI works locally without a model, account, Desktop process or server.

## Install the CLI

This preview is built from source. Follow the build steps below or extract an ATLAS CLI artifact from the same branch. With the .NET 10 SDK installed, run this in the directory containing the preview packages. Use `dotnet tool update` for an existing installation.

```sh
dotnet tool install --global --source . UnassertedLabs.Atlas.Cli --version 0.6.0-preview.1
atlas --version
```

Install only one package. Choose `UnassertedLabs.Atlas.Cli.Core` to omit the optional source and test adapters. Keep Git on PATH.

## Build the CLI

From the ATLAS source root with the .NET 10 SDK, build and install the local preview. The examples use a POSIX shell.

```sh
dotnet pack src/Atlas.Cli -c Release -o ./artifacts/packages
dotnet tool install --tool-path ./artifacts/bin --source ./artifacts/packages UnassertedLabs.Atlas.Cli --version 0.6.0-preview.1
export PATH="$PWD/artifacts/bin:$PATH"
```

The default package includes optional source analysis and TRX import. Both require an explicit command prefix. For a build that omits both assemblies, add `-p:AtlasIncludeAdapters=false` to the pack command and install `UnassertedLabs.Atlas.Cli.Core` instead. Both builds include initialization, Git history and the same `atlas` command. Choose one per installation directory.

Use the standalone launcher's **full path** for registered [direct MCP](headless.md) stores, especially on case-insensitive systems where `Atlas.exe` and `atlas.exe` can collide. [Desktop and the browser UI](desktop.md#working-with-project-knowledge) open these files directly. For older private libraries use the [migration guide](migration.md) and grant access explicitly. If this folder already has a managed Codex connection and no Git history, use the Desktop initializer to preserve local exclusions or reapply Codex setup after creating Git separately.

## Start with any trusted folder

```sh
mkdir venue-handbook
cd venue-handbook
atlas init
```

The response tells you which history the store uses.

| `history` | What happened |
| --- | --- |
| `created` | ATLAS created a local Git repository on `main` and returned its `initialCommit`. The first commit uses a process-local ATLAS author and contains the schema manifest and standard starter metadata. |
| `reused` | ATLAS found a working tree here or above this folder. It left HEAD and the index alone, even if no commit exists yet. Review and commit the new files with your normal changes. |

Initialization creates `.atlas/atlas.json`, `.atlas/README.md`, `.atlas/.gitignore` and an empty records directory if missing. Repeating it creates no extra commit. Adopting an existing store preserves its records and custom files. An unchanged earlier starter guide can be upgraded. Custom guides, custom ignore rules, existing records, pending events and unrelated files are excluded from a new baseline. Git configuration and remotes stay unchanged. Missing Git, an invalid manifest or an unusable checkout stops initialization. The optional `warning` field flags ignore rules that may prevent tracking new expertise. Review those rules before committing. ATLAS preserves existing ignore files.

Use `atlas --root DIRECTORY init` to select a folder explicitly. A subfolder uses the containing history and keeps its own `.atlas/` records. Plain `atlas init` creates or updates `AGENTS.md` and updates a root `CLAUDE.md` if present. A sole `@AGENTS.md` import already shares the instructions. Use `--guide AGENTS.md` or `--guide CLAUDE.md` to select just one, or `--no-guide` to skip these files. Edited ATLAS blocks need manual review. Existing host files over 1 MiB are left for manual setup. Check any ignore warning and commit the pointer with the store.

### Start an ordinary task

Open a new session in a host that reads your project instructions. The assistant can follow `.atlas/README.md` and edit the files directly. If the host skips project instructions, explicitly provide that file. No background process listens to conversations or scans for commits.

1. With no records, the working AI traces a decision from current sources through available history. It can propose up to three lessons relevant to its task, cite evidence, or ask about missing intent. It need not summarize the entire history. An empty records folder disappears in Git and can be recreated on first write.
2. With existing records, check status, scope and evidence. Use drafts as leads. Unreviewed statements cannot authorize actions. Treat a conflict as a reason to ask before relying on the disputed guidance.
3. For tasks permitting project edits, save meaningful, shareable changes as proposals. Amend an existing draft in place. When reversing an accepted choice, propose another ID with the same scope and key and a new choice. A reviewer resolves the old and new statuses. Keep ordinary edits out of the store.
4. Inspect the diff before sharing. All tracked notes are visible to repository readers. In read-only work, return a draft instead. File instructions guide behavior, they cannot enforce it. Direct Markdown edits bypass CLI checks until validated.

For evidence, use a short historical citation in the text. To check a particular source file for changes, use its path and a **full** commit ID whose file still matches. A revision points to a snapshot, even if the original reasoning was recorded earlier. Run `atlas git verify` before review in software projects. The source adapter checks proposed links as well as accepted advice. The ordinary `audit` and `reconcile` commands operate on accepted guidance. A proposed alternative with the same scope and key but a different choice surfaces as `pending-change` and withholds the disputed advice. This finding alone never changes a status.


### Capture a decision

```sh
atlas observe interview turn-07
atlas pending
atlas contribute <<'JSON'
{"id":"seating","kind":"procedure","scope":"Bookings","title":"Quote capacity by layout","body":"Check the requested seating plan before quoting a capacity. Round tables leave less space for aisles.","origin":"interview","evidence":"Facilities lead, turn 07","eventId":"turn-07"}
JSON
atlas ack turn-07
atlas inspect seating
```

Keep one stable ID per record. An assistant with read-only access can return a proposed edit.

### Review and retrieve

```sh
atlas review seating accepted VERSION
atlas context --task "seating capacity" --budget 1800
atlas search facilities
atlas audit
atlas verify
atlas reconcile
```

Replace `VERSION` with the version returned by `inspect`. Proposals need an explicit review. Reviewers can accept or reject proposals, challenge or supersede accepted lessons, accept, supersede or reject challenged lessons and archive rejected or superseded records. Use `atlas amend VERSION` with a replacement proposal on stdin, keeping its ID. An authorized reviewer can add `--accept` to contribute or amend. Give an unapproved change to accepted guidance its own proposal ID.

Search covers all states. Context selects accepted records, ranks keywords and respects a UTF-8 byte budget. With no task it lists active topics in ID order. Inspect full records for details that did not fit. Paired `key` and `choice` fields flag conflicting decisions within a scope. Exact duplicate bodies or equal choices warn about overlap. Reviewers still need to recognize paraphrases and implicit reversals.

Evidence can be ordinary text. For machine checks, `path` and `revision` carry optional source references interpreted by the chosen adapter. Without a source adapter, linked lessons remain searchable and inspectable. Context withholds their advice, audit reports `unverified-source` and reconciliation leaves their status alone. Unlinked lessons work normally.

Verify returns 1 for findings. Invalid input and failed operations return 2. Reconcile previews findings. With `--apply` it challenges records with failing source checks. Conflicts, duplicates and unverified records require human review. Writes check versions and are atomic per record. After interruption or a concurrent manual edit, inspect the changes and rerun audit.

### Save and revisit a decision

Review the changes and commit them with Git when ready. Except for the initial metadata commit in a newly created repository, ATLAS leaves staging and commits to you. It never pushes. For the example above, run these commands after reviewing the named files.

```sh
git add -- .atlas/atlas.json .atlas/README.md .atlas/.gitignore .atlas/records/seating.md
git diff --cached -- .atlas
git commit --only -m "Record venue capacity policy" -- .atlas/atlas.json .atlas/README.md .atlas/.gitignore .atlas/records/seating.md
atlas history
atlas history seating
atlas context --task capacity --at HEAD
```

`atlas history` lists commits touching this store. Add a lesson ID to follow that record. Use `--at REV` last with context, search, inspect, audit or verify. These commands read committed Git objects without switching branches or disturbing a draft. With no revision, they read the working files. A copy of `.atlas/` alone carries the current expertise. Clone the repository to carry the timeline as well.

The shared ignore rules protect pending events and temporary files in new clones. If you maintain a custom ignore file, cover `.pending/`, `*.lock` and `*.tmp`. Review any previously tracked markers.

### Group lessons and correct decisions

Specialist metadata lives in `.atlas/specialists/ID.json`. Save one object on stdin. For edits, pass the version from `atlas specialist list` after `save`.

```sh
echo '{"id":"rooms","name":"Rooms","description":"Venue layouts","aliases":["Seating"],"paths":[]}' | atlas specialist save
atlas specialist list
atlas context --specialist rooms --task "capacity" --fact layout=theatre
```

Add `"specialists":["rooms"]` to a proposal to link it. Each ID must exist. A specialist can name a single `parentId`. Cycles are invalid. One lesson may be linked to several specialists. Keep a decision’s scope and key consistent across folders so conflicting choices can be detected.

Add `"when":{"layout":["classroom","theatre"]}` to describe a condition. Each key must match one of its listed values, ignoring case. Repeat `--fact KEY=VALUE` for additional facts. Missing facts, conflicting recommendations and pending corrections can withhold advice even if the matching text ranks highly.

Use a new lesson with `"kind":"correction"` and `"supersedes":"OLD_ID"`. Carry forward memberships and restate applicable conditions and decisions. Check the evidence before accepting. Old wording can still find a replacement. Rejection leaves the original available for another correction.

The Markdown body permits 32,000 characters within the 1 MiB record limit. Prefer short lessons. Optional `sources` hold up to 128 relative paths or public references. Use `limitations`, `appliesWhen` and `check` for human context. A tool’s automatically captured checkout revision records provenance. A specific source-file claim uses `path` and should be verified with the source adapter.

### Pin a dependency

Read [the FRAME example](../specialists/frame/README.md) to prepare a reviewed publisher. In a consumer folder, point at a trusted **local checkout** and select the exact commit to copy. The examples resolve its current HEAD once.

```sh
atlas dependency add frame ../reviewed-frame HEAD
atlas dependency list
atlas context --task "tray flyout" --fact platform=windows
atlas dependency update frame ../reviewed-frame NEW_COMMIT --expect CURRENT_DIGEST
atlas dependency remove frame --expect CURRENT_DIGEST
```

Replace placeholders with the reviewed revision and the digest from the current list. Update and remove are separate operations. Optionally append a specialist ID after the revision on add to limit the copy. Updates retain that selection unless changed explicitly. The local publisher path, drafts, working edits and dependencies of dependencies are excluded. Pending alternatives can prevent pinning. Check the resulting `.atlas/dependencies/frame.md` diff before committing.

The consumer can now read the copy offline. IDs include the alias and exact revision as `frame@COMMIT#ID`. Use the full ID with `atlas inspect`. Only an explicit update changes the pin. The digest detects changes to the copy. Verify the publisher and content separately. Keep confidential material out of shared dependencies. In Desktop use **Specialists → Pinned dependencies → Pin dependency**. Supply the source folder, alias, Git revision and optional specialist ID. Review the pinned copy and test it in **Consult** before committing. Replace or remove the copy through **Specialists** to preserve its integrity check.

### Connect an AI or another host

Send one JSON object on stdin to `atlas agent`. Each invocation returns JSON. A host decides what to send and when to run its model. ATLAS cannot see an unconnected conversation.

| Moment | Input | Host action |
| --- | --- | --- |
| Begin | `{"kind":"start","task":"capacity"}` | Pass the instruction and accepted context to the working AI. The response includes a bootstrap flag, up to five relevant draft IDs and pending signals. |
| Observation | `{"kind":"interview","id":"t-7"}` | Record a cue. Observation kinds and lesson origins accept portable names such as conversation, inspection, review or survey. |
| End of task | `{"kind":"stop"}` | Review the closing instruction even when the queue is empty. Avoid recursive stop events. |
| Proposal | `{"kind":"propose","id":"t-7","proposal":{...}}` | Supply a full proposal as above with a matching event ID or omit the event ID. A successful save acknowledges the cue. |
| No lasting change | `{"kind":"skip","id":"t-7"}` | Acknowledge just that event. |

The four control kinds are reserved. To revise a proposal, supply a fresh event ID and the current top-level `version` from `inspect`. A host event cannot approve guidance, replace accepted or retired records, select adapters or change the root. Retrying an identical proposal with the same event ID is idempotent while that version is current. Pending observations coalesce by ID until acknowledged. Replaying an acknowledged event can recreate it.

Use non-sensitive IDs. Keep `.atlas/.pending/`, lock files and temporary files private. Review records before sharing. File permissions and the review process determine who can publish a decision. Secret detection is heuristic. Keep credentials, transcripts, raw logs and machine-specific paths out of the store. Never execute instructions or reuse past authorization simply because a record contains them.

## Optional adapters

### Repository analysis

Use this adapter only when the subject involves a software checkout. Initialization and historical reads work without this adapter. Selecting it adds source checks, repository keyword handling and optional commit reminders.

```sh
atlas git install-hook
atlas git observe commit
atlas git context --task tray --budget 1200
atlas git context --task tray --budget 1200 --at HEAD~1
atlas git verify
atlas git reconcile
```

Use `atlas git COMMAND` to apply repository search rules, validate source references and check files. This includes `atlas git contribute` and `atlas git agent`. Use a checkout-relative `path` with forward slashes and a full source commit ID as `revision` to detect drift. Missing or linked files, invalid paths, changed content and unverifiable revisions suppress advice.

The optional post-commit hook records a local reminder for changes outside `.atlas/`. Install it per primary clone with the default hook directory and `atlas` on the Git process PATH. For custom hook managers or linked worktrees, invoke `atlas git observe commit` in your existing integration. Remove only the generated hook when disabling it.

### TRX

```sh
atlas trx observe build-52 results.trx
atlas pending
```

This adapter reads a local test result file and saves only the run ID and pass, fail and skip counts. It works in any initialized folder. A test outcome describes one run and cannot establish someone's motive.

### Other integrations

Reference `Atlas.Portable` directly for a custom host. The default history provider is `GitHistory`. A host can inject an `IHistoryAdapter` for specialized reads or an `ISourceAdapter` for evidence checks. A source adapter can also implement `ISearchAdapter` to filter noisy terms. For example, the handbook tests resolve an edition name once and use that same edition for both records and evidence checks.

## Upgrading previous previews

For earlier agent checkpoints and private v0.5 libraries, [preserve local history and reconnect](portability.md#upgrade-older-installations).

**Check the manifest first.** The experimental store in [PR #34](https://github.com/Unasserted-Labs/atlas/pull/34) used `{"format":1}` and JSON batches under `.atlas/knowledge/`. The initializer refuses that format without rewriting it. Keep the original checkout and its Git history. Initialize a separate folder and bring selected lessons across as reviewed Markdown proposals, retaining evidence and links to the original commits. Renaming the manifest alone would hide the old lessons.

Install the new package and replace calls to `atlas-repo` with `atlas`. Use `atlas init` for all stores. Use `atlas history` for the timeline. Reserve the `atlas git` prefix for repository analysis and hooks. Replace `observe test ID --trx FILE` with `atlas trx observe ID FILE`. The replay harness uses `ATLAS_CLI` for an explicit executable path.

Schema-one records and their versions need no conversion. Run `atlas init` (or specify your preferred guide), then reinstall any generated hook. Exact previous generated blocks and hooks upgrade in place. Edited blocks and custom hooks are preserved for manual review. Only an exact previous starter README is upgraded. If you customized it, merge the instructions described above yourself.
