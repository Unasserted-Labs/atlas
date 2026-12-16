# Bring an existing journal into project knowledge

A previous installation may have two kinds of data. The project journal contains prompts, answers and user-edited groups. The separate research library holds specialist snapshots under its existing grants. Project import applies only to the selected checkout's journal. It grants no access to the research library.

## Before updating

1. Close ATLAS and save a private copy of the entire data directory and the Codex configuration for the checkout. The usual directory is `%LOCALAPPDATA%\ATLAS\specialists-v2` on Windows or `~/.local/share/ATLAS/specialists-v2` on Linux. Include any custom data location instead if configured. Keep the backup and its secrets outside Git.
2. Start the new build and check the project root and knowledge branch. Decide whether to keep capturing raw prompts and final answers. Checkpointing works with text capture turned off.
3. Review the journal groups. Name and curate groups you want to keep. Hide groups that should remain private. Review names and aliases as carefully as document content because these labels become readable under the knowledge branch's permissions.

## What the import does

Preview the import before confirming it. ATLAS counts candidate groups, skips inferred and hidden groups, and lists duplicate names or collisions with existing specialists. Unavailable references include missing or quarantined turns in saved associations. Review conflicts in the journal and rename groups where needed.

One confirmation adds eligible groups to a single baseline checkpoint. Each specialist gets its name, aliases and references to its included sources. A group can span multiple document records. Corrections and contradictions link the original IDs when both are selected in the same group. Excluded turns stay out of the import. The private journal retains the original membership rules, text and full link graph.

A source such as `journal:<binding-id>:<turn-id>` identifies a private turn. The ID alone gives no permission to fetch it. The import does not attach prompt or answer text or convert conversations into accepted decisions. Review any conclusions before saving them separately. The checkpoint's timestamp and Git state describe the import, not events in the old journal.

Repeating an import of unchanged groups creates no duplicate records. If the branch moves or the previewed selections change, refresh the preview. Imports are snapshots. Editing a legacy group leaves earlier knowledge intact. A changed group with an existing destination name requires review.

## Verification and rollback

- Compare the imported specialist names, aliases and source IDs against the journal. Check the previous knowledge revision to confirm the imported records appear only from the baseline onward. Repeat the preview and verify that unchanged groups are skipped.
- Export Markdown for the selected revision to inspect its records and provenance. It includes superseded records labeled as such. This is a readable view. A complete restore requires the private data directory.
- **Clear journal** removes captured turns, labels, links and pending recall receipts for this checkout. Saved checkpoints, deliberately copied excerpts, hook delivery metadata and other checkouts remain. Old references can become unavailable. Turn off text capture first to prevent future collection.
- To roll back, close the new version. Preserve the updated directory separately if you need its new work. Restore the complete pre-update copy and matching Codex configuration before starting the former build. Check the old grant and timeline. Rotate credentials that may have been exposed during handling.
