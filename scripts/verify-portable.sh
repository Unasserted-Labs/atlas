#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
version=0.1.0-preview.8
python3 scripts/project006/score.py
# Restore the core-only graph first. The normal restore below reinstates the adapters.
dotnet restore src/Atlas.Cli --locked-mode -p:AtlasIncludeAdapters=false
dotnet pack src/Atlas.Cli --no-restore -c Debug -p:AtlasIncludeAdapters=false -o "$scratch/packages"
dotnet tool install --tool-path "$scratch/core" --source "$scratch/packages" UnassertedLabs.Atlas.Cli.Core --version "$version"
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
