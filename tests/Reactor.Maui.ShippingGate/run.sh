#!/usr/bin/env bash
# The shipping gate (spec 905 §2.14 premise 10): the packed packages, consumed by fresh apps outside the repository.
#
#   tests/Reactor.Maui.ShippingGate/run.sh pack                         pack Reactor.Core and Reactor.Maui into the feed
#   tests/Reactor.Maui.ShippingGate/run.sh headless                     the net11.0 consumer (the unit-test path)
#   tests/Reactor.Maui.ShippingGate/run.sh <csharp|xaml> maccatalyst
#   tests/Reactor.Maui.ShippingGate/run.sh <csharp|xaml> ios <simulator-udid>
#   tests/Reactor.Maui.ShippingGate/run.sh <csharp|xaml> android <adb-serial>
#
# REACTOR_SHIP_UPSTREAM replaces nuget.org as the consumers' other source.
# A build is Debug (the configuration Hot Reload runs in). REACTOR_SHIP_PUBLISH=1 publishes instead of building: Android trimmed (TrimMode=full), iOS and Mac Catalyst with
# NativeAOT. The build's IL warnings (trim, AOT) are saved beside it, and any that names a Reactor assembly fails the
# run. Work goes to $REACTOR_SHIP_WORK (default ~/.cache/reactor-maui-ship), outside the repository, so none of the
# repository's MSBuild props, central package versions or feeds reach the consumers: their only Reactor reference
# is the packed Microsoft.UI.Reactor.Maui from the local feed. Each app prints SHIP-CHECK lines and SHIP-DONE.
set -euo pipefail

command="${1:?usage: run.sh pack | headless | csharp|xaml maccatalyst|ios|android [device]}"
platform="${2:-}"
device="${3:-}"
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
work="${REACTOR_SHIP_WORK:-$HOME/.cache/reactor-maui-ship}"
feed="$work/feed"
publish="${REACTOR_SHIP_PUBLISH:-}"
timeout_seconds="${REACTOR_SHIP_TIMEOUT:-600}"
# Where everything but Reactor comes from (a mirror of nuget.org where nuget.org itself isn't reachable). The packed
# version is unique per pack, so the shared global packages folder can't serve a stale Reactor package.
upstream="${REACTOR_SHIP_UPSTREAM:-https://api.nuget.org/v3/index.json}"
# REACTOR_SHIP_IL_CONTROL=1 compiles a known IL2057 into the app: the detector's positive control (the count is non-zero).
il_control="$( [[ -n "${REACTOR_SHIP_IL_CONTROL:-}" ]] && echo true || echo false )"
export NuGetAudit=false
mkdir -p "$work"

with_timeout() { perl -e 'alarm shift; exec @ARGV' "$timeout_seconds" "$@"; }

# Copies a consumer (and the shared files it lists) to the work folder, with props that stop MSBuild's upward search.
stage() {
  local name="$1" dir="$work/$1"
  shift
  [[ -f "$work/version.txt" ]] || { echo "Run 'run.sh pack' first." >&2; exit 2; }
  rm -rf "$dir"
  mkdir -p "$dir"
  for item in "$@"; do cp -R "$here/Shared/$item" "$dir/"; done
  cp -R "$here/$name/." "$dir/"
  cp "$root/global.json" "$dir/"
  cat > "$dir/Directory.Build.props" <<EOF
<Project><PropertyGroup><ReactorShipVersion>$(cat "$work/version.txt")</ReactorShipVersion></PropertyGroup></Project>
EOF
  echo '<Project />' > "$dir/Directory.Build.targets"
  echo '<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>' > "$dir/Directory.Packages.props"
  cat > "$dir/NuGet.config" <<EOF
<configuration>
  <packageSources>
    <clear />
    <add key="reactor-ship" value="$feed" />
    <add key="upstream" value="$upstream" />
  </packageSources>
  <disabledPackageSources>
    <clear />
  </disabledPackageSources>
  <!-- Reactor's packages come only from the packed feed, everything else only from upstream: an upstream package of
       the same id can never stand in for the build under test. -->
  <packageSourceMapping>
    <packageSource key="reactor-ship">
      <package pattern="Microsoft.UI.Reactor.*" />
    </packageSource>
    <packageSource key="upstream">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
EOF
  echo "$dir"
}

# Reads the markers: fails on any FAIL or ERROR line, or a missing SHIP-DONE.
verdict() {
  local log="$1"
  grep -E "SHIP-(CHECK|ERROR|DONE)" "$log" | sed -E 's/^.*(SHIP-)/\1/' || true
  grep -q "SHIP-DONE checks=[0-9]* failures=0" "$log" && ! grep -qE "SHIP-CHECK FAIL|SHIP-ERROR" "$log"
}

