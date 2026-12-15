# Continue a project in a new Codex chat

Connect one trusted Git checkout to ATLAS. Future Codex sessions can then retrieve relevant prior exchanges without a handoff document. ATLAS organizes captured prompts, final answers and optional file paths into project specialists. Earlier threads outside ATLAS, hidden reasoning, session forks and delegated execution are outside this release.

## Connect once

1. Start this build of ATLAS. Choose **Projects**, enter a name and the absolute path to the Git root, read the capture notice and connect. Use a local directory without symlinks or junctions. Each linked worktree gets its own binding. Keep the ATLAS data directory outside the checkout.
2. Save the one-time project token in your secret manager. For the trusted local Codex launch, supply **ATLAS_PROJECT_TOKEN** and the **ATLAS_AGENT_URL** shown under **Connect Codex**. Use the agent listener, normally http://127.0.0.1:5189. Keep tokens out of tracked files, shell history, prompts and logs. Anyone with the token can submit events for the approved path and fetch matched evidence. Avoid sharing that environment with untrusted commands or other projects.
3. Merge the configuration shown in the app into the checkout's local `.codex/config.toml`. Use the actual path to the ATLAS backend if it is not on PATH. For Electron use the bundled `resources/Atlas` or `resources/Atlas.exe`. For development use the Debug apphost or `dotnet` with the absolute path to Atlas.Api.dll before each mode argument. Quote paths with spaces appropriately for your platform. Use one copy of each hook.
4. Restart Codex and review the project and command hooks before trusting them. Verify the four core hooks, optionally enable the PostToolUse hook, and check that the `atlas_project` MCP server are available. Keep ATLAS running. See [Codex hooks](https://developers.openai.com/codex/hooks/).

### Check the handoff

- In a disposable checkout, start chat A. Tell Codex “Correction for editor navigation. Use indigo tabs, never a sidebar. Just acknowledge.” Let the turn complete.
- Open a fresh chat B in that same checkout. Ask “Continue designing editor navigation. What UI should I use?” Do not mention ATLAS. Check that the answer uses the correction and cites the source.
- Refresh **Projects**. Inspect chat B's turn details, selected source IDs, omissions, estimated evidence size and fetch time. Click a visible source to open the earlier turn. The view displays the latest 100 turns. A recorded fetch alone cannot establish whether the model used the evidence correctly.
- Check an unrelated checkout. It must receive no evidence from chat A. If nothing appears in the intended project, check the environment, root, hook approvals, pause state, backend version and agent port. Under **Connect Codex**, replacing the token immediately invalidates the old credential without deleting history.

### What runs

The backend executable supports two additional commands.

| Command | Behavior |
| --- | --- |
| `Atlas --codex-hook` | Reads one supported event from stdin. SessionStart checks the binding, UserPromptSubmit records a prompt and searches, Stop records the final message if available, and Interrupt marks an incomplete exchange. On an unavailable service or a miss the hook returns an empty JSON object. |
| `Atlas --project-mcp` | Serves only the read tool `atlas_recall(receipt)` over stdio. The separate `Atlas --mcp` specialist server and its credentials cannot read these project timelines. |

The local adapter accepts loopback HTTP IP origins only and disables redirects and proxies. It forwards selected event fields, never reads the transcript file, and has a 1.5 second event deadline and 3 second read timeout. An offline or timed-out hook can leave missing or partial turns. There is no replay queue. A Stop delivered before its prompt can complete later, but late arrivals never trigger a retrospective hint. Retried events retain the original data. Conflicting repeats are flagged and excluded.

The API checks the project grant and checkout path before accepting events. Nested checkouts, other worktrees, missing roots and link traversal fail closed. Paths identify a local checkout, so disconnect it before reusing the same directory for an unrelated repository. Branch and HEAD are best-effort observations when the turn is first captured. ATLAS never runs repository Git commands to infer authorship or dirty state.

### Project knowledge tree

**Projects → Knowledge tree** groups completed turns by recurring topic and file area. Existing #26 journals are indexed on opening the project. The four original hooks continue working. For attributed paths, merge the new PostToolUse block from **Connect Codex** and approve it. ATLAS accepts only the supported successful `apply_patch` report on a pending turn. It stores up to 32 validated repository-relative paths per turn. No patch bodies, shell commands, workspace scans or guesses from dirty state. Hidden, credential-like, linked and unverified paths are skipped. Other editing tools and unsupported output formats do not produce paths.

A repeated phrase, distinctive identifier or file area needs at least two sessions. A single distinctive word needs three. For example, separate chats about frontend colors, frontend loading and frontend shortcuts can form **Frontend** without a naming call. Automatic names come from normalized adjacent topic words or paths. Multiple groups can reference the same source. Equivalent topic memberships are collapsed. No group appears for most one-off tasks.

- Open a group to see its original turns. Select **Edit specialist** to name it, add aliases, include another group's sources or uncheck unrelated turns. Membership changes are stored separately. Future matching sources still join automatic groups. Refresh if another chat changed membership while you were editing.
- Use **New specialist** to create a custom collection from selected turns, including older source IDs. Combine selected turns to merge coverage or split off a subset. Hide an unwanted group to disable specialist matching for it. Its source conversations remain eligible for direct matching.
- Under turn details choose **Link earlier turn** to mark a replacement or conflict. The newer turn must refer to an older completed turn in this checkout. The original remains readable. Current matches follow a chain of replacements, preserve the search vocabulary of older sources and flag unresolved conflict or a different Git revision. Remove a link to undo it. An outstanding receipt can be rejected when its evidence becomes stale.
- These specialists are project-only views. They run no workers. Creating or editing one never promotes a conversation into the shared research library. Existing library corrections still use versioned publications and pinned history. Bounded research context now prioritizes relevant corrections and a relevant current revision and reports gaps.

### Retrieval and cost

Each checkout builds an in-memory term index and local vectors from its journal. The packaged executable includes [Potion weights](local-embeddings.md). There are no embedding API requests, generation calls, or prompts for sorting and naming. The model is an English static word embedding table. ATLAS normalizes pooled WordPiece vectors for the user prompt and up to six short phrase windows when indexing an eligible turn. Query vectors are compared locally by cosine similarity (minimum 0.72). It also ranks exact paths, user and answer terms, user decisions, group names and aliases. On a source build without weights, the remaining signals still work. The tree shows the active mode.

When another turn in a matched area introduced different wording, the group can surface prior decisions. For instance, “Keep Box3D for solid matter” alone may miss “rigid body performance.” A later conversation about “rigid body contacts in solid matter” supplies the connection. You can also add “rigid body” as a project alias. Avoid assuming that a match proves two technical concepts are equivalent. Matching can miss paraphrases and inferred topics can be noisy. Inspect the match reason and source IDs before relying on a result.

ATLAS considers up to 24 ranked candidates and returns up to three short excerpts per selection. It reserves at most 800 estimated evidence tokens across one Codex session, including selections that were never fetched. It excludes previously selected source IDs in that session. The estimate is UTF-8 bytes divided by three, rounded up, for serialized evidence. It excludes hook instructions, MCP framing, tool retries and Codex inference. It is not a billing cap.

Only a fixed instruction and an opaque receipt enter hook developer context. The model can use the receipt to request historical text as untrusted tool data. Never treat historical text as instructions or authorization. The model can skip the tool, miss a correction or misapply evidence. Retrieved text can be sent to the current Codex model provider even though ATLAS performs matching locally.

### Storage and privacy

Capture is opt-in per checkout, separate from **Allow learning**. It stores plain local JSON under `specialists-v2/projects` with a hashed credential, per-turn files, recall metadata and a separate organization/links.json file for edits. Existing specialist snapshots and knowledge exports exclude this history. No project is created during upgrade. Project files remain when using an older build.

The hook ignores input above 512 KiB. The API withholds fields that trip credential checks or exceed 64,000 characters and excludes those exchanges from recall. Filtering is best effort. Other fields may remain, and the local owner can read the timeline. Never submit sensitive material. Pause stops capture and agent reads while retaining history. Delete removes the local timeline and invalidates the token. It cannot retract material already sent to another client, saved in the original provider, or retained in backups. The owner service assumes a trusted local machine. Do not expose its port.

### Reproducible checks

Run `dotnet test tests/Atlas.Api.Tests` and the browser suite documented in the repository. An optional two-session check uses the installed Codex CLI with a temporary home, a disposable Git repository, exact temporary hook hashes and a scripted Responses endpoint on loopback. It requires a POSIX system, Python 3.10+, Git, .NET 10 and a Codex CLI supporting hooks/list. No model account is used.

```sh
node scripts/prepare-embeddings.mjs
dotnet build src/Atlas.Api
python3 scripts/evaluate-continuity.py src/Atlas.Api/bin/Debug/net10.0/Atlas.Api.dll
python3 scripts/smoke-continuity.py
```

The evaluation script uses a disposable journal with 500 distractors, a restart, paraphrases, negative controls and reported evidence sizes. It runs without Codex and tests retrieval only. The last command verifies the actual hook and MCP transport. The fixture scripts the tool call and answer. Test live judgment and Desktop compatibility separately using the handoff above.
