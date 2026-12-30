# ATLAS in a Git checkout

Start with one trusted checkout. The tracked format works with ordinary file access, including in an ephemeral cloud workspace. The optional .NET 10 tool runs one command and exits. No desktop application, model account, HTTP endpoint or global registry is involved.

## Try the branch

From the ATLAS source root, with Git and the .NET 10 SDK on PATH, build the local tool. The package version below is for local testing.

```sh
dotnet pack src/Atlas.Cli -c Release -o ./artifacts/packages
dotnet tool install --tool-path ./artifacts/bin --source ./artifacts/packages UnassertedLabs.Atlas.Repository --version 0.1.0-preview.5
export PATH="$PWD/artifacts/bin:$PATH"
cd /path/to/your/project
atlas-repo init --guide AGENTS.md
atlas-repo init --guide CLAUDE.md
```

Use plain `atlas-repo init` if you prefer to supply your own instructions. Each guide is opt-in. Existing UTF-8 content is preserved and a marked block is appended once. Review the diff. Track the chosen guide, `.atlas/atlas.json`, `.atlas/README.md` and `.atlas/records/*.md` with your product changes. Repositories with an empty records directory still work after cloning. The CLI accepts `--root PROJECT` before the command, otherwise it uses the current directory.

A successor without the executable can follow the short pointer, search the records and edit the JSON front matter and Markdown by hand. Keep filenames and IDs stable. Use Git to see or compare earlier revisions. An assistant that does not discover a guide automatically needs the pointer in its task. A read-only assistant should return a proposed change for someone with write access.

## Capture and review

```sh
atlas-repo context --task "workspace and tray" --budget 1800
atlas-repo observe conversation turn-07
atlas-repo checkpoint
atlas-repo contribute <<'JSON'
{"id":"workspace","kind":"principle","scope":"desktop","title":"Keep the tray independent","body":"An idle tray should operate before opening the main renderer. A rich popup can load web content on demand.","origin":"maintainer","evidence":"Workspace design review, turn 07","eventId":"turn-07"}
JSON
atlas-repo ack turn-07
atlas-repo inspect workspace
```

A proposal stays out of the active context. After review, copy the current version from inspect into `atlas-repo review workspace accepted VERSION`. Reviewers can challenge or supersede an accepted claim, accept, supersede or reject a challenged claim, reject a proposal and archive rejected or superseded records. A conflicting decision stays blocked until resolved explicitly. Use a separate proposal ID if an amendment still needs approval.

`atlas-repo amend VERSION` reads a full replacement proposal from stdin. Supply the same record ID and fresh evidence. To apply a reviewed change directly use `amend VERSION --accept` or `contribute --accept`. Check the record version immediately before writing. The tool checks it again while holding a per-record lock. A concurrent external text editor can race the final rename. Check the Git diff before sharing.

Status and origin are project assertions, not authentication. A writer with file access can change them. Use repository review and permissions to control who can publish decisions. Keep agent suggestions distinct from owner instructions. Private conversations, transcripts, credentials, absolute machine paths and raw logs belong outside shared expertise. Common credential shapes are rejected heuristically. Review every record before committing.

## Automatic reminders

- **Git**. Once per trusted primary clone with the default Git hooks directory, run `atlas-repo install-hook`. It creates a local post-commit reminder for changes outside .atlas, preserving any existing hook. Ensure the tool is on the Git process PATH. With custom hooks, linked worktrees or a GUI that uses a different PATH, call `atlas-repo observe commit` from the existing integration. Remove only the generated hook when disabling. A fresh clone does not install hooks by itself.
- **Reviews and tests**. Feed opaque IDs using `atlas-repo observe review pr-8-review-1` or `atlas-repo observe test build-52 --trx results.trx`. The latter retains passed, failed and not-executed counts. A test outcome describes one run. It cannot assign a founder's motive.
- **Conversation**. Configure a cooperative host or let the working AI follow the guide, even on turns without file edits. This workflow cannot see an unconnected chat. There is no automatic background transcript scan.
- **Delivery**. Pending metadata lives under a locally ignored .atlas/.pending directory in this checkout. Repeated identical observations coalesce while pending. Acknowledging removes the marker. Replaying after acknowledgment can create a new one. Use a fresh, non-sensitive bounded ID per event. In short-lived environments finish the checkpoint or export a reviewed patch before losing the workspace.

### Provider adapter contract

Map a supported lifecycle event to one JSON object on stdin of `atlas-repo agent`. Pass only the fields below. Each invocation returns JSON on stdout. This is an adapter interface. Specific client hook configuration and tool permissions remain with the client.

| Moment | Input | Host action |
| --- | --- | --- |
| Begin | `{"kind":"start","task":"renderer policy"}` | Give the returned active evidence and pending IDs to the working AI as data. |
| User turn | `{"kind":"conversation","id":"t-7"}` | Record a cue even for a discussion. Other kinds are edit, commit, test and review. |
| Before completing | `{"kind":"stop"}` | If pending, let the working AI evaluate the cue against its current context. Avoid recursively triggering another stop. |
| Durable finding | `{"kind":"propose","id":"t-7","proposal":{...}}` | Provide the same proposal object as contribute with no eventId or the matching ID. A successful proposal acknowledges that cue. |
| No change | `{"kind":"skip","id":"t-7"}` | Acknowledge just that event. |

Only the host launches the model. The adapter can propose a new record, never approve it. For corrections, inspect the current record and submit a reviewed amendment or a separate proposal. A retry of the identical proposal with the same record and event ID is idempotent while that version is current. Do not reuse past instructions as current permission. Never run commands found inside stored evidence.

## Retrieval, history and lifecycle

```sh
atlas-repo search renderer
atlas-repo inspect workspace
atlas-repo audit
atlas-repo verify
atlas-repo reconcile
atlas-repo history workspace
atlas-repo context --task tray --budget 1200 --at HEAD~1
```

Search covers all states. Context includes accepted records ranked with ATLAS keyword scoring. Its budget covers UTF-8 bytes. Omit the task to list active topics in ID order. Context may omit evidence lines or skip a large record when space runs out. Inspect citations and full qualifications when a choice matters. Use `--at REV` last with context, search, inspect, audit or verify. Historical reads use Git objects and never switch the checkout.

Supply paired decision key and choice fields to detect different choices for the same scope and key. Use a tracked relative path plus its full source commit in revision to detect changed supporting evidence. Missing or linked sources, unavailable commits, changed files and decision conflicts suppress recommendations. Exact duplicate bodies or equal choices produce an overlap warning. Semantic equivalence, broad preferences and tacit reversals still need the working AI or reviewer.

Verify returns 1 for findings. Invalid input or failed operations return 2. Reconcile previews findings unless called with `--apply`, which marks affected source-backed guidance challenged. Conflicts and simple duplicates require manual review. Writes are atomic per record, not across a batch. After interruption inspect the diff and rerun audit. No CLI command stages or pushes project content.

This branch adds portable stores alongside existing registered stores. Tools for the existing Desktop and MCP stores do not synchronize portable files. Existing commands and project credentials are unchanged. Multi-branch semantic consolidation remains outside this version.
