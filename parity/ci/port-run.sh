#!/usr/bin/env bash
# parity.yml's port-runs job (spec 910 §10, 909 §10.2's last step): one platform × one app per runner, the patched
# original against its Reactor port (parity/apps/<app>/port), every flow, the port's launch verified as registry=direct
# (PC8). The report names the app <app>-port. Android runs inside the emulator action; Apple after the simulator boots.
# usage: port-run.sh android|ios|mac <app>
set -u
platform=$1; APP=$2
source parity/ci/app-env.sh "$APP"
mkdir -p out
H="$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll"
export APPIUM_HOME=$RUNNER_TEMP/appium/home
port_dir="$GITHUB_WORKSPACE/parity/apps/$APP/port"
if [ "$platform" = android ]; then
  adb shell settings put global hide_error_dialogs 1
  for i in $(seq 1 24); do f=$(adb shell dumpsys window | grep -m1 mCurrentFocus); echo "$i $f"; echo "$f" | grep -q -i 'not responding' && adb shell input keyevent KEYCODE_ENTER; sleep 5; done
fi
(cd "$RUNNER_TEMP/appium" && npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done
case $platform in
  android)
    target=(--platform android --udid emulator-5554)
    original=$(ls "$RUNNER_TEMP"/orig/maui-samples/"$PROJ_DIR"/bin/Release/net11.0-android/*-Signed.apk | head -1)
    port=$(ls "$port_dir"/bin/Release/net11.0-android/*-Signed.apk | head -1) ;;
  ios)
    udid=$(xcrun simctl list devices available -j | python3 -c 'import json,sys; d=json.load(sys.stdin)["devices"]; print(next(x["udid"] for r in sorted(d, reverse=True) if "iOS-27" in r for x in d[r] if x["name"]=="iPhone 18 Pro"))')
    xcrun simctl boot "$udid" || true; xcrun simctl bootstatus "$udid" -b
    target=(--platform ios --udid "$udid" --wdaport 8120)
    original=$(ls -d "$RUNNER_TEMP/orig/maui-samples/$PROJ_DIR/bin/Release/net11.0-ios/iossimulator-arm64"/*.app | head -1)
    port=$(ls -d "$port_dir/bin/Release/net11.0-ios/iossimulator-arm64"/*.app | head -1) ;;
  mac)
    target=(--platform mac --systemport 10120)
    original=$(ls -d "$RUNNER_TEMP/orig/maui-samples/$PROJ_DIR/bin/Release/net11.0-maccatalyst/maccatalyst-arm64"/*.app | head -1)
    port=$(ls -d "$port_dir/bin/Release/net11.0-maccatalyst/maccatalyst-arm64"/*.app | head -1) ;;
esac
echo "original: $original"; echo "port: $port"
read -r -a px <<< "$PIXEL_ARGS"
# shellcheck disable=SC2206
common=("${target[@]}" --maui-version 11.0.0 --bundle "$BUNDLE" --flows "parity/apps/$APP/flows/bin/Release/net11.0/Flows.dll"
  --manifest "parity/apps/$APP/manifest.json" --observability parity/observability.json $CLOCK_ARGS)
s=$(date +%s)
dotnet "$H" run "${common[@]}" --original "$original" --port "$port" --port-launch registry=direct --app-name "$APP-port" ${px[@]+"${px[@]}"} --out out/op < /dev/null
echo "$platform $APP original vs port: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
if [ "$platform" = android ]; then adb emu kill || true; sleep 5; pkill -9 -f qemu-system || true; fi
