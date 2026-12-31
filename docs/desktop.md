# Running and building ATLAS

[ATLAS Desktop](../README.md#install-optional-tools) uses [FRAME](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85). Extract the entire unsigned `AtlasDesktop` archive for your platform.

Windows x64 requires the WebView2 Runtime. Linux x64 requires a graphical session, GTK 3, WebKitGTK 4.1 and libnotify. Run as an ordinary user. The standalone browser package needs no desktop dependencies.

Launch AtlasDesktop for the full workspace or pass `--background` for the tray alone. On Windows use **Start with Windows** in the tray menu to opt in to silent startup with the default profile. The current user can turn it off in the same menu. A second launch activates the running owner without forwarding paths or arguments. Close other standalone copies using the same data directory or port first.

The owner starts one local API and sends its bound loopback port to a FRAME renderer over private stdin. Closing the workspace releases the WebView. If a tray is available, click the icon to reopen or choose **Quit ATLAS** to stop the host. Linux needs an XEmbed panel for background operation. Keep the bundled Git runtime in `resources/atlas-git` beside the application.

FRAME serves its script from the local application under a same-origin CSP. Folder selection returns one path or cancellation. Open in browser targets the running local server. Use the window controls or Ctrl+R, Ctrl+Q, F11, Ctrl+plus, Ctrl+minus and Ctrl+0. Standard editing shortcuts stay with the WebView.

## Working with project knowledge

Choose **Open folder** and enter a trusted local path. Desktop also offers a folder picker. Select the root or its `.atlas` folder. Opening an existing store leaves the working files untouched. The local shortcut contains the path and an ID, with no copy of the lessons. **Switch folder** lets you change or forget shortcuts.

- If the store is missing, **Initialize .atlas** creates it, adds guidance to `AGENTS.md`, and reuses Git or creates a local repository with an initial metadata commit. Cancel to leave the folder alone.
- **Records** reads [the same Markdown](portable.md) as an assistant or the CLI. Use **New record** or **Edit record** and **Save record**. Changes are available immediately. If someone else edited the file, cancel and refresh before retrying. Follow the replacement link on an older record to see the correction.
- Commit changes with your Git tools. **Timeline** lists commits touching this store. Inspecting a revision is read-only. **Compare to current** checks the selected record against the working files without a checkout.
- **Specialists** manages names, aliases, project paths, parent relationships and read-only [dependencies](portable.md#pin-a-dependency). To publish, expand **Release compatibility** and enter the source URL and supported editions. Saving changes the local files only. To pin, select a trusted local checkout, a revision, a published specialist ID and the exact release you use.
- **Consult** searches local and pinned records together or by specialist. It shows pinned versions. If the actual version differs, enter a fact such as `frame.version=0.1.0-dev.6` to exclude a mismatched copy. **Records** edits local lessons only. Questions and hypotheses remain searchable there and never direct a recommendation.
- **Review migration** appears for recognized private v0.5 libraries. Follow the [preview and conversion instructions](migration.md) to create a separate review folder.
- **Graph** shows specialists and records on the current page. Open a record from the graph or return to **Records** to change the filter or page.

## Local configuration

Both builds accept `--port 5188` and `--data-dir <parent>`. Choose a private path outside the working folders. The local UI listens on loopback and stores bookmarks in `<parent>/expertise/folders.json`. The standalone `Atlas` executable starts the browser UI. Use `Atlas --service` to serve it without opening a browser. Keep its `atlas-git` directory alongside it. The standalone package also provides [migration](migration.md) and [checkpoint export](checkpoint-export.md).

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

Stop development servers before the browser tests. Install Python 3.12 for the standalone checks. The portable store and CLI tests also run independently with `bash scripts/verify-portable.sh`.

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

Publish the standalone package first. The desktop build copies its bundled Git. On Linux, install `xvfb` and `xauth` for the smoke test.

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

The packaged test uses an isolated data directory and a desktop-only smoke flag. It waits for a React mount, exercises the folder workflow with bundled Git and checks that the owner port is released on quit. Use a real desktop session for accessibility and interactive picker testing.

## Changing runtimes

FRAME owns backend selection and the native bridge. Update `FrameVersion` in `src/Atlas.Desktop/Atlas.Desktop.csproj` and rerun both packaged smoke tests when adopting a new release. The [desktop comparison](measurements/README.md) and Linux tray tests use separately pinned FRAME test helpers. The [FRAME specialist API checks](../scripts/frame_api_check/README.md) use their own revision.
