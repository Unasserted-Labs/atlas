# FRAME specialist

Use this specialist when contributing to [FRAME at 05ca105](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85). The [maintained Markdown](FRAME.md) has 24 lessons covering 12 choices, including native versus web tray surfaces, renderer lifetimes, bridge commands, profile persistence and shutdown. Each lesson has a reason, conditions, a proposed check and a source path with line numbers at that revision. Read it directly or install it in ATLAS.

Two limitations deserve special attention. [Forced disposal bypasses consent](https://github.com/Unasserted-Labs/frame/blob/05ca10535f15da28b92edec408625d7ffe95df85/docs/closing.md#L135-L139), so keep recoverable state outside the view. [Cancelling a typed command](https://github.com/Unasserted-Labs/frame/blob/05ca10535f15da28b92edec408625d7ffe95df85/docs/bridge.md#L70) cannot undo earlier side effects.

## Build a standalone specialist

Review [FRAME.md](FRAME.md) first. Use Python 3.10+, Git on PATH and the ATLAS apphost from this branch with .NET SDK 10. Run from the ATLAS repository root in a private terminal. Choose a new output directory. On Windows the built executable ends in `.exe`.

```sh
dotnet build src/Atlas.Api -c Release
atlas="$PWD/src/Atlas.Api/bin/Release/net10.0/Atlas.Api"
clone="$HOME/.local/share/atlas-specialists/frame.git"
python3 specialists/frame/seed.py --atlas "$atlas" --output "$clone"
```

The script registers a disposable project, contributes the lessons over MCP, reads each back to verify the evidence and exports a new bare Git repository. It prints a JSON object containing the clone path, `pin` and `frameRevision`. The pin names the **expertise checkpoint**. The revision names FRAME's source code. Each fresh build creates new record IDs and a new checkpoint. To give several projects the same expertise, reuse one reviewed clone and pin.

## Attach to a project

In the same shell, change into an already [registered project folder](../../docs/headless.md). Close any ATLAS host holding its data directory or use the [owner API](../../docs/attachments.md). Add the same `--data-dir` to the ATLAS commands if you used one at setup. Check that the reviewed checkpoint matches the printed `pin` before attaching.

```sh
cd /absolute/path/to/registered/project
pin="$(git -C "$clone" rev-parse main)"
echo "$pin"
"$atlas" attach frame --from "$clone" --pin "$pin"
"$atlas" attachments
```

The project retains its own writable history. Its readers gain access to the attached snapshot. Review your MCP client's sharing settings before attaching private material. See [attachment management](../../docs/attachments.md) for upgrades and rollback. To remove this copy, run `"$atlas" detach frame --expected-pin "$pin"` from the same project.

## Try a consultation

Ask the project's MCP client to call `atlas_context` with these arguments.

```json
{
  "task": "How should I implement the tray surface with the workspace closed?",
  "facts": { "content": "commands", "platform": "macos" }
}
```

With just FRAME attached and no competing local policy, look for `native-flyout`. Change `content` to `html` to find `web-flyout`. Omit `content` and look for `needsFacts`. Resolve missing facts or conflicts before choosing. Call `atlas_inspect` with the returned qualified record ID and the same facts. Read the prose conditions, confirm the source revision still applies and run the suggested check on the target platform.

## Maintain the evidence

Edit the Markdown as the single source. Keep each section in the existing format with one line per field. In `When`, backtick each exact condition, e.g. `platform=windows|macos`. A pipe separates alternative values and distinct keys must all match. Unquoted prose describes other assumptions a contributor must still check. The heading pairs a decision with its outcome. Reuse the decision name for mutually exclusive outcomes. The seed script uses one atomic contribution of up to 32 lessons.

When updating to another FRAME revision, review each source range, update both the Markdown header and `REVISION` in [seed.py](seed.py), then rerun the [comparison](../../docs/frame-benchmark.md). Keep the fixture hashes with any reported results. The comparison's fictional kiosk policies are separate and never enter this specialist.
