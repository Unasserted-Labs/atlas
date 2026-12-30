---
{
  "schema": 1,
  "id": "conflicts-before-ranking",
  "kind": "experience",
  "scope": "ATLAS retrieval",
  "title": "Check competing decisions before trimming search results",
  "evidence": "PR #27 discussion 4934968030 and ab24480 tests/Atlas.Api.Tests/ProjectTreeTests.cs document the original regression. At 07255b5 see tests/Atlas.Portable.Tests/QueryTests.cs and src/Atlas.Portable/Query.cs for the current behavior.",
  "origin": "history",
  "status": "accepted",
  "key": "conflict-detection",
  "choice": "Check scoped alternatives beyond the ranked matches"
}
---

A real recall bug hid a laptop exception. The test asked about atmospheric scattering. The linked correction only said “Disable it for laptops.” A keyword search found the default and missed the exception. The older recall engine expanded the links and warned when the opposing evidence did not fit.

When optimizing search, check for competing choices across the relevant scope and decision key before limiting the answer. In portable stores, a proposed reversal must flag the accepted advice for review even when the query only matches the old wording. Keep unrelated scopes independent. Test with disjoint wording and a tight context budget.
