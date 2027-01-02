#!/usr/bin/env bash
# Phase 6 characterization (spec 910 §2), inside lockrun.sh: each wave-1 original (Release) on this Mac's Mac Catalyst
# and on emulator-5560 (API 35; never 5554): what changes by itself (texts, pixels), what the perf instruments read.
set -u
B=~/.cache/devruns/6/build; C=~/.cache/devruns/6/char; J=~/.cache/devruns/6-progress.md
SDK=~/Library/Android/sdk; export ANDROID_HOME=$SDK PATH=$SDK/platform-tools:$PATH
log() { echo "- $(date '+%F %T') char: $*" >> $J; }
proj() { case $1 in calculator) echo 11.0/Apps/Calculator/src/Calculator;; weathertwentyone) echo 11.0/Apps/WeatherTwentyOne/src/WeatherTwentyOne;; wordpuzzle) echo 11.0/Apps/WordPuzzle/WordPuzzle;; developerbalance) echo 11.0/Apps/DeveloperBalance;; esac; }
bundle() { case $1 in calculator) echo com.companyname.calculator;; weathertwentyone) echo com.companyname.WeatherTwentyOne;; wordpuzzle) echo com.companyname.wordpuzzle;; developerbalance) echo com.companyname.developerbalance;; esac; }
axdump() { osascript -e "tell application \"System Events\" to tell (first process whose unix id is $1) to get {role, value, description, name} of every UI element of entire contents of window 1" 2>&1 | tr ',' '\n' | sed 's/^ *//' | grep -v '^missing value$' | grep -v '^$'; }
winrect() { osascript -e "tell application \"System Events\" to tell (first process whose unix id is $1) to get {position, size} of window 1" 2>/dev/null | tr -d ' '; }
# ---- Mac Catalyst (no assistive access for osascript here: windows from CGWindowList, tools/wininfo)
WI=~/.cache/devruns/6/tools/wininfo
now() { python3 -c 'import time;print(time.time())'; }
for app in calculator weathertwentyone wordpuzzle developerbalance; do
  a=$(ls -d $B/$app/$(proj $app)/bin/Release/net11.0-maccatalyst/maccatalyst-arm64/*.app 2>/dev/null | head -1)
  [ -d "$a" ] || { log "mac $app: no app"; continue; }
  bid=$(bundle $app); out=$C/mac-$app; rm -rf $out; mkdir -p $out
  for run in 1 2 3 4; do
    defaults delete $bid >/dev/null 2>&1; rm -rf ~/Library/Containers/$bid ~/Library/Application\ Support/$bid 2>/dev/null
    t0=$(now); open -n "$a"; pid=""; w=""
    for i in $(seq 1 400); do pid=$(pgrep -n -f "$a/Contents/MacOS/"); [ -n "$pid" ] && break; sleep 0.02; done
    tp=$(now)
    for i in $(seq 1 1500); do w=$($WI $pid); [ -n "$w" ] && break; sleep 0.02; done
    t1=$(now)
    echo "run $run pid $pid process $(python3 -c "print(round(($tp-$t0)*1000))") ms window $(python3 -c "print(round(($t1-$t0)*1000))") ms [$w]" >> $out/launch.txt
    if [ $run = 4 ]; then
      wid=${w%% *}; sleep 4; screencapture -x -o -l $wid $out/shot-0.png
      footprint -p $pid 2>/dev/null | grep -i 'phys_footprint' | head -2 > $out/footprint.txt; ps -o time= -p $pid > $out/cpu.txt
      sleep 5; screencapture -x -o -l $wid $out/shot-5.png
      cmp -s $out/shot-0.png $out/shot-5.png && echo same > $out/shot-cmp.txt || echo DIFFERENT > $out/shot-cmp.txt
      sleep 5; screencapture -x -o -l $wid $out/shot-10.png
      cmp -s $out/shot-5.png $out/shot-10.png && echo same >> $out/shot-cmp.txt || echo DIFFERENT >> $out/shot-cmp.txt
    fi
    kill $pid 2>/dev/null; sleep 2
  done
  log "mac $app: $(tr '\n' ';' < $out/launch.txt) shots 0-5 / 5-10 $(tr '\n' ' ' < $out/shot-cmp.txt); $(tr '\n' ' ' < $out/footprint.txt)"
done
# xctrace probes on Calculator (App Launch; Animation Hitches on WeatherTwentyOne; P6-3, P6-5)
a=$(ls -d $B/calculator/$(proj calculator)/bin/Release/net11.0-maccatalyst/maccatalyst-arm64/*.app | head -1)
timeout 120 xcrun xctrace record --template 'App Launch' --time-limit 8s --output $C/mac-calc-launch.trace --launch -- "$a" > $C/xctrace-launch.log 2>&1; echo "rc=$?" >> $C/xctrace-launch.log
for p in $(pgrep -f "$a/Contents/MacOS/"); do kill $p; done
[ -d $C/mac-calc-launch.trace ] && xcrun xctrace export --input $C/mac-calc-launch.trace --toc > $C/mac-calc-launch.toc.xml 2>&1
a=$(ls -d $B/weathertwentyone/$(proj weathertwentyone)/bin/Release/net11.0-maccatalyst/maccatalyst-arm64/*.app | head -1)
timeout 120 xcrun xctrace record --template 'Animation Hitches' --time-limit 8s --output $C/mac-w21-hitches.trace --launch -- "$a" > $C/xctrace-hitches.log 2>&1; echo "rc=$?" >> $C/xctrace-hitches.log
for p in $(pgrep -f "$a/Contents/MacOS/"); do kill $p; done
[ -d $C/mac-w21-hitches.trace ] && xcrun xctrace export --input $C/mac-w21-hitches.trace --toc > $C/mac-w21-hitches.toc.xml 2>&1
log "xctrace launch: $(tail -1 $C/xctrace-launch.log), hitches: $(tail -1 $C/xctrace-hitches.log)"
# ---- Android
$SDK/emulator/emulator -avd Reactor_API_35_sync2 -read-only -port 5560 -no-window -no-audio -no-snapshot -no-boot-anim -gpu swiftshader_indirect > $C/emu.log 2>&1 &
adb -s emulator-5560 wait-for-device
for i in $(seq 1 120); do [ "$(adb -s emulator-5560 shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 5; done
A="adb -s emulator-5560"
$A shell settings put global window_animation_scale 0; $A shell settings put global transition_animation_scale 0; $A shell settings put global animator_duration_scale 0
log "emulator-5560 booted ($($A shell getprop ro.build.version.sdk | tr -d '\r'))"
udump() { $A shell uiautomator dump /sdcard/u.xml >/dev/null 2>&1; $A shell cat /sdcard/u.xml | python3 -c 'import sys,re; x=sys.stdin.read(); [print(f"{m[0]!r} [{m[1]}] {m[2]}") for m in re.findall(r"text=\"([^\"]*)\"[^>]*?resource-id=\"([^\"]*)\"[^>]*?bounds=\"([^\"]*)\"", x) if m[0]]'; }
for app in calculator weathertwentyone wordpuzzle developerbalance; do
  apk=$(ls $B/$app/$(proj $app)/bin/Release/net11.0-android/android-arm64/*-Signed.apk 2>/dev/null | head -1)
  [ -f "$apk" ] || { log "android $app: no apk"; continue; }
  pkg=$(basename $apk -Signed.apk); out=$C/android-$app; mkdir -p $out
  $A uninstall $pkg >/dev/null 2>&1; $A install -r "$apk" > $out/install.txt 2>&1
  comp=$($A shell cmd package resolve-activity --brief $pkg | tail -1 | tr -d '\r')
  for run in 1 2 3 4; do $A shell am start -W -S -n $comp 2>&1 | grep -E 'TotalTime|WaitTime' | tr '\n' ' ' >> $out/amstart.txt; echo >> $out/amstart.txt; sleep 3; done
  sleep 3; udump > $out/ui-0.txt; $A exec-out screencap -p > $out/shot-0.png
  $A shell dumpsys meminfo $pkg | grep -E 'TOTAL PSS|TOTAL:|Java Heap|Native Heap' | head -4 > $out/meminfo.txt
  sleep 5; udump > $out/ui-5.txt; $A exec-out screencap -p > $out/shot-5.png
  cmp -s $out/shot-0.png $out/shot-5.png && echo same > $out/shot-cmp.txt || echo DIFFERENT > $out/shot-cmp.txt
  diff $out/ui-0.txt $out/ui-5.txt > $out/ui-diff.txt
  # a scripted scroll: gfxinfo around two swipes (up, then down) in the content's middle
  $A shell dumpsys gfxinfo $pkg reset >/dev/null; $A shell input swipe 540 1700 540 600 300; sleep 1; $A shell input swipe 540 600 540 1700 300; sleep 2
  $A shell dumpsys gfxinfo $pkg | grep -E 'Total frames rendered|Janky frames|50th|90th|95th|99th' > $out/gfxinfo.txt
  if [ $app = wordpuzzle ]; then
    $A shell am start -W -S -n $comp >/dev/null; sleep 3
    b=$(udump | grep "'Randomize'" | head -1 | sed -E 's/.*\[([0-9]+),([0-9]+)\]\[([0-9]+),([0-9]+)\].*/\1 \2 \3 \4/'); read x1 y1 x2 y2 <<< "$b"
    $A shell input tap $(( (x1+x2)/2 )) $(( (y1+y2)/2 )); for t in 1 3 6 9 12 15; do sleep 3; echo "t+$((t))s: $(udump | grep -E "'[0-9]{2}:[0-9]{2}:[0-9]{2}'|'Randomize'" | tr '\n' ' ')" >> $out/randomize.txt; done
    $A exec-out screencap -p > $out/shot-randomized.png
  fi
  log "android $app: amstart [$(tr '\n' ';' < $out/amstart.txt)] shots $(cat $out/shot-cmp.txt) ui-diff $(wc -l < $out/ui-diff.txt) lines; $(tr '\n' ' ' < $out/meminfo.txt | tr -s ' '); gfx $(tr '\n' ' ' < $out/gfxinfo.txt | tr -s ' ')"
done
$A shell reboot -p >/dev/null 2>&1; sleep 10
# ---- iOS simulator (the iPhone, already booted by its owner; its WDA untouched): xctrace on the simulator (P6-3, P6-5)
U=6B8971B9-F0E9-499B-B67A-AB31E189758E
for app in calculator weathertwentyone; do
  a=$(ls -d $B/$app/$(proj $app)/bin/Release/net11.0-ios/iossimulator-arm64/*.app 2>/dev/null | head -1); bid=$(bundle $app); out=$C/ios-$app; mkdir -p $out
  [ -d "$a" ] || { log "ios $app: no app"; continue; }
  xcrun simctl uninstall $U $bid 2>/dev/null; xcrun simctl install $U "$a"
  for run in 1 2 3; do t0=$(python3 -c 'import time;print(time.time())'); l=$(xcrun simctl launch --terminate-running-process $U $bid 2>&1); t1=$(python3 -c 'import time;print(time.time())'); echo "run $run: $l in $(python3 -c "print(round(($t1-$t0)*1000))") ms" >> $out/launch.txt; sleep 4; done
  pid=$(tail -1 $out/launch.txt | sed -E 's/.*: ([0-9]+) in.*/\1/'); footprint -p $pid 2>/dev/null | grep -i 'phys_footprint\|Footprint:' | head -3 > $out/footprint.txt
  xcrun simctl terminate $U $bid
  timeout 120 xcrun xctrace record --template 'App Launch' --device $U --time-limit 8s --output $out/launch.trace --launch -- "$a" > $out/xctrace-launch.log 2>&1; echo "rc=$?" >> $out/xctrace-launch.log
  [ -d $out/launch.trace ] && xcrun xctrace export --input $out/launch.trace --toc > $out/launch.toc.xml 2>&1
  xcrun simctl terminate $U $bid 2>/dev/null
  timeout 120 xcrun xctrace record --template 'Animation Hitches' --device $U --time-limit 8s --output $out/hitches.trace --launch -- "$a" > $out/xctrace-hitches.log 2>&1; echo "rc=$?" >> $out/xctrace-hitches.log
  xcrun simctl terminate $U $bid 2>/dev/null; xcrun simctl uninstall $U $bid
  log "ios $app: $(tr '\n' ';' < $out/launch.txt) $(tr '\n' ' ' < $out/footprint.txt); xctrace launch $(tail -1 $out/xctrace-launch.log) hitches $(tail -1 $out/xctrace-hitches.log)"
done
log "characterization chain done; emulator-5560 shut down"
