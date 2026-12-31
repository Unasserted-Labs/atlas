---
{
  "schema": 1,
  "id": "review-decision-changes",
  "kind": "procedure",
  "scope": "ATLAS maintenance",
  "title": "Capture the reason while it is available",
  "evidence": "Project 007 audit of 07221f3. 40cb329 created three approved lessons. b2bc7e3 and 75445f8 added two drafts. e14fd9b, f78a8bf and a05f11a kept editing those drafts. Compare .atlas/README.md with src/Atlas.Portable/Query.cs.",
  "origin": "review",
  "check": "Can a fresh reader explain the tradeoff and its exception, even when searching with the old wording?"
}
---

In Project 007 several independent changes accumulated in one Desktop draft. It referred to the old storage rule in prose under a different key. Validation passed and Consult still returned the old rule.

Ask which choice a successor could get wrong from the diff alone. Keep one lesson per independently changeable decision. Save the reason, alternative, exception and evidence together. Refine it in place. When reversing it, link the new choice with supersedes and retain the original scope, key, conditions and specialist memberships. Check a question using the old wording.
