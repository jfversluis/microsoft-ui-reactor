#!/usr/bin/env bash
# ParityFixture's end-to-end runs on the Android emulator (run by parity.yml's fixture-android job inside
# android-emulator-runner): settle the launcher ANR (a known hazard), start Appium, run XAML vs each variant.
set -u
mkdir -p out
adb shell settings put global hide_error_dialogs 1
for i in $(seq 1 24); do f=$(adb shell dumpsys window | grep -m1 mCurrentFocus); echo "$i $f"; echo "$f" | grep -q -i 'not responding' && adb shell input keyevent KEYCODE_ENTER; sleep 5; done
(cd "$RUNNER_TEMP/appium" && APPIUM_HOME="$RUNNER_TEMP/appium/home" npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done
apk=$(ls "$GITHUB_WORKSPACE"/parity/fixture/ParityFixture/bin/Release/net11.0-android/*-Signed.apk | head -1)
flows=$(ls "$GITHUB_WORKSPACE"/parity/fixture/flows/bin/Release/net11.0/FixtureFlows.dll)
mv=$(dotnet msbuild parity/fixture/ParityFixture/ParityFixture.csproj -getProperty:MauiVersion -p:TargetFramework=net11.0-android | tr -d '[:space:]')
for port in xaml direct controls; do
  dotnet "$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll" run --platform android --original "$apk" \
    --original-variant xaml --port-variant $port --udid emulator-5554 --flows "$flows" --manifest parity/fixture/manifest.json \
    --observability parity/observability.json $([ $port = xaml ] || echo --known-missing parity/fixture/known-missing.json) $PIXEL_ARGS --maui-version "$mv" --out out/run-xaml-vs-$port
  echo "xaml vs $port: exit $?" | tee -a out/summary.txt
done
# rev 3.10: the launch check's control — the port expected as a variant that doesn't exist must fail as `launch`
dotnet "$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll" run --platform android --original "$apk" \
  --original-variant xaml --port-variant xaml --udid emulator-5554 --flows "$flows" --manifest parity/fixture/manifest.json \
  --observability parity/observability.json --flow fields --control-launch-mismatch --maui-version "$mv" --out out/launch-mismatch < /dev/null
echo "launch-mismatch: exit $? ($(grep -rho '"kind": *"launch"' out/launch-mismatch | head -1 || true))" | tee -a out/summary.txt
# §5.3: ParityFixture's negative controls, selected at launch (rev 2.7), each against the XAML variant.
dotnet "$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll" controls --platform android --original "$apk" \
  --original-variant xaml --port-variant xaml --udid emulator-5554 --flows "$flows" --manifest parity/fixture/manifest.json \
  --observability parity/observability.json --mutants parity/fixture/mutants.json --default-thresholds parity/thresholds/floors.json $CONTROL_PIXEL_ARGS --maui-version "$mv" --out out/controls < /dev/null
echo "controls: exit $?" | tee -a out/summary.txt
if [ "${CALIBRATE:-0}" = 1 ]; then
  dotnet "$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll" calibrate --platform android --app-name fixture --maui-version "$mv" --original "$apk" \
    --original-variant xaml --udid emulator-5554 --flows "$flows" --manifest parity/fixture/manifest.json --observability parity/observability.json --n 10 --out out/calibrate < /dev/null
  echo "calibrate: exit $?" | tee -a out/summary.txt
fi
# V-2 on the button role's text (the fixture's fx_target text now flips): three launches, analysed in place.
dotnet "$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll" premises --platform android --server http://127.0.0.1:4723 --app "$apk" --udid emulator-5554 --repeat 3 --reads minimal --variants xaml --out out/premises
dotnet "$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll" premises-analyze --platform android --in out/premises || true
adb emu kill || true; sleep 5; pkill -9 -f qemu-system || true
