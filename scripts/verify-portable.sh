#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
# Restore the core-only graph first. The normal restore below reinstates the adapters.
dotnet restore src/Atlas.Cli --locked-mode -p:AtlasIncludeAdapters=false
dotnet pack src/Atlas.Cli --no-restore -c Debug -p:AtlasIncludeAdapters=false -o "$scratch/packages"
dotnet tool install --tool-path "$scratch/core" --source "$scratch/packages" UnassertedLabs.Atlas.Cli.Core --version 0.1.0-preview.6
if find "$scratch/core" -name 'Atlas.Adapters.*.dll' | grep -q .; then
    echo "Unexpected adapter in the core package" >&2
    exit 1
fi
mkdir "$scratch/handbook"
"$scratch/core/atlas" --root "$scratch/handbook" init
"$scratch/core/atlas" --root "$scratch/handbook" verify
dotnet restore src/Atlas.Cli --locked-mode
for suite in tests/Atlas.Portable.Tests tests/Atlas.Adapters.Tests; do
    dotnet restore "$suite" --locked-mode
    dotnet test "$suite" --no-restore -c Release
done
dotnet pack src/Atlas.Cli --no-restore -c Release -o "$scratch/packages"
dotnet tool install --tool-path "$scratch/bin" --source "$scratch/packages" UnassertedLabs.Atlas.Cli --version 0.1.0-preview.6
ATLAS_CLI="$scratch/bin/atlas" python3 scripts/project005/smoke.py
# Assembly loading must stay lazy even in the bundled build.
find "$scratch/bin" -name 'Atlas.Adapters.*.dll' -delete
"$scratch/bin/atlas" --root "$scratch/handbook" observe interview turn-1
"$scratch/bin/atlas" --root "$scratch/handbook" pending | grep -q 'turn-1'
