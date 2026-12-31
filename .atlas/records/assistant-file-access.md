---
{
  "schema": 1,
  "id": "assistant-file-access",
  "kind": "decision",
  "scope": "ATLAS product",
  "title": "Why MCP, Codex setup, agent connections and hooks were removed",
  "evidence": "Owner simplification request in PR #40. d7a5b7d introduced headless tools, 4153d7b installed callbacks and 484b850 protected settings. a05f11a removed the listener and integrations. See 07221f3 AGENTS.md and README.md.",
  "origin": "review",
  "status": "proposed",
  "key": "assistant-access",
  "choice": "Use the existing file permissions of the working assistant"
}
---

Earlier builds supplied MCP tools, per-project credentials and Codex hooks. That required client-specific setup, extra permissions and another way to edit the same knowledge. A fresh assistant with file access should inherit expertise even on a machine where ATLAS has never run.

Point the assistant at .atlas/README.md through its normal instructions. If it ignores AGENTS.md, supply the pointer explicitly. The working assistant must deliberately save shareable reasoning as a proposal during authorized work. Nothing monitors conversations, commits or tests. A decision left only in chat stays there. Treat installed settings from old clients as a separate upgrade concern.
