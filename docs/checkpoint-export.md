# Preserve local checkpoints from an earlier v0.6 preview

This export is only for earlier private checkpoint refs. Some preview builds also wrote local Git refs for agent checkpoints and forks. A fork may contain work that never reached the working files. A normal clone of the project usually omits these refs.

Stop old clients and keep a private backup of the original checkout, including its Git metadata. For linked worktrees, include the common repository. In the **original checkout**, check for local tips.

```sh
git for-each-ref --format='%(refname) %(objectname)' refs/atlas/
```

If this prints nothing, there are no visible checkpoint refs to export here. Check other machines and clones separately. For a **v0.5 private library**, follow [the migration guide](migration.md).

## Export once

Run the standalone `Atlas` or `Atlas.exe` application. Supply absolute local paths without symbolic links or junctions. Choose a new directory under an existing private parent outside all repositories and ATLAS stores. On Windows, restrict the parent to your account.

```sh
Atlas export-checkpoints --from /work/project --to /private/checkpoints.git
```

This copies **every** local `refs/atlas/` history in the containing repository, including other subfolders and forks. The result is an independent bare Git repository. Each tip becomes a numbered branch retaining its original Git ID and ancestry. The private `atlas-checkpoints.json` file at the archive root lists each `source` ref, destination `branch` and `commit`. Keep that file with the archive. Cloning the archive copies the branches but omits the map.

Review this archive as sensitive data. It includes all reachable content, potentially including old drafts, removed evidence and project files. Back up uncommitted work and private application settings separately. Export leaves the source files, index, branches and original checkpoint refs untouched. Current ATLAS uses the working files and ordinary Git commits. It never needs this archive to run.

## Verify and recover a lesson

```sh
git -C /private/checkpoints.git fsck --full
git -C /private/checkpoints.git for-each-ref --format='%(refname) %(objectname)' refs/heads/
git -C /private/checkpoints.git log --all --graph --oneline
git -C /private/checkpoints.git ls-tree -r --name-only checkpoint-000001 -- .atlas
```

Compare the map with both ref lists. To recover a lesson, use the mapped branch or an older commit with `git show`, for example `git -C /private/checkpoints.git show checkpoint-000001:.atlas/records/room-capacity.md`. Review the evidence, then bring the relevant parts into the project's working files using the current record format. Commit changes through the usual Git workflow.

An existing target, shallow source, grafts or broken history stops export. Keep the original and resolve problems on a private backup. An interrupted process can leave a private `.atlas-export-…` directory beside the destination. Only the final directory has passed verification.
