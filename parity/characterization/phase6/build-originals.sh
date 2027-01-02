#!/usr/bin/env bash
# Phase 6 characterization: the wave-1 originals at the pinned SHA, built Release for Mac Catalyst and Android with the
# fork's MAUI (spec 909 PA5's properties), outside the repo (PA5: no Directory.Packages.props leak).
set -u
W=/Users/jfversluis/Projects/copilot-worktrees/microsoft-ui-reactor/ports
B=~/.cache/devruns/6/build; L=~/.cache/devruns/6/logs; J=~/.cache/devruns/6-progress.md
export RestoreSources=https://packagefeedproxy.microsoft.io/nuget/v3/index.json NuGetAudit=false LANG=en_US.UTF-8
cd $W
for spec in "calculator:11.0/Apps/Calculator:11.0/Apps/Calculator/src/Calculator:Calculator.csproj:parity/apps/calculator/original.patch" \
            "weathertwentyone:11.0/Apps/WeatherTwentyOne:11.0/Apps/WeatherTwentyOne/src/WeatherTwentyOne:WeatherTwentyOne.csproj:parity/apps/weathertwentyone/original.patch" \
            "wordpuzzle:11.0/Apps/WordPuzzle:11.0/Apps/WordPuzzle/WordPuzzle:WordPuzzle.csproj:" \
            "developerbalance:11.0/Apps/DeveloperBalance:11.0/Apps/DeveloperBalance:DeveloperBalance.csproj:"; do
  IFS=: read app tree proj csproj patch <<< "$spec"
  dest=$B/$app
  if [ -n "$patch" ]; then bash parity/ci/fetch-original.sh parity/originals/maui-samples "$tree" "$patch" "$proj" "$dest" > $L/fetch-$app.log 2>&1
  else rm -rf $dest; git clone -q --filter=blob:none --no-checkout "$(git config -f .gitmodules submodule.parity/originals/maui-samples.url)" $dest && git -C $dest sparse-checkout set --cone "$tree" && git -C $dest checkout -q "$(git ls-tree HEAD parity/originals/maui-samples | awk '{print $3}')"; fi
  for tfm in net11.0-maccatalyst net11.0-android; do
    rid=$([ $tfm = net11.0-android ] && echo android-arm64 || echo maccatalyst-arm64)
    s=$(date +%s)
    taskpolicy -b nice -n 19 dotnet build "$dest/$proj/$csproj" -c Release -f $tfm -p:RuntimeIdentifier=$rid -p:MauiVersion=11.0.0 -p:EmbedAssembliesIntoApk=true -m:2 -nologo -v:q > $L/build-$app-$tfm.log 2>&1
    rc=$?
    echo "- $(date '+%F %T') char build $app $tfm rc=$rc in $(( $(date +%s) - s )) s ($(grep -cE ' error ' $L/build-$app-$tfm.log) errors)" >> $J
  done
done
# iOS simulator builds (Calculator, WeatherTwentyOne) for the xctrace-on-simulator probes (P6-3, P6-5)
for spec in "calculator:11.0/Apps/Calculator/src/Calculator:Calculator.csproj" "weathertwentyone:11.0/Apps/WeatherTwentyOne/src/WeatherTwentyOne:WeatherTwentyOne.csproj"; do
  IFS=: read app proj csproj <<< "$spec"; s=$(date +%s)
  taskpolicy -b nice -n 19 dotnet build "$B/$app/$proj/$csproj" -c Release -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64 -p:MauiVersion=11.0.0 -m:2 -nologo -v:q > $L/build-$app-ios.log 2>&1
  echo "- $(date '+%F %T') char build $app net11.0-ios rc=$? in $(( $(date +%s) - s )) s" >> $J
done
