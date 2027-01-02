#!/usr/bin/env bash
# PA1: fetch a pinned original (a submodule) sparsely — blobs on demand, only the app's subtree and its ancestors'
# files — at the SHA this repository records, then apply the app's AutomationId patch (PA2) in place.
# PA5: the copy lives OUTSIDE this repository, or MSBuild walks up into the fork's Directory.Packages.props (NU1008).
# usage: fetch-original.sh <submodule path> <app subtree> <patch file> <project dir relative to the submodule> <dest>
set -euo pipefail
sm=$1; tree=$2; patch=$(cd "$(dirname "$3")" && pwd)/$(basename "$3"); proj=$4; sub=$5
sha=$(git ls-tree HEAD "$sm" | awk '{print $3}')
url=$(git config -f .gitmodules "submodule.$sm.url")
rm -rf "$sub"; mkdir -p "$(dirname "$sub")"
git clone -q --filter=blob:none --no-checkout "$url" "$sub"
git -C "$sub" sparse-checkout set --cone "$tree"
git -C "$sub" checkout -q "$sha"
# PA2c (rev 3.12): a named baseline change beside the AutomationId patch is applied first — the pinned original plus it
# is the baseline root both apps build from — and the AutomationId patch on top
base="$(dirname "$patch")/baseline.patch"
if [ -s "$base" ]; then
  git -C "$sub" apply --check --directory="$proj" "$base"
  git -C "$sub" apply --directory="$proj" "$base"
  echo "baseline change applied: $(shasum -a 256 "$base" | cut -c1-12)"
fi
git -C "$sub" apply --check --directory="$proj" "$patch"
git -C "$sub" apply --directory="$proj" "$patch"
echo "original $sub @ $sha, patch applied to $proj:"; git -C "$sub" diff --stat
