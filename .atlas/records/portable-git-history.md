---
{
  "schema": 1,
  "id": "portable-git-history",
  "kind": "decision",
  "scope": "ATLAS portable stores",
  "title": "Use one Git history model for every subject",
  "evidence": "915b19e introduced portable stores. cc6a67f isolated adapters. a1b0883 restored Git at initialization. 07255b5 docs/portable.md documents the file-only path and the separate managed library.",
  "origin": "history",
  "status": "accepted",
  "key": "storage-contract",
  "choice": "One Git-backed folder readable as plain files"
}
---

A venue handbook needs a decision timeline just as much as a software project. When separating repository analysis, we briefly made Git history optional too. That lost the common way to trace a change of mind. Keep a single atlas init that reuses the containing Git history or starts one. Keep code analysis and test imports in optional adapters.

A fresh assistant with file access must be able to read and propose lessons in .atlas/ without installing a CLI, starting Desktop or choosing a model provider. Git is needed for initialization and historical queries. The managed Desktop library is separate today. Never assume it syncs with these files.
