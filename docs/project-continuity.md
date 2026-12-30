# Local Codex Desktop setup

Codex can read the project's Markdown without a connection. To add [MCP tools](project-mcp.md), checkpoint comparisons and optional hooks, connect the same folder in ATLAS. Codex decides which tools to call. Hook messages contain fixed guidance and an opaque session handle. Retrieved lessons are evidence. They confer no permissions. Extra tool turns and reminders use the current Codex session's budget.

## Connect a project folder

1. Choose **Open folder** and browse or enter the full path to the trusted project or its `.atlas` directory. Use a local path outside ATLAS data without symbolic links or junctions. Choose **Initialize .atlas** if needed. This creates the store, sets up project instructions and reuses or creates Git history. Review the generated files before sharing them.
2. Choose **Agent tools**. Leave **Set up Codex Desktop** checked for managed setup. **Let Codex save proposals** is off by default. Enable it only if agents should write proposals. The optional reminder can ask Codex once about a supported edit missing a checkpoint. Select **Connect project**. For an existing connection, use **Codex Desktop → Set up Codex Desktop** or **Reapply setup**.
3. Keep ATLAS running. Open the same folder in local Codex Desktop. Trust only the intended project. [Review and enable the ATLAS hooks](https://developers.openai.com/codex/hooks/). Codex controls trust and skips unapproved hooks. Start a fresh local thread.
4. Under **Agent tools → Codex Desktop**, choose **Copy test prompt**, send it in the new thread and select **Reload**. A new **Hook received** timestamp confirms delivery. **Hint issued** means ATLAS returned guidance. **Brief requested** confirms a request for context with the hook handle. Check **Checkpoints** for a save. A no-change acknowledgement creates no commit.

Each connection is scoped to its folder. Nested checkouts and separately connected subfolders need their own credentials. A subfolder can use the containing Git history for records. Only a Git checkout at the selected root supplies the agent's source revision.

## Review a handoff

Use a disposable folder for this test. With proposals enabled on the default checkpoint branch, ask Codex to compare two implementations, verify a concrete failure and record the decision with its evidence.

1. In **Records**, select the proposed lesson. Check its scope, source, conditions and verification steps. Use **Edit proposal** if needed. A fresh agent can inspect the draft, but `atlas_context` withholds the recommendation.
2. Choose **Review**, choose `accepted` only if the evidence warrants it and select **Save review**. Use **Refresh** for folder changes and **Reload** in Agent tools. Ask a fresh thread about the failure in different words. Change one relevant fact to check that the advice stops applying.
3. For a correction, create a new record that names the previous ID under **Supersedes**. Preserve the relevant conditions, decision key and specialist links. Review the replacement and verify that a new thread follows it. The older evidence stays inspectable.
4. Review and commit the intended `.atlas/` changes with Git for a handoff to another checkout. **Timeline** shows those ordinary commits. **Agent tools → Checkpoints** shows local tool snapshots, including changes read from the working files. The checkpoint branch `main` follows the folder. Separate checkpoint forks stay on local Git references. See [pins and worktrees](worktrees.md).

## Manage access

| Action | Effect |
| --- | --- |
| **Project settings → Codex permissions → Save permissions** | Change proposal access or the reminder for this connection. |
| **Pause access** / **Resume access** | Suspend or restore agent calls. The owner can still inspect the folder. |
| **Codex Desktop → Manual setup and project token → Replace project token** | Revoke the old manual token and show its replacement once. Update clients privately. |
| **Codex Desktop → Remove ATLAS entries** | Revoke managed setup and remove the unchanged managed section. A separately issued manual token remains independent. |
| **Project settings → Disconnect project → Revoke access** | Remove the connection, its private state and attachments. The files, Git history and worktrees remain. Disconnect linked worktree connections first. |
| **Switch folder → Forget folder** | Remove the local shortcut only. Agent access stays active. |

After changes to a grant, pin or checkpoint branch, start a fresh thread. Revocation cannot erase material a client already received. Access checks govern ATLAS tools. Local processes may have their own file permissions.

## What managed setup changes

ATLAS adds one marked section to this folder's `.codex/config.toml`. It registers the [project MCP server](https://developers.openai.com/codex/mcp/) and five local command hooks for `SessionStart`, `UserPromptSubmit`, `PostToolUse`, `Stop` and `Interrupt`. Commands use the running ATLAS installation. PATH, global settings, hook trust, the Git index and shared ignore files stay unchanged.

- **Untracked configuration.** Setup checks the nearest containing checkout, including a parent checkout. If needed, it adds a path-specific rule in Git's local `info/exclude` and verifies that Git ignores the file. The rule covers the entire configuration, including preexisting local settings. Other files under `.codex` stay visible. Linked worktrees share the exclusion file. An overriding ignore rule can prevent protection. Setup stops if it cannot protect the file.
- **Tracked or staged configuration.** Setup skips the file. The folder remains connected. Review any entries from an earlier installation before committing. Disconnecting leaves tracked contents alone. Force-adding an ignored file can also expose local settings.
- **Reapply setup** repairs missing configuration or updates a moved installation. Review changed hooks in Codex. ATLAS preserves unrelated entries and refuses to overwrite edited managed sections, conflicting registrations or malformed configuration. Reapply after initializing Git separately. Desktop protects managed configurations before creating local Git history.
- **Credentials** stay outside the project. Each running host issues a separate managed credential per configured folder and replaces it on restart. Commands reference a local session file. For manual setup, clear the setup checkbox before connecting, save the token privately and follow **Codex Desktop → Manual setup and project token**. [Direct stdio](headless.md) works without an open host.

## Troubleshooting

- **No hook activity** — confirm the exact trusted folder, hook approvals and running ATLAS host. Reopen the project or restart Codex and start a fresh local thread.
- **Hint without a brief** — check the MCP working directory. The model can skip tools. See [host events](adapters.md) for supported edits and reminders.
- **Old source revision** — repeat the suggested check against the current files. Propose a correction if the evidence changes.
- **Old private library** — use [migration preview](migration.md) for v0.5 checkpoints. Reconnect only after reviewing the converted folder. Old grants do not move automatically.
