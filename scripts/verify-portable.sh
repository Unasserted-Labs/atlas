#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
dotnet restore src/Atlas.Cli --locked-mode
dotnet restore tests/Atlas.Portable.Tests --locked-mode
dotnet test tests/Atlas.Portable.Tests --no-restore -c Release
dotnet pack src/Atlas.Cli --no-restore -c Release -o "$scratch/packages"
dotnet tool install --tool-path "$scratch/bin" --source "$scratch/packages" UnassertedLabs.Atlas.Repository --version 0.1.0-preview.5
export PATH="$scratch/bin:$PATH"
python3 scripts/project005/smoke.py
