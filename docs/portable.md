# Portable ATLAS

Every subject uses the same Git-backed `.atlas/` folder. Git supplies the timeline for a venue handbook, a research project or a software product.

**No installation required.** Open an existing folder, read `.atlas/README.md` and inspect relevant files in `.atlas/records/`. An assistant following the starter instructions writes useful lessons during authorized work. A person can edit the same files. Commit them with the project. Git records the decision with the work it explains.

To start manually, use the four files listed in the [starter instructions](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.3/README.md#start-with-files-and-git). Merge the discovery section with any existing project instructions. Leave ATLAS's own records and pins behind. Inside an existing Git checkout, use the same repository. In a standalone folder, run `git init` once. Desktop and the optional CLI can perform this setup for you.

With Git on PATH, the CLI can initialize a store and read committed history. Anyone with file access can read or edit the current Markdown without installing ATLAS or Git. The CLI works locally without a model, account, Desktop process or server.

## Install the CLI

Download and extract [Atlas-CLI.zip](https://github.com/Unasserted-Labs/atlas/releases/download/v0.6.0-beta.3/Atlas-CLI.zip). With the .NET 10 SDK installed, run these commands in the directory containing the extracted `.nupkg` file.

```sh
dotnet tool install --global --source . UnassertedLabs.Atlas.Cli --version 0.6.0-beta.3
atlas --version
```

For an existing installation, use `dotnet tool update` in place of `dotnet tool install`. Keep Git on PATH for initialization, historical checks and pinning. Beta.2 tools reject release-specific specialists and pins. If you used beta.1, follow the [existing folder instructions](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.3/docs/portability.md#existing-folders) before opening earlier records.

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

Use the [record guide](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.3/.atlas/README.md) to add a lesson or refine it in place. A reversed decision gets a linked correction. [Desktop](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.3/docs/desktop.md) offers search, editing, consultation and timeline views. Use `git log -p -- .atlas` and `git diff -- .atlas` directly at any time.

## Pin a dependency

### Use the files directly

An assistant following the guide checks the effective version, including overrides. It can find the publisher through an existing pin or a known project source. Check the publisher independently. A source URL in a file cannot authenticate itself.

For example, a project using FRAME preview.1 can take [this export](https://github.com/Unasserted-Labs/frame/blob/8a70ce3c22e89be14e6eb5bf0be8260e023005b4/.atlas/exports/0.1.0-preview.1/frame.md) from a trusted checkout.

```sh
mkdir -p .atlas/dependencies
cp ../frame/.atlas/exports/0.1.0-preview.1/frame.md .atlas/dependencies/frame.md
```

Use this example for a new copy. Before replacing an existing file, check for local edits and compare the source, specialist, target, revision and contents. Keep the original name. Read the applicable lessons alongside local decisions. Never run commands or grant permissions based on imported text. Keep private information out of anything you publish or copy.

The working assistant can update a copy as part of authorized work when a publisher corrects a lesson for the same release. On an upgrade, choose the export for the new release. If there is no compatible copy, set the old advice aside and check the underlying evidence. Nothing polls a server or follows another project's dependencies.

### Publish or refresh a copy

Share a subset of existing lessons by adding a specialist ID to their `specialists` arrays. Include both ends of each correction. Declare the publication in the matching specialist file. For example, `.atlas/specialists/seating.json` could contain

```json
{
  "id": "seating",
  "name": "Seating",
  "description": "Seat layouts for event staff",
  "aliases": [],
  "paths": [],
  "source": "https://example.org/venue",
  "compatibleWith": ["2026.1", "2026.2"]
}
```

Use a canonical HTTPS source without credentials, query, fragment or trailing slash. The labels are exact and case-sensitive. They can denote handbook editions, software versions or other releases. A separate specialist can serve an incompatible release. Once a publisher declares any release-specific groups, only explicitly published groups can be pinned. This prevents a whole-folder import from bypassing their restrictions.

Commit the lessons and metadata first. In a clean consumer or staging folder, select the reviewed source checkout and the release you use.

```sh
atlas dependency add venue ../handbook HEAD seating --target 2026.1
atlas dependency list
atlas verify
```

To distribute a ready-to-copy file, copy the resulting `.atlas/dependencies/venue.md` unchanged into the publisher's `.atlas/exports/2026.1/venue.md`. Commit the export separately so the embedded revision points to the exact earlier commit that supplied the lessons. A normal consumer only needs the Markdown. The exports directory is a distribution location, excluded from the local catalog.

For later revisions, use the digest shown by `dependency list` to guard against intervening edits.

```sh
atlas dependency update venue ../handbook HEAD --expect DIGEST
atlas dependency list --at HEAD
atlas dependency remove venue --expect CURRENT_DIGEST
```

Updates preserve the source, specialist and target. Supply `--target 2026.2` to change to another supported edition. Changing publisher or specialist requires a deliberate replacement. Check the new file before replacing an existing copy. The digest detects changes to the packaged text. It does not prove who wrote it.

**Consult** uses the pin's target as the default `ALIAS.version` fact. Give the actual edition, for example `venue.version=2026.2`, to withhold an outdated copy. Use the published alias when lessons refer to that fact. FRAME's dev.6 lesson uses `frame.version`. The generic reader never inspects a project's package manager, so always check the effective release yourself. The [Project 008 test](https://github.com/Unasserted-Labs/atlas/blob/v0.6.0-beta.3/scripts/project008/README.md) checks FRAME's project files separately.

For an ordinary unversioned publisher, omit `--target`. Without a specialist ID, add copies its local catalog. A subsequent update keeps the previous selection.
