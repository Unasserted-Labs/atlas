# Local Codex Desktop setup

ATLAS saves project knowledge through [MCP](project-mcp.md). Codex decides what to inspect and write. Hook messages contain fixed guidance and an opaque session handle. No previous answer becomes a privileged instruction. Extra model context, tool turns and any continuation use the current Codex session's budget.

## Connect a checkout

1. Start ATLAS. Choose **Add project** and enter the absolute root of a trusted local Git checkout. Each registered checkout has its own token. Separate clones never share data by name or remote. Register [linked worktrees](worktrees.md) explicitly.
2. Choose permissions. Enable **Let Codex save knowledge checkpoints** for agent writes. Enable the extra reminder only if you want a continuation after a supported edit without a checkpoint. Leave raw capture off unless you also want private prompts and final replies in **Journal**.
3. Copy the token once. Set `ATLAS_PROJECT_TOKEN` and `ATLAS_AGENT_URL` for the Codex Desktop process using this checkout. Use the origin shown by ATLAS, normally `http://127.0.0.1:5189`. Keep credentials out of the checkout, tracked files, command arguments and logs. A single environment variable pair applies to that process. Isolate environments for different credentials. Replacing a token invalidates its predecessor.
4. Make the backend `Atlas` or `Atlas.exe` available on PATH, including for GUI launches. In desktop distributions it is under the application's resources. In development use the built Atlas.Api apphost and substitute its path in the command entries. Under **Codex Desktop**, copy the generated TOML and merge into the checkout's local `.codex/config.toml`. Review the checkout path, MCP environment and commands. Preserve unrelated entries and avoid duplicate hooks. ATLAS does not silently rewrite client files.
5. Restart Codex Desktop with that environment. Trust only the intended project and [review the hooks](https://developers.openai.com/codex/hooks/). Use a fresh local thread. Check both MCP availability and hook approval. Local command hooks require local execution.
6. Use **Reload** in ATLAS. A hook timestamp shows delivery. A hint shows that guidance was returned. A brief request means a tool fetched context using the handle. A checkpoint timestamp can also mean a no-change acknowledgement. Inspect the actual commit in **History**. Timestamps are scoped to the current permission generation. None of these proves the model used the evidence correctly.

## First handoff

Use a disposable checkout for this test. With writes enabled, ask Codex to compare two implementations, verify one concrete failure and record the decision with its evidence. Confirm the failure is visible. Close that conversation. In a fresh thread, describe the problem in different words without mentioning ATLAS. Check whether the agent found the earlier failure before choosing an approach. Verify a later correction in a third thread. Pin the earlier checkpoint and start another fresh thread to check that future evidence is absent. Remove the disposable binding when finished. Deleting a project removes its ATLAS data and keeps the code checkout intact.

Use **History** to inspect without changing the client. A binding pin constrains agent reads to that checkpoint and its ancestors and blocks writes. A model may remember evidence already in its conversation. After changing a branch, pin or permissions, start a fresh session. The owner can inspect and export other branches. A knowledge branch does not change your Git checkout.

## Failure modes and privacy

- **No hint** — verify the PATH, token, origin, exact checkout, hook approval, pause state and local execution. Wrong checkouts and revoked tokens fail closed. If ATLAS is unavailable the hook allows work to continue. A bounded local queue replays minimal metadata. It cannot reconstruct lost text.
- **Hint without brief** — check MCP permissions and the server configuration. The model may skip a tool. It can also explicitly open, search or checkpoint using MCP without hooks.
- **Missing checkpoint** — the optional reminder requires a successfully opened brief, a writable binding and a recognized edit. Unsupported tools, read-only research and interrupted tasks depend on the working agent. Acknowledged routine edits produce no commit. The stop hook never requests a second retry for the same attempt.
- **Search misses** — search terms, aliases, linked paths and correction chains are deterministic. Browse specialists and history for paraphrases. No vector model runs. Explicitly fetched evidence may be sent to the host model provider.
- **Journal** — optional prompt and reply capture is separate from authored records. Credential-shaped and oversized fields are filtered, which cannot detect every secret. Clear the journal in settings to remove private turns and links. Previously saved checkpoints, excerpts and exports remain. Use [migration](project-migration.md) to import curated source references without promoting entire conversations.
- **Older integrations** — the previous event and recall routes require text capture and an unpinned binding. Receipt hints do not count as deliveries. Legacy recall charges an estimated 800-token session allowance on the first fetch, and rejects overlapping late receipts or receipts above the remaining budget. The separate research library connection cannot access project data.

## Verification

The backend tests exercise host fixtures, MCP over stdio, permission changes, migration and revision isolation. See [adapter tests](adapters.md). A scripted client tests the protocol only.

For a release pilot, run ten independent relevant handoffs between local Codex Desktop threads and separate unrelated controls. Record the Desktop version, model, starting revision, permissions, input and output tokens, number of continuations, correct evidence use before action, acceptance tests and repeated work. Compare ordinary repo guidance, the previous release and this build under equivalent budgets. Target at least nine correct handoffs. Treat any cross-project read, future evidence under a pin, silent lost update or continuation loop as a release blocker.
