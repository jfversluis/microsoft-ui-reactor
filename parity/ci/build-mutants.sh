#!/usr/bin/env bash
# §5.3: each mutant is a patch on top of the AutomationId patch, built as the "port" in Release, from its own copy of
# the original's fetched subtree. usage: build-mutants.sh <app dir> <submodule> <project dir> <tfm> <out dir>
set -euo pipefail
app=$1; sub=$2; proj=$3; tfm=$4; out=$5
mkdir -p "$out"
# tr: Windows' Python prints CRLF, and a trailing CR ends up in the patch file name.
# a mutant scoped to platforms ("platforms": [...]) is built only for a TFM of one of them
python3 -c "
import json,sys
t=sys.argv[2]
for m in json.load(open(sys.argv[1])):
    ps=m.get('platforms')
    if ps is None or any(p.lower() in t for p in ps): print(m['name'], m['patch'])
" "$app/mutants/mutants.json" "$tfm" | tr -d '\r' |
while read -r name patch; do
  dir="$out/$name"; rm -rf "$dir"; mkdir -p "$dir"; cp -R "$sub" "$dir/src"
  git -C "$dir/src" apply --directory="$proj" "$(pwd)/$app/mutants/$patch" < /dev/null
  # the copy carries the original's build output: prove the mutant is in the source before building it
  if diff -rq -x bin -x obj "$sub/$proj" "$dir/src/$proj" > /dev/null; then echo "mutant $name changed nothing"; exit 1; fi
  s=$(date +%s)
  # shellcheck disable=SC2086
  dotnet build "$dir/src/$proj/$(basename "$proj").csproj" -f "$tfm" -c Release -p:TargetFrameworks="$tfm" -p:MauiVersion=11.0.0 -p:EmbedAssembliesIntoApk=true ${EXTRA_PROPS:-} -nologo -v:q < /dev/null
  echo "mutant $name built in $(( $(date +%s)-s ))s"
done
