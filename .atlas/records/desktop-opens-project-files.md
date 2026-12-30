---
{
  "schema": 1,
  "id": "desktop-opens-project-files",
  "kind": "decision",
  "scope": "ATLAS Desktop",
  "title": "Open the same lessons a fresh assistant sees",
  "evidence": "5c09324 README.md described the former private default. tests/Atlas.Browser/folders.spec.ts exercises an external edit, stale review and history. tests/Atlas.Api.Tests/FolderOwnerTests.cs checks folder boundaries.",
  "origin": "review",
  "status": "proposed",
  "key": "desktop-default",
  "choice": "Open the Git-backed folder directly"
}
---

A private default can hide useful decisions from the next person or assistant who opens the folder. Read and review the working .atlas files directly and use their Git history. Keep only private shortcuts for these folders. Forgetting a shortcut must preserve the files. Keep legacy checkpoints and MCP grants accessible separately because silently publishing private notes or permissions into a shared folder would violate the owner's expectations.
