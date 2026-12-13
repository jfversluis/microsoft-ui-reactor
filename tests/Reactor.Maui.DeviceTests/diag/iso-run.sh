#!/usr/bin/env bash
# iso-run.sh <tag> <device udid> <ios ver> <wda port> <filter> <repeat> <stray: 0|1> [loops]
W=/Users/jfversluis/Projects/copilot-worktrees/microsoft-ui-reactor/scratch-iso; D=~/.cache/devruns/flakes/r5/iso; J=~/.cache/devruns/flakes-progress.md
mkdir -p $D; cd $W || exit 1
tag=$1 udid=$2 ver=$3 port=$4 filter=$5 rep=$6 stray=$7 loops=${8:-1}
rm -f artifacts/device-tests/ios.log
before=$(ls ~/Library/Logs/DiagnosticReports | grep -c Reactor.Maui.DeviceTests)
sp=""
if [[ $stray == 1 ]]; then
  STRAY_KINDS=$STRAY_KINDS STRAY_ONLY=$STRAY_ONLY STRAY_PAUSE=$STRAY_PAUSE REACTOR_WDA_PORT=$port python3 -u ~/.cache/devruns/flakes/r5/stray.py $udid $ver ~/.cache/devruns/4f3/runs/round15/B.ios.log $W/artifacts/device-tests/ios.log $loops > $D/$tag.stray.log 2>&1 & sp=$!
fi
REACTOR_DEVICE_TEST_FILTER="$filter" REACTOR_DEVICE_TEST_REPEAT=$rep REACTOR_DEVICE_TEST_TIMEOUT=${TIMEOUT:-1800} tests/Reactor.Maui.DeviceTests/run.sh ios $udid > $D/$tag.log 2>&1
[[ -n $sp ]] && kill $sp 2>/dev/null
cp artifacts/device-tests/ios.log $D/$tag.ios.log 2>/dev/null; cp artifacts/device-tests/ios.tap $D/$tag.tap 2>/dev/null
after=$(ls ~/Library/Logs/DiagnosticReports | grep -c Reactor.Maui.DeviceTests)
so=$(grep -c "Stack overflow" $D/$tag.ios.log 2>/dev/null)
echo "- $(date +%H:%M:%S) iso $tag: $(grep -E '^# passed' $D/$tag.tap | tail -1); done $(grep -c 'REACTOR-DEVICE-TESTS-DONE' $D/$tag.tap); stack overflow $so; new crash reports $((after-before)); last ok: $(grep -E '^(not )?ok' $D/$tag.tap | tail -1 | cut -c1-70)" >> $J
