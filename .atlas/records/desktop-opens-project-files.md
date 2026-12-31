---
{
  "schema": 1,
  "id": "desktop-opens-project-files",
  "kind": "decision",
  "scope": "ATLAS Desktop",
  "title": "People and assistants edit the same Git-backed folder",
  "evidence": "717c002 is the v0.5 baseline. cd97570 removes the private writer after comparison. PR #40 retires connections. See tests/Atlas.Api.Tests/UnifiedFolderTests.cs, tests/Atlas.Api.Tests/CheckpointExportTests.cs and docs/portable.md.",
  "origin": "review",
  "status": "proposed",
  "key": "desktop-default",
  "choice": "Open the Git-backed folder directly"
}
---

A private library hid decisions from the next contributor. In v0.6 the earlier separation described in portable-git-history applies only to old installations. Desktop opens the working files directly. Assistants can read the guide and propose Markdown edits using the file access they already have. No separate service or provider configuration is needed. The optional CLI initializes and validates stores and maintains dependency pins. Review proposals before relying on them.

Use ordinary Git commits as the only timeline. Private refs made reads write objects and left history behind on clone. Never stage work or create a second history on refresh. Preserve preview refs in place and offer export to a private archive. Convert v0.5 libraries only into a new private folder after preview. A prior grant for private notes is no authority to publish them.
