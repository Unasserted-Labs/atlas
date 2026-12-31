---
{
  "schema": 1,
  "id": "frame-desktop-host",
  "kind": "decision",
  "scope": "ATLAS Desktop",
  "title": "Use FRAME to host the same web interface on the desktop",
  "evidence": "Owner discussion of UI reuse and Electron overhead, December 2026. PRs #35 and #38. Compare 5a22457 with 94aca99 in docs/measurements/README.md. See 07221f3 src/Atlas.Desktop/Atlas.Desktop.csproj and scripts/smoke-desktop.py.",
  "origin": "review",
  "status": "proposed",
  "key": "desktop-host",
  "choice": "Host the shared web UI in FRAME",
  "limitations": "Two launches per shell on one Linux runner, before the current tray implementation. No universal startup or CPU claim."
}
---

Use the common web UI for new screens. FRAME supplies the system WebView and native desktop integration, while the standalone browser experience remains usable separately. Reusing the same UI avoids maintaining two versions. Shipping Electron also carried a second browser runtime. The v0.6 host uses published FRAME packages.

In the historical Linux comparison, extracted size fell from about 550 to 369 MB. The local API became healthy sooner but the first window appeared later. Neither event proves the screen is usable. Test a real React mount, tray lifetime and shutdown before changing the host.
