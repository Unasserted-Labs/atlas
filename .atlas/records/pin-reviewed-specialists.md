---
{
  "schema": 1,
  "id": "pin-reviewed-specialists",
  "kind": "decision",
  "scope": "ATLAS sharing",
  "title": "Pin a reviewed specialist for offline use and update it deliberately",
  "evidence": "7d4b94e introduced composition. 04bf339 and cd97570 moved sharing to folders. See 07221f3 src/Atlas.Portable/Dependencies.cs and tests/Atlas.Api.Tests/UnifiedFolderTests.cs.",
  "origin": "review",
  "status": "accepted",
  "key": "specialist-distribution",
  "choice": "Local revision-pinned copies with explicit updates",
  "check": "Disconnect the source, consult the copy and verify that a stale digest cannot overwrite a newer pin."
}
---

A specialist groups related lessons. Link one lesson to several groups when they share a decision. A parent organizes topics. For another folder, review the publisher and redistribution rights, then pin a Git revision, optionally selecting one specialist. A readable, read-only copy under .atlas/dependencies travels with the consumer after commit and works with the publisher offline.

The publisher can change independently without silently changing advice. Review later revisions explicitly, guard the update with the previous digest and inspect the diff. A routine update retains the specialist selection. Copy only accepted and superseded records in that selection. A draft anywhere in the source that disputes a selected decision blocks the update. Leave the old copy intact until the publisher resolves it. Otherwise a consumer could inherit advice under review simply by narrowing the selection. Removing a dependency leaves earlier copies in Git history.
