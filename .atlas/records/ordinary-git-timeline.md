---
{
  "schema": 1,
  "id": "ordinary-git-timeline",
  "kind": "decision",
  "scope": "ATLAS portable stores",
  "title": "Use ordinary commits and preserve old checkpoint forks",
  "evidence": "Owner request to preserve checkpoints and avoid nested Git histories. Compare e14fd9b and f78a8bf. See 07221f3 docs/checkpoint-export.md, docs/worktrees.md and tests/Atlas.Api.Tests/CheckpointExportTests.cs.",
  "origin": "review",
  "status": "accepted",
  "key": "history-writes",
  "choice": "Only normal Git commits advance the timeline",
  "check": "Test staged and unstaged work, a detached worktree and a read-only source. Check that the archive survives taking the source offline."
}
---

Private checkpoint refs once let ATLAS create Git objects during reads. A normal clone could leave decisions and experimental forks behind. Keep drafts in working files and commit chosen changes through the usual project workflow. In an existing checkout leave the index and HEAD alone. Use ordinary branches or worktrees for parallel experiments.

Before discarding an old v0.6 preview checkout, back up uncommitted work and inspect refs/atlas/ on each machine. If present, run the standalone Atlas export-checkpoints into a new private bare archive outside the project. Verify the mapped tips and ancestry independently and retain the originals. This is recovery, never a second active timeline.
