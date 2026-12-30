# Continuing from a historical checkpoint

For an earlier version of the folder's committed records, open **Timeline**, select a Git commit and use **Compare to current**. This read-only view leaves the working files and agent connection alone.

For an earlier tool session, open **Agent tools → Checkpoints → Inspect checkpoint**. A checkpoint records the expertise available at that point. A separate source revision, when present, identifies the code commit. The IDs can differ.

## Select the knowledge for a session

- To restrict agent reads to the selected checkpoint and its ancestors, choose **Pin for Codex**, then start a fresh thread. A pin blocks contributions through the connection. It leaves ordinary files and the Git checkout unchanged. Private attachments still follow the current grant. Use **Unpin and return to branch** to resume.
- To explore a different decision, choose **Fork** and give the new checkpoint branch a name. Forking leaves the current connection on its previous branch. Choose the new branch in **Expertise branch** and confirm the switch if this connection should follow it.
- The default checkpoint branch `main` follows the original folder's working records. Other checkpoint branches advance local Git references under `refs/atlas/` without publishing into the working folder. A checkpoint branch switch leaves the checked-out source branch alone. Review useful changes from a fork before carrying them into the working records and committing them with Git.

## Connect a source worktree

Use a trusted Git checkout at the project root. **Worktree** appears when ATLAS has a source revision and a checkpoint branch whose tip matches the selected checkpoint. If necessary, fork the checkpoint first. A session based on an earlier file edit alone may have no recorded source revision.

1. Choose **Worktree** and the checkpoint branch. Reusing a branch shares future checkpoints with every connection on it. Pick a fork for an isolated experiment.
2. For **Create worktree**, enter a new absolute local directory outside the source repository, existing connections and ATLAS data. Its parent must exist and the path must have no symbolic links or junctions. Alternatively, select **Register an existing worktree** for another linked checkout of the same repository. Check its source revision yourself. Registration leaves its existing files unchanged.
3. Save the separate token privately. The new connection starts read-only and has its own Codex setup, permissions and private attachments. Check the **Worktree linked to** path in **Agent tools** before enabling **Let Codex save proposals** in **Project settings**.

**Records** always opens the selected worktree's own files. A linked **Agent tools** connection uses the original folder's checkpoint history. Writes through a shared `main` connection can therefore change the original folder's `.atlas/` files. A fork keeps its changes in the checkpoint branch. Neither route automatically copies changes into the linked checkout's working files.

## What can be reproduced

A newly created worktree uses a detached HEAD at the recorded full local commit. Your original checkout, staged changes and uncommitted files remain in place. Create a Git branch in the new worktree before committing changes you want to keep.

- Git must have the recorded commit and its required objects locally. If they are missing, you can still inspect the checkpoint. ATLAS cannot recover uncommitted changes or untracked files. Unknown working tree status does not establish that the original checkout was clean.
- ATLAS uses an isolated index without repository checkout hooks or configured smudge filters. Files may contain Git LFS pointers. Submodules remain uninitialized. Check project setup before building.
- After an interruption, inspect the destination and run `git worktree list` in the original checkout before retrying. ATLAS leaves partial destinations for inspection.
- Disconnect linked projects before the original project. Disconnecting preserves the Git worktree and checkpoint branches. **Forget folder** alone leaves the connection active.
