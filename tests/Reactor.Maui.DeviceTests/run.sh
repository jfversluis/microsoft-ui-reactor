#!/usr/bin/env bash
# Runs the Reactor MAUI device tests on one platform and exits non-zero on any failure.
#
#   tests/Reactor.Maui.DeviceTests/run.sh maccatalyst
#   tests/Reactor.Maui.DeviceTests/run.sh ios [simulator-udid]      (default: the booted simulator)
#   tests/Reactor.Maui.DeviceTests/run.sh android [adb-serial]      (default: the only device)
#
# REACTOR_DEVICE_TEST_FILTER=<substring>[|<substring>...] runs only matching fixtures (and on-demand ones it names).
# REACTOR_HOST_GESTURES=1 (iOS) tells fixtures that host-gestures.py is performing their REACTOR-GESTURE drags.
# REACTOR_HOST_APPEARANCE=1 (iOS simulator, Android) answers a fixture's REACTOR-LOOK-TOGGLE-SYSTEM <dark|light> by
# setting the device's system appearance (Theme_SystemAppearance, Theme_ForcedTheme); without it they skip.
# REACTOR_HOST_MOTION=1 opts in to changing the device's motion settings: on the iOS simulator REACTOR-ANIM-MOTION
# <off|on> sets Reduce Motion; on Android REACTOR-ANIM-MOTION <off|on|scale|lowpower-on|lowpower-off> sets
# animator_duration_scale or battery saver. The run saves each setting it changes first and puts back the saved value
# (not a default) at the end. Without it the motion fixtures skip and nothing on the device changes.
# REACTOR_APP_LOCALE=<tag> (iOS simulator, Android) launches the app in that language (e.g. ar): iOS through the
# -AppleLanguages/-AppleLocale launch arguments, Android through the per-app locale (cmd locale set-app-locales), which
# is reset when the run ends. The device's own locale is never changed.
# A fixture that logs REACTOR-A11Y-DUMP <id> gets the platform's accessibility tree saved to
# artifacts/device-tests/a11y-<id>.xml: on Android here (uiautomator dump), only with REACTOR_HOST_A11Y_DUMP=1; on iOS
# by host-gestures.py (XCUITest's source). When a fixture logged HOST-TREE lines, host-tree-check.py checks the dumps
# after the run, and a failing check fails the run.
# On Android, a fixture that logs REACTOR-KEY-BACK gets a real back key (adb shell input keyevent 4):
# an app can't inject key events into itself. The desktop-interaction characterization (spec 906) also logs
# REACTOR-TAP, -HOLD, -KEY, -KEYCOMBO, -DND and -MOUSE, answered here with adb shell input (iOS: host-gestures.py).
# The TAP report is written to artifacts/device-tests/<platform>.tap.
# Mac Catalyst: a fixture still running REACTOR_HANG_GRACE (default 90) s after its own limit is a hang (the runner's
# limit runs on the app's UI thread): the main thread is sampled into maccatalyst-hang-<n>.txt, the fixture reported not
# ok, and the app started again at the next fixture; any hang fails the run.
set -euo pipefail

platform="${1:?usage: run.sh maccatalyst|ios|android [device]}"
device="${2:-}"
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
project="$here/Reactor.Maui.DeviceTests.csproj"
app_id="com.microsoft.reactor.maui.devicetests"
out="$root/artifacts/device-tests"
tap="$out/$platform.tap"
# The whole run, from launch to the done marker. The suite is over 200 fixtures, so this leaves room
# for a slow CI simulator.
timeout_seconds="${REACTOR_DEVICE_TEST_TIMEOUT:-1500}"
launched=$SECONDS
done_marker="# REACTOR-DEVICE-TESTS-DONE"
mkdir -p "$out"

# Runs a command with a time limit (macOS has no timeout(1)).
with_timeout() { launched=$SECONDS; perl -e 'alarm shift; exec @ARGV' "$timeout_seconds" "$@"; }

# Keeps the TAP lines, dropping the NSLog ("date time App[pid:tid] ") or logcat ("... DOTNET : ")
# prefix in front of them.
extract_tap() {
  perl -ne 's/^\d{4}-\d\d-\d\d [\d:.]+ \S+\[\d+:\d+\] //; s/^.*?\bDOTNET\s*: //; print if /^((not )?ok \d+|#|1\.\.\d+)/'
}

