# FRAME desktop decisions

For [Unasserted-Labs/frame at 05ca10535f15da28b92edec408625d7ffe95df85](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85) (0.1.0-preview.1). Paths and line numbers refer to this checkout. Recheck before transferring advice to another release. The checks are suggestions for a contributor. They have no execution authority.

## Tray surface / native-flyout

Use the first tray item's Flyout provider for browser-free commands. Keep status in a thread-safe snapshot, queue slow work elsewhere and call RefreshFlyout after changes.

- When `content=commands` and `platform=windows|macos` before browser startup.
- Why Native tray controls can run before a workspace opens. Right-click still shows the ordinary menu.
- Check Cold-start the tray sample, invoke a command and confirm no browser starts.
- Source README.md#L113-L129

## Tray surface / web-flyout

Use OnFlyoutClick and post the icon bounds to FrameApp.ToggleFlyout on the dispatcher for an HTML tray popup. Give the popup its own command list.

- When `content=html` and `platform=windows|macos` and browser startup is acceptable.
- Why A React or HTML popup creates a browser view on first use even with a hidden workspace.
- Check Launch the React tray sample, open its popup and verify focus loss dismisses it.
- Source README.md#L131-L144

## Session owner / request-quit

Await DesktopSession.RequestQuitAsync from a custom owner quit command. Dispose the session after successful completion.

- When `termination=orderly` and renderer vetoes must be honored.
- Why A session-wide quit lets watched renderers vote before the owner commits.
- Check Veto in a watched renderer and confirm the session keeps running.
- Source docs/closing.md#L98-L102

## Session owner / force-dispose

Use DesktopSession.Dispose for forced teardown of an owner. Keep drafts recoverable outside the renderer.

- When `termination=forced` and the session owner cannot wait for renderer consent.
- Why Losing the owner forces shutdown and bypasses the normal quit veto.
- Check With disposable test data, end the owner and verify renderer cleanup and draft recovery.
- Source README.md#L156-L157

## Retained window / dismiss

Call window.Dismiss() for a temporary close. With Adaptive retention, refocus before expiry to reuse the document.

- When `intent=temporary` and the window has Adaptive retention.
- Why Dismiss honors the configured OnClose policy and a veto can block dismissal.
- Check Reopen Compact within its retention period and confirm the same document remains.
- Source README.md#L152-L153

## Retained window / destroy

Call window.Close() for permanent destruction even with Adaptive retention. Handle a possible Closing veto.

- When `intent=permanent` and a retained window must be destroyed.
- Why Close ignores the retention policy, although consent checks still apply.
- Check Allow the request and confirm Closed fires instead of scheduling an eviction.
- Source docs/closing.md#L39-L44

## Request validation / strict-contract

Give BindAsync a strict JSON context with UnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters and RespectNullableAnnotations.

- When `fields=exact` and the request contract rejects typos and missing required parameters.
- Why Default deserialization can silently substitute zero for an omitted integer.
- Check Send the misspelled limit field and confirm invalid_payload before dispatch.
- Source docs/bridge.md#L93-L125

## Request validation / compatible-contract

Keep ordinary System.Text.Json defaults for a forward-compatible BindAsync contract. Validate required business values separately.

- When `fields=extensible` and an older handler must tolerate new request fields.
- Why Extra fields are ignored by default. Missing values may silently receive defaults.
- Check Send a valid request with an extra field and confirm the handler can still process it.
- Source docs/bridge.md#L93-L97

## Command dispatch / dialog-binding

Use synchronous Bind on the dispatcher with frameDesktop.callDialog for a native file picker. Move subsequent file IO off the dispatcher.

- When `work=modal` and the command opens a native dialog.
- Why A cancelled picker can report null while the page still distinguishes a failed command.
- Check Cancel the picker and compare its result with a missing command error.
- Source docs/dialogs.md#L5-L38

## Command dispatch / async-binding

Use BindAsync with frameDesktop.invoke for concurrent typed commands. Observe the cancellation token and use FrameApp.Post for window updates.

- When `work=background` and the command performs slow service or database IO.
- Why Typed handlers run concurrently on workers. Cancellation cannot reverse existing side effects.
- Check Abort a slow lookup and verify cancellation and responsiveness.
- Source docs/bridge.md#L9-L48

## Bridge errors / page-code

Catch the rejected invoke and inspect FrameError.code in the page. Represent expected business failures in the response contract.

- When `audience=page` and the frontend needs to handle a failed typed command.
- Why The public failure code is stable. Host exception messages stay private.
- Check Throw in a test handler and confirm the page receives handler_failed.
- Source docs/bridge.md#L58-L69

## Bridge errors / host-event

Subscribe to FrameApp.BridgeError before Run and inspect the stage, command and exception locally. Avoid logging sensitive payloads.

