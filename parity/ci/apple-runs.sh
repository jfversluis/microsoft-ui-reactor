#!/usr/bin/env bash
# parity.yml's apple-runs job: ParityFixture (XAML vs XAML, vs direct, vs Controls) and Calculator PC1 on the iOS
# simulator, then on Mac Catalyst. Bundles are found by glob (Mac Catalyst names them after ApplicationTitle).
set -u
mkdir -p out
H="$GITHUB_WORKSPACE/tools/Reactor.Parity/bin/Release/net11.0/Reactor.Parity.dll"
FX="$GITHUB_WORKSPACE/parity/fixture/ParityFixture/bin/Debug"
CALC="$RUNNER_TEMP/orig/maui-samples/11.0/Apps/Calculator/src/Calculator/bin/Release"
fxflows=$(ls "$GITHUB_WORKSPACE"/parity/fixture/flows/bin/Release/net11.0/FixtureFlows.dll)
calcflows=$(ls "$GITHUB_WORKSPACE"/parity/apps/calculator/flows/bin/Release/net11.0/Flows.dll)
export APPIUM_HOME=$RUNNER_TEMP/appium/home
(cd "$RUNNER_TEMP/appium" && npx appium --address 127.0.0.1 --port 4723 --keep-alive-timeout 1800 --log "$GITHUB_WORKSPACE/out/appium.log" --log-timestamp &)
for i in $(seq 1 90); do curl -sf http://127.0.0.1:4723/status >/dev/null && break; sleep 2; done

udid=$(xcrun simctl list devices available -j | python3 -c 'import json,sys; d=json.load(sys.stdin)["devices"]; print(next(x["udid"] for r in sorted(d, reverse=True) if "iOS-27" in r for x in d[r] if x["name"]=="iPhone 18 Pro"))')
xcrun simctl boot $udid || true; xcrun simctl bootstatus $udid -b
ios="--platform ios --udid $udid --wdaport 8120"
fxapp=$(ls -d $FX/net11.0-ios/iossimulator-arm64/*.app | head -1)
calcapp=$(ls -d $CALC/net11.0-ios/iossimulator-arm64/*.app | head -1)
for port in xaml direct controls; do
  s=$(date +%s)
  dotnet "$H" run $ios --original "$fxapp" --original-variant xaml --port-variant $port --flows "$fxflows" --manifest parity/fixture/manifest.json --observability parity/observability.json $([ $port = xaml ] || echo --known-missing parity/fixture/known-missing.json) --pixels measure --out out/ios/fixture-xaml-vs-$port
  echo "ios fixture xaml vs $port: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
done
s=$(date +%s)
dotnet "$H" run $ios --original "$calcapp" --bundle com.companyname.calculator --app-name calculator --flows "$calcflows" --manifest parity/apps/calculator/manifest.json --observability parity/observability.json --pixels measure --out out/ios/calculator-pc1
echo "ios calculator PC1: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt

mac="--platform mac --systemport 10120"
fxmac=$(ls -d $FX/net11.0-maccatalyst/maccatalyst-arm64/*.app | head -1)
calcmac=$(ls -d $CALC/net11.0-maccatalyst/maccatalyst-arm64/*.app | head -1)
for port in xaml direct controls; do
  s=$(date +%s)
  dotnet "$H" run $mac --original "$fxmac" --original-variant xaml --port-variant $port --flows "$fxflows" --manifest parity/fixture/manifest.json --observability parity/observability.json $([ $port = xaml ] || echo --known-missing parity/fixture/known-missing.json) --pixels measure --out out/mac/fixture-xaml-vs-$port
  echo "mac fixture xaml vs $port: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
done
s=$(date +%s)
dotnet "$H" run $mac --original "$calcmac" --bundle com.companyname.calculator --app-name calculator --flows "$calcflows" --manifest parity/apps/calculator/manifest.json --observability parity/observability.json --pixels measure --out out/mac/calculator-pc1
echo "mac calculator PC1: exit $? ($(( $(date +%s)-s ))s)" | tee -a out/summary.txt
