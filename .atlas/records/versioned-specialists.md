---
{
  "schema": 1,
  "id": "versioned-specialists",
  "kind": "correction",
  "scope": "ATLAS sharing",
  "title": "Match shared expertise to the consumer's actual release",
  "evidence": "Project 008. FRAME 227ab53 uses PhotinoX, 05ca105 uses the native host, and db54167 publishes expertise for both. See scripts/project008, src/Atlas.Portable/Dependencies.cs and tests/Atlas.Portable.Tests/QueryTests.cs.",
  "origin": "test",
  "key": "specialist-distribution",
  "choice": "Source-aware copies with exact targets, maintained during relevant work",
  "supersedes": "pin-reviewed-specialists",
  "check": "Try a different edition offline. Keep local lessons available and withhold the incompatible copy."
}
---

A new lesson can correct advice for an old release. Track the publisher's
knowledge commit independently of the edition in use. In Project 008 a whole
current FRAME copy passed structural checks but recommended an unavailable
backend for DISPATCH. Select the smallest compatible published specialist.

During authorized dependency work the assistant can discover or refresh a
matching copy directly. Keep normal Git history and the digest check. A source
label cannot establish trust. Avoid network polling, transitive imports and
local edits to shared text. Only publish material intended for recipients.

Keep the core independent of package managers. Verify the actual edition from
the project and supply it if it differs from the pin. Unversioned local sharing
still works when the source publishes no versioned specialists.
