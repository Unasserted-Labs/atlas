# ATLAS V1 · version control for expertise

A person or coding agent owns a task. ATLAS supplies selected evidence, preserves meaningful deltas and can reconstruct a historical knowledge state. A model call, a conversation checkpoint and a publication are three distinct events.

## ADR 1 · extend the single-owner store

The #22 implementation has a useful SHA-256 object store, file lease, per-run JSON checkpoints and an atomic manifest. It currently packs all findings into a single artifact, publishes one head at a time and derives identity and ancestry from the prompt and previous turn. Keep the JSON store and extend its schemas additively. Each new curated record is an immutable artifact. A stable record identity can have successive versions linked by exact supersession edges. A contrary observation can link to another record without displacing it. Retain the evidence status, execution, origin, scope and applicable conditions. Research summaries remain session answers. Store only supported findings as interpretations. Imports and older composite artifacts retain their original representation and provenance.

Validate the whole bounded write set inside the existing writer lock. Resolve current heads again and check stale corrections and identity changes. Append independent additions to the latest head while retaining the starting inputs. Flush immutable objects, then replace one manifest containing every changed head and the complete publication receipt. Unpublished objects can remain after a crash. Rebuild lookup views from reachable objects. Recover completed publications from receipts. Never replay uncertain inference. Local filesystem and one server only.

A manifest catalog supplies present-day names, archives and conceptual relationships. Changing this view never rewrites historical names, previous versions, immutable parent references or record bodies. Archive excludes automatic discovery but preserves explicit historical access.

## ADR 2 · authority and scope

The shared domain is the original library. A project is an existing Atlas workspace ID. A project may read shared evidence and its own records. No other project contacts its private records. Only a host-authorized scope enters the router. Agent project scope is constrained by the current connection's default workspace, including direct pins, original artifact inspection, retries and outstanding work. The older preview catalog stays domain-only. Per-scope learning controls are checked on acceptance and again before writes. Read-only calls never spend. A project-specific contribution capability and a revocable policy allow routine unverified reports without control of campaigns or inference. General publication and model execution continue to require explicit authority.

## ADR 3 · route, retrieve, perform, curate

The router resolves natural requests and references using recent complete turns, a rebuildable term index, normalized concept aliases and caller pins. Keep unresolved references conversational. Prefer generalists and use only explicit pins or known conceptual affinities for inheritance. The context engine walks exact snapshot edges. It ranks individual records, excludes superseded versions at that point in history and emits whole evidence under a configurable estimated token allowance with progressive pointers. Recent conversation has a separate budget. No opaque provider state or transcript becomes canonical knowledge.

Use the existing provider boundary. Research can propose structured topics and classifications in the same paid invocation as the findings. A local curator restricts those proposals, checks evidence, drops empty work, groups changes and validates publication. A coding agent may do the reflection itself and send a structured lesson. No extra model call or recursive delegation. Model-backed consultation is explicit and isolated. Extraction stays free. Preserve the original six compact MCP names.

## ADR 4 · client integration

Use a project-scoped MCP configuration, short standing guidance and an optional local SessionStart hint. No hook reads transcripts, forwards prompts or promotes the last assistant response. The parent requests a bounded brief and passes it to a native worker when appropriate. An explicitly authorized structured contribution is the completion event. Avoid credential-bearing config in the checkout.

## Migration and rollback

Before upgrading, stop ATLAS and copy the entire data directory, including specialists-v1, SQLite files and credentials, to private backup storage. Old files are read as-is. No address rewrite, workspace migration, Git runtime or new database. The knowledge JSON export remains available for inspection. Never open an upgraded writable store with an older executable because it cannot enforce the new scopes or preserve manifest fields. For rollback stop the new app, save a separate private copy, restore the complete pre-upgrade backup and launch the previous binary. Newer work remains in the separate copy.

## Design inputs and access limits

Direct documentation URLs were blocked by the environment. Public upstream sources consulted include the [OpenAI memory and compaction cookbook](https://github.com/openai/openai-cookbook/blob/main/examples/agents_sdk/building_reliable_agents_memory_compaction.ipynb), [agents and session guides](https://github.com/openai/openai-agents-python/tree/main/docs), [structured output examples](https://github.com/openai/openai-python/tree/main/examples/responses), [Codex hook schemas for the installed release](https://github.com/openai/codex/tree/rust-v0.172.0-alpha.2/codex-rs/hooks/schema/generated), its project instruction loader and agent instructions, [Anthropic context cookbook](https://github.com/anthropics/claude-cookbooks/tree/main/tool_use/context_engineering), [Claude Code hook examples](https://github.com/anthropics/claude-code/tree/main/examples/hooks), [ACE reference implementation](https://github.com/ace-agent/ace) and [LangChain memory guide](https://github.com/langchain-ai/docs/blob/main/src/oss/concepts/memory.mdx). The key distinctions are run continuity versus durable learning, task-specific retrieval, structured incremental updates and independent host validation.
