#!/usr/bin/env bash
# parity.yml's apple job, one platform (ios|mac) × one app (fixture|calculator|weathertwentyone) per runner (V-13:
# one job for everything ran 2 h 15 min). ParityFixture: XAML vs XAML (PC5), vs direct, vs Controls, its launch-selected
# negative controls. An app: its PC (the patched original against itself, with its fixtures) and its patch-built
# negative controls. With CALIBRATE=1, N = 10 calibration of the original too (§4). Mac Catalyst names bundles after
# ApplicationTitle ("Parity Fixture.app"): every path is quoted, arguments are arrays.
set -u
# macOS's bash 3.2 treats "${a[@]}" of an empty array as unbound under set -u: every optional array expands as
# ${a[@]+"${a[@]}"} (run 53206606230 stopped on known[@] and cpx[@])
platform=$1; APP=$2
mkdir -p out
H="$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll"
export APPIUM_HOME=$RUNNER_TEMP/appium/home
(cd "$RUNNER_TEMP/appium" && npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done

if [ "$platform" = ios ]; then
  udid=$(xcrun simctl list devices available -j | python3 -c 'import json,sys; d=json.load(sys.stdin)["devices"]; print(next(x["udid"] for r in sorted(d, reverse=True) if "iOS-27" in r for x in d[r] if x["name"]=="iPhone 18 Pro"))')
  xcrun simctl boot "$udid" || true; xcrun simctl bootstatus "$udid" -b
  target=(--platform ios --udid "$udid" --wdaport 8120); tfm=net11.0-ios/iossimulator-arm64
else
  target=(--platform mac --systemport 10120); tfm=net11.0-maccatalyst/maccatalyst-arm64
fi
log() { echo "$platform $APP $1: exit $2 ($3s)" | tee -a out/summary.txt; }
# diagnostics (run 53206606230: on Mac both the original's .app and the harness were missing at this point)
echo "harness: $(ls -la "$H" 2>&1)"
echo "apps under the original: $(find "$RUNNER_TEMP/orig" -maxdepth 12 -name '*.app' -type d 2>/dev/null | head -5 | tr '\n' ' ')"

# K1: the profile's MAUI version — the fork's workload for the fixture, the pinned one for the originals
if [ "$APP" = fixture ]; then mv=$(dotnet msbuild parity/fixture/ParityFixture/ParityFixture.csproj -getProperty:MauiVersion -p:TargetFramework=net11.0-ios | tr -d '[:space:]'); else mv=11.0.0; fi
read -r -a px <<< "$PIXEL_ARGS"; read -r -a cpx <<< "${CONTROL_PIXEL_ARGS:-}"
if [ "$APP" = fixture ]; then
  app=$(ls -d "$GITHUB_WORKSPACE/parity/fixture/ParityFixture/bin/Release/$tfm"/*.app | head -1)
  common=("${target[@]}" --maui-version "$mv" --original "$app" --original-variant xaml --flows "$(ls "$GITHUB_WORKSPACE"/parity/fixture/flows/bin/Release/net11.0/FixtureFlows.dll)"
    --manifest parity/fixture/manifest.json --observability parity/observability.json)
  for port in xaml direct controls; do
    s=$(date +%s)
    known=(); [ $port = xaml ] || known=(--known-missing parity/fixture/known-missing.json)
    dotnet "$H" run "${common[@]}" --port-variant $port ${known[@]+"${known[@]}"} ${px[@]+"${px[@]}"} --out out/run-xaml-vs-$port < /dev/null
    log "xaml vs $port" $? $(( $(date +%s)-s ))
  done
  # rev 3.10: the launch check's control — the port expected as a variant that doesn't exist must fail as `launch`
  dotnet "$H" run "${common[@]}" --port-variant xaml --flow fields --control-launch-mismatch --out out/launch-mismatch < /dev/null
  rc=$?; log "launch-mismatch ($(grep -rho '"kind": *"launch"' out/launch-mismatch | head -1 || true))" $rc 0
  s=$(date +%s)
  dotnet "$H" controls "${common[@]}" ${cpx[@]+"${cpx[@]}"} --port-variant xaml --mutants parity/fixture/mutants.json --default-thresholds parity/thresholds/floors.json --out out/controls < /dev/null
  log controls $? $(( $(date +%s)-s ))
else
  source parity/ci/app-env.sh "$APP"
  app=$(ls -d "$RUNNER_TEMP/orig/maui-samples/$PROJ_DIR/bin/Release/$tfm"/*.app | head -1)
  # shellcheck disable=SC2206
  common=("${target[@]}" --maui-version "$mv" --bundle "$BUNDLE" --app-name "$APP" --flows "parity/apps/$APP/flows/bin/Release/net11.0/Flows.dll"
    --manifest "parity/apps/$APP/manifest.json" --observability parity/observability.json $CLOCK_ARGS)
  s=$(date +%s)
  dotnet "$H" run "${common[@]}" --original "$app" ${px[@]+"${px[@]}"} --out out/pc < /dev/null
  log PC $? $(( $(date +%s)-s ))
  if [ -d "$RUNNER_TEMP/mutants" ]; then
    mkdir -p "$RUNNER_TEMP/mutant-apps"
    for d in "$RUNNER_TEMP"/mutants/*/; do
      n=$(basename "$d"); m=$(ls -d "$d"src/"$PROJ_DIR"/bin/Release/$tfm/*.app 2>/dev/null | head -1)
      [ -n "$m" ] && echo "$m" > "$RUNNER_TEMP/mutant-apps/$n.path"
    done
    s=$(date +%s)
    dotnet "$H" controls "${common[@]}" ${cpx[@]+"${cpx[@]}"} --original "$app" --mutants "parity/apps/$APP/mutants/mutants.json" \
      --mutant-apps "$RUNNER_TEMP/mutant-apps" --default-thresholds parity/thresholds/floors.json --out out/controls < /dev/null
    log controls $? $(( $(date +%s)-s ))
  fi
fi
if [ "${CALIBRATE:-0}" = 1 ]; then
  s=$(date +%s)
  dotnet "$H" calibrate "${common[@]}" --app-name "$APP" $([ "$APP" = fixture ] || echo --original "$app") --n 10 --out out/calibrate < /dev/null
  log calibrate $? $(( $(date +%s)-s ))
fi
