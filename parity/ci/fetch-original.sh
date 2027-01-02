#!/usr/bin/env bash
# PA1: fetch a pinned original (a submodule) sparsely — blobs on demand, only the app's subtree and its ancestors'
# files — at the SHA this repository records, then apply the app's AutomationId patch (PA2) in place.
# PA5: the copy lives OUTSIDE this repository, or MSBuild walks up into the fork's Directory.Packages.props (NU1008).
# Spec 910 PL2a: the app's baseline.patch (a named baseline change, §12 A909-4), when there is one, is applied first;
# with a sixth argument the result — the baseline root, without the AutomationId patch — is copied there before the
# AutomationId patch is applied to <dest> (the original's closure). Both patches' SHA-256 are printed and, when
# $GITHUB_OUTPUT is set, exported as baseline_patch_sha256 / automationid_patch_sha256.
# usage: fetch-original.sh <submodule path> <app subtree> <patch file> <project dir relative to the submodule> <dest> [<baseline dest>]
set -euo pipefail
sm=$1; tree=$2; patch=$(cd "$(dirname "$3")" && pwd)/$(basename "$3"); proj=$4; sub=$5; base=${6:-}
baseline=$(dirname "$patch")/baseline.patch
sha=$(git ls-tree HEAD "$sm" | awk '{print $3}')
url=$(git config -f .gitmodules "submodule.$sm.url")
hash() { if [ -f "$1" ]; then (shasum -a 256 "$1" 2>/dev/null || sha256sum "$1") | awk '{print $1}'; else echo none; fi; }
rm -rf "$sub"; mkdir -p "$(dirname "$sub")"
git clone -q --filter=blob:none --no-checkout "$url" "$sub"
git -C "$sub" sparse-checkout set --cone "$tree"
git -C "$sub" checkout -q "$sha"
if [ -f "$baseline" ]; then
  git -C "$sub" apply --check --directory="$proj" "$baseline"
  git -C "$sub" apply --directory="$proj" "$baseline"
  echo "baseline change applied to $proj:"; git -C "$sub" diff --stat
fi
if [ -n "$base" ]; then
  rm -rf "$base"; mkdir -p "$(dirname "$base")"
  cp -R "$sub" "$base"
  echo "baseline root $base"
fi
git -C "$sub" apply --check --directory="$proj" "$patch"
git -C "$sub" apply --directory="$proj" "$patch"
echo "original $sub @ $sha, patch applied to $proj:"; git -C "$sub" diff --stat
bh=$(hash "$baseline"); ah=$(hash "$patch")
echo "baseline.patch sha256 $bh; AutomationId patch sha256 $ah"
if [ -n "${GITHUB_OUTPUT:-}" ]; then echo "baseline_patch_sha256=$bh" >> "$GITHUB_OUTPUT"; echo "automationid_patch_sha256=$ah" >> "$GITHUB_OUTPUT"; fi
