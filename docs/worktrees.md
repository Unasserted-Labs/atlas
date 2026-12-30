# Explore an earlier decision with Git

In Desktop, open **Timeline** and select a commit affecting the folder's records. **Compare to current** is read-only. To inspect the same history from the folder containing `.atlas/`, use Git directly.

```sh
git log --oneline -- .atlas
git log -p -- .atlas/records/room-capacity.md
```

## Try a change in isolation

From the repository root, choose a commit and a new sibling directory. This creates an ordinary branch and working tree for the experiment.

```sh
git worktree add -b revisit-capacity ../capacity-review COMMIT
```

Replace `COMMIT` with a reviewed Git revision. For an inspection without a new branch, use `git worktree add --detach ../capacity-review COMMIT`. A worktree includes the files committed at that revision. Untracked files and unsaved edits from the original folder stay there.

Open the new worktree in your editor or Desktop. An assistant with file access can follow the project's instructions directly. If you need [agent tools](project-continuity.md), connect the new folder separately and review its permissions. Each connection reads and writes its own working files. Shared commits travel through normal Git merges.

## Finish the experiment

Review `git status --short` in the new worktree. Commit the changes you want to keep and merge or cherry-pick them through your usual workflow. Resolve competing advice as well as textual conflicts. If you connected the worktree, revoke that connection when finished. From the original checkout, run `git worktree remove ../capacity-review` when the worktree is clean.

For local agent forks from an older preview, see [checkpoint export](checkpoint-export.md).
