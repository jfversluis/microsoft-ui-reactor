#!/usr/bin/env bash
# Phase 6 characterization, follow-up (inside lockrun.sh): DeveloperBalance on emulator-5560 with logcat; the iOS
# simulator probes (the iPhone booted here and shut down again, as found).
set -u
B=~/.cache/devruns/6/build; C=~/.cache/devruns/6/char; J=~/.cache/devruns/6-progress.md
SDK=~/Library/Android/sdk; export ANDROID_HOME=$SDK PATH=$SDK/platform-tools:$PATH
log() { echo "- $(date '+%F %T') char2: $*" >> $J; }
A="adb -s emulator-5560"
$SDK/emulator/emulator -avd Reactor_API_35_sync2 -read-only -port 5560 -no-window -no-audio -no-snapshot -no-boot-anim -gpu swiftshader_indirect > $C/emu2.log 2>&1 &
$A wait-for-device; for i in $(seq 1 120); do [ "$($A shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 5; done
$A shell settings put global window_animation_scale 0; $A shell settings put global transition_animation_scale 0; $A shell settings put global animator_duration_scale 0
udump() { $A shell uiautomator dump /sdcard/u.xml >/dev/null 2>&1; $A shell cat /sdcard/u.xml | python3 -c 'import sys,re; x=sys.stdin.read(); [print(f"{m[0]!r} [{m[1]}] {m[2]}") for m in re.findall(r"text=\"([^\"]*)\"[^>]*?resource-id=\"([^\"]*)\"[^>]*?bounds=\"([^\"]*)\"", x) if m[0] or "content-desc" in m[1]]'; }
apk=$(ls $B/developerbalance/11.0/Apps/DeveloperBalance/bin/Release/net11.0-android/android-arm64/*-Signed.apk | head -1); pkg=$(basename $apk -Signed.apk); out=$C/android-developerbalance; rm -rf $out; mkdir -p $out
$A uninstall $pkg >/dev/null 2>&1; $A install -r "$apk" > $out/install.txt 2>&1
comp=$($A shell cmd package resolve-activity --brief $pkg | tail -1 | tr -d '\r'); echo "component $comp" > $out/component.txt
$A logcat -c; $A shell am start -W -S -n $comp > $out/amstart-1.txt 2>&1; sleep 12
$A logcat -d > $out/logcat-1.txt; udump > $out/ui-0.txt; $A exec-out screencap -p > $out/shot-0.png; $A shell pidof $pkg > $out/pid.txt
for run in 2 3 4; do $A shell am start -W -S -n $comp 2>&1 | grep -E 'Status|TotalTime|WaitTime|LaunchState' | tr '\n' ' ' >> $out/amstart.txt; echo >> $out/amstart.txt; sleep 8; done
sleep 4; udump > $out/ui-a.txt; $A exec-out screencap -p > $out/shot-a.png; sleep 5; udump > $out/ui-b.txt; $A exec-out screencap -p > $out/shot-b.png
cmp -s $out/shot-a.png $out/shot-b.png && echo same > $out/shot-cmp.txt || echo DIFFERENT > $out/shot-cmp.txt; diff $out/ui-a.txt $out/ui-b.txt > $out/ui-diff.txt
$A shell dumpsys meminfo $pkg | grep -E 'TOTAL PSS|Java Heap|Native Heap' | head -3 > $out/meminfo.txt
$A shell dumpsys gfxinfo $pkg reset >/dev/null; $A shell input swipe 540 1900 540 700 300; sleep 1; $A shell input swipe 540 700 540 1900 300; sleep 2
$A shell dumpsys gfxinfo $pkg | grep -E 'Total frames rendered|Janky frames|50th|90th|99th' | head -6 > $out/gfxinfo.txt
log "android developerbalance: $(cat $out/amstart-1.txt | grep -E 'Status|TotalTime|WaitTime' | tr '\n' ' '); later [$(tr '\n' ';' < $out/amstart.txt)] pid $(cat $out/pid.txt); shots $(cat $out/shot-cmp.txt); ui-diff $(wc -l < $out/ui-diff.txt); $(tr '\n' ' ' < $out/meminfo.txt | tr -s ' '); crash lines $(grep -ciE 'FATAL|AndroidRuntime: |UnhandledException' $out/logcat-1.txt)"
$A shell reboot -p >/dev/null 2>&1; sleep 10
# ---- iOS simulator: boot the iPhone here (found shut down), probe, shut it down again
U=6B8971B9-F0E9-499B-B67A-AB31E189758E
xcrun simctl boot $U 2>/dev/null; xcrun simctl bootstatus $U -b > $C/ios-boot.log 2>&1
xt() { # xctrace with a hard 90 s bound (it ignores SIGTERM while waiting)
  xcrun xctrace record "$@" > "$XLOG" 2>&1 & local p=$!; for i in $(seq 1 90); do kill -0 $p 2>/dev/null || break; sleep 1; done
  if kill -0 $p 2>/dev/null; then for q in $(pgrep -f "xctrace record"); do kill -9 $q; done; echo "killed after 90 s" >> "$XLOG"; fi; wait $p 2>/dev/null; echo "rc=$?" >> "$XLOG"; }
for app in calculator weathertwentyone; do
  case $app in calculator) a=$(ls -d $B/calculator/11.0/Apps/Calculator/src/Calculator/bin/Release/net11.0-ios/iossimulator-arm64/*.app | head -1); bid=com.companyname.calculator;;
               weathertwentyone) a=$(ls -d $B/weathertwentyone/11.0/Apps/WeatherTwentyOne/src/WeatherTwentyOne/bin/Release/net11.0-ios/iossimulator-arm64/*.app | head -1); bid=com.companyname.WeatherTwentyOne;; esac
  out=$C/ios-$app; rm -rf $out; mkdir -p $out
  xcrun simctl uninstall $U $bid 2>/dev/null; xcrun simctl install $U "$a"
  for run in 1 2 3 4; do t0=$(python3 -c 'import time;print(time.time())'); l=$(xcrun simctl launch --terminate-running-process $U $bid 2>&1); t1=$(python3 -c 'import time;print(time.time())'); echo "run $run: $l in $(python3 -c "print(round(($t1-$t0)*1000))") ms" >> $out/launch.txt; sleep 4; done
  pid=$(tail -1 $out/launch.txt | sed -E 's/.*: ([0-9]+) in.*/\1/'); footprint -p $pid 2>/dev/null | grep -i 'phys_footprint' | head -2 > $out/footprint.txt
  xcrun simctl io $U screenshot $out/shot-0.png >/dev/null 2>&1; sleep 5; xcrun simctl io $U screenshot $out/shot-5.png >/dev/null 2>&1
  cmp -s $out/shot-0.png $out/shot-5.png && echo same > $out/shot-cmp.txt || echo DIFFERENT > $out/shot-cmp.txt
  xcrun simctl terminate $U $bid 2>/dev/null
  XLOG=$out/xctrace-launch.log xt --template 'App Launch' --device $U --time-limit 8s --output $out/launch.trace --launch -- "$a"
  [ -d $out/launch.trace ] && xcrun xctrace export --input $out/launch.trace --toc > $out/launch.toc.xml 2>&1
  xcrun simctl terminate $U $bid 2>/dev/null
  XLOG=$out/xctrace-hitches.log xt --template 'Animation Hitches' --device $U --time-limit 8s --output $out/hitches.trace --launch -- "$a"
  [ -d $out/hitches.trace ] && xcrun xctrace export --input $out/hitches.trace --toc > $out/hitches.toc.xml 2>&1
  xcrun simctl terminate $U $bid 2>/dev/null; xcrun simctl uninstall $U $bid
  log "ios $app: $(tr '\n' ';' < $out/launch.txt) $(tr '\n' ' ' < $out/footprint.txt | tr -s ' '); shots $(cat $out/shot-cmp.txt); xctrace launch $(tail -2 $out/xctrace-launch.log | tr '\n' ' ') hitches $(tail -2 $out/xctrace-hitches.log | tr '\n' ' ')"
done
xcrun simctl shutdown $U
log "follow-up done; emulator-5560 and the iPhone shut down (as found)"
