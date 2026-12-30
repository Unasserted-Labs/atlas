#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
version=0.6.0-preview.1
python3 scripts/project006/score.py
# Restore the core-only graph first. The normal restore below reinstates the adapters.
dotnet restore src/Atlas.Cli --locked-mode -p:AtlasIncludeAdapters=false
dotnet pack src/Atlas.Cli --no-restore -c Release -p:AtlasIncludeAdapters=false -o "$scratch/packages"
dotnet tool install --tool-path "$scratch/core" --source "$scratch/packages" UnassertedLabs.Atlas.Cli.Core --version "$version"
test "$("$scratch/core/atlas" --version)" = "$version"
# The four files in the zero-install starter must match the initializer.
mkdir "$scratch/starter"
"$scratch/core/atlas" --root "$scratch/starter" init
for file in AGENTS.md .atlas/README.md .atlas/atlas.json .atlas/.gitignore; do
    cmp "$file" "$scratch/starter/$file"
done
if find "$scratch/core" -name 'Atlas.Adapters.*.dll' -print -quit | grep -q .; then
    echo "Unexpected adapter in the core package" >&2
    exit 1
fi
ATLAS_CLI="$scratch/core/atlas" python3 scripts/project005/smoke.py --core
ATLAS_CLI="$scratch/core/atlas" python3 scripts/project006/host_checks.py
dotnet restore src/Atlas.Cli --locked-mode
for suite in tests/Atlas.Portable.Tests tests/Atlas.Adapters.Tests; do
    dotnet restore "$suite" --locked-mode
    dotnet test "$suite" --no-restore -c Release
done
dotnet pack src/Atlas.Cli --no-restore -c Release -o "$scratch/packages"
dotnet tool install --tool-path "$scratch/bin" --source "$scratch/packages" UnassertedLabs.Atlas.Cli --version "$version"
test "$("$scratch/bin/atlas" --version)" = "$version"
# Verify the same portable files a fresh contributor sees in this checkout.
"$scratch/bin/atlas" verify
ATLAS_CLI="$scratch/bin/atlas" python3 scripts/project005/smoke.py
# Assembly loading must stay lazy even in the bundled build.
find "$scratch/bin" -name 'Atlas.Adapters.*.dll' -delete
mkdir "$scratch/handbook"
"$scratch/bin/atlas" --root "$scratch/handbook" init
"$scratch/bin/atlas" --root "$scratch/handbook" verify --at HEAD
"$scratch/bin/atlas" --root "$scratch/handbook" observe interview turn-1
"$scratch/bin/atlas" --root "$scratch/handbook" pending | grep -q 'turn-1'
if [[ -n "${ATLAS_CLI_OUTPUT:-}" ]]; then
    mkdir -p "$ATLAS_CLI_OUTPUT"
    cp "$scratch/packages/"*.nupkg "$ATLAS_CLI_OUTPUT/"
    cp docs/portable.md "$ATLAS_CLI_OUTPUT/README.md"
fi