case "$platform" in
  maccatalyst)
    dotnet build "$project" -f net11.0-maccatalyst -c Debug
    app="$(ls -d "$here"/bin/Debug/net11.0-maccatalyst/*/*.app | head -1)"
    log="$out/maccatalyst.log"
    # open --stderr appends; a stale report must not count.
    rm -f "$log" "$out"/maccatalyst.segment-*.log "$out"/maccatalyst-hang-*.txt
    # The app is supervised: the runner's own per-fixture limit runs on the app's UI thread, so a fixture still running
    # 90 s after its limit means that thread stopped (CI: the app froze in Flow_Walk and Inclusion_DelegateChain and the
    # job ran into the suite limit). The main thread is sampled into maccatalyst-hang-<n>.txt, the app is ended, the
    # fixture is reported not ok with the sample's top frames, and the app starts again at the next fixture
    # (REACTOR_DEVICE_TEST_FROM).
    from=1; hangs=0; crashes=0; total=""; launched=$SECONDS
    : > "$log"
    while :; do
      segment="$out/maccatalyst.segment-$from.log"
      # NSLog writes Console output to stderr. open -W waits for the app to exit.
      open -W -n "$app" --stderr "$segment" --env "REACTOR_DEVICE_TEST_FILTER=${REACTOR_DEVICE_TEST_FILTER:-}" \
        --env "REACTOR_DEVICE_TEST_FROM=$from" --env "REACTOR_MARSHALED_EXCEPTION_TRAP=${REACTOR_MARSHALED_EXCEPTION_TRAP:-}" \
        --env "REACTOR_DEVICE_TEST_REPEAT=${REACTOR_DEVICE_TEST_REPEAT:-}" --env "REACTOR_GC_STRESS_MS=${REACTOR_GC_STRESS_MS:-}" \
        --env "REACTOR_MARSHAL_DIAG=${REACTOR_MARSHAL_DIAG:-}" --env "REACTOR_RELEASED_HOLD=${REACTOR_RELEASED_HOLD:-}" &
      opener=$!
      current=""; current_since=$SECONDS; segment_since=$SECONDS; hung=""; timed_out=""; warned=""
      while kill -0 "$opener" 2>/dev/null; do
        sleep 5
        pid="$(perl -ne 'if (/^\d{4}-\d\d-\d\d [\d:.]+ \S+\[(\d+):\d+\]/) { print $1; exit }' "$segment" 2>/dev/null || true)"
        # Before the app's first line (or if NSLog's prefix changes), the app's process by its executable's path.
        [[ -n "$pid" ]] || pid="$(pgrep -nf "$app/Contents/MacOS/" 2>/dev/null || true)"
        if [[ -z "$pid" && -z "$warned" ]] && (( SECONDS - segment_since > 60 )); then
          warned=1
          echo "::warning::run.sh: no Mac Catalyst app process found 60 s after its launch; a hang can't be sampled"
        fi
        if (( SECONDS - launched >= timeout_seconds )); then
          timed_out=1
          [[ -z "$pid" ]] || kill -9 "$pid" 2>/dev/null || true
          # Without the app's pid, open -W would wait for it; the suite limit ends the opener too.
          kill "$opener" 2>/dev/null || true
          break
        fi
        # "REACTOR-FIXTURE-START <n> <limit s> <name>", logged by the runner as each fixture starts.
        start="$(perl -ne 'print "$1\n" if /^\d{4}-\d\d-\d\d [\d:.]+ \S+\[\d+:\d+\] REACTOR-FIXTURE-START (\d+ \d+ .*)$/' "$segment" 2>/dev/null | tail -1 || true)"
        [[ -n "$start" ]] || continue
        n="${start%% *}"; rest="${start#* }"; limit="${rest%% *}"; name="${rest#* }"
        # Read from the app's log: only numbers reach the arithmetic and the patterns below.
        [[ "$n" =~ ^[0-9]+$ && "$limit" =~ ^[0-9]+$ ]] || continue
        if [[ "$n" != "$current" ]]; then current="$n"; current_since=$SECONDS; fi
        if ! grep -qE "\] (not )?ok $n - " "$segment" && (( SECONDS - current_since > limit + ${REACTOR_HANG_GRACE:-90} )) && [[ -n "$pid" ]]; then
          hung=1
          sample "$pid" 3 -file "$out/maccatalyst-hang-$n.txt" > /dev/null 2>&1 || true
          kill -9 "$pid" 2>/dev/null || true
          break
        fi
      done
      wait "$opener" 2>/dev/null || true
      cat "$segment" >> "$log" 2>/dev/null || true
      [[ -n "$total" ]] || total="$(perl -ne 's/^.*\] //; if (/^1\.\.(\d+)$/) { print $1; exit }' "$segment" 2>/dev/null || true)"
      if [[ -n "$hung" ]]; then
        hangs=$((hangs + 1))
        # The main thread's innermost frames as sample(1) printed them (its call tree's deepest lines).
        frames="$(awk '/^ *[0-9]+ Thread_[0-9]+.*(DispatchQueue_1|main-thread)/{p=1; next} p && /^ *[0-9]+ Thread_/{exit} p' "$out/maccatalyst-hang-$n.txt" 2>/dev/null \
          | sed -E 's/^[ +!:|]*[0-9]+ //; s/ +\(in [^)]*\).*$//' | tail -6 | paste -sd ';' - || true)"
        { echo "not ok $n - $name"
          echo "#   hang: the app stopped responding (no result $((SECONDS - current_since)) s after the fixture started, its limit $limit s);"
          echo "#   the main thread's innermost frames: ${frames:-unavailable} (maccatalyst-hang-$n.txt)"
          exception="$(grep -E 'REACTOR-MARSHALED-EXCEPTION ' "$segment" 2>/dev/null | tail -1 | sed -E 's/^.*REACTOR-MARSHALED-EXCEPTION //' | cut -c1-400 || true)"
          [[ -z "$exception" ]] || echo "#   the last managed exception that reached Objective-C: $exception"; } >> "$log"
        echo "Mac Catalyst: $name hung; the app was ended and starts again at the next fixture." >&2
        if [[ -n "$total" ]] && (( n < total )); then from=$((n + 1)); continue; fi
      else
        # The last fixture the app started, read again now that it ended (it can end between two polls).
        start="$(perl -ne 'print "$1\n" if /^\d{4}-\d\d-\d\d [\d:.]+ \S+\[\d+:\d+\] REACTOR-FIXTURE-START (\d+ \d+ .*)$/' "$segment" 2>/dev/null | tail -1 || true)"
        n=""; if [[ -n "$start" ]]; then n="${start%% *}"; rest="${start#* }"; name="${rest#* }"; [[ "$n" =~ ^[0-9]+$ ]] || n=""; fi
      fi
      if [[ -z "$hung" && -z "$timed_out" && -n "$n" ]] && ! grep -qF "$done_marker" "$segment" && ! grep -qE "\] (not )?ok $n - " "$segment"; then
        # The app ended inside a fixture: the test host aborts on a managed exception that reached Objective-C (see
        # MauiProgram), which AppKit would otherwise trap into a hang. Reported, and the suite goes on at the next fixture.
        crashes=$((crashes + 1))
        { echo "not ok $n - $name"
          echo "#   crash: the app ended during the fixture, with no result"
          exception="$(grep -E 'REACTOR-MARSHALED-EXCEPTION ' "$segment" 2>/dev/null | tail -1 | sed -E 's/^.*REACTOR-MARSHALED-EXCEPTION //' | cut -c1-600 || true)"
          if grep -q 'REACTOR-MARSHALED-EXCEPTION-ABORT' "$segment"; then
            echo "#   the test host aborted on a managed exception that reached Objective-C: $exception"
            object="$(grep -E 'REACTOR-MARSHALED-OBJECT ' "$segment" 2>/dev/null | tail -1 | sed -E 's/^.*REACTOR-MARSHALED-OBJECT //' | cut -c1-1500 || true)"
            [[ -z "$object" ]] || echo "#   the object it failed to marshal: $object"
          fi; } >> "$log"
        echo "Mac Catalyst: $name crashed; the app starts again at the next fixture." >&2
        [[ -n "$total" ]] || total="$(perl -ne 's/^.*\] //; if (/^1\.\.(\d+)$/) { print $1; exit }' "$segment" 2>/dev/null || true)"
        if [[ -n "$total" ]] && (( n < total )); then from=$((n + 1)); continue; fi
      fi
      break
    done
    extract_tap < "$log" > "$tap"
    if (( hangs + crashes > 0 )); then
      # One report from the segments: their headers and plans once, their own tallies and done markers replaced by the
      # whole run's, which fails.
      perl -ne 'BEGIN { $h = 0; $p = 0 } next if /^# (passed \d+|REACTOR-DEVICE-TESTS-DONE)/; if (/^# Reactor MAUI device tests on /) { next if $h++ } if (/^1\.\.\d+$/) { next if $p++ } print' "$tap" > "$tap.merged"
      mv "$tap.merged" "$tap"
      passed=$(grep -cE '^ok [0-9]+ - ' "$tap" || true); skipped=$(grep -cE '^ok [0-9]+ - .* # SKIP' "$tap" || true)
      failed=$(grep -cE '^not ok [0-9]+ - ' "$tap" || true)
      { echo "# passed $((passed - skipped)), skipped $skipped, failed $failed, crashes $crashes, hangs $hangs"
        [[ -n "$timed_out" ]] || echo "$done_marker exit=1"; } >> "$tap"
    fi
    ;;
  ios)
    if [[ -z "$device" ]]; then
      device="$(xcrun simctl list devices booted | sed -nE 's/.*\(([0-9A-F-]{36})\) \(Booted\).*/\1/p' | head -1)"
    fi
    [[ -n "$device" ]] || { echo "No booted iOS simulator; boot one or pass its UDID." >&2; exit 2; }
    # Before the build: a previous run's log must not be there for host-gestures.py while this run builds and starts.
    rm -f "$out/ios.log"
    arch="$( [[ "$(uname -m)" == "arm64" ]] && echo arm64 || echo x64 )"
    dotnet build "$project" -f net11.0-ios -r "iossimulator-$arch" -c Debug
    app="$(ls -d "$here"/bin/Debug/net11.0-ios/iossimulator-"$arch"/*.app | head -1)"
    xcrun simctl install "$device" "$app"
    rm -f "$out/ios.log"
    if [[ -n "${REACTOR_HOST_APPEARANCE:-}" ]]; then
      # Follows the console log and answers each appearance request once, in order.
      (
        answered=0
        for _ in $(seq 1 "$timeout_seconds"); do
          sleep 0.3
          [[ -f "$out/ios.log" ]] || continue
          targets="$(grep -oE "REACTOR-LOOK-TOGGLE-SYSTEM (dark|light)" "$out/ios.log" | awk '{print $2}' || true)"
          count="$(printf '%s\n' "$targets" | grep -c . || true)"
          while (( answered < count )); do
            answered=$((answered + 1))
            xcrun simctl ui "$device" appearance "$(printf '%s\n' "$targets" | sed -n "${answered}p")"
          done
          grep -q "$done_marker" "$out/ios.log" && break
        done
      ) &
    fi
    if [[ -n "${REACTOR_HOST_MOTION:-}" ]]; then
      # Follows the console log and answers each reduce-motion request once, in order; the simulator's own setting is
      # saved first and put back when the run ends.
      ios_motion_saved="$(xcrun simctl spawn "$device" defaults read com.apple.Accessibility ReduceMotionEnabled 2>/dev/null || echo unset)"
      restore_ios_motion() {
        if [[ "$ios_motion_saved" == unset ]]; then
          xcrun simctl spawn "$device" defaults delete com.apple.Accessibility ReduceMotionEnabled > /dev/null 2>&1 || true
        else
          xcrun simctl spawn "$device" defaults write com.apple.Accessibility ReduceMotionEnabled -bool "$([[ "$ios_motion_saved" == 1 ]] && echo YES || echo NO)" > /dev/null 2>&1 || true
        fi
        xcrun simctl spawn "$device" notifyutil -p com.apple.accessibility.reduce.motion.status > /dev/null 2>&1 || true
      }
      trap restore_ios_motion EXIT
      (
        answered=0
        for _ in $(seq 1 "$timeout_seconds"); do
          sleep 0.3
          [[ -f "$out/ios.log" ]] || continue
          targets="$(grep -oE "REACTOR-ANIM-MOTION (off|on)" "$out/ios.log" | awk '{print $2}' || true)"
          count="$(printf '%s\n' "$targets" | grep -c . || true)"
          while (( answered < count )); do
            answered=$((answered + 1))
            if [[ "$(printf '%s\n' "$targets" | sed -n "${answered}p")" == off ]]; then value=YES; else value=NO; fi
            xcrun simctl spawn "$device" defaults write com.apple.Accessibility ReduceMotionEnabled -bool "$value" || true
            xcrun simctl spawn "$device" notifyutil -p com.apple.accessibility.reduce.motion.status || true
            xcrun simctl spawn "$device" notifyutil -p com.apple.UIKit.ReduceMotionStatusDidChange || true
          done
          grep -q "$done_marker" "$out/ios.log" && break
        done
      ) &
    fi
    launch_args=()
    if [[ -n "${REACTOR_APP_LOCALE:-}" ]]; then
      [[ "$REACTOR_APP_LOCALE" =~ ^[A-Za-z]{2,3}([_-][A-Za-z0-9]{2,8})?$ ]] || { echo "REACTOR_APP_LOCALE must be a language tag" >&2; exit 2; }
      launch_args=(-AppleLanguages "($REACTOR_APP_LOCALE)" -AppleLocale "$REACTOR_APP_LOCALE")
    fi
    SIMCTL_CHILD_REACTOR_DEVICE_TEST_FILTER="${REACTOR_DEVICE_TEST_FILTER:-}" SIMCTL_CHILD_REACTOR_HOST_GESTURES="${REACTOR_HOST_GESTURES:-}" SIMCTL_CHILD_REACTOR_HOST_MOTION="${REACTOR_HOST_MOTION:-}" \
    SIMCTL_CHILD_REACTOR_DEVICE_TEST_REPEAT="${REACTOR_DEVICE_TEST_REPEAT:-}" SIMCTL_CHILD_REACTOR_GC_STRESS_MS="${REACTOR_GC_STRESS_MS:-}" SIMCTL_CHILD_REACTOR_RELEASED_HOLD="${REACTOR_RELEASED_HOLD:-}" \
      with_timeout xcrun simctl launch --console-pty --terminate-running-process "$device" "$app_id" ${launch_args[@]+"${launch_args[@]}"} > "$out/ios.log" 2>&1 || true
    extract_tap < "$out/ios.log" > "$tap"
    ;;
  android)
    adb_cmd=(adb)
    [[ -n "$device" ]] && adb_cmd+=(-s "$device")
    abi="$("${adb_cmd[@]}" shell getprop ro.product.cpu.abi | tr -d '\r')"
    case "$abi" in
      arm64-v8a) rid=android-arm64 ;;
      x86_64) rid=android-x64 ;;
      *) echo "Unsupported device ABI '$abi'." >&2; exit 2 ;;
    esac
    # Debug APKs fast-deploy their assemblies; embed them so a plain install runs.
    dotnet build "$project" -f net11.0-android -r "$rid" -c Debug -p:EmbedAssembliesIntoApk=true
    apk="$here/bin/Debug/net11.0-android/$rid/$app_id-Signed.apk"
    "${adb_cmd[@]}" install -r "$apk"
    activity="$("${adb_cmd[@]}" shell cmd package resolve-activity --brief "$app_id" | tail -1 | tr -d '\r')"
    # A process left from an earlier run would answer pidof below.
    "${adb_cmd[@]}" shell am force-stop "$app_id"
    # The app's own locales, saved before the run changes them and put back on any exit (the trap is in place before
    # the change, so a failure right after it still restores).
    saved_app_locales=""
    restore_locale() {
      [[ -n "${REACTOR_APP_LOCALE:-}" ]] || return 0
      if [[ -n "$saved_app_locales" ]]; then "${adb_cmd[@]}" shell cmd locale set-app-locales "$app_id" --locales "$saved_app_locales" > /dev/null 2>&1 || true
      else "${adb_cmd[@]}" shell cmd locale set-app-locales "$app_id" > /dev/null 2>&1 || true; fi
      return 0
    }
    if [[ -n "${REACTOR_APP_LOCALE:-}" ]]; then
      [[ "$REACTOR_APP_LOCALE" =~ ^[A-Za-z]{2,3}([_-][A-Za-z0-9]{2,8})?$ ]] || { echo "REACTOR_APP_LOCALE must be a language tag" >&2; exit 2; }
      # "Locales for <package> for user 0 are [ar,he]": the bracketed list, kept only if it is a list of tags.
      saved_app_locales="$("${adb_cmd[@]}" shell cmd locale get-app-locales "$app_id" 2>/dev/null | tr -d '\r' | sed -nE 's/.*\[([A-Za-z0-9_,-]*)\].*/\1/p')"
      trap restore_locale EXIT
      "${adb_cmd[@]}" shell cmd locale set-app-locales "$app_id" --locales "$REACTOR_APP_LOCALE"
      "${adb_cmd[@]}" shell am force-stop "$app_id"
    fi
    "${adb_cmd[@]}" logcat -c
    # adb shell re-parses the command on the device, so the filter goes in single quotes (it may
    # contain | or [ ]); fixture names never contain one, so a filter with ' is rejected.
    if [[ "${REACTOR_DEVICE_TEST_FILTER:-}" == *"'"* ]]; then echo "REACTOR_DEVICE_TEST_FILTER must not contain '" >&2; exit 2; fi
    "${adb_cmd[@]}" shell am start -n "$activity" ${REACTOR_DEVICE_TEST_FILTER:+-e REACTOR_DEVICE_TEST_FILTER "'$REACTOR_DEVICE_TEST_FILTER'"} \
      ${REACTOR_HOST_MOTION:+-e REACTOR_HOST_MOTION 1} ${REACTOR_HOST_A11Y_DUMP:+-e REACTOR_HOST_A11Y_DUMP 1} \
      ${REACTOR_RUNNER_PER_WINDOW:+-e REACTOR_RUNNER_PER_WINDOW 1} > /dev/null
    launched=$SECONDS
    deadline=$((SECONDS + timeout_seconds))
    # Requests are taken only from the app's own process: logcat is scoped to its PID, and each request
    # line must match its exact shape (integers only) before any of it reaches the shell.
    app_pid=""
    for _ in $(seq 1 100); do
      app_pid="$("${adb_cmd[@]}" shell pidof -s "$app_id" 2>/dev/null | tr -d '\r' || true)"
      [[ "$app_pid" =~ ^[0-9]+$ ]] && break
      app_pid=""
      sleep 0.1
    done
    if [[ -z "$app_pid" ]]; then echo "The app's process didn't start." >&2; exit 1; fi
    request='^I/DOTNET[[:space:]]*\([[:space:]]*[0-9]+\):[[:space:]]'
    gesture_re="${request}REACTOR-GESTURE ([0-9]{1,6}) (-?[0-9]{1,5}) (-?[0-9]{1,5}) (-?[0-9]{1,5}) ([0-9]{1,5}) ([0-9]{1,5})\$"
    key_back_re="${request}REACTOR-KEY-BACK [0-9]{1,6}\$"
    appearance_re="${request}REACTOR-LOOK-TOGGLE-SYSTEM (dark|light)\$"
    to_front_re="${request}REACTOR-BRING-TO-FRONT\$"
    dump_re="${request}REACTOR-A11Y-DUMP ([0-9]{1,6})\$"
    # Spec 906 (4e): keys, key combinations, drag and drop, mouse events, taps and holds from the shell (integers only).
    tap_re="${request}REACTOR-TAP [0-9]{1,6} ([0-9]{1,5}) ([0-9]{1,5})\$"
    hold_re="${request}REACTOR-HOLD [0-9]{1,6} ([0-9]{1,5}) ([0-9]{1,5}) ([0-9]{1,5})\$"
    key_re="${request}REACTOR-KEY [0-9]{1,6} ([0-9]{1,3})\$"
    combo_re="${request}REACTOR-KEYCOMBO [0-9]{1,6} ([0-9]{1,3}( [0-9]{1,3}){1,3})\$"
    dnd_re="${request}REACTOR-DND [0-9]{1,6} ([0-9]{1,5}) ([0-9]{1,5}) ([0-9]{1,5}) ([0-9]{1,5}) ([0-9]{1,5})\$"
    mouse_re="${request}REACTOR-MOUSE [0-9]{1,6} (MOVE|DOWN|UP) ([0-9]{1,5}) ([0-9]{1,5})\$"
    # Spec 906 §7 revision 2 (B2): an acknowledged input, performed synchronously and in order, then its id appended
    # to the app's files/reactor-acks (run-as works for this debuggable app).
    seq_re="${request}REACTOR-SEQ ([0-9]{1,6}) (TAP|HOLD|KEY|COMBO) ([0-9]{1,5})( [0-9]{1,5})?( [0-9]{1,5})?\$"
    motion_re="${request}REACTOR-ANIM-MOTION (off|on|lowpower-on|lowpower-off|[0-9]{1,2}(\.[0-9]{1,2})?)\$"
    # A decimal integer the regex already matched (an optional minus and digits), without octal surprises.
    int_of() { local v="$1" sign=1; [[ "$v" == -* ]] && { sign=-1; v="${v#-}"; }; echo $((sign * 10#$v)); }
    # Fixtures that need a real back key (an app can't inject one into itself) log REACTOR-KEY-BACK;
    # each one gets one key event to the focused window. The runner logs REACTOR-BRING-TO-FRONT when a
    # fixture left the app in the background; the shell can bring it back, which the app itself can't.
    # The log is followed as a stream, so a request is answered at once: polling full dumps fell
    # seconds behind on a loaded machine, and a key that came after its fixture gave up landed on the
    # next one.
    fifo="$out/android-logcat.fifo"
    rm -f "$fifo"
    mkfifo "$fifo"
    "${adb_cmd[@]}" logcat --pid="$app_pid" -v brief -s DOTNET:I > "$fifo" &
    logcat_pid=$!
    # The device's own values, saved before anything changes them (REACTOR_HOST_MOTION=1 only); only what this run
    # changed is put back, to what it was.
    saved_scale="" saved_low_power="" changed_scale="" changed_low_power="" changed_battery=""
    if [[ -n "${REACTOR_HOST_MOTION:-}" ]]; then
      saved_scale="$("${adb_cmd[@]}" shell settings get global animator_duration_scale | tr -d '\r')"
      saved_low_power="$("${adb_cmd[@]}" shell settings get global low_power | tr -d '\r')"
    fi
    put_back() { # <setting> <saved value>
      if [[ "$2" == null || -z "$2" ]]; then "${adb_cmd[@]}" shell settings delete global "$1" > /dev/null 2>&1 || true
      else "${adb_cmd[@]}" shell settings put global "$1" "$2" > /dev/null 2>&1 || true; fi
    }
    restore_motion() {
      [[ -n "$changed_scale" ]] && put_back animator_duration_scale "$saved_scale"
      [[ -n "$changed_low_power" ]] && put_back low_power "$saved_low_power"
      [[ -n "$changed_battery" ]] && { "${adb_cmd[@]}" shell cmd battery reset > /dev/null 2>&1 || true; }
      return 0
    }
    trap 'kill "$logcat_pid" 2>/dev/null || true; rm -f "$fifo"; restore_motion; restore_locale' EXIT
    exec 3< "$fifo"
    while :; do
      if (( SECONDS > deadline )); then echo "Timed out waiting for the device tests." >&2; break; fi
      if ! IFS= read -r -t 1 line <&3; then
        kill -0 "$logcat_pid" 2>/dev/null || { echo "adb logcat stopped." >&2; break; }
        continue
      fi
      line="${line%$'\r'}"
      if [[ "$line" == *"$done_marker"* ]]; then
        break
      elif [[ "$line" =~ $key_back_re ]]; then
        "${adb_cmd[@]}" shell input keyevent 4
      elif [[ -n "${REACTOR_HOST_APPEARANCE:-}" && "$line" =~ $appearance_re ]]; then
        if [[ "${BASH_REMATCH[1]}" == dark ]]; then "${adb_cmd[@]}" shell cmd uimode night yes > /dev/null; else "${adb_cmd[@]}" shell cmd uimode night no > /dev/null; fi
      elif [[ -n "${REACTOR_HOST_MOTION:-}" && "$line" =~ $motion_re ]]; then
        case "${BASH_REMATCH[1]}" in
          off) changed_scale=1; "${adb_cmd[@]}" shell settings put global animator_duration_scale 0 > /dev/null ;;
          on) changed_scale=1; "${adb_cmd[@]}" shell settings put global animator_duration_scale 1 > /dev/null ;;
          lowpower-on) changed_battery=1; changed_low_power=1; "${adb_cmd[@]}" shell cmd battery unplug > /dev/null; "${adb_cmd[@]}" shell settings put global low_power 1 > /dev/null ;;
          lowpower-off) changed_low_power=1; "${adb_cmd[@]}" shell settings put global low_power 0 > /dev/null; "${adb_cmd[@]}" shell cmd battery reset > /dev/null ;;
          *) changed_scale=1; "${adb_cmd[@]}" shell settings put global animator_duration_scale "${BASH_REMATCH[1]}" > /dev/null ;;
        esac
      elif [[ -n "${REACTOR_HOST_A11Y_DUMP:-}" && "$line" =~ $dump_re ]]; then
        # The accessibility tree as UiAutomator (an accessibility service) reads it, opted in: the dump holds the
        # screen's text. Written to the shell's private /data/local/tmp, pulled, then removed from the device.
        dump_id=$(int_of "${BASH_REMATCH[1]}")
        dump_path="/data/local/tmp/reactor-a11y-$dump_id.xml"
        ( "${adb_cmd[@]}" shell uiautomator dump --compressed "$dump_path" > /dev/null 2>&1 \
          && "${adb_cmd[@]}" pull "$dump_path" "$out/a11y-$dump_id.xml" > /dev/null 2>&1; \
          "${adb_cmd[@]}" shell rm -f "$dump_path" > /dev/null 2>&1 ) &
      elif [[ "$line" =~ $seq_re ]]; then
        seq_id=$(int_of "${BASH_REMATCH[1]}"); seq_a=$(int_of "${BASH_REMATCH[3]}")
        seq_b="${BASH_REMATCH[4]# }"; seq_c="${BASH_REMATCH[5]# }"
        case "${BASH_REMATCH[2]}" in
          TAP) "${adb_cmd[@]}" shell input tap "$seq_a" "$(int_of "$seq_b")" > /dev/null 2>&1 ;;
          HOLD) "${adb_cmd[@]}" shell input swipe "$seq_a" "$(int_of "$seq_b")" "$seq_a" "$(int_of "$seq_b")" "$(int_of "$seq_c")" > /dev/null 2>&1 ;;
          KEY) "${adb_cmd[@]}" shell input keyevent "$seq_a" > /dev/null 2>&1 ;;
          COMBO) "${adb_cmd[@]}" shell input keycombination "$seq_a" "$(int_of "$seq_b")" > /dev/null 2>&1 ;;
        esac
        "${adb_cmd[@]}" shell run-as "$app_id" sh -c "'echo $seq_id >> files/reactor-acks'" > /dev/null 2>&1 || true
      elif [[ "$line" =~ $tap_re ]]; then
        "${adb_cmd[@]}" shell input tap "$(int_of "${BASH_REMATCH[1]}")" "$(int_of "${BASH_REMATCH[2]}")" > /dev/null 2>&1 &
      elif [[ "$line" =~ $hold_re ]]; then
        hx=$(int_of "${BASH_REMATCH[1]}"); hy=$(int_of "${BASH_REMATCH[2]}")
        "${adb_cmd[@]}" shell input swipe "$hx" "$hy" "$hx" "$hy" "$(int_of "${BASH_REMATCH[3]}")" > /dev/null 2>&1 &
      elif [[ "$line" =~ $key_re ]]; then
        "${adb_cmd[@]}" shell input keyevent "$(int_of "${BASH_REMATCH[1]}")" > /dev/null 2>&1 &
      elif [[ "$line" =~ $combo_re ]]; then
        # The codes were matched as space-separated integers; word splitting is intended.
        # shellcheck disable=SC2086
        "${adb_cmd[@]}" shell input keycombination ${BASH_REMATCH[1]} > /dev/null 2>&1 &
      elif [[ "$line" =~ $dnd_re ]]; then
        "${adb_cmd[@]}" shell input draganddrop "$(int_of "${BASH_REMATCH[1]}")" "$(int_of "${BASH_REMATCH[2]}")" \
          "$(int_of "${BASH_REMATCH[3]}")" "$(int_of "${BASH_REMATCH[4]}")" "$(int_of "${BASH_REMATCH[5]}")" > /dev/null 2>&1 &
      elif [[ "$line" =~ $mouse_re ]]; then
        "${adb_cmd[@]}" shell input mouse motionevent "${BASH_REMATCH[1]}" "$(int_of "${BASH_REMATCH[2]}")" "$(int_of "${BASH_REMATCH[3]}")" > /dev/null 2>&1 &
      elif [[ "$line" =~ $to_front_re ]]; then
        "${adb_cmd[@]}" shell am start -n "$activity" > /dev/null
      elif [[ "$line" =~ $gesture_re ]]; then
        # A real touch drag from the shell: REACTOR-GESTURE <id> <x> <y> <dx> <moveMs> <holdMs> (screen pixels).
        gx=$(int_of "${BASH_REMATCH[2]}"); gy=$(int_of "${BASH_REMATCH[3]}"); gdx=$(int_of "${BASH_REMATCH[4]}")
        ghold=$(int_of "${BASH_REMATCH[6]}")
        steps=4; script="input motionevent DOWN $gx $gy"
        for ((i = 1; i <= steps; i++)); do script+="; input motionevent MOVE $((gx + gdx * i / steps)) $gy"; done
        (( ghold > 0 )) && script+="; sleep $((ghold / 1000)).$(printf '%03d' $((ghold % 1000)))"
        script+="; input motionevent UP $((gx + gdx)) $gy"
        "${adb_cmd[@]}" shell "$script" > /dev/null 2>&1 &
      fi
    done
    exec 3<&-
    kill "$logcat_pid" 2>/dev/null || true
    wait "$logcat_pid" 2>/dev/null || true
    rm -f "$fifo"
    "${adb_cmd[@]}" logcat -d --pid="$app_pid" -s DOTNET:I > "$out/android.log"
    extract_tap < "$out/android.log" > "$tap"
    ;;
  *)
    echo "Unknown platform '$platform'." >&2
    exit 2
    ;;
esac

cat "$tap"
# Host_Tree's dumps are checked here, on the host that wrote them (spec 905 §4.7).
host_tree_failed=""
case "$platform" in
  ios|android)
    if grep -q "HOST-TREE " "$out/$platform.log" 2>/dev/null; then
      python3 "$here/host-tree-check.py" "$platform" || host_tree_failed=1
    fi
    ;;
esac
[[ -z "$host_tree_failed" ]] || { echo "The host's accessibility tree check failed on $platform." >&2; exit 1; }
# Exactly one run's report, and it passed.
if ! grep -q "^$done_marker" "$tap" && (( SECONDS - launched >= timeout_seconds )); then
  echo "Device tests on $platform were stopped after the ${timeout_seconds} s limit (REACTOR_DEVICE_TEST_TIMEOUT), before they finished." >&2
fi
[[ "$(grep -c "^$done_marker" "$tap")" == 1 ]] && grep -q "^$done_marker exit=0" "$tap" || { echo "Device tests failed or did not finish on $platform." >&2; exit 1; }
