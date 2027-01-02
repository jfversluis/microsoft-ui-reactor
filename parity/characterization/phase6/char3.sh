#!/usr/bin/env bash
set -u
B=~/.cache/devruns/6/build; C=~/.cache/devruns/6/char; J=~/.cache/devruns/6-progress.md
SDK=~/Library/Android/sdk; export ANDROID_HOME=$SDK PATH=$SDK/platform-tools:$PATH; A="adb -s emulator-5560"
$SDK/emulator/emulator -avd Reactor_API_35_sync2 -read-only -port 5560 -no-window -no-audio -no-snapshot -no-boot-anim -gpu swiftshader_indirect > $C/emu3.log 2>&1 &
$A wait-for-device; for i in $(seq 1 120); do [ "$($A shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 5; done
$A shell settings put global animator_duration_scale 0; $A shell settings put global window_animation_scale 0; $A shell settings put global transition_animation_scale 0
udump() { $A shell uiautomator dump /sdcard/u.xml >/dev/null 2>&1; $A shell cat /sdcard/u.xml | python3 -c 'import sys,re; x=sys.stdin.read(); [print(f"{m[0]!r} {m[1]}") for m in re.findall(r"text=\"([^\"]*)\"[^>]*?bounds=\"([^\"]*)\"", x) if m[0]]'; }
for v in maui1120 untrimmed; do
  apk=$(ls $B/db-$v/11.0/Apps/DeveloperBalance/bin/Release/net11.0-android/android-arm64/*-Signed.apk | head -1); pkg=com.companyname.developerbalance; out=$C/android-db-$v; rm -rf $out; mkdir -p $out
  $A uninstall $pkg >/dev/null 2>&1; $A install -r "$apk" > $out/install.txt 2>&1
  comp=$($A shell cmd package resolve-activity --brief $pkg | tail -1 | tr -d '\r')
  $A logcat -c; $A shell am start -W -S -n $comp > $out/amstart.txt 2>&1; sleep 12
  $A logcat -d > $out/logcat.txt; pid=$($A shell pidof $pkg | tr -d '\r'); udump > $out/ui-0.txt; $A exec-out screencap -p > $out/shot-0.png
  sleep 5; udump > $out/ui-5.txt; diff $out/ui-0.txt $out/ui-5.txt > $out/ui-diff.txt
  [ -n "$pid" ] && $A shell dumpsys meminfo $pkg | grep -E 'TOTAL PSS' | head -1 > $out/meminfo.txt
  echo "- $(date '+%F %T') char3: developerbalance android $v: $(grep -E 'TotalTime|WaitTime' $out/amstart.txt | tr '\n' ' ') pid '${pid}' fatal $(grep -c 'FATAL EXCEPTION' $out/logcat.txt) [$(grep -A2 'FATAL EXCEPTION' $out/logcat.txt | grep -o 'JavaProxyThrowable: .*' | head -1)] ui $(wc -l < $out/ui-0.txt) texts, ui-diff $(wc -l < $out/ui-diff.txt) lines; $(cat $out/meminfo.txt 2>/dev/null | tr -s ' ')" >> $J
done
$A shell reboot -p >/dev/null 2>&1; sleep 10
