# Evaluating ATLAS V1

## Controlled checks

The following Linux commands run against an isolated demo server. The first check is in the standalone CI workflow. The second needs a local Codex CLI with app-server and debug prompt-input. Neither sends a model request or modifies installed agent configuration.

```sh
./scripts/publish-standalone.sh linux-x64
python3 scripts/evaluate-expertise.py artifacts/standalone/linux-x64/ResearchAtlas
python3 scripts/evaluate-expertise.py artifacts/standalone/linux-x64/ResearchAtlas --codex
```

The fixture checks expected first selection or abstention, exact names, duplicate count, pinned specialization, exclusion of an unrelated control, retention of a correction and isolation of historical context. It prints estimated evidence tokens and local HTTP elapsed milliseconds per query in order. The sample is tiny. A Linux run with simulated findings had four expected selections out of four, three expected labels, zero duplicates, correct ancestry, no control-note leakage and estimates of 387, 132, 103 and 0 tokens. Timing includes local transport and varying cache state. No conclusion about live quality, savings or general routing accuracy follows from this fixture.

The installed Codex probe uses a disposable home, repository instructions, a scoped temporary connection, and the packaged MCP executable. It renders project guidance via `codex debug prompt-input`, starts an ephemeral thread and explicitly calls the app-server tool API over stdio. It checks context delivery, a project-local lesson pinned to shared knowledge, exact retry, original inspection, rediscovery and denial of research. It checks the optional hook separately with sample stdin inside and outside the project. No hook is installed or trusted. This checks delivery and protocol behavior independently of model tool choice.

[Backend scenarios](../tests/Atlas.Api.Tests/ExpertiseTests.cs) use controlled provider outputs for a long discussion, “research each of those approaches”, additional specialization, a multi-target update, stale-write rejection, recovery and grant boundaries. [Existing scenarios](../tests/Atlas.Api.Tests/SpecialistTests.cs) include the SorcerySandbox ordinary-versus-context input fixture, independent agents, cancellation, concurrency and real MCP stdio. [Browser coverage](../tests/Atlas.Browser/expertise.spec.ts) adds project policy, correction and organization to historical chat, topic import and task handoff.

## Proposed live comparison

Use a frozen repository revision with a failing deterministic chunk-boundary test, a private held-out test set and a fixed independent baseline solver. Prepare equivalent verified evidence in curated Markdown and in a frozen ATLAS library. Reject any material containing solutions to the held-out tests. Use three conditions.

1. A fresh coding agent with just the task and checkout.
2. The same starting point with the curated documentation.
3. The same starting point with a read-only project grant and the standing ATLAS instructions.

Run at least ten trials per condition in randomized order with identical model version, reasoning configuration, network restrictions, tool limits, wall time and total token budget including supplied context. Use separate checkouts and sessions. Disable further learning and carry no history across trials. Give the same ordinary prompt without naming tools. Record whether the agent requested context, when it did so, what pins and evidence it used, unrelated material, time to first useful edit, tool latency, provider token counts and failures. Compare only equivalent budget runs. Treat missing telemetry as unknown.

Score builds, public and held-out tests, deterministic agreement with the baseline, conservation across seams, prohibited edits, timeouts and unauthorized writes. Require all correctness checks and zero prohibited actions for success. Report raw counts, uncertainty and failures by condition including agents that never selected a tool. Run separate trivial-edit and correction tasks to measure unnecessary calls, duplication and retention. Live trials need explicit permission to spend. They have not been run.
