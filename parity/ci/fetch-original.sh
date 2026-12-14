#!/usr/bin/env bash
# PA1: fetch a pinned original (a submodule) sparsely — blobs on demand, only the app's subtree and its ancestors'
# files — at the SHA this repository records, then apply the app's AutomationId patch (PA2) in place.
# usage: fetch-original.sh <submodule path> <app subtree> <patch file> <project dir relative to the submodule>
set -euo pipefail
sub=$1; tree=$2; patch=$(cd "$(dirname "$3")" && pwd)/$(basename "$3"); proj=$4
sha=$(git ls-tree HEAD "$sub" | awk '{print $3}')
url=$(git config -f .gitmodules "submodule.$sub.url")
rm -rf "$sub"
git clone -q --filter=blob:none --no-checkout "$url" "$sub"
git -C "$sub" sparse-checkout set --cone "$tree"
git -C "$sub" checkout -q "$sha"
git -C "$sub" apply --check --directory="$proj" "$patch"
git -C "$sub" apply --directory="$proj" "$patch"
echo "original $sub @ $sha, patch applied to $proj:"; git -C "$sub" diff --stat
