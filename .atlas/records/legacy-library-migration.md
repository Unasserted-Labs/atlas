---
{
  "schema": 1,
  "id": "legacy-library-migration",
  "kind": "procedure",
  "scope": "ATLAS Desktop",
  "title": "Convert a private v0.5 library without publishing its history",
  "evidence": "Owner required migration and parity before removal. 04bf339 introduced preview, cd97570 retired the writer and e14fd9b preserved translated pins. See 07221f3 docs/migration.md and docs/portability.md.",
  "origin": "review"
}
---

A v0.5 library could hold unpublished lessons, attachments and bindings outside the checkout. A clone can miss them. Close the old clients, back up the full private data directory and retain the old app for rollback. Preview the trusted bare expertise.git repository with the standalone Atlas migrate command. Review the preview locally before using --apply with a new private destination outside any checkout. This recovery command is only for private v0.5 libraries.

Check branch tips, parent order, conditions, linked corrections and specialist membership. Commit IDs change. Keep the private .git/atlas-migration.json translation map with the backup and recover attachments separately. Converted records are usable immediately, so keep the destination private. Recheck sharing rights across old revisions before publishing, even if the current tree looks clean.
