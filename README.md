# ATLAS

ATLAS keeps decisions, procedures and the evidence behind them available to the next person or AI. A specialist can cover a business process, a design practice, a product or a codebase.

## Start with a portable expertise store

Build the [portable CLI](docs/portable.md#build-the-cli) and run `atlas init` in a trusted folder. ATLAS uses one Git-backed `.atlas/` store for every subject. It reuses the containing Git working tree. If there is none, it creates a local repository and makes an initial commit of store metadata. Existing branches, staged changes and unrelated files stay untouched.

By default, initialization adds a short pointer to `AGENTS.md` and an existing root `CLAUDE.md`. Use `--no-guide` to leave host files alone. Review and commit the guides with the store. A compatible assistant can then discover it on an ordinary task, investigate relevant history when empty and leave short proposals as decisions change. The working AI does this work. Initialization runs no model, captures no chats and grants no new permissions.

Use `atlas history` for the store timeline, `atlas history ID` for a single lesson or `atlas context --at REV` for a committed snapshot. People and AIs can read and edit the Markdown files directly without Desktop or the CLI. Review and commit lesson changes with Git.

For software work, `atlas git context` optionally checks linked source files. Hooks and TRX test imports are also opt-in. None of them is needed for the store's own history.

[Build the CLI and use adapters](docs/portable.md) · [Blind FRAME handoffs](scripts/project006/README.md) · [Chronological FRAME replay](scripts/project005/README.md)

This repository uses the same [guide](.atlas/README.md) and [records](.atlas/records) you get by following that workflow. Try `atlas context --task "search conflicts"` here, or simply open [the retrieval lesson](.atlas/records/conflicts-before-ranking.md).

## Use Desktop from source

[ATLAS Desktop](docs/desktop.md) uses FRAME on Windows and Linux. Close the workspace to release the WebViews and keep the tray available for Codex. Choose **Quit ATLAS** to stop the host. Without a working tray the last close exits.

In **Project settings → Open portable expertise**, initialize the folder, search its Markdown and propose a decision. The managed library remains separate. Its Explorer, Graph, Timeline and Compare views work on private checkpoints. The portable files and private checkpoints do not sync. Keep the standalone launcher in its own folder and use its full path for [direct MCP setup](docs/headless.md).

### Consult reusable specialists

Build from source to use **Project settings → Attach expertise**. Pin [FRAME](specialists/frame/README.md) or another trusted ATLAS snapshot to the current project. Keep your own notes writable, consult multiple specialists together and change or remove a pin independently. The published beta packages below predate these changes.

[Manage attachments](docs/attachments.md) · [Consult with known facts](docs/project-mcp.md#consulting-multiple-stores) · [FRAME comparison and limitations](docs/frame-benchmark.md)

## Install

These downloads are the **v0.4.0-beta.1** release. They predate the portable CLI, FRAME host, new workspace and attachments. For the current Desktop build use the [packaging workflow](https://github.com/Unasserted-Labs/atlas/actions/workflows/standalone.yml) or [build from source](docs/desktop.md).

| Package | Windows x64 | Linux x64 |
| --- | --- | --- |
| **Desktop** · includes folder picker | [Download ZIP](https://github.com/Unasserted-Labs/atlas/releases/download/v0.4.0-beta.1/AtlasDesktop-win-x64.zip) | [Download tar.gz](https://github.com/Unasserted-Labs/atlas/releases/download/v0.4.0-beta.1/AtlasDesktop-linux-x64.tar.gz) |
| **Standalone** · browser UI or direct MCP | [Download ZIP](https://github.com/Unasserted-Labs/atlas/releases/download/v0.4.0-beta.1/Atlas-win-x64.zip) | [Download tar.gz](https://github.com/Unasserted-Labs/atlas/releases/download/v0.4.0-beta.1/Atlas-linux-x64.tar.gz) |

[v0.4.0-beta.1 release notes](https://github.com/Unasserted-Labs/atlas/releases/tag/v0.4.0-beta.1) · [SHA-256 checksums](https://github.com/Unasserted-Labs/atlas/releases/download/v0.4.0-beta.1/SHA256SUMS.txt) · [All releases](https://github.com/Unasserted-Labs/atlas/releases)

Extract **one** package and keep its files together. Both include Git and the .NET runtime. Your project can be any trusted local folder, including one without a Git repository.

- **Desktop** — Run `AtlasDesktop.exe` on Windows or `./AtlasDesktop-linux-x64/AtlasDesktop` on Linux.
- **Standalone** — Run `Atlas.exe` on Windows or `./Atlas` on Linux to open the browser UI. Keep the `atlas-git` folder beside the executable.

## Connect Codex to the managed library

1. In ATLAS, choose **Add project**. Use **Browse** on desktop or paste the full folder path in the browser.
2. Leave **Set up Codex Desktop** checked. Enable **Let Codex save expertise checkpoints** to save lessons, or leave it off for read-only access. Choose **Connect project**.
3. Keep ATLAS running. Open that same folder in Codex, confirm you trust the project and review the ATLAS hooks before enabling them. Start a new local thread.
4. In ATLAS, open **Codex Desktop → Copy test prompt**. Send it in Codex, then click **Reload** in ATLAS. A new **Brief requested** timestamp confirms that Codex fetched project context. An empty result is normal for a new project.

Setup adds a project Model Context Protocol (MCP) server and hooks to `.codex/config.toml`. ATLAS skips tracked or staged configurations. If setup stops there, see [configuration and troubleshooting](docs/project-continuity.md). For Codex CLI or another client that should launch ATLAS on demand, use [direct MCP setup](docs/headless.md) instead.

### Try a handoff between sessions

In a project with tests, enable saving and try this prompt.

> Find the command for running one focused test in this project. Verify it against the repository and run it. If it works, use atlas_contribute to save the command, its working directory, and the evidence. Leave source files unchanged.

Check **Timeline** (**History** in the beta) for the saved lesson. Open a fresh thread in the same folder and try this prompt.

> Use atlas_context to find the focused test command. Check it against the current files and tell me when to use it.

Search uses keywords. If a lesson is missing, try an exact command, filename or symbol from the original session. [See all five MCP tools](docs/project-mcp.md).

## What travels with a clone

**Portable folders** travel with the containing project once you commit the files. A copy carries the current lessons. A full Git clone carries the earlier versions too.

**Managed libraries** use a separate local Git repository. Each checkpoint records a version of the lessons. A copy includes their history and evidence references. Source files, credentials and access permissions stay separate. Recheck older findings against the current code.

**Back up before removing a project.** Removal deletes its managed expertise and leaves the project’s portable files in place. Corrections preserve earlier text in history, so keep secrets out of lessons and review the history before sharing. Codex may send retrieved context to your model provider.

[Back up or import expertise](docs/portability.md) · [Try a separate worktree](docs/worktrees.md)

## Upgrading from earlier previews

This beta starts a fresh expertise store. Earlier libraries, journals and credentials remain on disk without automatic migration. Reconnect each folder, restart MCP clients and update instructions that reference older tools.

## Evaluate

The [handoff benchmark](docs/benchmark.md) compares ATLAS with fresh coding sessions and maintained Markdown. The initial pilot is too small to establish time or token savings.

[Build from source](docs/desktop.md) · [Hook events](docs/adapters.md) · [License and Commons Clause](LICENSE)
