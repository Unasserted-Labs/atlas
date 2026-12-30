---
{
  "schema": 1,
  "id": "desktop-opens-project-files",
  "kind": "decision",
  "scope": "ATLAS Desktop",
  "title": "Use the same Git-backed folder for people and agents",
  "evidence": "717c002 is the v0.5 baseline. cd97570 removes the private writer after comparison. See tests/Atlas.Api.Tests/UnifiedFolderTests.cs, tests/Atlas.Api.Tests/MigrationTests.cs and docs/migration.md.",
  "origin": "review",
  "status": "proposed",
  "key": "desktop-default",
  "choice": "Open the Git-backed folder directly"
}
---

A private default can hide a decision from the next person or assistant. Desktop, the CLI and optional agent tools should read the same working .atlas files. Keep local checkpoint pins in the folder’s Git database without changing the user's branch or index. Review agent proposals in the folder before relying on them. Forgetting a shortcut preserves files and does not revoke a separate tool connection.

Earlier Desktop builds kept a second writable library for MCP. Retire it only after checking migration and feature parity. Preview conversion into a new private folder. A prior grant for private notes is no authority to publish them or edit a shared folder. Require fresh authorization and leave the original intact.
