# Running and building ATLAS

This branch builds ATLAS Desktop with [FRAME](https://github.com/Unasserted-Labs/frame/pull/1). Existing beta downloads still use the earlier shell. Use the unsigned desktop build from the **Standalone executable** workflow to try this branch. Windows x64 requires the WebView2 Runtime. On Linux x64 install libwebkit2gtk-4.1-0, libgtk-3 and libnotify4 and use a graphical session. Browser and headless installations need no desktop dependencies.

Desktop embeds the API in its own process and enters the native loop on the main thread after the loopback listener starts. The window loads only the owned address. Closing it stops the API and its agent listener. A second launch activates the first window without forwarding arguments. Close any standalone copy using the same data directory or port before launching Desktop.

Keep the resources directory beside AtlasDesktop. The headless Atlas executable and its bundled Git remain there because previously installed Codex configurations can reference that path. Using a separate executable preserves stdio behavior and avoids requiring GTK or WebView2 for hooks. Two self-contained executables duplicate part of the runtime on disk. Only the desktop host runs continuously.

FRAME serves its script from the local application under a same-origin CSP. Folder selection returns one path or cancellation. Open in browser targets the running local server. Closing the desktop ends that session. Use the window controls or Ctrl+R, Ctrl+Q, F11, Ctrl+plus, Ctrl+minus and Ctrl+0. Standard editing shortcuts stay with the WebView.

## Working with project knowledge

- **Compact** watches the selected project while the app is open at the current branch. It checks for a new head every 15 seconds. A brief notice opens Timeline on demand. A hidden desktop window also requests a system notification without project details. Closing the application stops the watcher.
- **Focused** opens from **Missing · Repair link** in Explorer. Select the replacement inside the project or type its relative path. The browser shows the same task in a dialog. **Later** leaves the lesson untouched. **Update link** saves a correction for all linked specialists. A stale checkpoint requires a reload before retrying.
- **Expanded** is the main workspace. Press Ctrl+K or Cmd+K to search. Explorer shows evidence and revision details. Graph follows actual specialist memberships and parent relationships. Select a node to recenter, drag to pan, or open a lesson. Timeline filters checkpoints by author and summary. Inspecting an old checkpoint leaves the agent binding alone until you explicitly pin it. Compare selects two points in this history and highlights changed fields in either direction.

## Local configuration

- Both builds accept `--port 5188` and `--data-dir <parent>`. The service uses `<parent>/expertise`. Choose a private local directory. The owner interface binds to loopback.
- Run `Atlas --service` for browser-free operation. The MCP adapter uses `Atlas --project-mcp` with the running service. The separate loopback agent port defaults to 5189. To change it, set `Integrations__AgentPort` before launch and update the agent URL.
- Keep the packaged service and its bundled `atlas-git` directory together. The desktop folder picker uses the operating system dialog. The browser UI accepts a typed or pasted path. Use an absolute data parent outside source checkouts.

## Develop from source

Install the .NET 10 SDK, Node 22 with npm and Git 2.31 or later on PATH for local development and tests. From the repository root, start the API and UI in separate terminals.

```sh
dotnet restore Atlas.slnx --locked-mode
dotnet run --project src/Atlas.Api --no-launch-profile --urls http://127.0.0.1:5188
```

```sh
npm --prefix src/Atlas.Web ci
npm --prefix src/Atlas.Web run dev
```

Open http://127.0.0.1:5173. To isolate development data set `Atlas__DataPath` to a new private folder before starting the API. This development override specifies the parent of the expertise directory. For packaged apps use `--data-dir`.

## Verify and package

Stop development servers before the browser tests. Install Python 3.12 for the standalone checks.

```sh
dotnet test tests/Atlas.Api.Tests --configuration Release
dotnet build src/Atlas.Api
npm --prefix src/Atlas.Web run build
cd tests/Atlas.Browser
npm ci
npx playwright install --with-deps chromium
npm test
cd ../..
```

Packaging uses tar and downloads a pinned [Dugite native Git build](https://github.com/desktop/dugite-native/releases/tag/v2.56.1-1). The publish script verifies the archive checksum before extracting it. See `atlas-git/SOURCES.txt` in the package for source links.

Run `./scripts/publish-standalone.sh linux-x64` on Linux or `./scripts/publish-standalone.ps1 -Runtime win-x64` in PowerShell on Windows. For Windows substitute `artifacts/standalone/win-x64/Atlas.exe` in the verification commands.

```sh
python3 scripts/smoke-standalone.py artifacts/standalone/linux-x64/Atlas
python3 scripts/prepare-frame.py
python3 scripts/publish-desktop.py linux-x64
xvfb-run -a python3 scripts/smoke-desktop.py artifacts/desktop/AtlasDesktop-linux-x64/AtlasDesktop
```

On Windows use Python with win-x64 and run the smoke against artifacts/desktop/AtlasDesktop-win32-x64/AtlasDesktop.exe without xvfb-run. The prepare step fetches exactly the FRAME revision recorded in scripts/prepare-frame.py. It creates a local NuGet source in .frame/feed. Source mapping keeps those packages separate from the public feed. No existing FRAME checkout is needed. The API, portable tooling and standalone publish remain independently buildable.

The packaged check uses an isolated data directory and a desktop-only smoke flag. The application waits for a mounted React document and a private stdin signal before closing. The test verifies CSP, activation, private Git, generated Codex commands, restart, real MCP retrieval and release of both ports. Use a real desktop session for accessibility and interactive picker testing.
