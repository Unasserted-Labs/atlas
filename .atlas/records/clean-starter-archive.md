---
{
  "schema": 1,
  "id": "clean-starter-archive",
  "kind": "procedure",
  "scope": "ATLAS distribution",
  "title": "Ship the starter without the publisher’s expertise",
  "evidence": "v0.6.0-beta.1 release review, scripts/release-beta.sh and README.md. A local trial with a tracked sample record produced only the four intended files.",
  "origin": "review",
  "status": "accepted",
  "check": "List the non-directory ZIP entries and compare each with its Git blob at the release tag. Try setup in a project with existing agent instructions."
}
---

This repository uses its own store. Archiving all of .atlas would give a new project our decisions and drafts, including guidance that could conflict with its own. Build Atlas-Starter.zip from an explicit list of AGENTS.md, .atlas/README.md, .atlas/atlas.json and .atlas/.gitignore. Distribute a specialist separately when sharing actual expertise.

Extract outside the destination. Merge the discovery section with existing instructions and preserve any existing store. Verify that hidden files survived extraction.
