# Connect an agent once

Start ATLAS. Add a lesson in **Specialists** if the library is empty. A project can be a specialist. For example, save an ATLAS implementation decision under `ATLAS`.

1. Open **Settings → Connections**. Enter a name and check the specialists the agent may read. Access covers their full history and attached records, including code references and task metadata. An inherited specialist requires its own permission. **All current and future specialists** is an explicit broader grant.
2. Leave contributions and inference disabled for local retrieval only. Optionally select one readable specialist as the contribution destination. Enable paid answers and research separately if appropriate. Learning must also be enabled in **Settings → Data** for updates.
3. Choose **Create connection**. Save the one-time token privately. The service keeps a digest. Supply the secret as `ATLAS_AGENT_TOKEN` in the calling agent's environment. Keep ATLAS running. Use separate tokens for clients with different access.
4. Revoke a connection to block future tool calls and pending publication. Create another to change its scope or replace a lost token. Revocation cannot retract evidence already returned or cancel charges already incurred.

A connection is a capability. Only enable inference and writing for an agent you trust with those actions. A writer able to read several specialists can report material from those sources to its destination. Restrict reads accordingly. The owner service assumes a trusted local OS account. Run untrusted code behind a separate OS security boundary.

## Codex

Copy the generated **Codex configuration** into the appropriate Codex `config.toml`, preserving existing entries. It supplies the absolute executable path, arguments and local URL. A typical standalone setup looks like this.

```toml
[mcp_servers.atlas]
command = "/absolute/path/to/Atlas"
args = ["--mcp"]
env_vars = ["ATLAS_AGENT_TOKEN"]

[mcp_servers.atlas.env]
ATLAS_AGENT_URL = "http://127.0.0.1:5189"
```

For desktop use its bundled `resources/Atlas` or `resources/Atlas.exe`. Launch Codex with the secret available. Add the [short instructions](specialist-agent-instructions.md) to the intended repository's `AGENTS.md`. Restart Codex and check `codex mcp list`. No project identifier, transcript ingestion or hook installation is required. To use a static opt-in hint instead, review [session_start.py](../integrations/codex/session_start.py) and configure a SessionStart command with `python3 /absolute/path/session_start.py --root /absolute/repository`. The helper checks the event and working directory and prints guidance only. ATLAS never installs hooks or edits client files.

Try a normal task in this repository.

> Check whether correcting a saved lesson changes an older chat's evidence. Add a regression test for any gap, run the focused tests, and record any reusable finding with the code revision and test result.

The host agent decides when to use tools. For a controlled integration check with Codex installed, run `python3 scripts/evaluate-expertise.py artifacts/standalone/linux-x64/Atlas --codex`. It uses a disposable configuration, checks instruction rendering and drives explicit app-server calls through MCP stdio. It tests hook input separately. It neither prompts a live model nor demonstrates spontaneous tool choice.

## Claude Code and other MCP clients

Configure a local stdio server with the same command and arguments. Pass both environment variables to the subprocess. For Claude Code, export the secret and URL in the parent shell, then run `claude mcp add --transport stdio --scope local atlas -- /absolute/path/to/Atlas --mcp`. Check `claude mcp list` and add the standing instructions to `CLAUDE.md`. This is a generic stdio setup. Native Claude lifecycle integration and live Claude behavior are untested.

## Six operations

| Tool | Behavior |
| --- | --- |
| `atlas_context` | Send a natural-language `task` with optional `pins`. Returns bounded untrusted evidence, limitations, exact snapshot IDs and artifact pointers. Default evidence budget is 3,000 estimated tokens and 12,000 characters. |
| `atlas_consult` | Send a `question` for a short extractive lookup. No inference. |
| `atlas_inspect` | List accessible specialists, optionally paginated by `offset`. Supply `id` to inspect one specialist, snapshot or original artifact. |
| `atlas_remember` | Submit a meaningful report to the configured specialist with provenance and a stable retry key. Preserves code context and distinguishes reports from validated sources. |
| `atlas_learn` | Send a `task` and `idempotencyKey` for one authorized research call. Requires inference and contribution permissions. |
| `atlas_execution` | Poll with `id`, optionally `cancel: true`. Supply `question` and `idempotencyKey` instead of an ID for an authorized model answer with no publication. |

Inspect `omittedCount` and `omitted` on context or consultation results. The latter contains up to eight artifact IDs for progressive `atlas_inspect` reads. Discovery and evidence selection inspect all authorized revisions in the selected history. The returned brief remains bounded. Refine the task or inspect an earlier authorized snapshot. Execution receipts expose `context` (local estimates, record IDs and omissions), `usage` (provider counts and observed searches where known), and `knowledge` (added, supported, refined, superseded and unchanged proposals). A completed investigation can have no publication.

Pins accept up to four current specialist IDs or exact snapshot IDs. Hand the returned evidence, scope and snapshot IDs to a native subagent as data. Use the original pins when reporting back. The connection supplies the destination automatically.

```json
{
  "text": "Checked correction isolation",
  "provenance": "Controlled example, synthetic test",
  "idempotencyKey": "example-check-1",
  "code": {
    "repository": "Unasserted-Labs/research-atlas",
    "revision": "fixture",
    "path": "tests/Atlas.Api.Tests/ExpertiseTests.cs",
    "tests": "Synthetic historical lookup"
  },
  "lessons": [
    {"kind": "procedure", "text": "Pin a snapshot before testing a correction and compare both lookups."}
  ]
}
```

Use `supersedes` with the original artifact ID for a correction, or `contradicts` to preserve conflicting observations. Retry identical arguments with the same key on transport failure. A different payload needs a new key. Inspect interrupted receipts before authorizing further work.
