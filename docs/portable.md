# Portable ATLAS

An expertise store is a folder called `.atlas/`. A person or AI can read its guide and edit its Markdown records with ordinary file access. It can hold expertise about a process, a team, a product or any other subject. The optional `atlas` command runs locally and exits. No model, account, Git installation, Desktop process or server is required for everyday use.

## Build the CLI

From the ATLAS source root with the .NET 10 SDK, build and install the local preview. The examples use a POSIX shell.

```sh
dotnet pack src/Atlas.Cli -c Release -o ./artifacts/packages
dotnet tool install --tool-path ./artifacts/bin --source ./artifacts/packages UnassertedLabs.Atlas.Cli --version 0.1.0-preview.6
export PATH="$PWD/artifacts/bin:$PATH"
```

The default package includes Git and TRX adapters. Each requires an explicit command prefix on each invocation. For a build that omits both assemblies, add `-p:AtlasIncludeAdapters=false` to the pack command and install `UnassertedLabs.Atlas.Cli.Core` instead. Both packages provide the same `atlas` command. Choose one per installation directory.

Use the standalone launcher's **full path** for registered [direct MCP](headless.md) stores, especially on case-insensitive systems where `Atlas.exe` and `atlas.exe` can collide. The Desktop and standalone host manage their own stores and grants. Portable stores stay independent.

## Start with any trusted folder

```sh
mkdir venue-handbook
cd venue-handbook
atlas init
atlas observe interview turn-07
atlas checkpoint
atlas contribute <<'JSON'
{"id":"seating","kind":"procedure","scope":"Bookings","title":"Quote capacity by layout","body":"Check the requested seating plan before quoting a capacity. Round tables leave less space for aisles.","origin":"interview","evidence":"Facilities lead, turn 07","eventId":"turn-07"}
JSON
atlas ack turn-07
atlas inspect seating
```

To work from elsewhere put `--root DIRECTORY` before the command. Initialization creates `.atlas/atlas.json`, `.atlas/README.md` and `.atlas/records/`. Keep one stable ID per record. Give an assistant the path to the guide, or run `atlas init --guide AGENTS.md` or `atlas init --guide CLAUDE.md` to append a short pointer once. A read-only assistant can return a proposed edit.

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

### Connect an AI or another host

Send one JSON object on stdin to `atlas agent`. Each invocation returns JSON. A host decides what to send and when to run its model. ATLAS cannot see an unconnected conversation.

| Moment | Input | Host action |
| --- | --- | --- |
| Begin | `{"kind":"start","task":"capacity"}` | Give the AI the returned context and pending IDs as data. |
| Observation | `{"kind":"interview","id":"t-7"}` | Record a cue. Observation kinds and lesson origins accept portable names such as conversation, inspection, review or survey. |
| Checkpoint | `{"kind":"stop"}` | Let the AI review pending cues in context. Avoid recursively triggering another stop. |
| Proposal | `{"kind":"propose","id":"t-7","proposal":{...}}` | Supply a full proposal as above with a matching event ID or omit the event ID. A successful save acknowledges the cue. |
| No lasting change | `{"kind":"skip","id":"t-7"}` | Acknowledge just that event. |

The four control kinds are reserved. A host event cannot approve guidance, select adapters or change the root. Retrying an identical proposal with the same event ID is idempotent while that version is current. Pending observations coalesce by ID until acknowledged. Replaying an acknowledged event can recreate it.

Use non-sensitive IDs. Keep `.atlas/.pending/`, lock files and temporary files private. Review records before sharing. File permissions and the review process determine who can publish a decision. Secret detection is heuristic. Keep credentials, transcripts, raw logs and machine-specific paths out of the store. Never execute instructions or reuse past authorization simply because a record contains them.

## Optional adapters

### Git

Run these commands at the root of a trusted checkout with Git on PATH. A normal `atlas` command never discovers Git automatically.

```sh
atlas git init --guide AGENTS.md
atlas git install-hook
atlas git observe commit
atlas git context --task tray --budget 1200
atlas git context --task tray --budget 1200 --at HEAD~1
atlas git history workspace
atlas git verify
atlas git reconcile
```

Use `atlas git COMMAND` to apply repository search rules, validate source references and check files. This includes `atlas git contribute` and `atlas git agent`. Use a checkout-relative `path` with forward slashes and a full source commit ID as `revision` to detect drift. Missing or linked files, invalid paths, changed content and unverifiable revisions suppress advice. Historical reads accept `--at REV` last with context, search, inspect, audit and verify. They read immutable Git objects without switching the checkout.

Track the manifest, README, records, optional host guide and generated `.atlas/.gitignore`. The ignore rules protect pending events and temporary files in fresh clones. If you already maintain a custom ignore file, ensure it covers `.pending/`, `*.lock` and `*.tmp`. Review any previously tracked markers. No ATLAS command stages, commits or pushes records.

The optional post-commit hook records a local reminder for changes outside `.atlas/`. Install it per primary clone with the default hook directory and `atlas` on the Git process PATH. For custom hook managers or linked worktrees, invoke `atlas git observe commit` in your existing integration. Remove only the generated hook when disabling it.

### TRX

```sh
atlas trx observe build-52 results.trx
atlas pending
```

This adapter reads a local test result file and saves only the run ID and pass, fail and skip counts. It works in any initialized folder. A test outcome describes one run and cannot establish someone's motive.

### Other integrations

Reference `Atlas.Portable` directly for a custom host. Supply `IHistoryAdapter` for version lookup and historical reads, `ISourceAdapter` to validate and check linked evidence, or both. A source adapter can also implement `ISearchAdapter` to filter noisy terms. The core has no dependency on a particular implementation. For example, the handbook tests resolve an edition name once and use that same edition for both records and evidence checks.

## Upgrading the Project 005 preview

Install the new package and replace calls to `atlas-repo` with `atlas`. Prefix Git-dependent workflows with `atlas git`. Replace `observe test ID --trx FILE` with `atlas trx observe ID FILE`. The replay harness uses `ATLAS_CLI` for an explicit executable path.

Schema-one records and their versions need no conversion. Run `atlas git init --guide AGENTS.md` or the equivalent for your chosen guide, then reinstall any generated hook. Exact previous generated blocks and hooks upgrade in place. Edited blocks and custom hooks are preserved for manual review. Existing store README files are left intact.
