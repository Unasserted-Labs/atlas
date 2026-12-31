# ATLAS

ATLAS keeps the reasons behind a project's decisions in ordinary Markdown files. Any person or AI with access to the folder can learn from them and contribute. The project can be a codebase, a handbook, a research effort or any other subject.

## Start with files and Git

[Download Atlas-Starter.zip](https://github.com/Unasserted-Labs/atlas/releases/download/v0.6.0-beta.2/Atlas-Starter.zip) and extract it **outside your project**. No ATLAS installation is required.

1. For a new store, copy the hidden `.atlas/` folder to your project root, including its `.gitignore`. If the project already has a store, follow the [upgrade instructions](docs/portability.md#existing-folders) before switching.
2. Copy `AGENTS.md` or merge its [ATLAS section](AGENTS.md) into the project's existing instructions. An assistant that reads those instructions can find the knowledge and keep it current as it works. If your assistant uses another instruction file, put the same block there.
3. Use the existing Git checkout. For a standalone folder, run `git init` once at its root. Commit the files with your work. Git provides the timeline.

To build the same four-file starter from an ATLAS checkout, run this at the repository root.

```sh
git archive --format=zip -o ../Atlas-Starter.zip HEAD -- AGENTS.md .atlas/README.md .atlas/atlas.json .atlas/.gitignore
```

## Work with your AI

Give the assistant an ordinary task. When project edits are allowed, it can save a decision, its reason, the evidence and any exceptions directly in `.atlas/records/`. For example, a later assistant can learn [why ATLAS uses FRAME](.atlas/records/frame-desktop-host.md) even if the code only tells it which packages to install.

Refine a lesson in place. Link a changed decision to the one it replaces with `supersedes`. Questions and hypotheses are searchable, and stay out of **Consult** recommendations. Skip routine changes and keep private details out of tracked files.

Nothing watches conversations or commits. The working assistant has to follow the instructions and write the lesson. Saved changes are immediately available in that folder. Use `git status` to see new files, `git diff -- .atlas` for edits and `git log -p -- .atlas` for history.

## Install optional tools

[Desktop](docs/desktop.md) opens and edits the same files, organizes specialists and compares Git revisions. The [CLI](docs/portable.md) handles initialization, validation and dependency maintenance. Both reuse an existing checkout or initialize Git at the subject root. Neither is required to read or write lessons.

[ATLAS v0.6.0-beta.2](https://github.com/Unasserted-Labs/atlas/releases/tag/v0.6.0-beta.2) includes Desktop and standalone browser builds for Windows and Linux x64, plus the optional CLI. Use the starter and tools from the same release. **Upgrading from beta.1?** Earlier record headers with a `status` field need [updating](docs/portability.md#existing-folders).

## Share a specialist

Group lessons in **Specialists**. A lesson can belong to multiple groups. A linked correction keeps the original evidence discoverable. Use **Consult** to give ATLAS the facts that affect a recommendation. When two applicable choices disagree or a required fact is missing, check the warning before relying on either.

For another folder’s expertise, use **Pin dependency** or run these commands in a consumer folder after reviewing the publisher’s commit.

```sh
atlas dependency add frame ../reviewed-frame HEAD
atlas verify
atlas dependency list
```

The copy in `.atlas/dependencies/frame.md` travels with Git and works offline. Updates are explicit. See [the FRAME walkthrough](specialists/frame/README.md) for a real example. Only share material you have permission to redistribute.

## Existing projects

See [existing folders and private backups](docs/portability.md#existing-folders) and [parallel work with Git](docs/worktrees.md). The assistant works with its existing permissions. Git can retain earlier text and the assistant's provider may receive the context it reads.

## Evaluate

The [handoff benchmark](docs/benchmark.md) compares ATLAS with fresh coding sessions and maintained Markdown. The initial pilot is too small to establish time or token savings.

[ATLAS handoff study](scripts/project007/README.md) · [Blind FRAME handoffs](scripts/project006/README.md) · [Chronological FRAME replay](scripts/project005/README.md)

[Build from source](docs/desktop.md) · [Backup and sharing](docs/portability.md) · [License and Commons Clause](LICENSE)
