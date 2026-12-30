# Consult expertise from another folder

Both options use a reviewed Git snapshot from a trusted local source. Neither writes back to the publisher. Choose based on who should receive the copy.

| | Pinned dependency | Private attachment |
| --- | --- | --- |
| Set up in Desktop | **Specialists → Pin dependency** | **Agent tools → Project settings → Attach expertise** |
| Contents | Accepted and superseded records from one specialist or the whole store, plus specialist metadata | A shallow copy of the selected checkpoint. Its evidence can include drafts and history |
| Where it lives | `.atlas/dependencies/ALIAS.md` in the consumer | Private ATLAS data for one connection |
| Where to consult | Folder **Consult**, portable CLI and the default agent checkpoint branch | **Agent tools → Explorer → Consult project and attached specialists** and MCP |
| How it travels | Commit the copy with the project | Each connection needs its own grant and copy |

Use a different alias for each source, including private attachments. `local` is reserved. A duplicate alias can prevent a combined consultation. A pin identifies a snapshot. It cannot verify the truth or suitability of a recommendation.

## Pin a dependency for the project

1. In the publisher, review the records, their evidence and any proposed corrections. Commit the intended files and copy the Git commit ID. Uncommitted edits and the publisher's own dependencies are excluded.
2. In the receiving folder, open **Specialists → Pinned dependencies → Pin dependency**. Supply an alias, the source folder, the Git revision and optionally one **Specialist ID**. An ID selects the records linked directly to that specialist. Check the resulting copy before sharing. A publisher with only proposals has no accepted advice to transfer.
3. Use **Consult** with confirmed facts. Inspect `.atlas/dependencies/ALIAS.md` and commit it with the project. The copy works without a connection or the original checkout. Use **Update** or **Remove** to change it. An update retains a previous single-specialist selection when the ID is omitted.

The [portable CLI](portable.md) offers the same operations. This example uses a dedicated [FRAME publication](../specialists/frame/README.md). From the consumer folder, set `publisher` to the local checkout and `pin` to the full commit you reviewed.

```sh
atlas dependency add frame "$publisher" "$pin"
atlas dependency list
atlas context --task "Which tray surface?" --fact platform=macos --fact content=commands
```

Use `atlas dependency update frame "$publisher" "$next_pin" --expect "$digest"` for an upgrade or rollback, or `atlas dependency remove frame --expect "$digest"` for removal. Obtain the current digest from `dependency list` before each change. A stale digest fails. Restore a damaged copy from Git before updating it. Editing the generated Markdown by hand breaks its integrity check.

## Attach privately in Desktop

1. In the publisher's **Agent tools → Project settings → Expertise repository**, copy **Repository path** and **Local branch head**. Choose an earlier reviewed checkpoint if needed. A dedicated checkout with a committed root `.atlas/` can also supply a Git commit. Review the entire selected tree, including any superseded or unapproved material. Prefer a dedicated publication if the source repository also contains private project files.
2. In the receiver's **Agent tools → Project settings → Read-only attachments**, select **Attach expertise**. Enter an alias such as `frame`, the publisher's repository path and the full 40-character lowercase checkpoint ID. A read-only agent connection can consult an owner-approved attachment.
3. Confirm the alias and pin. Choose **Replace** for another checkpoint or **Detach** to remove the private copy. If another owner changed the pin, cancel and use **Reload** before retrying.

## Attach privately with the standalone executable

Run these commands at the root of an existing [project connection](headless.md). Use the same absolute `--data-dir` as setup if customized. Close any ATLAS service holding the directory or use the owner API below. Here `Atlas` stands for the standalone executable's full path. The portable `atlas` CLI manages folder dependencies.

In a connected publishing folder, `Atlas store` prints the repository path and selected head. A head of `empty` has no checkpoint to share. Use the returned values for `--from` and `--pin` in the receiving folder. For a dedicated Git publication, use its checkout path and reviewed commit.

```sh
Atlas attach frame --from "$publisher" --pin "$pin"
Atlas attachments
Atlas attach frame --from "$publisher" --pin "$next_pin" --expected-pin "$pin"
Atlas detach frame --expected-pin "$next_pin"
```

Private aliases use 1–40 lowercase ASCII letters, digits, underscores or hyphens, starting with a letter. Management commands print the current aliases and pins. Replacing or detaching requires the installed pin. A stale pin leaves the active snapshot unchanged.

## Access and review

ATLAS validates a private copy before activating it. Changes to the publisher leave that copy unchanged. Anyone with access to the receiving connection can inspect the attached evidence and their client may send it to a model provider. **The attachment is available across sessions authorized for that connection.** A new linked worktree starts without the original connection's private attachments. Disconnecting removes its private copies. Forgetting a folder only removes the shortcut.

A private attachment change updates the grant version. Start a new hook session and restart paged queries. Existing MCP tokens still authenticate against the new grant unless revoked. Use `Atlas rotate` to replace a manual token. Revocation cannot withdraw evidence already delivered. Private attachments remain independent of the receiving project's `head`, `atlas_history` and working files. Folder dependencies are part of the checkpoint snapshot. See [consulting multiple stores](project-mcp.md#consulting-multiple-stores).

## Owner API

Paths are relative to `/api/projects/{id}` on the local owner service. Mutations require JSON. The agent listener exposes no attachment management operations.

| Method | Path | Body |
| --- | --- | --- |
| GET | `/attachments` | None |
| POST | `/attachments` | `{"alias":"frame","clonePath":"/absolute/path/to/publisher","pin":"<40-hex>"}` |
| POST | `/attachments` | Same body with `"expectedPin":"<current-40-hex>"` to replace an existing alias |
| POST | `/attachments/remove` | `{"alias":"frame","expectedPin":"<current-40-hex>"}` |

Successful operations return an array of `{"alias":"frame","pin":"<40-hex>"}` entries sorted by alias. An empty list is `[]`.
