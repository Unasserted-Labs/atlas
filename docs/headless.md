# Direct stdio setup

This connection is optional. Use direct stdio when an MCP client can start a local process. The client launches the standalone ATLAS apphost, with no open Desktop window, HTTP listener or model provider required by ATLAS. Use [hosted setup](project-continuity.md) for Codex hooks or a live UI alongside MCP. For ordinary file access, open the project's [portable store](portable.md) directly.

## Register a project folder

Close any ATLAS host using the same data directory. In a private terminal, change to the trusted local project folder. Use the **full path** to the standalone executable or built Atlas.Api apphost. It has different commands from the portable `atlas` CLI, even on systems where their filenames differ only by case. Packaged builds include Git. For source builds, put Git on PATH.

```sh
/absolute/path/to/Atlas init --write
```

Omit `--write` for read-only access. Use `--data-dir /absolute/private/path` outside the project for separate test storage. The default data directory is shared with the UI. Use the same directory for all later commands on this connection.

- **Existing store.** Tools read the working `.atlas/` files, including uncommitted changes. Reading a file-only copy leaves it as supplied. Clone the project for full history.
- **No store yet.** Registration creates the private connection. The first substantive save creates `.atlas/` and uses the containing Git history or initializes a local repository. Direct setup leaves client configuration and instruction files alone.
- **Earlier previews.** [Preserve existing history and reconnect](portability.md#upgrade-older-installations). To consult another folder, [pin a dependency](portable.md#pin-a-dependency).

To revoke a grant later, use [Manage agent access](project-continuity.md#manage-access) in the UI with the same data directory. This works even for folders that have never been opened in Desktop.

The command prints a **private** JSON server definition. It includes the command, argument list, working directory and a token under `env.ATLAS_PROJECT_TOKEN`. Save the token securely when displayed. It remains usable until revoked or replaced. Keep it out of version control, logs and AI conversations. Configure the server only for the intended folder. A hard-coded working directory in global client settings can grant unrelated sessions access.

For Codex, set `ATLAS_PROJECT_TOKEN` in a dedicated client environment. Merge these entries into the trusted project's private configuration using the actual command, arguments and working directory from the output. This example assumes a packaged executable.

```toml
[mcp_servers.atlas_project]
command = "/absolute/path/to/Atlas"
args = ["--local-mcp", "--data-dir", "/absolute/private/path"]
cwd = "/absolute/path/to/project"
env_vars = ["ATLAS_PROJECT_TOKEN"]
```

## Check the handoff

1. Start a fresh thread. Call `atlas_context` with a task and check the returned `head`, `branch` and `writable`. Use the current working version in `head` as `expectedHead` for writes. `Atlas store` shows the connected folder and working version.
2. With proposal access, have the agent propose one verified observation with `atlas_contribute`. Confirm that a new file under `.atlas/records/` has status `proposed`. Use `atlas_inspect` to see the full evidence. Context withholds the proposal's recommendation.
3. Review it in **Records → Review** between sessions or use the portable CLI's `atlas inspect ID` followed by `atlas review ID accepted VERSION` if warranted. Start a new thread and check the [project tools](project-mcp.md) again. Review the Git diff and commit the intended files to share them.

## Access and concurrency

- Repeating `init` fails for an already registered folder. Run `Atlas rotate` from that folder to replace a lost manual token. Update the client with the new private configuration. Rotation invalidates the old manual token and preserves permissions and pauses.
- Multiple stdio sessions can remain open. Each tool call briefly claims the data directory, validates the grant and working directory, then releases the lease. A running UI or service holds that lease continuously. Close it before direct use or use its hosted MCP connection.
- Open the folder in Desktop with the same data directory to change access under **Agent tools → Project settings**. Read-only connections block agent writes. **Pause access** blocks tool access. These controls apply to ATLAS calls. A local process with independent file access can still read and edit the files.
