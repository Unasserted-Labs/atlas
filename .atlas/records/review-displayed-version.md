---
{
  "schema": 1,
  "id": "review-displayed-version",
  "kind": "experience",
  "scope": "ATLAS Desktop",
  "title": "Approval belongs to the version a person read",
  "evidence": "Project 007 independent handoff exposed missing review guidance. See 07221f3 docs/desktop.md, src/Atlas.Portable/Contributions.cs, src/Atlas.Portable/Store.cs and tests/Atlas.Api.Tests/FolderOwnerTests.cs.",
  "origin": "review",
  "status": "accepted",
  "check": "Edit one of two open proposals externally. The edited version needs fresh review while the unchanged one can still be reviewed. Check the timeline before and after commit."
}
---

An editor or assistant can change a lesson in the working folder without changing the latest Git commit. An edit to an exception or limitation can reverse the meaning of an otherwise identical recommendation. Accepting the latest text automatically would transfer approval to something the reviewer never saw.

Compare each displayed record version when saving a review. On a mismatch, stop that review and show the current record for a new decision. Leave independent reviews available. Successful reviews update the working files. They appear on Timeline when committed through the ordinary Git workflow.
