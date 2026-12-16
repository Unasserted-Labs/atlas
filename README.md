# ATLAS

ATLAS keeps a local library of expertise that people and coding agents can use across tasks. Ask in **Chat**, open **Specialists** to revisit a decision, and use **Activity** to see what ran and what changed. **Settings** controls providers, agent access and learning.

- A **specialist** is a durable identity for a subject or project, such as ATLAS itself.
- A **snapshot** pins the exact knowledge records and inherited revisions available at that point.
- A **session** is an independent conversation or task using that context. Asking a question leaves the source snapshots unchanged.

## Carry a decision into a fresh Codex chat

Open **Projects** to opt a local Git checkout into [project continuity](docs/project-continuity.md). After a one-time hook and MCP setup, ATLAS saves supported Codex prompts and final answers in a private project timeline. A related prompt in another session can retrieve excerpts with source IDs. The timeline distinguishes selected evidence from a recorded fetch. A knowledge tree forms automatically across sessions. Inspect a specialist, add project aliases or link a correction. Packaged builds include [local embeddings](docs/local-embeddings.md). Discovery and matching require no paid inference. Codex still uses context and may spend a tool turn.

Capture starts off. Project tokens and timelines are separate from specialist access, learning and knowledge exports. Existing chat, research and the six specialist tools continue to work.

## Install

Download a build from a successful [Standalone executable run](../../actions/workflows/standalone.yml). Choose one package for your OS. Extract the GitHub artifact first.

| Package | Launch |
| --- | --- |
| `AtlasDesktop-win-x64` | Keep the extracted folder together and run `AtlasDesktop.exe`. |
| `AtlasDesktop-linux-x64` | Run `tar -xzf AtlasDesktop-linux-x64.tar.gz` and then `./AtlasDesktop-linux-x64/AtlasDesktop`. |
| `Atlas-win-x64` or `Atlas-linux-x64` | Run `Atlas.exe` or `chmod +x Atlas && ./Atlas`. This opens the same UI in your browser at http://127.0.0.1:5188. |

The desktop package includes Electron and the self-contained .NET service. The standalone package is one executable. Neither needs a database server, Git, Node, or an installed .NET SDK. See [desktop and build instructions](docs/desktop.md) for dependencies and configuration.

**Existing installations.** ATLAS reopens the same `specialists-v2` library created by the consolidated app (PR #24). Close the earlier build before launching a newer one. No migration is needed. A first installation starts empty. Existing Research Atlas files stay where they are. There is no automatic migration or old workspace interface. Keep the previous application and backups if you need to open older data. Reconnect providers and agents in Settings.

## Try the lifecycle

1. In **Specialists → Add knowledge**, enter `ATLAS` and a lesson such as “A correction should preserve the original record for historical sessions.” Add the source or test conditions and save.
2. In a new chat ask “What have we learned about ATLAS?” Local demo mode retrieves saved evidence and makes no provider calls.
3. Open the specialist and choose **Correct this record**. Save a more precise lesson. Use the revision selector to return to v1 and choose **Chat with v1**. The old chat sees the original lesson. The current specialist keeps the correction.
4. Use **Prepare context** for a bounded brief or [connect a coding agent](docs/specialist-mcp.md) for automatic discovery. To build on another specialist, select an optional pinned parent when adding a new one. Reorganizing the list later leaves inheritance unchanged.

For generated answers and web research select **Settings → Provider**. Connect an eligible ChatGPT account through the browser or launch with `OPENAI_API_KEY` set and select OpenAI API. Select the model and save. Provider limits and charges apply.

Ask naturally, for example “Could you investigate ways to make retrying a background job safe?” Clear requests can run one research call and publish sourced findings. Automatic intent detection is conservative and English-oriented. Choose **Research & save**, **Ask only** or **Remember** to be explicit. An observation needs a clear destination. If ATLAS cannot identify one, choose or name a specialist. With **Settings → Data → Allow learning** off, new publications and research are blocked. Questions and session recording remain available.

## Follow up and review changes

For example, ask for three prototype recommendations. After the answer, send “Ok research those 3 topics.” Automatic mode checks the current message for a direct request, even after a sentence explaining your goal. The same authorized research call resolves references and compares findings against retrieved records. Indirect wording can stay in discussion. In that case the chat model can suggest **Review as a research request**, which prepares an editable draft. You decide whether to send it. An ordinary question or a model suggestion cannot start a second call.

Open **Turn details** below an answer to see the conversation and evidence estimates, any excerpts, additional retrieval, selected and omitted record IDs, and the knowledge changes. The estimates cover local text only. Provider-reported input and output tokens and observed search calls appear separately when available. An unknown count means the provider supplied insufficient information. Open a session from **Activity** to revisit the same information.

## How it works

- The .NET API discovers up to four candidates by matching names, record text and code references within the caller's access. Local matching can miss synonyms. Explicit pins bypass discovery. There is no built-in subject tree.
- During authorized research the provider proposes an enduring subject and individual findings in the same structured response. ATLAS checks observed source URLs, reuses existing names, rejects unresolved references and can separate topics supported by multiple findings. Check the original sources. Model interpretations and external reports remain unverified.
- A session preserves completed turns. The model receives a contiguous recent history of up to 16 exchanges and roughly 4,000 estimated tokens. If the latest exchange alone is too large, marked excerpts prioritize headings, lists and relevant sentences from both speakers. Check the original when details matter.
- A pinned chat stays on its selected revisions. Unpinned chats can discover current knowledge on each turn. The service can expand a 12-record brief with relevant records before model dispatch, within the same authorized snapshot history. The ceiling is 24 records and 4,500 estimated evidence tokens for discussion or 6,000 for research, subject to the configured input budget. The model has no direct library tools.
- During owner research, the model can recommend reusing an exact consulted specialist, linking a related specialist or inheriting from an exact consulted snapshot when creating a new specialty. A catalog link affects navigation. A research basis records consultation. Only inheritance brings parent knowledge into future sessions. Existing parents stay fixed. Agent connections keep their configured destination.
- An investigation can finish with zero new knowledge. Research can add a record, attach a new source to a claim, refine it, or supersede it. Updates must reference supplied, active research records in the same specialist. A new record version preserves its identity and links to the original. Previously saved reports stay under human or contributor control. A recommendation is distinct from an adopted decision, and a potential risk is distinct from an observed failure. Existing duplicates are left intact.
- The JSON store hashes immutable objects, validates each batch and atomically replaces one local manifest containing heads and receipts. Corrections link to prior records. A single process owns the library. Interrupted requests are reconciled from receipts or marked interrupted without automatic replay. Review usage before starting new work.

The default data folder is `%LOCALAPPDATA%\ATLAS\specialists-v2` on Windows or `~/.local/share/ATLAS/specialists-v2` on Linux with default XDG settings. Knowledge, sessions and source references remain on disk until removed. Archiving hides a specialist from discovery and preserves history and access. Revoke unwanted connections separately. **Download knowledge as JSON** includes the full library and evidence, excluding sessions and credentials. For a private backup, close ATLAS and copy the entire versioned folder. Protect credentials, keys and backups. To start clean, close ATLAS and move that folder aside or specify another data directory.

ATLAS assumes a trusted local machine. Do not expose its owner port or send secrets in prompts. Agent permissions constrain the MCP connection. They cannot sandbox an external process that already has access to local files or the owner's HTTP API.
