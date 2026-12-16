# Running and building ATLAS

Follow the [installation table](../README.md#install) for packaged builds. Windows and Linux x64 artifacts are unsigned development builds retained by Actions for 14 days. Linux desktop needs a graphical session and the system libraries required by Chromium. Run as an ordinary user. Use the standalone browser build on hosts without Electron support.

ATLAS Desktop starts its own packaged `Atlas` service, waits for readiness over a private pipe and stops it on exit. The renderer uses a sandbox, context isolation and no Node integration. External links and ChatGPT authorization open in your system browser. Complete sign-in there, then return to Settings to choose a model and save. If you previously ran a standalone copy, close that process before launching the desktop app with the same data or port.

## Local configuration

- Both builds accept `--port 5188` and `--data-dir <parent>`. The service uses `<parent>/specialists-v2`. Choose a private local directory. The owner interface binds to loopback.
- Run `Atlas --service` for browser-free operation. The MCP adapter uses `Atlas --mcp` with the running service. The separate loopback agent port defaults to 5189. To change it, set `Integrations__AgentPort` before launch and update the agent URL.
- Demo is the initial provider. Set `OPENAI_API_KEY` in the launch environment for OpenAI API use. ChatGPT sign-in stores protected OAuth credentials locally. Protect the Data Protection key directory alongside them.
- `Research__Concurrency` defaults to 2 and accepts 1–8. `Research__TimeoutSeconds` caps each call at 1–300 seconds. `Context__InputTokenLimit` defaults to 32768 estimated input tokens. A single request may include provider-managed searches. Cancellation and timeouts cannot reverse provider usage.

## Develop from source

Install the .NET 10 SDK and Node 22 with npm. From the repository root, start the API and UI in separate terminals.

```sh
dotnet restore Atlas.slnx --locked-mode
dotnet run --project src/Atlas.Api --no-launch-profile --urls http://127.0.0.1:5188
```

```sh
npm --prefix src/Atlas.Web ci
npm --prefix src/Atlas.Web run dev
```

Open http://127.0.0.1:5173. To isolate development data set `Research__DataPath` to a new private folder before starting the API. This development override specifies the exact service folder. For packaged apps use `--data-dir`.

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

Run `./scripts/publish-standalone.sh linux-x64` on Linux or `./scripts/publish-standalone.ps1 -Runtime win-x64` in PowerShell on Windows. For Windows substitute `artifacts/standalone/win-x64/Atlas.exe` in the verification commands.

```sh
python3 scripts/smoke-standalone.py artifacts/standalone/linux-x64/Atlas
python3 scripts/evaluate-expertise.py artifacts/standalone/linux-x64/Atlas
npm --prefix src/Atlas.Desktop ci --ignore-scripts
npm --prefix src/Atlas.Desktop test
npm --prefix src/Atlas.Desktop run package
node --test tests/Atlas.Browser/desktop-smoke.mjs
```

The desktop package appears under `artifacts/desktop/`. CI verifies standalone restart, embedded assets, legacy file preservation, real MCP stdio, desktop startup, isolation and shutdown on both platforms. Linux also runs the offline retrieval fixture. The fixture uses synthetic observations and explicitly named specialists. Backend tests simulate structured research across several subjects. These checks do not measure live model effectiveness or billing.
