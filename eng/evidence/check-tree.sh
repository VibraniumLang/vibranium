#!/usr/bin/env bash
# Fails unless the checked-out tree equals the release commit (eng/evidence/release-commit.txt) outside the evidence
# kit's own files, so that a run on a temporary branch is evidence for the release commit.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
release="$(tr -d '[:space:]' < eng/evidence/release-commit.txt)"
[[ "$release" =~ ^[0-9a-f]{40}$ ]] || { echo "release-commit.txt must hold one full commit hash" >&2; exit 1; }
git cat-file -e "$release^{commit}" 2>/dev/null || git fetch --no-tags --depth=1 origin "$release"
changed="$(git diff --name-only "$release" HEAD -- . ':(exclude)eng/evidence/**' ':(exclude,glob).github/workflows/evidence-*.yml')"
if [[ -n "$changed" ]]; then
    printf 'the tree differs from release commit %s outside the evidence kit:\n%s\n' "$release" "$changed" >&2
    exit 1
fi
echo "tree equals release commit $release outside the evidence kit"
if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
    printf 'Release commit under test: `%s` (the tree is identical outside the evidence kit).\n\n' "$release" >> "$GITHUB_STEP_SUMMARY"
fi
