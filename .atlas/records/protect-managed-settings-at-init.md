---
{
  "schema": 1,
  "id": "protect-managed-settings-at-init",
  "kind": "experience",
  "scope": "ATLAS Desktop initialization",
  "title": "Review private settings when creating a new Git history",
  "evidence": "484b850 established local Codex protection. The PR #38 review reproduced the later initialization gap. See 95e7140 tests/Atlas.Api.Tests/PortableOwnerTests.cs for the earlier behavior. See PR #40 and src/Atlas.Portable/GitHistory.Init.cs for the current protection.",
  "origin": "review",
  "status": "proposed",
  "key": "local-config-visibility",
  "choice": "Keep the initial commit limited to known metadata and warn about private files"
}
---

A folder can gain Git after Desktop has already installed local Codex settings. In that order, a new Git repository exposed .codex/config.toml to staging and the connection lost its protected status. A parent folder can expose a nested connection too.

ATLAS no longer creates or manages these settings. Leave existing configuration and ignore rules alone. Limit any initial commit to known store metadata and warn the owner to review untracked files before staging. A later broad Git add can still expose private files, including settings in nested folders.
