# Back up and share a managed ATLAS library

This guide covers **Legacy library**. For the default folder workspace see [using .atlas files](desktop.md#working-with-project-knowledge).

For a project’s own `.atlas/` folder, [commit the Markdown and clone the project](portable.md#save-and-revisit-a-decision). The steps below cover the independent library used by registered clients.

The managed bare Git repository contains readable `specialists/<id>.json`, `lessons/<id>.json` and `checkpoint.json` files. Each substantive checkpoint advances one branch by one commit. If the selected folder is a Git checkout root, the checkpoint can also record its source revision. An ATLAS pin refers to an **expertise commit**, which may describe a different code revision from your current checkout. Working tree cleanliness is unknown. Recheck conditions, source changes and missing evidence.

1. Copy the repository path under **Project settings**. For a full local copy with every branch, use a local Git CLI to run `git clone --bare --no-local "<repository path>" my-expertise.git`.
2. Choose **Add project** for a different project folder and supply the absolute path to your trusted copy. ATLAS copies local branches into an independent repository and issues a fresh token. A regular clone supplies its local branches only. Import requires a nonempty main branch.
3. Review the findings before reuse. The clone carries references to source files, not their contents. It does not establish a sync relationship. Use ATLAS for writes. Arbitrary edits and Git merges can invalidate lesson relationships.

Credentials, host state, grant permissions and retry receipts stay outside history. The search index rebuilds from the pinned Git tree. Review all revisions before sharing. A correction leaves earlier text in Git. Removing a project deletes its managed data. Back it up first.
