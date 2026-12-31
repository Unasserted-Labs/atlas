---
{
  "schema": 1,
  "id": "save-lessons-directly",
  "kind": "correction",
  "scope": "ATLAS Desktop",
  "title": "Save useful lessons during ordinary work",
  "evidence": "Owner decision after the 16-record backlog at c2907c3. See AGENTS.md, the record guide and the folder edit tests in tests/Atlas.Api.Tests/FolderOwnerTests.cs.",
  "origin": "conversation",
  "supersedes": "review-displayed-version",
  "key": "contribution-workflow",
  "choice": "Save once and make the lesson available immediately"
}
---

The working AI decides whether a shareable lesson would change a future choice. During authorized edits it writes or updates the file directly. The old approval queue made the owner revisit decisions already made and kept useful knowledge from the next worker. Requiring a second AI would recreate that dependency.

Desktop edits the same files. A stale edit must still stop before overwriting someone else's changes. Questions and hypotheses remain searchable without directing decisions. Ordinary Git commits preserve the timeline. Independent agents can test the product without becoming a step in using it.
