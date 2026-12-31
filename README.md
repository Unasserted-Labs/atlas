# ATLAS

ATLAS keeps decisions, procedures and the evidence behind them available to the next person or AI. A specialist can cover a business process, a design practice, a product or a codebase.

## Start with files and Git

ATLAS is a convention for keeping expertise in Markdown. A project’s ordinary Git commits are its timeline. An assistant with file access can read and propose changes without running Desktop, installing the CLI or connecting a service.

[Download Atlas-Starter.zip](https://github.com/Unasserted-Labs/atlas/releases/download/v0.6.0-beta.1/Atlas-Starter.zip) and extract it **outside** your project. It contains four files and no project records.

1. For a new store, copy the hidden `.atlas/` folder to the project root, including its `.gitignore`. If a store already exists, keep it and review any differences before copying files.
2. Add the [short discovery block](AGENTS.md) to your project’s existing agent instructions, such as `AGENTS.md`. Keep the rest of the file intact. This is how an assistant that reads those instructions finds the guide.
3. Use your existing Git repository. For a standalone folder with no containing repository, run `git init` once at the project root. Keep `.atlas/` an ordinary directory. Review and commit the files with your work.

To build the same starter from an ATLAS checkout, run this command at the repository root.

```sh
git archive --format=zip -o ../Atlas-Starter.zip HEAD -- AGENTS.md .atlas/README.md .atlas/atlas.json .atlas/.gitignore
```

Look at [an example decision](.atlas/records/conflicts-before-ranking.md). Follow changes with `git log -p -- .atlas/records/conflicts-before-ranking.md` or see the whole timeline with `git log -- .atlas`. Drafts remain ordinary edits until you commit them. ATLAS never needs an inner repository or a submodule.

**Optional tools** can save some typing. [Desktop](docs/desktop.md) can initialize a folder, review proposals and compare commits. The [CLI](docs/portable.md) offers `atlas init`, `atlas verify` and dependency maintenance. Both initializers reuse a containing checkout and create a metadata commit only when starting a new repository. In existing checkouts both leave staging and committing to you.

[ATLAS handoff study](scripts/project007/README.md) · [Blind FRAME handoffs](scripts/project006/README.md) · [Chronological FRAME replay](scripts/project005/README.md)

## Work with your AI

1. Ask your assistant to read `.atlas/README.md`, find relevant accepted guidance and check it against the current work. It can do that with ordinary file access, even with Desktop closed.
2. When a decision changes, ask for a proposal with the reason, evidence and limits. You can also choose **New proposal** in [Desktop](docs/desktop.md).
3. **Refresh** to see external changes. Check the evidence and choose **Review**. Acceptance updates the Markdown file. Commit it with Git to add it to **Timeline**. Select an earlier commit and **Compare to current** to see what changed.
4. Open another folder or use **Switch folder**. Forgetting a folder removes only its shortcut on this device.

## Install optional tools

[ATLAS v0.6.0-beta.1](https://github.com/Unasserted-Labs/atlas/releases/tag/v0.6.0-beta.1) includes Desktop and standalone browser builds for Windows and Linux x64, plus the optional CLI. See the [Desktop setup guide](docs/desktop.md) or [CLI installation instructions](docs/portable.md#install-the-cli).

## Share a specialist

Group lessons in **Specialists**. A lesson can belong to multiple groups. A linked correction keeps the original evidence discoverable. Use **Consult** to give ATLAS the facts that affect a recommendation. When two accepted choices disagree or a required fact is missing, check the warning before relying on either.

For another folder’s expertise, use **Pin dependency** or run these commands in a consumer folder after reviewing the publisher’s commit.

```sh
atlas dependency add frame ../reviewed-frame HEAD
atlas verify
atlas dependency list
```

The copy in `.atlas/dependencies/frame.md` travels with Git and works offline. Updates are explicit. See [the FRAME walkthrough](specialists/frame/README.md) for a real example. Only share material you have permission to redistribute.

## Upgrading a preview

The assistant works within its existing file permissions. There is no ATLAS agent service, MCP server, managed Codex setup or hook installation. Disable legacy integrations in the old client before switching. The new build leaves your existing settings and hooks alone. See [upgrade and backup](docs/portability.md#upgrade-older-installations).

Earlier preview users should [export local checkpoints](docs/checkpoint-export.md) before discarding a checkout. A normal clone omits those refs. Use [ordinary branches and worktrees](docs/worktrees.md) for parallel work.

## Upgrading from v0.5

Existing Markdown stores open directly. Use [the migration guide](docs/migration.md) for a private v0.5 library. Preview first, convert into a new private folder and review the migrated proposals. Originals are preserved.

Git history can retain earlier text. Keep credentials and private details out of shared records. Your assistant may send the context it reads to its provider.

## Evaluate

The [handoff benchmark](docs/benchmark.md) compares ATLAS with fresh coding sessions and maintained Markdown. The initial pilot is too small to establish time or token savings.

[Build from source](docs/desktop.md) · [Backup and sharing](docs/portability.md) · [License and Commons Clause](LICENSE)
