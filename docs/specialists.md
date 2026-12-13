# Use ATLAS

Open Atlas at **http://127.0.0.1:5188/** in a [standalone build](standalone.md) or at **http://127.0.0.1:5173/** in development. No workspace setup is needed for Chat. The existing map, campaigns, approvals, imports and backups are under **Research workspaces** at `/research`.

## Try a conversation

Demo mode uses **simulated** research and shows sample context. Choose a [live provider](integrations.md) in Settings for generated answers and actual research. A live question can consume model allowance even when it does no web search.

1. Ask “Explain cellular automata.” Atlas discovers prior knowledge, answers and keeps a private session. No revision is created.
2. In a new chat, send “Research computational matter simulation.” Then “Research granular matter.” Then “Research cellular automata.” Each investigation may create a specialist with a pinned, relevant parent. A topic switch alone never establishes ancestry.
3. Send “Investigate GPU-based implementations more deeply.” This can extend the focused specialist. A repeated demo finding may produce no change. Check the revision links under the answer.
4. Select **Specialists**, choose an older revision and **Chat with v1**. Ask “Which approaches did we reject and why?” This independent chat defaults to **Ask only** and retains its original pin. **Prepare context** builds a copyable JSON brief for a task without spending model allowance.
5. To add a measurement, send “Remember these benchmark results” with the actual setup, revision, observations and limitations in the same message. On a pinned chat choose **Remember** explicitly. The report is attributed and unverified. Corrections append to the current version and keep the older basis visible.

**Automatic** recognizes direct requests including “Could you look into …?” and “Please investigate …” as research authorization. Ask a follow-up like “Research each of those approaches” after discussing specific options. Ambiguous references can fall back to discussion. Use **Ask only** for quoted commands, **Research & save** to authorize an investigation explicitly, and **Remember** for an original observation. The English intent rules can miss requests. Provider-backed research can suggest a subject and group distinct findings. Unsupported or repeated material may yield no new revision.

Use **Activity** to reopen a session and inspect routing, results, usage or cancellation. Stopping work cannot retract charges. Interrupted requests stay interrupted.

## Choose what can be learned

The top selector defaults to **Shared expertise**. Select a workspace to work within its project. Changing scope opens a separate chat. A project can use shared knowledge. Its own reports stay in the project. Review the selector before sharing private results. Projects use existing workspace IDs, so create a workspace in **Research workspaces** if you need a new scope.

**Settings → Data** shows the scope and project ID. Turn off learning there to disable new publications, including pending research. Routine project reporting is off by default. Enable it only for authorized project connections. You can revoke the setting or the individual grant. This does not erase reports already saved.

Use **Organize specialist** to rename, group, relate or archive the current identity. An archived identity leaves automatic discovery and remains visible for inspection. Restore it by clearing Archive. Select **Correct this record** on a revision to replace one record in new context. A second correction to the same stale version is rejected. The original remains readable. For a legacy composite import, a correction replaces the whole artifact. Inspect the revision details first.

## Bring existing simulation research

Use **Specialists → Import a topic**. Select the workspace and topic, then import once. For a workspace backup, restore it in **Research workspaces** first. This is an explicit copy into the installation-wide library. Review the material for secrets and sharing permissions. Identical imports reuse their revision. A matching normalized title across projects appends to the same history. One import includes the topic question, stored topic summary, local findings, local sources, original IDs and reported campaign experiment outcomes. It does not copy the subtree, generated summary cache, private discussions, workspace instructions, original attached documents, jobs or approval history. Consult the workspace for cross-topic links and the full record. No past specialist session is manufactured.

Try “Using our SorcerySandbox granular matter and cellular automata research, compare the chunk boundaries we considered for a sparse 3D solver. Which approaches did we reject, what evidence supports that, and what still needs a benchmark?” Pin the relevant revision for exact historical answers.

## Storage, privacy and recovery

- One local `specialists-v1` directory lives in the standalone data directory (development uses `Research:DataPath`). A lock prevents simultaneous servers using that library. Atomic manifest updates and hash-checked JSON files preserve earlier versions and separate them from turn records. The app uses no Git history for these records.
- Stop Atlas before copying or replacing the complete `specialists-v1` directory, including its manifest, snapshots, runs and artifacts. Preserve the whole data directory privately for disaster recovery, including any SQLite journal files. Keep provider credentials and protection keys private. The existing workspace backup format is unchanged and excludes the specialist library. **Settings → Data → Download knowledge as JSON** exports shared and selected project revisions, including evidence and provenance. It excludes transcripts and is for inspection and external use. Restore the original directory for a working library. JSON reimport is deferred.
- Sessions, execution receipts and revisions persist until the library is removed. There is no automatic expiration or per-record erasure in this version. Deleting a workspace or correcting a claim does not erase previously copied material. To discard the entire library, stop Atlas and remove only the `specialists-v1` directory. This also discards retry protection. Account separately for backups, exports, external agents and provider retention. Deleting a file does not guarantee physical erasure.
- Do not submit secrets. Credential-shaped input, outputs and signed URLs are screened before persistence. Pattern checks cannot recognize every secret. Storage is local plaintext and depends on OS account and disk security. Configured providers receive the selected excerpts, current prompt and recent turns. A local client with the same OS permissions can access local files. Atlas supplies no repository handle, shell or filesystem tool to provider calls.

## Limits of the experiment

One model request per authorized chat or investigation, no recursive delegation, up to 32 pending/running operations, the existing shared concurrency gate and a 1–300 second execution window (180 default, subject to shorter configured limits). Hosted web search can include multiple provider-side actions. The model is instructed to use at most six searches. There is no hard provider-side search or cost guarantee. Usage is shown per completed turn. Legacy campaign counters do not include specialist work.

The local index combines term overlap, aliases and a small concept vocabulary. It can miss synonyms and match unrelated work. Context examines up to 64 snapshots across four roots. It returns up to 12 whole records and pointers to omitted evidence. The default evidence allowance is 3,000 estimated tokens with a separate 12,000-character ceiling. Tasks, metadata and tool wrappers cost extra. The model receives recent complete turn pairs within a separate allowance of up to 4,000 estimated tokens. Large pairs can be skipped. The provider checks input limits separately. Large imports above 512,000 serialized characters are refused. Keep simulation fixtures in a separate data directory.

See the [architecture and rollback guide](expertise-v1-design.md) and [Codex and Claude Code setup](specialist-mcp.md).
