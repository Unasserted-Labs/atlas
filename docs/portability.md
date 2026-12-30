# Back up and share a Git-backed ATLAS folder

The working `.atlas/` folder holds the lessons. Desktop, the portable CLI, a text editor and the default agent checkpoint branch use those files. A colleague with a copy can read the Markdown without a running service or a credential.

## Choose what to share

| Material | Where it lives | What a normal project clone receives |
| --- | --- | --- |
| Records and specialist definitions | `.atlas/records/*.md` and `.atlas/specialists/*.json` | The versions committed to the project, including any committed drafts |
| Pinned dependencies | `.atlas/dependencies/*.md` | The committed, read-only copies with their source commits and digests |
| Store metadata and instructions | `.atlas/atlas.json`, the store guide and ignore rules, and any project instruction files | Only tracked versions |
| Agent checkpoints and forks | Git references under `refs/atlas/` in the containing repository | Ordinary branch clones omit these local references |
| Connections, hook state, retry receipts, bookmarks and private attachments | Local ATLAS data | None. Each recipient configures access separately |

## Share the working folder

1. Review the files under `.atlas/` and any changes to `AGENTS.md` or `CLAUDE.md`. Check the contents of proposals and pinned copies, even if context withholds their advice. Git preserves prior versions. Exclude secrets, personal paths, transcripts, local reminders, credentials and machine-specific Codex settings.
2. Use `git status --short` and inspect new files as well as `git diff -- .atlas`. Commit the intended files with your normal Git workflow. Review corrections together with their source records, specialist memberships and evidence. An accepted status alone does not commit a file.
3. In a fresh clone, open the project or its `.atlas` directory in Desktop. **Timeline** shows ordinary Git commits affecting the store. **Records** shows the working files. Check a known question under **Consult** with the facts that should change its answer. Recheck linked evidence in the appropriate checkout.

To share only a reviewed specialist, publish a dedicated checkout or select a specialist when [pinning a dependency](attachments.md). A dependency carries readable material into the receiving project. Removing it later leaves any previously committed copy in history.

## Back up local work

**Agent tools → Checkpoints** records tool snapshots using local Git references. On the default checkpoint branch, reading externally changed files can create a new snapshot. Agent writes update the working files. Neither operation stages changes or advances the project's Git branch. A checkpoint fork can contain work that was never written to the folder.

For a private backup, stop writers, preserve the working files and the complete containing Git repository, including its Git metadata and local references. A linked worktree's `.git` file alone points elsewhere. Include the common repository and any separate working directories. Check `git for-each-ref refs/atlas/` and `git status --short` when verifying the backup. Back up the private ATLAS data directory separately if connection state or private attachments matter. Keep these backups private.

**Forget folder** removes a shortcut. Revoke access in **Agent tools → Project settings** to remove a connection and its private attachment copies. Neither action erases the working records or the Git history.

## Import a starting point

For an editable copy of the ordinary project history, clone the project with Git and open that clone. To seed a different folder from an ATLAS repository, choose a trusted destination without a store. In **Open folder**, choose **Start from an existing expertise repository** at the initialization prompt, or use [direct registration](headless.md) with `--from`.

Import prefers the donor's local ATLAS checkpoint branches when a main checkpoint exists. Otherwise it uses local Git branches. Choose a donor with a nonempty `main` and valid ATLAS snapshots on the branches being imported. Review the donor first. Import brings branch history into the destination's local checkpoint references and writes the main records, specialists and dependencies into `.atlas/`. It creates a new connection, leaves the source checkout unchanged and sets up no ongoing synchronization. Review the result before committing. Tokens, hook state and private attachments stay with the original connection.

For a private v0.5 library, follow the [migration preview and verification steps](migration.md) before connecting a new folder.
