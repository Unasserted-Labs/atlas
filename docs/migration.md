# Move a private v0.5 library into a Git-backed folder

Use the **standalone** v0.6 executable (`Atlas` or `Atlas.exe`) for this one-time local conversion. The optional portable CLI is a separate program. Existing Markdown stores need no conversion.

Close v0.5 and its clients first. Back up the entire private data directory, including `expertise/projects/bindings.json`, the project directories, receipts and attachments. Keep the v0.5 application available for rollback. A Git clone alone omits the private state.

## Preview and convert

Find the **expertise repository** path in v0.5 project settings or with the v0.5 `Atlas store` command. It normally ends in `expertise/projects/<project-id>/expertise.git`. Use a trusted **bare** repository. For linked worktrees use the shared repository once.

Choose a **new** directory with an existing private parent, outside ATLAS data, other stores and Git checkouts. Use absolute local paths without symbolic links or junctions. On Windows choose a parent whose permissions restrict access to your account.

```sh
Atlas migrate --from /private/backup/expertise/projects/PROJECT_ID/expertise.git --to /private/review
```

The default preview reads all reachable checkpoints and writes nothing. Inspect the JSON locally. It includes branch heads, checkpoint count and counts of proposals, replacements, shared lessons and conditional lessons at each tip. With the original directory layout and registry, `bindings` also lists selected branches, pins and attachment aliases, pins and store IDs. A standalone bare backup cannot report missing private settings. Keep this output private.

After checking the source and destination, repeat with `--apply`.

```sh
Atlas migrate --from /private/backup/expertise/projects/PROJECT_ID/expertise.git --to /private/review --apply
```

ATLAS builds the repository beside the destination, opens each migrated checkpoint with the folder reader and publishes the completed directory in one rename. Unsupported versions, broken relationships, suspicious credentials or local paths, invalid history and existing destinations stop conversion. Fix problems on a separate backup. Never rewrite the original to force an import. If a process is killed, a private temporary directory named `.atlas-migrate-…` may remain beside the destination.

## Verify the result

Open the new folder in Desktop. It starts on `main`. Check the branch tips and history with Git.

```sh
git -C /private/review branch
git -C /private/review log --all --graph --oneline
git -C /private/review status --short
```

Each reachable v0.5 checkpoint has a corresponding commit with the same parent order, summary and checkpoint time. Git IDs change. Use `pins` in `.git/atlas-migration.json` to translate an old checkpoint to a new commit. The report stays outside tracked files and does not travel with a clone. Back it up privately. On first connection, **Agent tools → Checkpoints** can also open the translated branches and pins through local Git references to these same commits. Choose a prior pin explicitly to resume it. No checkout, client or permission is redirected.

- One Markdown file keeps each lesson ID, full text, basis, limitations, checks, conditions, source references and correction links. The first line supplies a short title. A missing basis is marked explicitly. Evidence files remain at their original locations.
- Specialist IDs preserve sharing, renames and parent relationships. Structured decisions use scope `ATLAS` so choices for the same decision can still conflict across specialists. The private report keeps their original specialist names under `originalSpecialists`. The original decision, outcome and origin become `key`, `choice` and `sourceOrigin`.
- Each historical tree contains `.atlas/checkpoint.json` with the old summary, role, time and source Git metadata. Its source revision can differ from the expertise pin. This file describes the imported checkpoint and is not updated as you edit the new folder.
- **Active lessons become proposals.** Replaced lessons are superseded. Review the sources and conditions before accepting anything, then commit your reviews. Review old revisions too before sharing a repository. Git retains earlier wording.

## Recover attachments and reconnect

An attachment belongs to its old binding. Conversion leaves it in the backup. Prefer converting its publisher's full repository separately and translating the old pin with that publisher's map. If only a private shallow copy remains, use the binding ID, store ID and full 40-character lowercase attachment pin from the preview.

```sh
Atlas migrate --from /private/backup/expertise/projects/BINDING_ID/attachments/STORE_ID/expertise.git --to /private/rules --snapshot PIN
Atlas migrate --from /private/backup/expertise/projects/BINDING_ID/attachments/STORE_ID/expertise.git --to /private/rules --snapshot PIN --apply
```

This option requires the one-checkpoint shallow copy at exactly that pin. It creates a single root commit. Missing ancestors cannot be reconstructed. Review and commit the intended lessons in the converted publisher, then add a [dependency](portable.md) at the reviewed revision. Importing proposals alone leaves nothing approved for reuse.

Set up any optional connection to the new folder explicitly and issue fresh credentials. Old grants, tokens, connection settings, retry keys and hooks stay private in the old setup. Disable old clients you no longer need. Conversion does not revoke their existing access.

## Roll back

Stop clients using the new folder. Reopen the original data with v0.5, or restore your complete private backup and its matching application. Keep the new folder separately if it contains later edits. Changes made after conversion do not sync between the two copies.
