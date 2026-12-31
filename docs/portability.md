# Back up and share a Git-backed ATLAS folder

A copy of `.atlas/` carries the current expertise. A Git clone carries the committed timeline too. Desktop, assistants and ordinary editors read the same working files.

## Choose what to share

| Material | Where it lives | What a normal project clone receives |
| --- | --- | --- |
| Records and specialist definitions | `.atlas/records/*.md` and `.atlas/specialists/*.json` | The committed records, including open questions and hypotheses |
| Pinned dependencies | `.atlas/dependencies/*.md` | Read-only copies with their source commits, digests and any release constraints |
| Optional published copies | `.atlas/exports/TARGET/ALIAS.md` | Ready-to-copy files. They do not enter the publisher's own recommendations. |
| Store metadata and instructions | `.atlas/atlas.json`, the store guide and ignore rules, and project instruction files | Tracked versions |
| Folder bookmarks | Private local ATLAS data | Each recipient opens their own folder |

## Share the working folder

1. Review `.atlas/` and any changes to `AGENTS.md`. Check all records and pinned copies, even those omitted from recommendations. Keep secrets, personal paths, transcripts, logs and machine-specific settings private.
2. Use `git status --short` to find new files alongside `git diff -- .atlas` and `git diff --cached -- .atlas`. Commit intended changes with your normal Git workflow. Review corrections together with their source records, specialist memberships and evidence. Saving a lesson leaves it in the working tree until you commit it.
3. In a fresh clone, inspect `.atlas/README.md` and check `git log -- .atlas`. In Desktop, **Timeline** shows commits and **Records** shows working files. Recheck linked evidence against this checkout.

To work on an independent copy, clone the project or [add a worktree](worktrees.md). To share one reviewed specialist, publish a dedicated checkout or [pin a dependency](portable.md#pin-a-dependency). Pinning copies readable material into the receiving project. Removing a dependency leaves previous commits in history.

## Back up local work

Preserve uncommitted files separately from Git history. Include the common repository when backing up linked worktrees. **Forget folder** removes a local shortcut and leaves every working file and commit in place.

## Existing folders

Release-specific specialists and pins require the current reader. The beta.2 tools reject the extra fields. You can always read the files directly. To upgrade without installing anything, bring forward the current guide and merge the ATLAS block in `AGENTS.md`. Keep local records and customized instructions.

The direct-save format has no `status` field. Tools reject earlier headers that contain it. Git retains the original text, including old decisions. Use `git show REV:.atlas/records/ID.md` to read files from those revisions.

When switching from a preview, keep a backup. Bring forward only material you intend to use. Remove the old field on retained lessons, check correction links and keep unanswered questions labeled as questions. Recreate pinned copies from a current publisher revision. Replace the starter instructions while preserving your own text. `atlas init` can refresh an unchanged discovery block and guide. It never rewrites your records.

## Upgrade older installations

1. Back up private data and uncommitted work. Use your earlier build to remove any ATLAS-managed Codex setup. Check old client settings, project configuration and manually installed hooks. Remove only entries you recognize as belonging to ATLAS. Stop earlier services.
2. Preserve [preview checkpoints](checkpoint-export.md) from each original checkout. For a private v0.5 library, [preview conversion](migration.md) before publishing a new private copy.
3. Open the folder directly. Current tools leave legacy credentials, local settings and existing hooks untouched. Check local and nested configuration files before staging, particularly when creating Git history in an existing directory. Use explicit paths and inspect `git diff --cached` before committing.
