---
{
  "schema": 1,
  "id": "desktop-opens-project-files",
  "kind": "correction",
  "scope": "ATLAS portable stores",
  "title": "Desktop and assistants share one Markdown folder for any subject",
  "evidence": "Owner storage decision, Projects 005–007. a1b0883 restored Git at init. PRs #38–39 kept two stores. cd97570 retired the private writer. See 07221f3 docs/portable.md and tests/Atlas.Api.Tests/FolderOwnerTests.cs.",
  "origin": "history",
  "status": "accepted",
  "key": "storage-contract",
  "choice": "Desktop and file users share one Git-backed Markdown folder",
  "supersedes": "portable-git-history",
  "check": "Open a working folder in Desktop, edit a proposal externally and refresh. Confirm the same file changes without advancing HEAD."
}
---

In v0.6 the separate managed Desktop library is historical. A decision hidden in a private copy could disappear for the next contributor. Desktop opens the same working .atlas files an editor reads. A bookmark stores a path. If views disagree, check the selected folder, worktree, saved edits and review status, then refresh. There is no second live store to synchronize.

A venue handbook and a software project use the same format. Use the containing Git checkout when one exists. Otherwise start Git at the subject root, never inside .atlas. Plain Markdown with a small JSON header costs space but stays readable and editable across models without a runtime. Keep the reason and exception short. Code-specific analysis is outside the storage contract.
