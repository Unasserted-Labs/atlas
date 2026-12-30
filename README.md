# ATLAS

ATLAS keeps decisions, procedures and the evidence behind them available to the next person or AI. A specialist can cover a business process, a design practice, a product or a codebase.

## Start with a folder

In [Desktop or the browser](#install), choose **Open folder** and select a trusted folder or its `.atlas` directory. If the store is missing, review the prompt and choose **Initialize .atlas**. From a terminal, [install the CLI](docs/portable.md#install-the-cli) and run `atlas init` in the folder instead.

ATLAS uses one Git-backed `.atlas/` store for every subject. It reuses the containing Git working tree. If there is none, it creates a local repository and makes an initial commit of store metadata. Existing branches, staged changes and unrelated files stay untouched.

By default, initialization adds a short pointer to `AGENTS.md` and an existing root `CLAUDE.md`. Use `--no-guide` to leave host files alone. Review and commit the guides with the store. A compatible assistant can then discover it on an ordinary task, investigate relevant history when empty and leave short proposals as decisions change. The working AI does this work. Initialization runs no model, captures no chats and grants no new permissions.

Use `atlas history` for the store timeline, `atlas history ID` for a single lesson or `atlas context --at REV` for a committed snapshot. People and AIs can read and edit the Markdown files directly without Desktop or the CLI. Review and commit lesson changes with Git.

For software work, `atlas git context` optionally checks linked source files. Hooks and TRX test imports are also opt-in. None of them is needed for the store's own history.

[Build the CLI and use adapters](docs/portable.md) · [Blind FRAME handoffs](scripts/project006/README.md) · [Chronological FRAME replay](scripts/project005/README.md)

This repository uses the same [guide](.atlas/README.md) and [records](.atlas/records) you get by following that workflow. Try `atlas context --task "search conflicts"` here, or simply open [the retrieval lesson](.atlas/records/conflicts-before-ranking.md).

## Work with your AI

1. Ask your assistant to read `.atlas/README.md`, find relevant accepted guidance and check it against the current work. It can do that with ordinary file access, even with Desktop closed.
2. When a decision changes, ask for a proposal with the reason, evidence and limits. You can also choose **New proposal** in [Desktop](docs/desktop.md).
3. **Refresh** to see external changes. Check the evidence and choose **Review**. Acceptance updates the Markdown file. Commit it with Git to add it to **Timeline**. Select an earlier commit and **Compare to current** to see what changed.
4. Open another folder or use **Switch folder**. Forgetting a folder removes only its shortcut on this device.

## Install

Download **v0.5.0-beta.1** for Windows or Linux. Both app packages include Git and the .NET runtime. Anyone who can read the files can use existing records without installing ATLAS.

| Package | Windows x64 | Linux x64 |
| --- | --- | --- |
| **Desktop** · includes folder picker | [Download ZIP](https://github.com/Unasserted-Labs/atlas/releases/download/v0.5.0-beta.1/AtlasDesktop-win-x64.zip) | [Download tar.gz](https://github.com/Unasserted-Labs/atlas/releases/download/v0.5.0-beta.1/AtlasDesktop-linux-x64.tar.gz) |
| **Standalone** · browser UI or direct MCP | [Download ZIP](https://github.com/Unasserted-Labs/atlas/releases/download/v0.5.0-beta.1/Atlas-win-x64.zip) | [Download tar.gz](https://github.com/Unasserted-Labs/atlas/releases/download/v0.5.0-beta.1/Atlas-linux-x64.tar.gz) |

[v0.5.0-beta.1 release notes](https://github.com/Unasserted-Labs/atlas/releases/tag/v0.5.0-beta.1) · [SHA-256 checksums](https://github.com/Unasserted-Labs/atlas/releases/download/v0.5.0-beta.1/SHA256SUMS.txt) · [All releases](https://github.com/Unasserted-Labs/atlas/releases)

Extract the whole archive and keep its files together.

- **Desktop** — Run `AtlasDesktop.exe` on Windows or `./AtlasDesktop-linux-x64/AtlasDesktop` on Linux. [Desktop requirements](docs/desktop.md) include WebView2 on Windows or GTK 3, WebKitGTK 4.1 and libnotify on Linux.
- **Standalone** — Run `Atlas.exe` on Windows or `./Atlas` on Linux to open the browser UI. Keep the `atlas-git` folder beside the executable.
- **Optional CLI** — [Download Atlas-CLI.zip](https://github.com/Unasserted-Labs/atlas/releases/download/v0.5.0-beta.1/Atlas-CLI.zip) and [install one tool](docs/portable.md#install-the-cli) with the .NET 10 SDK. Keep the tool path separate from the standalone launcher.

## Upgrading and private projects

Desktop now opens the files in your chosen folder. Existing private projects, attachments and Codex connections are available under **Legacy library**. Their checkpoints live in a separate private Git repository. They do not sync with the folder. ATLAS leaves private data and permissions in place. If you want to share a decision, review the evidence and copy only the intended information into a proposal.

- To use the private MCP tools, open **Legacy library** and follow the [Codex Desktop guide](docs/project-continuity.md) or use [direct MCP setup](docs/headless.md). Restart the client if you change the executable path.
- To consult [FRAME](specialists/frame/README.md) or another trusted snapshot in the library, [attach expertise](docs/attachments.md) and [consult with known facts](docs/project-mcp.md#consulting-multiple-stores).
- [Back up a private project](docs/portability.md) before removing it. **Remove project** deletes managed expertise. **Forget folder** only removes a bookmark.

Git history can retain earlier text. Keep credentials and private details out of shared records. Your assistant may send the context it reads to its provider.

## Evaluate

The [handoff benchmark](docs/benchmark.md) compares ATLAS with fresh coding sessions and maintained Markdown. The initial pilot is too small to establish time or token savings.

[Build from source](docs/desktop.md) · [Hook events](docs/adapters.md) · [License and Commons Clause](LICENSE)
