#!/usr/bin/env bash
# Runs the MAUI renderer benchmark (Release) on one platform and saves its result lines.
#
#   tests/Reactor.Maui.Benchmark/run.sh maccatalyst
#   tests/Reactor.Maui.Benchmark/run.sh ios [simulator-udid]      (default: the booted simulator)
#   tests/Reactor.Maui.Benchmark/run.sh android [adb-serial]      (default: the only device)
#
# REACTOR_BENCH_MODE=anchor compares rows as components with and without a pass-through anchor
# per component (spec 901 §5) instead of the two renderers; output then goes to <platform>-anchor.*.
#
# REACTOR_BENCH_WARMUP, _MEASURED, _SHORT_REPEAT, _PREFIX, _INJECT_NS, _INJECT_BYTES, _SCENARIOS and _LOOK_LEGS reach the app (see BenchmarkPage).
# REACTOR_BENCH_APP_ID builds and runs under another application id, so two builds (a baseline and a candidate)
# can be installed side by side; REACTOR_BENCH_NO_BUILD=1 launches the installed app without building or
# installing (paired.py alternates them); REACTOR_BENCH_NAME overrides the output name.
#
# Output: artifacts/maui-bench/<platform>.jsonl, one JSON object per REACTOR_BENCH line
# ({"kind":"ENV"|"RESULT", ...}). Fails if the run reports an error or does not finish.
set -euo pipefail

platform="${1:?usage: run.sh maccatalyst|ios|android|windows [device]}"
device="${2:-}"
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
project="$here/Reactor.Maui.Benchmark.csproj"
app_id="${REACTOR_BENCH_APP_ID:-com.microsoft.reactor.maui.benchmark}"
build=(-p:ApplicationId="$app_id")
no_build="${REACTOR_BENCH_NO_BUILD:-}"
out="$root/artifacts/maui-bench"
name="${REACTOR_BENCH_NAME:-$platform${REACTOR_BENCH_MODE:+-$REACTOR_BENCH_MODE}}"
log="$out/$name.log"
timeout_seconds="${REACTOR_BENCH_TIMEOUT:-1200}"
mkdir -p "$out"
rm -f "$log"

with_timeout() { perl -e 'alarm shift; exec @ARGV' "$timeout_seconds" "$@"; }

