---
{
  "schema": 1,
  "id": "review-displayed-version",
  "kind": "experience",
  "scope": "ATLAS Desktop",
  "title": "Why the old Desktop checked the displayed version",
  "evidence": "Project 007 independent handoff exposed missing review guidance. See 07221f3 docs/desktop.md, src/Atlas.Portable/Contributions.cs, src/Atlas.Portable/Store.cs and tests/Atlas.Api.Tests/FolderOwnerTests.cs.",
  "origin": "review"
}
---

Before direct saving, Desktop attached a review to the exact version on screen. An editor could change the file without advancing Git. That made a commit ID alone insufficient to protect an edit. See the replacement in save-lessons-directly.