# The IL warnings of a build log; a Reactor one fails the run.
il_warnings() {
  local log="$1" out="$2"
  grep -oE "warning IL[0-9]+:[^[]*" "$log" | sort -u > "$out" || true
  echo "IL warnings: $(wc -l < "$out" | tr -d ' ') ($out)"
  if grep -q "Microsoft.UI.Reactor" "$out"; then
    echo "Reactor IL warnings:" >&2
    grep "Microsoft.UI.Reactor" "$out" >&2
    return 1
  fi
}

case "$command" in
  pack)
    version="0.0.0-ship.$(date +%Y%m%d%H%M%S)"
    rm -rf "$feed"
    dotnet pack "$root/src/Reactor.Core/Reactor.Core.csproj" -c Release -o "$feed" -p:Version="$version"
    dotnet pack "$root/src/Reactor.Maui/Reactor.Maui.csproj" -c Release -o "$feed" -p:Version="$version"
    echo "$version" > "$work/version.txt"
    ls "$feed"
    ;;
  headless)
    dir="$(stage Headless Ship.cs Identity.cs Wrappers.cs)"
    # The package's analyzers reach the consumer: AnalyzerProbe.cs's async lambda must draw REACTOR_ANIM_003, and no
    # other Reactor diagnostic may fire on the consumer's code.
    dotnet build "$dir/ShipHeadless.csproj" -c Release > "$dir/build.log" 2>&1 || { tail -30 "$dir/build.log" >&2; exit 1; }
    diagnostics="$(grep -oE "(warning|error) REACTOR_[A-Z0-9_]+" "$dir/build.log" | sort | uniq -c || true)"
    echo "Reactor diagnostics in the consumer build: ${diagnostics:-none}"
    grep -q "REACTOR_ANIM_003" "$dir/build.log" || { echo "SHIP-CHECK FAIL analyzers: the packed REACTOR_ANIM_003 didn't fire on AnalyzerProbe.cs" >&2; exit 1; }
    # Spec 908 WAN1: the hook rules on a MAUI component: REACTOR_HOOKS_001 exactly on the conditional hook, none on the
    # clean component (the negative control; the build log names the file and line).
    hooks="$(grep -oE "AnalyzerProbe\.cs\([0-9]+,[0-9]+\): (warning|error) REACTOR_HOOKS_001" "$dir/build.log" | sort -u || true)"
    [[ -n "$hooks" ]] || { echo "SHIP-CHECK FAIL analyzers: the packed REACTOR_HOOKS_001 didn't fire on the MAUI component's conditional hook" >&2; exit 1; }
    clean_line="$(grep -n "class AnalyzerProbeClean" "$dir/AnalyzerProbe.cs" | cut -d: -f1)"
    if echo "$hooks" | awk -F'[(,]' -v from="$clean_line" '$2 > from' | grep -q .; then
      echo "SHIP-CHECK FAIL analyzers: REACTOR_HOOKS_001 fired on the clean component" >&2; exit 1
    fi
    if grep -oE "(warning|error) REACTOR_[A-Z0-9_]+" "$dir/build.log" | grep -vE "REACTOR_ANIM_003|REACTOR_HOOKS_001" | grep -q .; then
      echo "SHIP-CHECK FAIL analyzers: another Reactor diagnostic fired on the consumer" >&2; exit 1
    fi
    echo "SHIP-CHECK ok analyzers: the packed REACTOR_ANIM_003 fires on an async lambda, REACTOR_HOOKS_001 on a MAUI component's conditional hook (not on its clean twin), and nothing else fires"
    dotnet run --project "$dir/ShipHeadless.csproj" -c Release --no-build | tee "$dir/run.log"
    verdict "$dir/run.log"
    ;;
  csharp|xaml)
    name="$( [[ "$command" == csharp ]] && echo CSharp || echo Xaml )"
    app_id="com.microsoft.reactor.maui.ship.$command"
    dir="$(stage "$name" Ship.cs Identity.cs Wrappers.cs Platforms Resources)"
    project="$dir/ShipApp.csproj"
    build_log="$dir/build.log"
    log="$dir/run.log"
    arch="$( [[ "$(uname -m)" == "arm64" ]] && echo arm64 || echo x64 )"
    # A build is the Debug configuration, Hot Reload's (Release trims MetadataUpdateHandler away); a publish is Release.
    config="$( [[ -n "$publish" ]] && echo Release || echo Debug )"
    case "$platform" in
      maccatalyst)
        if [[ -n "$publish" ]]; then
          dotnet publish "$project" -f net11.0-maccatalyst -c Release -r "maccatalyst-$arch" -p:PublishAot=true -p:ShipPublish=true -p:ShipILControl="$il_control" 2>&1 | tee "$build_log"
          app="$(ls -d "$dir"/bin/Release/net11.0-maccatalyst/maccatalyst-"$arch"/*.app | head -1)"
        else
          dotnet build "$project" -f net11.0-maccatalyst -c "$config" 2>&1 | tee "$build_log"
          app="$(find "$dir/bin/$config/net11.0-maccatalyst" -maxdepth 2 -name "*.app" | head -1)"
        fi
        with_timeout open -W -n "$app" --stdout "$log" --stderr "$log" &
        opener=$!
        until grep -qE "SHIP-DONE|SHIP-ERROR" "$log" 2>/dev/null; do kill -0 "$opener" 2>/dev/null || break; sleep 2; done
        sleep 1
        pid="$(pgrep -f "$(basename "$app")/Contents/MacOS" || true)"
        [[ -n "$pid" ]] && kill $pid
        wait "$opener" || true
        ;;
      ios)
        [[ -n "$device" ]] || { echo "Pass the simulator's UDID." >&2; exit 2; }
        if [[ -n "$publish" ]]; then
          # `publish` takes only a device RID; on a simulator, the build is made NativeAOT the way the SDK's publish
          # makes it (_UseNativeAot needs PublishAot and _IsPublishing). The log's "Generating native code" shows it.
          dotnet build "$project" -f net11.0-ios -c Release -r "iossimulator-$arch" -p:PublishAot=true -p:_IsPublishing=true -p:ShipPublish=true -p:ShipILControl="$il_control" 2>&1 | tee "$build_log"
        else
          dotnet build "$project" -f net11.0-ios -c "$config" -r "iossimulator-$arch" 2>&1 | tee "$build_log"
        fi
        app="$(ls -d "$dir"/bin/"$config"/net11.0-ios/iossimulator-"$arch"/*.app | head -1)"
        xcrun simctl install "$device" "$app"
        xcrun simctl launch --console-pty --terminate-running-process "$device" "$app_id" > "$log" 2>&1 &
        launcher=$!
        deadline=$((SECONDS + timeout_seconds))
        until grep -qE "SHIP-DONE|SHIP-ERROR" "$log" 2>/dev/null || (( SECONDS > deadline )); do sleep 2; done
        sleep 1
        xcrun simctl terminate "$device" "$app_id" 2>/dev/null || true
        wait "$launcher" 2>/dev/null || true
        ;;
      android)
        [[ -n "$device" ]] || { echo "Pass the adb serial." >&2; exit 2; }
        adb_cmd=(adb -s "$device")
        abi="$("${adb_cmd[@]}" shell getprop ro.product.cpu.abi | tr -d '\r')"
        rid="$( [[ "$abi" == arm64-v8a ]] && echo android-arm64 || echo android-x64 )"
        if [[ -n "$publish" ]]; then
          dotnet publish "$project" -f net11.0-android -c Release -r "$rid" -p:TrimMode=full -p:ShipPublish=true -p:ShipILControl="$il_control" 2>&1 | tee "$build_log"
          apk="$(ls "$dir"/bin/Release/net11.0-android/"$rid"/publish/*-Signed.apk | head -1)"
        else
          dotnet build "$project" -f net11.0-android -c "$config" -r "$rid" -p:EmbedAssembliesIntoApk=true 2>&1 | tee "$build_log"
          apk="$(ls "$dir"/bin/"$config"/net11.0-android/"$rid"/*-Signed.apk | head -1)"
        fi
        "${adb_cmd[@]}" install -r "$apk"
        "${adb_cmd[@]}" shell am force-stop "$app_id"
        "${adb_cmd[@]}" logcat -c
        activity="$("${adb_cmd[@]}" shell cmd package resolve-activity --brief "$app_id" | tail -1 | tr -d '\r')"
        "${adb_cmd[@]}" shell am start -n "$activity" > /dev/null
        deadline=$((SECONDS + timeout_seconds))
        until "${adb_cmd[@]}" logcat -d -s DOTNET:I | grep -qE "SHIP-DONE|SHIP-ERROR" || (( SECONDS > deadline )); do sleep 3; done
        sleep 2
        "${adb_cmd[@]}" logcat -d -s DOTNET:I > "$log"
        "${adb_cmd[@]}" shell am force-stop "$app_id"
        ;;
      *)
        echo "Unknown platform '$platform'." >&2
        exit 2
        ;;
    esac
    status=0
    il_warnings "$build_log" "$dir/il-warnings.txt" || status=1
    verdict "$log" || status=1
    exit $status
    ;;
  *)
    echo "Unknown command '$command'." >&2
    exit 2
    ;;
esac
