# ATLAS

ATLAS keeps a local library of expertise that people and coding agents can use across tasks. Ask in **Chat**, open **Specialists** to revisit a decision, and use **Activity** to see what ran and what changed. **Settings** controls providers, agent access and learning.

- A **specialist** is a durable identity for a subject or project, such as ATLAS itself.
- A **snapshot** pins the exact knowledge records and inherited revisions available at that point.
- A **session** is an independent conversation or task using that context. Asking a question leaves the source snapshots unchanged.

## Install

Download a build from a successful [Standalone executable run](../../actions/workflows/standalone.yml). Choose one package for your OS. Extract the GitHub artifact first.

| Package | Launch |
| --- | --- |
| `AtlasDesktop-win-x64` | Keep the extracted folder together and run `AtlasDesktop.exe`. |
| `AtlasDesktop-linux-x64` | Run `tar -xzf AtlasDesktop-linux-x64.tar.gz` and then `./AtlasDesktop-linux-x64/AtlasDesktop`. |
| `Atlas-win-x64` or `Atlas-linux-x64` | Run `Atlas.exe` or `chmod +x Atlas && ./Atlas`. This opens the same UI in your browser at http://127.0.0.1:5188. |

The desktop package includes Electron and the self-contained .NET service. The standalone package is one executable. Neither needs a database server, Git, Node, or an installed .NET SDK. See [desktop and build instructions](docs/desktop.md) for dependencies and configuration.

**Fresh installation.** This version starts with an empty library. Existing Research Atlas files stay where they are. There is no automatic migration or old workspace interface. Keep the previous application and backups if you need to open older data. Reconnect providers and agents in Settings.

## Try the lifecycle

1. In **Specialists → Add knowledge**, enter `ATLAS` and a lesson such as “A correction should preserve the original record for historical sessions.” Add the source or test conditions and save.
2. In a new chat ask “What have we learned about ATLAS?” Local demo mode retrieves saved evidence and makes no provider calls.
3. Open the specialist and choose **Correct this record**. Save a more precise lesson. Use the revision selector to return to v1 and choose **Chat with v1**. The old chat sees the original lesson. The current specialist keeps the correction.
4. Use **Prepare context** for a bounded brief or [connect a coding agent](docs/specialist-mcp.md) for automatic discovery. To build on another specialist, select an optional pinned parent when adding a new one. Reorganizing the list later leaves inheritance unchanged.

For generated answers and web research select **Settings → Provider**. Connect an eligible ChatGPT account through the browser or launch with `OPENAI_API_KEY` set and select OpenAI API. Select the model and save. Provider limits and charges apply.

Ask naturally, for example “Could you investigate ways to make retrying a background job safe?” Clear requests can run one research call and publish sourced findings. Automatic intent detection is conservative and English-oriented. Choose **Research & save**, **Ask only** or **Remember** to be explicit. An observation needs a clear destination. If ATLAS cannot identify one, choose or name a specialist. With **Settings → Data → Allow learning** off, new publications and research are blocked. Questions and session recording remain available.

## How it works

- The .NET API discovers up to four candidates by matching names, record text and code references within the caller's access. Local matching can miss synonyms. Explicit pins bypass discovery. There is no built-in subject tree.
- During authorized research the provider proposes an enduring subject and individual findings in the same structured response. ATLAS checks observed source URLs, reuses existing names, rejects unresolved references and can separate topics supported by multiple findings. Check the original sources. Model interpretations and external reports remain unverified.
- A session records its selected snapshots and completed turns. Model input uses bounded whole conversation pairs and ranked evidence with artifact IDs. A pinned chat stays on that revision. Unpinned chats can discover current knowledge on each turn.
- The JSON store hashes immutable objects, validates each batch and atomically replaces one local manifest containing heads and receipts. Corrections link to prior records. A single process owns the library. Interrupted requests are reconciled from receipts or marked interrupted without automatic replay. Review usage before starting new work.

The default data folder is `%LOCALAPPDATA%\ATLAS\specialists-v2` on Windows or `~/.local/share/ATLAS/specialists-v2` on Linux with default XDG settings. Knowledge, sessions and source references remain on disk until removed. Archiving hides a specialist from discovery and preserves history and access. Revoke unwanted connections separately. **Download knowledge as JSON** includes the full library and evidence, excluding sessions and credentials. For a private backup, close ATLAS and copy the entire versioned folder. Protect credentials, keys and backups. To start clean, close ATLAS and move that folder aside or specify another data directory.

ATLAS assumes a trusted local machine. Do not expose its owner port or send secrets in prompts. Agent permissions constrain the MCP connection. They cannot sandbox an external process that already has access to local files or the owner's HTTP API.
