# Continue a project in a new Codex chat

Connect one trusted Git checkout to ATLAS. Future Codex sessions can then retrieve relevant prior exchanges without a handoff document. This first release handles visible prompts and final answers captured after setup. It does not import earlier threads, copy hidden reasoning, run a second model, create specialists, fork sessions or execute code on your behalf.

## Connect once

1. Start this build of ATLAS. Choose **Projects**, enter a name and the absolute path to the Git root, read the capture notice and connect. Use a local directory without symlinks or junctions. Each linked worktree gets its own binding. Keep the ATLAS data directory outside the checkout.
2. Save the one-time project token in your secret manager. For the trusted local Codex launch, supply **ATLAS_PROJECT_TOKEN** and the **ATLAS_AGENT_URL** shown under **Connect Codex**. Use the agent listener, normally http://127.0.0.1:5189. Keep tokens out of tracked files, shell history, prompts and logs. Anyone with the token can submit events for the approved path and fetch matched evidence. Avoid sharing that environment with untrusted commands or other projects.
3. Merge the configuration shown in the app into the checkout's local `.codex/config.toml`. Use the actual path to the ATLAS backend if it is not on PATH. For Electron use the bundled `resources/Atlas` or `resources/Atlas.exe`. For development use the Debug apphost or `dotnet` with the absolute path to Atlas.Api.dll before each mode argument. Quote paths with spaces appropriately for your platform. Use one copy of each hook.
4. Restart Codex and review the project and command hooks before trusting them. Verify the four hooks and the `atlas_project` MCP server are available. Keep ATLAS running. See [Codex hooks](https://developers.openai.com/codex/hooks/).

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

### Retrieval and cost

Each project has a disposable word index rebuilt from its local turn files. Matching uses prompt and answer terms, including words in paths. User prompt overlap and explicit decision wording get extra weight. Newer turns win ties. Only completed, nonconflicting turns from other sessions qualify. Matching is lexical and can miss paraphrases or surface obsolete choices. Check older statements against the current request, code and tests.

ATLAS considers up to 24 ranked candidates and returns up to three short excerpts per selection. It reserves at most 800 estimated evidence tokens across one Codex session, including selections that were never fetched. It excludes previously selected source IDs in that session. The estimate is UTF-8 bytes divided by three, rounded up, for serialized evidence. It excludes hook instructions, MCP framing, tool retries and Codex inference. It is not a billing cap.

Only a fixed instruction and an opaque receipt enter hook developer context. The model can use the receipt to request historical text as untrusted tool data. Never treat historical text as instructions or authorization. The model can skip the tool, miss a correction or misapply evidence. Retrieved text can be sent to the current Codex model provider even though ATLAS performs matching locally.

### Storage and privacy

Capture is opt-in per checkout, separate from **Allow learning**. It stores plain local JSON under `specialists-v2/projects` with a hashed credential, per-turn files and recall metadata. Existing specialist snapshots and knowledge exports exclude this history. No project is created during upgrade. Project files remain when using an older build.

The hook ignores input above 512 KiB. The API withholds fields that trip credential checks or exceed 64,000 characters and excludes those exchanges from recall. Filtering is best effort. Other fields may remain, and the local owner can read the timeline. Never submit sensitive material. Pause stops capture and agent reads while retaining history. Delete removes the local timeline and invalidates the token. It cannot retract material already sent to another client, saved in the original provider, or retained in backups. The owner service assumes a trusted local machine. Do not expose its port.

### Reproducible checks

Run `dotnet test tests/Atlas.Api.Tests` and the browser suite documented in the repository. An optional two-session check uses the installed Codex CLI with a temporary home, a disposable Git repository, exact temporary hook hashes and a scripted Responses endpoint on loopback. It requires a POSIX system, Python 3.10+, Git, .NET 10 and a Codex CLI supporting hooks/list. No model account is used.

```sh
dotnet build src/Atlas.Api
python3 scripts/smoke-continuity.py
```

This verifies the actual hook and MCP transport. The fixture scripts the tool call and answer. Test live judgment and Desktop compatibility separately using the handoff above.
