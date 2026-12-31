---
{
  "schema": 1,
  "id": "maintenance-cli",
  "kind": "decision",
  "scope": "ATLAS product",
  "title": "Keep the CLI optional and limited to maintenance",
  "evidence": "Owner CLI scope in PR #40. cc6a67f previously split adapters. a05f11a removed both adapter packages and the second CLI variant. See 07221f3 src/Atlas.Cli/Program.cs and tests/Atlas.Portable.Tests/cli_smoke.py.",
  "origin": "review",
  "status": "accepted",
  "key": "cli-scope",
  "choice": "Initialization, validation and dependency maintenance only"
}
---

One package helps with repetitive or error-prone operations. Use atlas init to create a starter, atlas verify to inspect a store, and atlas dependency to list, add, update or remove reviewed pins. The old source adapters and task commands are gone.

Never require the CLI for reading, proposing or reviewing a lesson. Files already support those actions, Git tracks the changes and Desktop offers an optional review interface. A successful verify does not establish that the advice is complete or current. The standalone browser package has separate one-time data recovery commands.
