#!/usr/bin/env bash
# An app on the Android emulator (parity.yml's app-android job, APP=<app>): the PC (the patched original against itself,
# every flow, with its fixtures), a 10-session calibration, and its negative controls when it has mutants.
set -u
source parity/ci/app-env.sh "$APP"
mkdir -p out
adb shell settings put global hide_error_dialogs 1
for i in $(seq 1 24); do f=$(adb shell dumpsys window | grep -m1 mCurrentFocus); echo "$i $f"; echo "$f" | grep -q -i 'not responding' && adb shell input keyevent KEYCODE_ENTER; sleep 5; done
(cd "$RUNNER_TEMP/appium" && APPIUM_HOME="$RUNNER_TEMP/appium/home" npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done
apk=$(ls "$RUNNER_TEMP"/orig/maui-samples/"$PROJ_DIR"/bin/Release/net11.0-android/*-Signed.apk | head -1)
flows=$(ls "$GITHUB_WORKSPACE"/parity/apps/"$APP"/flows/bin/Release/net11.0/Flows.dll)
H="$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll"
common="--platform android --bundle $BUNDLE --udid emulator-5554 --flows $flows --manifest parity/apps/$APP/manifest.json --observability parity/observability.json --maui-version 11.0.0 $CLOCK_ARGS"
# shellcheck disable=SC2086
dotnet "$H" run $common --original "$apk" --app-name "$APP" $PIXEL_ARGS --out out/pc < /dev/null
echo "PC: exit $?" | tee -a out/summary.txt
dotnet "$H" calibrate $common --original "$apk" --app-name "$APP" --n 10 --out out/calibrate < /dev/null
echo "calibrate: exit $?" | tee -a out/summary.txt
if [ -f "parity/apps/$APP/mutants/mutants.json" ]; then
  # §5.3 negative controls through `controls`: each mutant against the unmutated original, its target oracle alone.
  mkdir -p "$RUNNER_TEMP/mutant-apps"
  for d in "$RUNNER_TEMP"/mutants/*/; do n=$(basename "$d"); cp "$(ls "$d"src/"$PROJ_DIR"/bin/Release/net11.0-android/*-Signed.apk | head -1)" "$RUNNER_TEMP/mutant-apps/$n.apk"; done
  # shellcheck disable=SC2086
  dotnet "$H" controls $common $CONTROL_PIXEL_ARGS --original "$apk" --app-name "$APP" --mutants "parity/apps/$APP/mutants/mutants.json" \
    --mutant-apps "$RUNNER_TEMP/mutant-apps" --default-thresholds parity/thresholds/floors.json --out out/controls < /dev/null
  echo "controls: exit $?" | tee -a out/summary.txt
fi
adb emu kill || true; sleep 5; pkill -9 -f qemu-system || true
