#!/usr/bin/env bash
# Calculator on the Android emulator (parity.yml's calculator-android job): PC1 (the patched original against itself,
# every flow) and a 10-session calibration of the original.
set -u
mkdir -p out
adb shell settings put global hide_error_dialogs 1
for i in $(seq 1 24); do f=$(adb shell dumpsys window | grep -m1 mCurrentFocus); echo "$i $f"; echo "$f" | grep -q -i 'not responding' && adb shell input keyevent KEYCODE_ENTER; sleep 5; done
(cd "$RUNNER_TEMP/appium" && APPIUM_HOME="$RUNNER_TEMP/appium/home" npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done
apk=$(ls "$GITHUB_WORKSPACE"/parity/originals/maui-samples/11.0/Apps/Calculator/src/Calculator/bin/Release/net11.0-android/*-Signed.apk | head -1)
flows=$(ls "$GITHUB_WORKSPACE"/parity/apps/calculator/flows/bin/Release/net11.0/Flows.dll)
H="$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll"
common="--platform android --bundle com.companyname.calculator --udid emulator-5554 --flows $flows --manifest parity/apps/calculator/manifest.json --observability parity/observability.json"
dotnet "$H" run $common --original "$apk" --app-name calculator --pixels measure --out out/pc1
echo "PC1: exit $?" | tee -a out/summary.txt
dotnet "$H" calibrate $common --original "$apk" --n 10 --out out/calibrate
echo "calibrate: exit $?" | tee -a out/summary.txt
# §5.3 negative controls: each mutant against the unmutated original, its target oracle alone; it must fail (exit ≠ 0).
python3 -c "import json; [print(m['name'], m['oracle']) for m in json.load(open('parity/apps/calculator/mutants/mutants.json'))]" |
while read -r name oracle; do
  mapk=$(ls "$RUNNER_TEMP"/mutants/$name/src/11.0/Apps/Calculator/src/Calculator/bin/Release/net11.0-android/*-Signed.apk | head -1)
  dotnet "$H" run $common --original "$apk" --port "$mapk" --app-name calculator --oracles "$oracle" --out out/controls/$name
  rc=$?; verdict=$([ $rc -ne 0 ] && echo caught || echo SURVIVED)
  echo "$name ($oracle): exit $rc → $verdict" | tee -a out/summary.txt
done
adb emu kill || true; sleep 5; pkill -9 -f qemu-system || true