case "$platform" in
  maccatalyst)
    [[ -n "$no_build" ]] || dotnet build "$project" -f net11.0-maccatalyst -c Release "${build[@]}"
    # The universal bundle; the per-architecture one in a RID folder is not validly signed.
    app="$(ls -d "$here"/bin/Release/net11.0-maccatalyst/*.app | head -1)"
    with_timeout open -W -n "$app" --stderr "$log" --env "REACTOR_BENCH_MODE=${REACTOR_BENCH_MODE:-}" \
      --env "REACTOR_BENCH_WARMUP=${REACTOR_BENCH_WARMUP:-}" --env "REACTOR_BENCH_MEASURED=${REACTOR_BENCH_MEASURED:-}" --env "REACTOR_BENCH_INJECT_NS=${REACTOR_BENCH_INJECT_NS:-}" --env "REACTOR_BENCH_INJECT_BYTES=${REACTOR_BENCH_INJECT_BYTES:-}" --env "REACTOR_BENCH_PREFIX=${REACTOR_BENCH_PREFIX:-}" --env "REACTOR_BENCH_SHORT_REPEAT=${REACTOR_BENCH_SHORT_REPEAT:-}" --env "REACTOR_BENCH_SCENARIOS=${REACTOR_BENCH_SCENARIOS:-}" --env "REACTOR_BENCH_LOOK_LEGS=${REACTOR_BENCH_LOOK_LEGS:-}" &
    opener=$!
    until grep -qE "REACTOR_BENCH_(DONE|ERROR)" "$log" 2>/dev/null; do
      kill -0 "$opener" 2>/dev/null || break
      sleep 5
    done
    pid="$(pgrep -f "$(basename "$app")/Contents/MacOS" || true)"
    [[ -n "$pid" ]] && kill $pid
    wait "$opener" || true
    ;;
  ios)
    if [[ -z "$device" ]]; then
      device="$(xcrun simctl list devices booted | sed -nE 's/.*\(([0-9A-F-]{36})\) \(Booted\).*/\1/p' | head -1)"
    fi
    [[ -n "$device" ]] || { echo "No booted iOS simulator; boot one or pass its UDID." >&2; exit 2; }
    arch="$( [[ "$(uname -m)" == "arm64" ]] && echo arm64 || echo x64 )"
    if [[ -z "$no_build" ]]; then
      dotnet build "$project" -f net11.0-ios -r "iossimulator-$arch" -c Release "${build[@]}"
      app="$(ls -d "$here"/bin/Release/net11.0-ios/iossimulator-"$arch"/*.app | head -1)"
      xcrun simctl install "$device" "$app"
    fi
    SIMCTL_CHILD_REACTOR_BENCH_MODE="${REACTOR_BENCH_MODE:-}" SIMCTL_CHILD_REACTOR_BENCH_WARMUP="${REACTOR_BENCH_WARMUP:-}" \
      SIMCTL_CHILD_REACTOR_BENCH_MEASURED="${REACTOR_BENCH_MEASURED:-}" SIMCTL_CHILD_REACTOR_BENCH_INJECT_NS="${REACTOR_BENCH_INJECT_NS:-}" \
      SIMCTL_CHILD_REACTOR_BENCH_INJECT_BYTES="${REACTOR_BENCH_INJECT_BYTES:-}" SIMCTL_CHILD_REACTOR_BENCH_PREFIX="${REACTOR_BENCH_PREFIX:-}" SIMCTL_CHILD_REACTOR_BENCH_SHORT_REPEAT="${REACTOR_BENCH_SHORT_REPEAT:-}" SIMCTL_CHILD_REACTOR_BENCH_SCENARIOS="${REACTOR_BENCH_SCENARIOS:-}" SIMCTL_CHILD_REACTOR_BENCH_LOOK_LEGS="${REACTOR_BENCH_LOOK_LEGS:-}" xcrun simctl launch --console-pty --terminate-running-process "$device" "$app_id" > "$log" 2>&1 &
    launcher=$!
    deadline=$((SECONDS + timeout_seconds))
    until grep -qE "REACTOR_BENCH_(DONE|ERROR)" "$log" 2>/dev/null || (( SECONDS > deadline )); do sleep 5; done
    xcrun simctl terminate "$device" "$app_id" 2>/dev/null || true
    wait "$launcher" 2>/dev/null || true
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
    if [[ -z "$no_build" ]]; then
      dotnet build "$project" -f net11.0-android -r "$rid" -c Release "${build[@]}"
      "${adb_cmd[@]}" install -r "$here/bin/Release/net11.0-android/$rid/$app_id-Signed.apk"
    fi
    activity="$("${adb_cmd[@]}" shell cmd package resolve-activity --brief "$app_id" | tail -1 | tr -d '\r')"
    # A run left behind (a killed harness) would take the intent and never report: start from a stopped app.
    "${adb_cmd[@]}" shell am force-stop "$app_id"
    "${adb_cmd[@]}" logcat -c
    "${adb_cmd[@]}" shell am start -n "$activity" ${REACTOR_BENCH_MODE:+-e REACTOR_BENCH_MODE "$REACTOR_BENCH_MODE"} \
      ${REACTOR_BENCH_WARMUP:+-e REACTOR_BENCH_WARMUP "$REACTOR_BENCH_WARMUP"} ${REACTOR_BENCH_MEASURED:+-e REACTOR_BENCH_MEASURED "$REACTOR_BENCH_MEASURED"} \
      ${REACTOR_BENCH_INJECT_NS:+-e REACTOR_BENCH_INJECT_NS "$REACTOR_BENCH_INJECT_NS"} \
      ${REACTOR_BENCH_INJECT_BYTES:+-e REACTOR_BENCH_INJECT_BYTES "$REACTOR_BENCH_INJECT_BYTES"} \
      ${REACTOR_BENCH_PREFIX:+-e REACTOR_BENCH_PREFIX "$REACTOR_BENCH_PREFIX"} \
      ${REACTOR_BENCH_LOOK_LEGS:+-e REACTOR_BENCH_LOOK_LEGS "$REACTOR_BENCH_LOOK_LEGS"} \
      ${REACTOR_BENCH_SHORT_REPEAT:+-e REACTOR_BENCH_SHORT_REPEAT "$REACTOR_BENCH_SHORT_REPEAT"} \
      ${REACTOR_BENCH_SCENARIOS:+-e REACTOR_BENCH_SCENARIOS "$REACTOR_BENCH_SCENARIOS"} > /dev/null
    deadline=$((SECONDS + timeout_seconds))
    until "${adb_cmd[@]}" logcat -d -s DOTNET:I | grep -qE "REACTOR_BENCH_(DONE|ERROR)" || (( SECONDS > deadline )); do sleep 10; done
    "${adb_cmd[@]}" logcat -d -s DOTNET:I > "$log"
    "${adb_cmd[@]}" shell am force-stop "$app_id"
    ;;
  windows)
    # Spec 908 §7.3: the unpackaged Release app on the runner's desktop (Git Bash). Each worktree has its own build, so
    # the application id isn't needed to keep a baseline and a candidate apart. (ls fails for the patterns that don't
    # match; under pipefail that ended the script silently, hence `|| true`.)
    tfm=net11.0-windows10.0.19041.0
    [[ -n "$no_build" ]] || dotnet build "$project" -f "$tfm" -c Release -p:Platform=x64
    exe="$(ls "$here"/bin/x64/Release/"$tfm"/*/Reactor.Maui.Benchmark.exe "$here"/bin/x64/Release/"$tfm"/Reactor.Maui.Benchmark.exe "$here"/bin/Release/"$tfm"/*/Reactor.Maui.Benchmark.exe 2>/dev/null | head -1 || true)"
    [[ -n "$exe" ]] || { echo "No benchmark executable under $here/bin." >&2; exit 2; }
    with_timeout "$exe" > "$log" 2>&1 &
    runner=$!
    until grep -qE "REACTOR_BENCH_(DONE|ERROR)" "$log" 2>/dev/null; do
      kill -0 "$runner" 2>/dev/null || break
      sleep 5
    done
    sleep 1
    kill "$runner" 2>/dev/null || true
    taskkill //F //IM Reactor.Maui.Benchmark.exe > /dev/null 2>&1 || true
    wait "$runner" 2>/dev/null || true
    ;;
  *)
    echo "Unknown platform '$platform'." >&2
    exit 2
    ;;
esac

perl -ne 'print qq({"kind":"$1",) . substr($2, 1) . "\n" if /REACTOR_BENCH_(ENV|RESULT) (\{.*\})\s*$/' "$log" > "$out/$name.jsonl"
if grep -q "REACTOR_BENCH_ERROR" "$log" || ! grep -q "REACTOR_BENCH_DONE" "$log"; then
  echo "Benchmark failed or did not finish on $platform; see $log. Its tail:" >&2
  tail -20 "$log" >&2 || true
  exit 1
fi
cat "$out/$name.jsonl"
