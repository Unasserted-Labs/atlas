# Running and building ATLAS

[ATLAS Desktop](../README.md#install) uses [FRAME](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85). Extract the entire unsigned `AtlasDesktop` archive for your platform.

Windows x64 requires the WebView2 Runtime. Linux x64 requires a graphical session, GTK 3, WebKitGTK 4.1 and libnotify. Run as an ordinary user. Browser and headless installations need no desktop dependencies.

Launch AtlasDesktop for the full workspace or pass `--background` for the tray alone. On Windows use **Start with Windows** in the tray menu to opt in to silent startup with the default profile. The current user can turn it off in the same menu. A second launch activates the running owner without forwarding paths or arguments. Close other standalone copies using the same data directory or port first.

The owner starts the API before sending the bound loopback port to a FRAME renderer over private stdin. The separate agent listener starts when a project is connected. Closing the workspace releases both windows and their WebViews. The tray keeps the API available for Codex. Click the icon to reopen. Use **Quit ATLAS** or Ctrl+Q to stop the owner and renderer together. Linux needs an XEmbed panel for background operation. Without a usable tray the last close exits. Lifecycle events rotate under `%LOCALAPPDATA%/UnassertedLabs.Atlas.Desktop/logs` on Windows.

Keep `resources/` beside `AtlasDesktop`. Existing Codex configurations may reference the headless `Atlas` executable there. Its bundled `atlas-git` directory serves both the desktop host and adapter. Using a separate executable preserves stdio behavior and avoids requiring GTK or WebView2 for hooks. Two self-contained executables duplicate part of the runtime on disk. Only the desktop host runs continuously.

FRAME serves its script from the local application under a same-origin CSP. Folder selection returns one path or cancellation. Open in browser targets the running local server. Use the window controls or Ctrl+R, Ctrl+Q, F11, Ctrl+plus, Ctrl+minus and Ctrl+0. Standard editing shortcuts stay with the WebView.

## Working with project knowledge

Choose **Open folder** and enter a trusted local path. Desktop also offers a folder picker. Select the root or its `.atlas` folder. Opening an existing store leaves the working files untouched. The local shortcut contains the path and an ID, with no copy of the lessons. **Switch folder** lets you change or forget shortcuts.

- If the store is missing, **Initialize .atlas** creates it, adds guidance to `AGENTS.md` and an existing `CLAUDE.md`, and reuses Git or creates a local repository with an initial metadata commit. Cancel to leave the folder alone.
- **Records** reads [the same Markdown](portable.md) as an assistant or the CLI. Search, filter by status and check warnings. **New proposal** and **Edit proposal** save drafts. **Review** changes the status of the displayed version only. Refresh and inspect any intervening edits before retrying.
- Commit changes with your Git tools. **Timeline** lists commits touching this store. Inspecting a revision is read-only. **Compare to current** checks the selected record against the working files without a checkout.
- **Specialists** manages names, aliases, project paths, parent relationships and read-only [dependencies](portable.md#pin-a-dependency). **Consult** searches the combined knowledge and checks the facts you provide. Neither requires an agent connection.
- **Review migration** appears for recognized private v0.5 libraries. Follow the [preview and conversion instructions](migration.md) before reconnecting an assistant.

### Optional Agent tools

Choose **Agent tools → Connect project** to enable local checkpoints, graph exploration and optional [Codex setup](project-continuity.md) for this folder. When connecting a file-only copy, ATLAS initializes local Git metadata and keeps existing lessons out of the initial commit. Agent proposals need review. Commit the reviewed files with Git for other users to receive them.

Use **Project settings → Attach expertise** to consult a [trusted local snapshot](attachments.md) on just this machine. In **Explorer**, expand **Consult project and attached specialists** and give known facts, one `name=value` per line. The graph and checkpoint history show local memberships. [Checkpoint refs](portability.md) stay local unless you export them. On the main checkpoint branch, edits to the folder appear in the next tool view.

- **Compact** watches the selected project while the app is open at the current branch. It checks for a new head every 15 seconds. A brief notice opens Checkpoints on demand. A hidden desktop window also requests a system notification without project details. Closing the workspace stops this UI watcher. The agent listener continues while the tray is active.
- **Focused** opens from **Missing · Repair link** in Explorer. Select the replacement inside the project or type its relative path. The browser shows the same task in a dialog. **Later** leaves the lesson untouched. **Update link** saves a correction for all linked specialists. A stale checkpoint requires a reload before retrying.
- **Expanded** is the main workspace. Press Ctrl+K or Cmd+K to search. Explorer shows evidence and revision details. Graph follows actual specialist memberships and parent relationships. Select a node to recenter, drag to pan, or open a lesson. Checkpoints filters history by author and summary. Inspecting an old checkpoint leaves the agent binding alone until you explicitly pin it. Compare selects two points in this history and highlights changed fields in either direction.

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

Stop development servers before the browser tests. Install Python 3.12 for the standalone checks. The CLI and adapter tests also run independently with `bash scripts/verify-portable.sh`.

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

Publish the standalone package first. The desktop build copies its headless adapter and bundled Git. On Linux, install `xvfb` and `xauth` for the smoke test.

```sh
./scripts/publish-standalone.sh linux-x64
python3 scripts/smoke-standalone.py artifacts/standalone/linux-x64/Atlas
python3 scripts/publish-desktop.py linux-x64
xvfb-run -a python3 scripts/smoke-desktop.py artifacts/desktop/AtlasDesktop-linux-x64/AtlasDesktop
```

On Windows, run these commands in PowerShell.

```powershell
./scripts/publish-standalone.ps1 -Runtime win-x64
python scripts/smoke-standalone.py artifacts/standalone/win-x64/Atlas.exe
python scripts/publish-desktop.py win-x64
python scripts/smoke-desktop.py artifacts/desktop/AtlasDesktop-win32-x64/AtlasDesktop.exe
python scripts/windows-desktop.py artifacts/desktop/AtlasDesktop-win32-x64
```

The Desktop project restores [UnassertedLabs.Frame.Desktop](https://www.nuget.org/packages/UnassertedLabs.Frame.Desktop/0.1.0-preview.1) and [UnassertedLabs.Frame.AspNetCore](https://www.nuget.org/packages/UnassertedLabs.Frame.AspNetCore/0.1.0-preview.1) at exactly `0.1.0-preview.1` from NuGet.org. Normal builds need no FRAME checkout or local package feed.

The packaged test uses an isolated data directory and a desktop-only smoke flag. The application waits for both React documents to mount and a private stdin signal before closing. The test verifies CSP, activation, bundled Git, generated Codex commands, restart, scoped decisions retrieved over MCP and release of both ports. It checks that tools see a new folder draft, withhold its content and return the reviewed advice after acceptance. Use a real desktop session for accessibility and interactive picker testing. The [desktop comparison](measurements/README.md) measures startup and resource use separately.

## Changing runtimes

FRAME owns backend selection and the native bridge. Update `FrameVersion` in `src/Atlas.Desktop/Atlas.Desktop.csproj` and rerun both packaged smoke tests when adopting a new release. The [desktop comparison](measurements/README.md) and Linux tray tests use separately pinned FRAME test helpers. The [FRAME specialist API checks](../scripts/frame_api_check/README.md) use their own revision.