- When `audience=host` and a developer needs diagnostics for a failed typed command.
- Why FRAME does no default logging. These callbacks are best effort and can overlap.
- Check Send a malformed typed value and inspect the host deserialization stage.
- Source docs/bridge.md#L76-L91

## Web storage / ephemeral-store

Keep WebStorage.Ephemeral for a browser profile that should disappear between app sessions. Private windows may still share data inside one process.

- When `lifetime=session` and browser storage need not survive relaunch.
- Why The default profile is nonpersistent. Durable account data belongs in the backend.
- Check Write a marker, stop the entire app and verify the marker is gone after relaunch.
- Source README.md#L90

## Web storage / persistent-store

Choose WebStorage.Persistent and keep both app identity and origin stable across launches. Keep durable account data in the backend.

- When `lifetime=across-launches` and the browser profile must survive relaunch.
- Why A new loopback port changes the web origin and can hide previously stored values.
- Check Relaunch at the same origin and verify the profile marker survives.
- Source README.md#L90

## Desktop runtime / gtk-runtime

Install GTK 3, WebKitGTK 4.1 and libnotify for the Linux x64 desktop runtime. Add libnotify-bin if tray notifications need it.

- When `platform=linux` and deploying the packaged x64 desktop host.
- Why Packaged applications still depend on OS runtime libraries.
- Check Start a packaged window on a clean Linux desktop with the runtime libraries present.
- Source README.md#L94-L100

## Desktop runtime / appkit-runtime

Use AppKit and WKWebView on macOS. Package frame_tray beside the application in Contents/MacOS, preserve execute permission and sign the helper before the bundle.

- When `platform=macos` and deploying a packaged menu bar application.
- Why FrameTray uses a separate executable to own its status item.
- Check On a clean Mac, open the menu and verify the icon disappears when its owner exits.
- Source docs/macos.md#L3-L25

## Bridge script / copy-bridge

Enable FrameCopyBridge in the project file and load frame.js before the application script from the build or publish output.

- When `delivery=files` and a local HTML page needs the matching bridge.
- Why The restored package can copy its adapter into the output automatically.
- Check Publish and verify frame.js is present and the page reaches frame-ready.
- Source docs/distribution.md#L39-L41

## Bridge script / map-bridge

Call web.MapFrameScript() to serve the restored bridge as frame.js. Invalidate cached copies when updating the host.

- When `delivery=aspnet` and an ASP.NET Core frontend needs the bridge.
- Why The endpoint serves the package's embedded client.
- Check Fetch the mapped script and verify typed commands after a host upgrade.
- Source docs/distribution.md#L39-L41

## Startup readiness / document-ready

Watch window.Ready for a successful document load. StartupTimeout covers the initial document and defaults to one minute.

- When `milestone=loaded` and startup readiness means a document finished loading.
- Why The application entry script can still fail after a successful load.
- Check Break the entry script and confirm a successful document load alone cannot prove UI health.
- Source docs/frontend.md#L3-L9

## Startup readiness / frontend-ready

Set FrontendTimeout and call window.MarkFrontendReady() in a bound dispatcher command once the UI is usable. A full reload needs a fresh acknowledgment.

- When `milestone=interactive` and startup readiness requires a usable frontend.
- Why The first document may load successfully even if the entry script crashes.
- Check Suppress the acknowledgment and verify a FrontendTimeout failure.
- Source docs/frontend.md#L3-L50

## Shutdown hooks / veto-hook

Use synchronous Closing or Quitting handlers and set request.Cancel before returning. If saving needs time, post another close after it succeeds.

- When `phase=before-approval` and unsaved work can veto shutdown.
- Why FRAME ignores nested close requests during a decision.
- Check Cancel a save dialog and confirm the dirty window remains open.
- Source docs/closing.md#L3-L46

## Shutdown hooks / drain-hook

Register ui.OnShutdown on the dispatcher for asynchronous cleanup. Respect the shared ShutdownTimeout and avoid UI work in the callback.

- When `phase=after-exit` and cleanup can run once the application loop ends.
- Why The dispatcher has stopped. Shutdown first waits for outstanding async handlers.
- Check Delay cleanup past the shared deadline and observe ShutdownTimedOut.
- Source docs/closing.md#L50-L74

## Renderer exit / single-window

Call window.Close() to request destruction of one renderer window. Closing may veto the request.

- When `scope=one-window` in a watched renderer with other windows open.
- Why This targets the individual window and its normal close checks.
- Check Close a secondary window and confirm another renderer remains active.
- Source docs/closing.md#L98-L102

## Renderer exit / whole-session

Call ui.Exit() in a watched renderer to start a session-wide quit. Ensure each renderer registered DesktopSession.WatchOwner.

- When `scope=all-windows` in a watched multi-process desktop session.
- Why Quit consults the participating renderers before committing.
- Check Veto in a different renderer and verify all views survive.
- Source docs/closing.md#L92-L102
