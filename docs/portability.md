# Back up and share a Git-backed ATLAS folder

A copy of `.atlas/` carries the current expertise. A Git clone carries the committed timeline too. Desktop, optional agent tools and ordinary editors read the same working files.

## Choose what to share

| Material | Where it lives | What a normal project clone receives |
| --- | --- | --- |
| Records and specialist definitions | `.atlas/records/*.md` and `.atlas/specialists/*.json` | The committed versions, including any committed drafts |
| Pinned dependencies | `.atlas/dependencies/*.md` | The committed read-only copies with their source commits and digests |
| Store metadata and instructions | `.atlas/atlas.json`, the store guide and ignore rules, and project instruction files | Tracked versions |
| Connections, hook state, retry receipts and bookmarks | Private local ATLAS data | Each recipient configures access separately |

## Share the working folder

1. Review `.atlas/` and any changes to `AGENTS.md` or `CLAUDE.md`. Check proposals and pinned copies even if context withholds their advice. Keep secrets, personal paths, transcripts, reminders and machine-specific Codex settings private.
2. Use `git status --short` to find new files alongside `git diff -- .atlas` and `git diff --cached -- .atlas`. Commit intended changes with your normal Git workflow. Review corrections together with their source records, specialist memberships and evidence. Saving or accepting a lesson leaves it in the working tree until you commit it.
3. In a fresh clone, inspect `.atlas/README.md` and check `git log -- .atlas`. In Desktop, **Timeline** shows commits and **Records** shows working files. Recheck linked evidence against this checkout.

To work on an independent copy, clone the project or [add a worktree](worktrees.md). To share one reviewed specialist, publish a dedicated checkout or [pin a dependency](portable.md#pin-a-dependency). Pinning copies readable material into the receiving project. Removing a dependency leaves previous commits in history.

## Back up local work

Preserve uncommitted files separately from Git history. Include the common repository when backing up linked worktrees. Protect the private ATLAS data directory separately if connection state matters. **Forget folder** removes a shortcut. **Agent tools → Project settings → Revoke access** removes a connection. Both actions leave records and Git history intact.

## Upgrade older installations

- Preserve any [local preview checkpoints](checkpoint-export.md) on the machine where they were created. Private v0.5 libraries have a separate [migration procedure](migration.md).
- Keep backups of old settings and private copies. Use the earlier build to remove any managed Codex setup before switching versions. New folder connections use `expertise/folder-connections` under the private ATLAS data directory. Reconnect trusted folders explicitly, review permissions again and update client credentials. Disable obsolete hooks and clients. Old access grants and private attachments stay with the previous installation.
