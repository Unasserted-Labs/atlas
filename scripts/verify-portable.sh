#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
version=0.6.0-beta.2
python3 scripts/project006/score.py
python3 scripts/project008/check.py
dotnet restore tests/Atlas.Portable.Tests --locked-mode
dotnet test tests/Atlas.Portable.Tests --no-restore -c Release
dotnet restore src/Atlas.Cli --locked-mode
dotnet pack src/Atlas.Cli --no-restore -c Release -o "$scratch/packages"

# Use a fresh package cache so a previous build of this version cannot satisfy the install.
package="UnassertedLabs.Atlas.Cli.$version.nupkg"
test -f "$scratch/packages/$package"
NUGET_PACKAGES="$scratch/install-cache" dotnet tool install --tool-path "$scratch/bin" \
    --source "$scratch/packages" UnassertedLabs.Atlas.Cli --version "$version"
test "$("$scratch/bin/atlas" --version)" = "$version"
"$scratch/bin/atlas" verify
python3 tests/Atlas.Portable.Tests/cli_smoke.py "$scratch/bin/atlas" "$scratch/packages/$package"

if [[ -n "${ATLAS_CLI_OUTPUT:-}" ]]; then
    mkdir -p "$ATLAS_CLI_OUTPUT"
    cp "$scratch/packages/$package" "$ATLAS_CLI_OUTPUT/"
    cp docs/portable.md "$ATLAS_CLI_OUTPUT/README.md"
fi
