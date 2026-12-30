---
{
  "schema": 1,
  "id": "protect-managed-settings-at-init",
  "kind": "experience",
  "scope": "ATLAS Desktop initialization",
  "title": "Keep local Codex settings private when Desktop creates Git history",
  "evidence": "484b850 established local Codex protection. The PR #38 review reproduced the later initialization gap. See 95e7140 tests/Atlas.Api.Tests/PortableOwnerTests.cs and scripts/smoke-desktop.py for nested projects, conflicting rules and a live connection.",
  "origin": "review",
  "status": "proposed",
  "key": "local-config-visibility",
  "choice": "Verify local exclusions before publishing Git metadata"
}
---

A folder can gain Git after Desktop has already installed local Codex settings. In that order, a new Git repository exposed .codex/config.toml to staging and the connection lost its protected status. A parent folder can expose a nested connection too.

Before publishing a new Git directory from Desktop, install and verify the local exclusions for managed projects it will cover. If an ignore rule overrides protection, leave the folder without a new repository and explain the conflict. Test both orders of setup. Other tools that create Git separately still require a protection check.
