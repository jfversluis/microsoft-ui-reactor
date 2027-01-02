#!/usr/bin/env bash
set -u
B=~/.cache/devruns/6/build; L=~/.cache/devruns/6/logs; J=~/.cache/devruns/6-progress.md
export RestoreSources=https://packagefeedproxy.microsoft.io/nuget/v3/index.json NuGetAudit=false LANG=en_US.UTF-8
src=$B/developerbalance
for v in maui1120 untrimmed; do
  d=$B/db-$v; rm -rf $d; cp -R $src $d; rm -rf $d/11.0/Apps/DeveloperBalance/bin $d/11.0/Apps/DeveloperBalance/obj
  props="-p:MauiVersion=11.0.0 -p:PublishTrimmed=false -p:AndroidLinkMode=None"; [ $v = maui1120 ] && props="-p:MauiVersion=11.0.20"
  s=$(date +%s)
  taskpolicy -b nice -n 19 dotnet build $d/11.0/Apps/DeveloperBalance/DeveloperBalance.csproj -c Release -f net11.0-android -p:RuntimeIdentifier=android-arm64 -p:EmbedAssembliesIntoApk=true $props -m:2 -nologo -v:q > $L/build-db-$v.log 2>&1
  echo "- $(date '+%F %T') char build developerbalance android $v ($props) rc=$? in $(( $(date +%s) - s )) s" >> $J
done
