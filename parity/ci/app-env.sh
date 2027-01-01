#!/usr/bin/env bash
# Exports an app's CI settings from parity/apps/<app>/app.json: SUBTREE, PROJ_DIR, CSPROJ, BUNDLE, ASSEMBLY, CLOCK_ARGS.
# usage: source parity/ci/app-env.sh <app>
app=$1
eval "$(python3 - "$app" <<'PY'
import json, sys
a = json.load(open(f"parity/apps/{sys.argv[1]}/app.json"))
proj = a["projectDir"]
print(f'SUBTREE="{a["subtree"]}"; PROJ_DIR="{proj}"; CSPROJ="{proj}/{a["assembly"]}.csproj"; BUNDLE="{a["applicationId"]}"; ASSEMBLY="{a["assembly"]}"')
print(f'CLOCK_ARGS="{"--clock-hour " + str(a["clockHour"]) if "clockHour" in a else ""}"')
PY
)"
export SUBTREE PROJ_DIR CSPROJ BUNDLE ASSEMBLY CLOCK_ARGS
