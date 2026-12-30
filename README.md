# ATLAS

ATLAS keeps decisions, procedures and the evidence behind them available to the next person or AI. A specialist can cover a business process, a design practice, a product or a codebase.

## Start with files and Git

ATLAS is a convention for keeping expertise in Markdown. A project’s ordinary Git commits are its timeline. An assistant with file access can read and propose changes without running Desktop, installing the CLI or connecting a service.

1. Create `.atlas/` at the root of the project. Copy the [guide](.atlas/README.md), [manifest](.atlas/atlas.json) and [ignore rules](.atlas/.gitignore) into it. Leave this project’s own records behind.
2. Add the [short discovery block](AGENTS.md) to your project’s existing agent instructions, such as `AGENTS.md` or `CLAUDE.md`. Keep the rest of the file intact. This is how an assistant that reads those instructions finds the guide.
3. Use your existing Git repository. For a standalone folder with no containing repository, run `git init` once at the project root. Keep `.atlas/` an ordinary directory. Review and commit the files with your work.

To prepare a clean starter from a checkout of this branch, run the following in ATLAS and extract the ZIP **outside** the destination project first. Merge existing agent instructions by hand.

```sh
git archive --format=zip -o ../Atlas-Starter.zip HEAD -- AGENTS.md .atlas/README.md .atlas/atlas.json .atlas/.gitignore
```

Look at [an example decision](.atlas/records/conflicts-before-ranking.md). Follow changes with `git log -p -- .atlas/records/conflicts-before-ranking.md` or see the whole timeline with `git log -- .atlas`. Drafts remain ordinary edits until you commit them. ATLAS never needs an inner repository or a submodule.

**Optional tools** can save some typing. [Desktop](docs/desktop.md) can initialize a folder, review proposals and compare commits. The [CLI](docs/portable.md) offers `atlas init`, `atlas verify`, dependency management and optional source checks. Both initializers reuse a containing checkout and create a metadata commit only when starting a new repository. Hooks and test imports are opt-in.

[Blind FRAME handoffs](scripts/project006/README.md) · [Chronological FRAME replay](scripts/project005/README.md)

## Work with your AI

1. Ask your assistant to read `.atlas/README.md`, find relevant accepted guidance and check it against the current work. It can do that with ordinary file access, even with Desktop closed.
2. When a decision changes, ask for a proposal with the reason, evidence and limits. You can also choose **New proposal** in [Desktop](docs/desktop.md).
3. **Refresh** to see external changes. Check the evidence and choose **Review**. Acceptance updates the Markdown file. Commit it with Git to add it to **Timeline**. Select an earlier commit and **Compare to current** to see what changed.
4. Open another folder or use **Switch folder**. Forgetting a folder removes only its shortcut on this device.

## Install optional tools

This branch is the **v0.6.0-preview.1 source**. [Build Desktop or the standalone host](docs/desktop.md#develop-from-source) or [build the CLI](docs/portable.md#build-the-cli). The [older releases](https://github.com/Unasserted-Labs/atlas/releases) predate this folder workflow.

## Share a specialist

Group lessons in **Specialists**. A lesson can belong to multiple groups. A linked correction keeps the original evidence discoverable. Use **Consult** to give ATLAS the facts that affect a recommendation. When two accepted choices disagree or a required fact is missing, check the warning before relying on either.

For another folder’s expertise, use **Pin dependency** or run these commands in a consumer folder after reviewing the publisher’s commit.

```sh
atlas dependency add frame ../reviewed-frame HEAD
atlas context --task "tray flyout" --fact platform=windows
atlas dependency list
```

The copy in `.atlas/dependencies/frame.md` travels with Git and works offline. Updates are explicit. See [the FRAME walkthrough](specialists/frame/README.md) for a real example. Only share material you have permission to redistribute.

## Optional agent tools

Use **Agent tools** for [Codex integration](docs/project-continuity.md) or [MCP](docs/headless.md) when you want a scoped connection. Grant proposal access explicitly. Saves edit the working files. They never stage files or advance a branch. Use [ordinary branches and worktrees](docs/worktrees.md) for parallel work. Disconnect revokes access. Forgetting a shortcut leaves the connection intact.

**Earlier v0.6 preview users** should [export local checkpoints](docs/checkpoint-export.md) from each original checkout before discarding it. The new tools leave old refs untouched and ignore them. A normal clone omits those refs. Reconnect tools explicitly after the upgrade. Reviewed dependencies replace private attachments.

## Upgrading from v0.5

Existing Markdown stores open directly. Use [the migration guide](docs/migration.md) for a private v0.5 library. Preview first, convert into a new private folder and review the migrated proposals. Originals are preserved. Grant access again only where intended.

Git history can retain earlier text. Keep credentials and private details out of shared records. Your assistant may send the context it reads to its provider.

## Evaluate

The [handoff benchmark](docs/benchmark.md) compares ATLAS with fresh coding sessions and maintained Markdown. The initial pilot is too small to establish time or token savings.

[Build from source](docs/desktop.md) · [Hook events](docs/adapters.md) · [License and Commons Clause](LICENSE)
