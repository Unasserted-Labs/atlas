# ATLAS desktop shell comparison

[Paired run](https://github.com/Unasserted-Labs/atlas/actions/runs/51004055435) · [Raw samples](atlas-linux.ndjson) · [Workflow](../../.github/workflows/desktop-comparison.yml)

The current workflow compares the Project 006 Electron build at `07255b5` with the proposed FRAME build. It packages both self-contained Release x64 apps on one Ubuntu runner. Download `atlas-comparison` from the pull request run for startup, memory, idle CPU and shutdown measurements. The workflow logs record package sizes.

## Historical measurements

The samples below predate Project 006. They compare Electron at `5a22457` with `94aca99` using FRAME `0.1.0-dev.2`. Both the FRAME runtime and ATLAS tray lifecycle have since changed. Each column shows a fresh profile followed by one reuse. The Electron control used its matching sandbox helper installed in the disposable runner. No sandbox flags were disabled.

| Measurement | Electron | FRAME |
|---|---:|---:|
| Extracted bytes including Git | 550,056,431 | 368,627,327 |
| tar.gz bytes | 237,032,112 | 158,903,709 |
| Git bytes included above | 157,902,272 | 157,902,272 |
| Window mapped, ms | 726 / 259 | 909 / 445 |
| Owner HTTP healthy, ms | 1,176 / 712 | 472 / 433 |
| Whole-tree RSS, MiB | 882 / 868 | 675 / 654 |
| Processes | 9 / 9 | 6 / 6 |
| Idle CPU, % of one core | 0.40 / 0.20 | 0.00 / 0.20 |
| Close to process exit and port release, ms | 139 / 97 | 98 / 97 |

Electron maps a splash before the API starts. FRAME waits for its own server before opening a window. This reduced the time to a usable API while delaying the first visible window. Neither probe measures React readiness. The packaged smoke separately requires a mounted React acknowledgment. All four runs exited cleanly and released the owner port.

RSS can double-count shared pages. Three Electron descendants denied PSS reads. FRAME PSS was 449 and 436 MiB. No like-for-like PSS reduction can be claimed. Five-second CPU intervals at 100 ticks per second cannot resolve small differences below 0.2% of a core. The sample count is too small to claim a general CPU improvement.

The new renderer removes Node and the Electron preload, keeps a frame-blocking CSP and passes only named commands. Browser and MCP builds have no FRAME dependency. Desktop still ships the independent headless adapter for existing Codex configuration paths. This costs an extra runtime on disk but avoids a long-lived second server process. Native chooser cancellation and shortcut routing have separate tests. OS-specific clipboard behavior, menu accessibility and external browser launches need manual desktop review.
