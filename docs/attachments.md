# Attach local expertise to a project

This guide covers **Legacy library**. For the default folder workspace see [using .atlas files](desktop.md#working-with-project-knowledge).

Keep a separate writable history for your project and attach one or more trusted local ATLAS snapshots for reference. A read-only project can also use attachments. The owner chooses the stores, the aliases and the exact checkpoints. Agents read them with the existing [project tools](project-mcp.md).

## Attach in the app

1. Open the publishing project’s **Project settings**. Under **Expertise repository**, copy the repository path and local branch head. The branch head is the latest expertise commit on that branch. Choose an earlier reviewed commit if needed.
2. Open the receiving project’s **Project settings** and select **Attach expertise**. Enter an alias such as `frame`, the publisher’s repository path and the full checkpoint ID.
3. Check the alias and pin under **Read-only attachments**. Use **Replace** to change that pin or **Detach** to remove the copy. If another owner changed the pin while the dialog was open, cancel and use **Reload** before retrying.

## Attach with the CLI

Run these commands in the root of an existing [project binding](headless.md). Use the same absolute `--data-dir` as setup if you customized it. Close any ATLAS service using this data directory first, or use that service’s owner API instead. Here `Atlas` stands for the full path to the standalone executable, including `resources/Atlas.exe` in Windows Desktop packages. This avoids selecting the portable `atlas` tool on case-insensitive systems.

The donor must be a trusted local ATLAS Git repository. Choose a full lowercase **expertise commit** from the donor. In another bound folder, `Atlas store` prints the private `repositoryPath` and selected `head`. Use those values for `--from` and `--pin`. If the head is `empty`, first save a checkpoint there. For a [portable clone](portability.md), obtain a reviewed commit with `git -C /absolute/path/to/expertise.git rev-parse main`.

```sh
Atlas attach frame --from /absolute/path/to/expertise.git --pin "$FRAME_PIN"
Atlas attach desktop-policy --from /absolute/path/to/policy.git --pin "$POLICY_PIN"
Atlas attachments
```

Use 1–40 lowercase ASCII letters, digits, underscores or hyphens, starting with a letter. The alias `local` is reserved. Each management command above prints the updated list of aliases and pins as JSON. Check the returned list before using the new specialist.

To upgrade, roll back or remove an attachment, supply the currently installed pin. A stale pin fails without replacing the active snapshot.

```sh
Atlas attach frame --from /absolute/path/to/expertise.git --pin "$NEXT_PIN" --expected-pin "$FRAME_PIN"
Atlas detach frame --expected-pin "$NEXT_PIN"
```

## What travels

- ATLAS stages a shallow copy of the selected checkpoint in private storage, validates the tree, then activates it. Local source files, project knowledge and the donor stay untouched. The donor may subsequently move or change without changing the active view.
- Review the **entire selected tree** before granting access. A checkpoint can retain historical lessons and corrections. Any agent allowed to read the project can inspect attached evidence. The client may send that material to a model provider. Installing a pin verifies its identity and structure, without verifying the accuracy of its advice.
- The binding owns the attachment. A linked worktree starts without the parent’s attachments even when it shares writable expertise. Removing a binding also removes its local attachment copies. Ordinary Git exports of the writable history omit the attachments.
- A change increments the binding’s grant version. Refresh cached pages, begin a new hook session and obtain a fresh composition from the first page. Existing MCP tokens still authenticate and see the new grant on their next call. Use `Atlas rotate` to revoke a manual token. Revoking access cannot withdraw evidence already delivered.
- `atlas_contribute`, local checkpoint IDs and `atlas_history` stay scoped to the writable project. Neither the CLI nor MCP writes back to a donor. If a required copy is missing, repair it by attaching again with its expected pin or detach it.

## Owner API

All paths are relative to `/api/projects/{id}` on the local owner service. Mutations require JSON. The separate agent listener exposes no attachment management operations.

| Method | Path | Body |
| --- | --- | --- |
| GET | `/attachments` | None |
| POST | `/attachments` | `{"alias":"frame","clonePath":"/absolute/path/to/expertise.git","pin":"<40-hex>"}` |
| POST | `/attachments` | Same body with `"expectedPin":"<current-40-hex>"` to replace an existing alias |
| POST | `/attachments/remove` | `{"alias":"frame","expectedPin":"<current-40-hex>"}` |

Successful operations return an array of `{"alias":"frame","pin":"<40-hex>"}` entries sorted by alias. Empty projects return `[]`. Deleting an attachment revokes access before removing the private copy.
