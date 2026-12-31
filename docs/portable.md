# Portable ATLAS

Every subject uses the same Git-backed `.atlas/` folder. Git supplies the timeline for a venue handbook, a research project or a software product.

**No installation required.** Open an existing folder, read `.atlas/README.md` and inspect relevant files in `.atlas/records/`. An assistant following the starter instructions writes useful lessons during authorized work. A person can edit the same files. Commit them with the project. Git records the decision with the work it explains.

To start manually, copy the [starter guide](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/.atlas/README.md), [manifest](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/.atlas/atlas.json) and [ignore rules](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/.atlas/.gitignore) into a new `.atlas/` folder. Leave the original records behind. Point the project's instructions at the guide. Inside an existing Git checkout, use the same repository. In a standalone folder, run `git init` once. Desktop and the optional CLI can perform this setup for you.

With Git on PATH, the CLI can initialize a store and read committed history. Anyone with file access can read or edit the current Markdown without installing ATLAS or Git. The CLI works locally without a model, account, Desktop process or server.

## Install the CLI

Download and extract [Atlas-CLI.zip](https://github.com/Unasserted-Labs/atlas/releases/download/v0.6.0-beta.2/Atlas-CLI.zip). With the .NET 10 SDK installed, run these commands in the directory containing the extracted `.nupkg` file.

```sh
dotnet tool install --global --source . UnassertedLabs.Atlas.Cli --version 0.6.0-beta.2
atlas --version
```

For an existing installation, use `dotnet tool update` in place of `dotnet tool install`. Keep Git on PATH for initialization, historical checks and pinning. If you used beta.1, follow the [existing folder instructions](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/docs/portability.md#existing-folders) before opening earlier records.

To build the package yourself, run `dotnet pack src/Atlas.Cli -c Release -o artifacts/cli` at the repository root and use `--source ./artifacts/cli`.

## Initialize and validate

```sh
atlas init
atlas verify
atlas verify --at HEAD
```

Use `atlas --root DIRECTORY` before the command to target another existing directory. Initialization writes the starter and a short discovery block in `AGENTS.md`. Use `atlas init --no-guide` to leave that file alone. If an existing block has custom wording, keep it and review any update manually.

A containing Git checkout keeps its index, branches and existing changes. Review and commit the new files yourself. Outside a checkout, initialization creates a repository at the selected root with a metadata-only first commit. Inspect untracked files and private settings before staging anything else. The first commit omits lessons and local instructions. A folder copied without Git history is readable as files.

Check the current files with `atlas verify`. Historical checks take a Git revision and only see committed files. Exit code 0 means no findings, 1 indicates review findings and 2 indicates an invalid command, invalid data or an operation failure. Check sources, rationale and scope yourself. Validation cannot establish whether a decision is true.

Use the [record guide](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/.atlas/README.md) to add a lesson or refine it in place. A reversed decision gets a linked correction. [Desktop](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/docs/desktop.md) offers search, editing, consultation and timeline views. Use `git log -p -- .atlas` and `git diff -- .atlas` directly at any time.

## Pin a dependency

Review a trusted local publisher checkout and the material you have permission to copy. Supply the revision and optionally a specialist ID.

```sh
atlas dependency add venue ../handbook HEAD rooms
atlas dependency list
atlas dependency list --at HEAD
atlas dependency update venue ../handbook HEAD --expect DIGEST
atlas dependency remove venue --expect DIGEST
```

Replace `DIGEST` with the current digest from the list before each change. The optional guard rejects an intervening edit. Without a specialist ID, add includes all specialists and update retains the previous selection. The reviewed copy in `.atlas/dependencies/venue.md` works offline. Inspect the diff and commit it with the project. A later change in the publisher has no effect until you update explicitly.

For earlier versions see [existing folders](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.2/docs/portability.md#existing-folders).
