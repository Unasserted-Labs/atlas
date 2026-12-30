# FRAME specialist

Use this specialist when contributing to [FRAME at 05ca105](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85). The [maintained Markdown](FRAME.md) has 24 lessons covering 12 choices, including native versus web tray surfaces, renderer lifetimes, bridge commands, profile persistence and shutdown. Each lesson has a reason, conditions, a proposed check and a source path with line numbers at that revision. Read it directly or install it in ATLAS.

Two limitations deserve special attention. [Forced disposal bypasses consent](https://github.com/Unasserted-Labs/frame/blob/05ca10535f15da28b92edec408625d7ffe95df85/docs/closing.md#L135-L139), so keep recoverable state outside the view. [Cancelling a typed command](https://github.com/Unasserted-Labs/frame/blob/05ca10535f15da28b92edec408625d7ffe95df85/docs/bridge.md#L70) cannot undo earlier side effects.

## Generate a review copy

Use Python 3.10+, Git and .NET SDK 10. Run these commands from the ATLAS repository root in a private terminal. On Windows, the executable names end in `.exe`.

```sh
dotnet build src/Atlas.Api -c Release
dotnet build src/Atlas.Cli -c Release
api="$PWD/src/Atlas.Api/bin/Release/net10.0/Atlas.Api"
atlas="$PWD/src/Atlas.Cli/bin/Release/net10.0/atlas"
review="$HOME/.local/share/atlas-specialists/frame-review"
python3 specialists/frame/seed.py --atlas "$api" --output "$review"
"$atlas" --root "$review" search tray
```

Choose a new directory for each run. The script registers a disposable project, contributes the lessons over local stdio and checks the returned proposals against every field in the Markdown. It exports a separate Git checkout containing only `.atlas/`. The registration, credential and private checkpoints stay in temporary storage. No running service is needed.

The first run produces **proposals**. Read [FRAME.md](FRAME.md), compare the generated `.atlas/records/*.md` with the cited source ranges and check the conditions. Proposals are visible to inspection. They do not supply accepted guidance to `atlas context` or to a pinned dependency.

## Publish the reviewed copy

Only if you accept **all 24 lessons** for this source revision, enter the `sha256` of the Markdown you reviewed from the first run. This explicit review publishes a fresh local checkout with accepted records. A mismatched digest stops publication. If you disagree with any entry, correct the Markdown and repeat the review first.

```sh
publisher="$HOME/.local/share/atlas-specialists/frame"
python3 specialists/frame/seed.py --atlas "$api" --output "$publisher" \
  --reviewed-sha256 YOUR_REVIEWED_SHA256
"$atlas" --root "$publisher" verify
git -C "$publisher" log -1 --oneline
```

Keep the returned `pin` for consumers. It identifies the publication commit. The separate `frameRevision` identifies FRAME source code. Each build creates new record IDs and a new publication commit. Reuse one reviewed checkout and pin for multiple projects.

## Add the specialist to another project

From a trusted consumer folder, run `"$atlas" init` if it has no `.atlas/` yet. Replace the placeholder with the full publication pin.

```sh
pin=YOUR_PUBLICATION_PIN
"$atlas" dependency add frame "$publisher" "$pin"
"$atlas" dependency list
"$atlas" context --specialist FRAME --task "Which tray surface?" \
  --fact platform=macos --fact content=commands
```

With no competing policy, look for `native-flyout`. Change `content=commands` to `content=html` to get `web-flyout`. Omit the content fact to see `needs-facts`. Resolve missing facts or conflicts before choosing. Pass the quoted, qualified ID to `"$atlas" inspect 'frame@COMMIT#ID'` to check the evidence and suggested test.

Review and commit the consumer’s `.atlas/dependencies/frame.md` with the project. It contains the pinned lessons and specialist metadata. A colleague can read it in a fresh checkout without access to the publisher, an installation or a service. Use `"$atlas" dependency update frame "$publisher" NEW_PIN` for a reviewed replacement or `"$atlas" dependency remove frame` to remove the local copy. Review the diff before sharing.

For the [retrieval comparison](../../docs/frame-benchmark.md), add `--cli "$atlas"` to exercise this portable dependency route. Omitting it keeps the original private-attachment comparison. The benchmark accepts only its inspected fixtures in fresh temporary projects.

## Maintain the evidence

Edit the Markdown as the single source. Keep each section in the existing format with one line per field. In `When`, backtick each exact condition, e.g. `platform=windows|macos`. A pipe separates alternative values and distinct keys must all match. Unquoted prose describes other assumptions a contributor must still check. The heading pairs a decision with its outcome. Reuse the decision name for mutually exclusive outcomes. The seed script uses one atomic contribution of up to 32 lessons.

When updating to another FRAME revision, review each source range, update both the Markdown header and `REVISION` in [seed.py](seed.py), then rerun the [comparison](../../docs/frame-benchmark.md). Keep the fixture hashes with any reported results. The comparison's fictional kiosk policies are separate and never enter this specialist.
