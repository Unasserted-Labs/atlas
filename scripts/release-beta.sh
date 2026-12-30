#!/usr/bin/env bash
# A release merge has the subject "Release ATLAS vX.Y.Z-beta.N (#PR)".
# Only use the two successful main workflows for this exact commit.
set -euo pipefail
subject="$(git log -1 --format=%s)"
[[ "$subject" =~ ^Release\ ATLAS\ (v[0-9]+\.[0-9]+\.[0-9]+-beta\.[0-9]+)(\ \(#[0-9]+\))?$ ]] || exit 1
tag="${BASH_REMATCH[1]}"
test "$(git rev-parse HEAD)" = "$GITHUB_SHA"
test -s "releases/$tag.md"
test "$(jq -r .version src/Atlas.Web/package.json)" = "${tag#v}"
api="repos/$GH_REPO"

for attempt in {1..60}; do
    run=$(gh api "$api/actions/workflows/ci.yml/runs?event=push&head_sha=$GITHUB_SHA&branch=main&per_page=1" --jq '.workflow_runs[0]')
    status=$(jq -r '.conclusion // "pending"' <<<"$run")
    case "$status" in
        success) break ;;
        pending) sleep 15 ;;
        *) echo "Build and verify ended with $status" >&2; exit 1 ;;
    esac
done
test "$status" = success
jq -e --arg sha "$GITHUB_SHA" '.head_sha == $sha and .head_branch == "main" and .event == "push"' <<<"$run"
ci=$(jq -r .id <<<"$run")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir "$work/out" "$work/verify"
for id in "$GITHUB_RUN_ID" "$ci"; do
    gh api "$api/actions/runs/$id/artifacts?per_page=100" > "$work/$id.json"
done
for name in AtlasDesktop-linux-x64 AtlasDesktop-win-x64 Atlas-linux-x64 Atlas-win-x64 Atlas-CLI; do
    id="$GITHUB_RUN_ID"
    if [[ "$name" == Atlas-CLI ]]; then id="$ci"; fi
    info=$(jq -ce --arg name "$name" '[.artifacts[] | select(.name == $name and .expired == false)] | select(length == 1) | .[0]' "$work/$id.json")
    digest=$(jq -er .digest <<<"$info")
    gh api "$api/actions/artifacts/$(jq -r .id <<<"$info")/zip" > "$work/input.zip"
    echo "${digest#sha256:}  $work/input.zip" | sha256sum -c -
    unzip -tq "$work/input.zip"
    if [[ "$name" == *-linux-x64 ]]; then
        unzip -p "$work/input.zip" "$name.tar.gz" > "$work/out/$name.tar.gz"
        tar -tzf "$work/out/$name.tar.gz" > "$work/list"
        exe=Atlas
        if [[ "$name" == AtlasDesktop-* ]]; then exe="$name/AtlasDesktop"; fi
        grep -Fx "$exe" "$work/list"
    else
        unzip -Z1 "$work/input.zip" > "$work/list"
        if [[ "$name" == Atlas-CLI ]]; then
            for package in Cli Cli.Core; do
                grep -Fx "UnassertedLabs.Atlas.$package.${tag#v}.nupkg" "$work/list"
            done
        else
            grep -Fx "${name%-win-x64}.exe" "$work/list"
        fi
        mv "$work/input.zip" "$work/out/$name.zip"
    fi
done
# A starter contains only the public guide, schema and ignore rules, never our own records.
git archive --format=zip -o "$work/out/Atlas-Starter.zip" HEAD -- \
    AGENTS.md .atlas/README.md .atlas/atlas.json .atlas/.gitignore
unzip -tq "$work/out/Atlas-Starter.zip"
(cd "$work/out" && sha256sum * > SHA256SUMS.txt)

# Do not move an existing tag or replace published files.
test "$(gh api "$api/commits/main" --jq .sha)" = "$GITHUB_SHA"
tags=$(gh api "$api/git/matching-refs/tags/$tag" --jq '.[].ref')
test -z "$tags"
gh release create "$tag" --target "$GITHUB_SHA" --draft --prerelease --title "ATLAS $tag" \
    --notes-file "releases/$tag.md" "$work"/out/*
gh release download "$tag" --dir "$work/verify"
(cd "$work/verify" && sha256sum -c ../out/SHA256SUMS.txt && cmp SHA256SUMS.txt ../out/SHA256SUMS.txt)
gh release edit "$tag" --draft=false --prerelease
gh api "$api/releases/tags/$tag" | jq -e '.prerelease and (.draft == false) and (.assets | length == 7)'
test "$(gh api "$api/commits/$tag" --jq .sha)" = "$GITHUB_SHA"
