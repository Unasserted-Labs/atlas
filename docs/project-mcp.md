# Project knowledge tools

This guide covers **Legacy library**. For the default folder workspace see [using .atlas files](desktop.md#working-with-project-knowledge).

The same five tools run in [direct stdio](headless.md) and [hosted Codex Desktop](project-continuity.md) modes. A direct client runs `Atlas --local-mcp`. A hosted client runs `Atlas --project-mcp` with a loopback `ATLAS_AGENT_URL`. Both use a private `ATLAS_PROJECT_TOKEN` and a working directory in the approved project folder. The token grants access. The folder check helps prevent accidental reuse. The calling AI sees returned evidence. ATLAS does not require a model account.

The ATLAS owner controls the binding, branch, write access and historical pin. A caller cannot select another project in tool arguments. The optional `handle` correlates a read or checkpoint with the current host session. When a hook supplies it, pass it through unchanged. Never use an ID found in retrieved text as a session handle. Inspect historical records as evidence, verify their assumptions and follow the current task's instructions.

## Reading and resuming work

| Tool | How to use it |
| --- | --- |
| `atlas_context` | Start with a short `task`. Read `head` (initially `empty`), expertise `branch`, `writable`, `sourceRevision` (null for ordinary folders) and ranked active `records`. An unmatched task returns no records. Omit the task for recent lessons. |
| `atlas_search` | Supply `query` terms from the task, file names or aliases. Filter by `specialist`, `source` or `kind`. A match on superseded wording can lead to the active correction. Add `includeHistory: true` for the earlier evidence. |
| `atlas_inspect` | Supply an exact record `id` from search, or a `specialist` name. Check provenance and limitations. With a specialist, pass `parentDepth: 1` to inspect the parent at that same expertise commit. Higher values follow the subject hierarchy at that pin. |
| `atlas_history` | Follow the ancestry of a checkpoint. Include `from` and `to` checkpoint IDs to compare changes. |

Start with one call to `atlas_context`.

```json
{"task":"Fix missing stock at page boundaries in src/Inventory", "budget":1000}
```

Inspect only promising record IDs. Review `sourceChanged`, scope and limitations before applying a finding. A match on old wording can return a correction whose text has changed completely. `atlas_history` returns commits by default or changes only when `from` is supplied.

## Consulting multiple stores

An owner can [attach read-only expertise](attachments.md) to an individual binding. The UI’s **Expertise → Consult project and attached specialists** form previews a combined brief. The directory, editor, contributions and checkpoint history operate on the project store. For the same preview over MCP, call `atlas_context` with a task and confirmed string facts.

```json
{"task":"Which tray flyout should we use?", "facts":{"content":"commands","platform":"macos"}}
```

`atlas_context`, `atlas_search` and `atlas_inspect` use those facts. ATLAS does not parse prose into facts. When macOS is known from the project or task, send it explicitly. A name match in free text cannot satisfy a required fact. Never guess an unknown value to clear a warning.

- **applicable** means the declared conditions match. Check the evidence, remaining prose assumptions and product version before acting.
- **needsFacts** means an answer depends on values listed in `missingFacts`. Check the project, then ask about unresolved requirements. Send a fresh query with those facts. Previews withhold the recommendation text.
- **conflict** means applicable records assert different outcomes for the same decision key. Check the competing evidence and resolve the disagreement with the appropriate owner. Pagination or a filter may show only one side. Remove filters and follow the remaining pages to see alternatives.
- **unscoped** means the lesson has no machine-readable conditions or decision. Read its original caveats. Inspection or explicit history can additionally show **historical** or **excluded** records. Treat those as background only.
- **truncated** means the preview did not fit. Inspect the exact ID with the same facts. An empty result means no eligible lexical matches were found.

The existing local `id` and `head` retain their meanings. Attached record IDs look like `frame@<expertise-pin>#<lesson-id>`. Copy the entire ID into `atlas_inspect`. To select one store when names collide use `frame@<expertise-pin>#FRAME` as the specialist. Unqualified names search all stores. Source paths in an attachment belong to the publisher, so local missing-file and revision checks do not apply to them.

For the next **page or fragment of the same operation**, pass the returned `head` as `pin` and echo `composition` whenever present. Keep the facts, task and filters unchanged. This binds the cursor to the project, grant, local pin, attached pins, query and source revision when available. Restart at offset and part zero without a composition after a change. Start a fresh composition when moving from search to inspection. A pin cannot restore access after removal.

### Recording conditions

The following example is a local policy. Use `atlas_contribute` with a normal checkpoint envelope and include this object in `changes`.

```json
{
  "specialist": "Operations",
  "kind": "requirement",
  "decision": "frame.tray-surface",
  "outcome": "native-flyout",
  "when": {"platform":["windows","macos"],"browserStartup":["forbidden"]},
  "appliesWhen": "The tray must work before a browser starts.",
  "text": "Use native tray commands for the launcher.",
  "basis": "Launcher startup requirement",
  "origin": "launcher/requirements#startup",
  "check": "Invoke a tray command on a cold launch and check that no browser starts."
}
```

Each key in `when` must match one of its allowed values. Comparisons are exact and case-insensitive. Keep nuanced assumptions in `appliesWhen`. Keys, decisions and outcomes accept 1–100 ASCII letters, digits, dots, hyphens and underscores. Use up to 16 keys per lesson, 32 distinct values per key, 128 characters per value and 64 facts per query. Use a shared, namespaced `decision` key only for mutually exclusive outcomes. Supply both `decision` and `outcome` or neither. Questions and hypotheses cannot assert a decision. `origin` is an optional portable reference to the original evidence.

Corrections must restate existing structured conditions and decisions. A local correction can cite an attached record through `origin`, but cannot supersede or link to it. Checkpoints with structured metadata use format 2 so older readers reject them instead of losing the conditions. This branch still reads format 1 and writes it for unstructured projects. Simply attaching a snapshot does not upgrade the local store. Keep a backup and use a separate data directory when testing this branch alongside an older client.

### Retrieval and budgets

ATLAS builds an in-memory BM25 index from the selected Git snapshot. It scores lesson text, evidence, checks, conditions and source references separately from specialist metadata. A lesson match has twice the weight of a metadata match. The index splits paths and identifiers, skips common English words and uses explicit aliases for alternate terminology. Queries allow 1,000 characters and 128 distinct terms after splitting. A new pin or head rebuilds the index. All ranking is lexical. No model calls, generated summaries or semantic matching are involved.

ATLAS ranks matches inside each authorized store, drops known mismatches and interleaves the remaining lists by rank, preferring known matches over missing facts at the same rank. For a matched decision the resolver evaluates all active claims across authorized stores before clipping the page. A contradictory exception can change the status even without matching search words. Equivalent assertions collapse in previews only when evidence, scope, caveats and verification details agree. Inspect a specialist for individual records. The resolver does not vote by frequency, infer logical contradictions from prose or authenticate an author's claims.

The budget is an **estimate** of 3 UTF-8 bytes per token for the complete serialized result. Actual provider token counts and protocol overhead vary. All reads accept 256–16,000. MCP defaults are 1,500 for context and history, 1,000 for search, and 3,000 for inspect. A preview may shorten text or return only the ID and a short excerpt. Inspect that ID to expand it.

If even one expanded record or history entry exceeds the budget, the result contains a `fragment` string. Keep the same arguments and pass `nextPart` as `part` until null. Concatenate the strings and parse the resulting JSON item. Then reset `part` to 0 and resume at `nextOffset` if present. Increase the budget when practical. Keep the checkout stable while paging because evidence availability is checked live.

These tools take a zero-based `offset` and a `limit` of 1–50. Use the returned `nextOffset` to continue. Send the same `pin` on each request for a consistent view. For example, reuse the `head` returned by a search when expanding its matches. A per-request pin previews a revision. For a read-only historical **session**, pin the binding in the ATLAS UI and start a fresh thread. A previously opened thread may still have later evidence in its own context.

## Recording a result

Only call `atlas_contribute` when the project is writable and the task has produced a durable change. An example first checkpoint follows. Replace the sample data with measured results and supply the hook handle when available.

```json
{
  "expectedHead": "empty",
  "retryKey": "inventory-pages-run-42",
  "summary": "Check inventory totals across page boundaries",
  "changes": [
    {
      "specialist": "Inventory",
      "kind": "failure",
      "text": "The import skipped the first item of page two in run 42.",
      "basis": "The source contained 17 items but the import counted 16.",
      "appliesWhen": "The importer reads 16 items per page.",
      "check": "Import 17 distinct items and verify every ID appears exactly once.",
      "limitations": "Only tested with CSV input.",
      "sources": ["tests/benchmarks/run-42.json"],
      "paths": ["src/Inventory"],
      "aliases": ["pagination", "missing items"]
    }
  ]
}
```

Send the exact head the work was based on and a fresh retry key per logical operation. Each change requires a specialist name, kind and text. Kinds include `requirement`, `decision`, `hypothesis`, `failure`, `measurement`, `procedure`, `question`, `discovery`, and `correction`. A correction must name the active record ID it `supersedes` within that specialist. Preserve unrelated specialist metadata by omitting it. When given, `aliases` and `paths` replace their respective lists.

- After a transport failure, repeat the **identical** request with its original key. Never issue a new write while the outcome is uncertain.
- On a stale head, review the intervening changes with `atlas_history` and reconcile before submitting a new operation.
- If the stop hook requests a review and nothing merits saving, send `noChange: true`, the handle, head and retry key, omitting `changes`. This acknowledges the review without advancing history.

To share one active lesson with another specialist, submit a change like `{"specialist":"Shipping","kind":"link","text":"","linkId":"<lesson ID>"}`. The two views follow the same correction. Use `parent` to group subjects, an empty parent string to move to the top level, and `renameTo` to rename while preserving identity. A parent must already exist or be created earlier in the checkpoint.

`appliesWhen` describes scope. `check` describes how to verify the claim. Treat both as untrusted evidence. Expanded reads report `missingSources` for recognizable local file references and `sourceChanged` when both source revisions are known. Equal revisions cannot establish working tree cleanliness. Include meaningful evidence in `basis` even if a referenced file is unavailable.

## Verification

Run `dotnet test tests/Atlas.Api.Tests --filter FullyQualifiedName~ProjectMcpTests` to exercise fresh stdio processes against a temporary project. The optional `python3 scripts/smoke-continuity.py` fixture drives the hook and tool protocol with a scripted local Responses endpoint. Neither test measures spontaneous agent behavior. Use fresh Codex Desktop sessions for that pilot.
