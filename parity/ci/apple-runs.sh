#!/usr/bin/env bash
# parity.yml's apple-runs job, on the iOS simulator and then Mac Catalyst: ParityFixture (XAML vs XAML, vs direct, vs
# Controls, then its launch-selected negative controls) and each app's PC (the patched original against itself, with its
# fixtures). Originals are fetched per app under $RUNNER_TEMP/orig/<app>; bundles are found by glob (Mac Catalyst names
# them after ApplicationTitle).
set -u
mkdir -p out
H="$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll"
FX="$GITHUB_WORKSPACE/parity/fixture/ParityFixture/bin/Debug"
fxflows=$(ls "$GITHUB_WORKSPACE"/parity/fixture/flows/bin/Release/net11.0/FixtureFlows.dll)
export APPIUM_HOME=$RUNNER_TEMP/appium/home
(cd "$RUNNER_TEMP/appium" && npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done

udid=$(xcrun simctl list devices available -j | python3 -c 'import json,sys; d=json.load(sys.stdin)["devices"]; print(next(x["udid"] for r in sorted(d, reverse=True) if "iOS-27" in r for x in d[r] if x["name"]=="iPhone 18 Pro"))')
xcrun simctl boot $udid || true; xcrun simctl bootstatus $udid -b

for platform in ios mac; do
  if [ $platform = ios ]; then
    target=(--platform ios --udid "$udid" --wdaport 8120); tfm=net11.0-ios/iossimulator-arm64
  else
    target=(--platform mac --systemport 10120); tfm=net11.0-maccatalyst/maccatalyst-arm64
  fi
  # arrays: Mac Catalyst names the bundle after ApplicationTitle ("Parity Fixture.app"), and word splitting broke it
  fxapp=$(ls -d "$FX/$tfm"/*.app | head -1)
  fxcommon=("${target[@]}" --original "$fxapp" --original-variant xaml --flows "$fxflows" --manifest parity/fixture/manifest.json --observability parity/observability.json)
  for port in xaml direct controls; do
    s=$(date +%s)
    dotnet "$H" run "${fxcommon[@]}" --port-variant $port $([ $port = xaml ] || echo --known-missing parity/fixture/known-missing.json) --pixels measure --out out/$platform/fixture-xaml-vs-$port < /dev/null
    echo "$platform fixture xaml vs $port: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
  done
  s=$(date +%s)
  dotnet "$H" controls "${fxcommon[@]}" --port-variant xaml --mutants parity/fixture/mutants.json --default-thresholds parity/thresholds/floors.json --out out/$platform/fixture-controls < /dev/null
  echo "$platform fixture controls: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
  for APP in ${APPS:-calculator weathertwentyone}; do
    source parity/ci/app-env.sh $APP
    app=$(ls -d "$RUNNER_TEMP/orig/$APP/maui-samples/$PROJ_DIR/bin/Release/$tfm"/*.app | head -1)
    s=$(date +%s)
    dotnet "$H" run "${target[@]}" --original "$app" --bundle "$BUNDLE" --app-name $APP --flows "parity/apps/$APP/flows/bin/Release/net11.0/Flows.dll" \
      --manifest parity/apps/$APP/manifest.json --observability parity/observability.json $CLOCK_ARGS --pixels measure --out out/$platform/$APP-pc < /dev/null
    echo "$platform $APP PC: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
  done
done

