# Check the FRAME specialist against the managed APIs

Use Linux x64, Python 3.10+, .NET SDK 10 and a trusted checkout of [FRAME at 05ca105](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85). From ATLAS, give the script the checkout path.

```sh
python3 scripts/frame_api_check/run.py ../frame
```

The script checks a SHA-256 digest of the required FRAME build inputs after normalizing line endings. It runs FRAME's `eng/pack.py --probe` in temporary storage, publishes the consumer against these local packages and runs it. Expect 12 `PASS` lines and a zero exit code.

- Four checks cover copying and mapping the matching bridge script, strict versus permissive JSON, and storage and timeout defaults.
- Five use FRAME's CI probe to check document and frontend readiness, close veto, adaptive dismissal, destruction and shutdown.
- Three use [ResumeProbe.cs](ResumeProbe.cs) to observe hide and suspend calls, focus restoring the retained window and the bridge's resume message. FRAME's minimal CI probe tries to read a `value` field on resume, while this message carries `resumed`. The local test double records these calls and messages without interpreting a reply.

Tray, renderer-session and file-picker calls also compile. The checks run without native UI, browser, picker or renderer processes. They exercise a hand-written consumer. Keep them separate from the [retrieval and model benchmark](../../docs/frame-benchmark.md).
