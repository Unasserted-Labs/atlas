---
{
  "schema": 1,
  "id": "review-decision-changes",
  "kind": "procedure",
  "scope": "ATLAS maintenance",
  "title": "Review the decision behind a change while its reason is available",
  "evidence": "Project 007 audit of 07221f3. 40cb329 created three approved lessons. b2bc7e3 and 75445f8 added two drafts. e14fd9b, f78a8bf and a05f11a kept editing those drafts. Compare .atlas/README.md with src/Atlas.Portable/Query.cs.",
  "origin": "review",
  "status": "proposed",
  "check": "Hand the files to a new reader. Can they explain the tradeoff, spot the exception and tell a proposal from approved guidance?"
}
---

The three-lesson limit applies to the first pass over an empty store. Revisit omitted high-impact choices as their topics recur. Several independent changes accumulated in one Desktop draft. It referred to the old storage rule in prose under a different key. Validation passed and Consult still returned the old rule.

At review, ask which choice a successor could get wrong from the diff alone. Save one shareable record for each choice that could change independently. Keep the reason, rejected option, exception and evidence together. For a reversal, set supersedes to the old ID, match its scope and key, and name the new choice. Test a question using the old wording. Withhold the advice pending review. A merged change alone does not approve a lesson.
