#!/usr/bin/env bash
# Select the Xcode the installed Apple workload requires (as maui.yml does): each workload pins an exact Xcode, and the
# runner image's default can be older or a newer beta (27.3's iOS SDK rejected 27.2 on 2027-01-01, run 53171711340).
set -euo pipefail
required=$(ls -d "${DOTNET_ROOT:-/nonexistent}"/packs/Microsoft.MacCatalyst.Sdk.net11.0_* ~/.dotnet/packs/Microsoft.MacCatalyst.Sdk.net11.0_* /usr/local/share/dotnet/packs/Microsoft.MacCatalyst.Sdk.net11.0_* 2>/dev/null \
  | sed -E 's/.*_([0-9]+\.[0-9]+)$/\1/' | sort -V | tail -1 || true) # ls fails on the paths that don't exist
if [ -n "$required" ]; then
  xcode=$(ls -d /Applications/Xcode_"$required"*.app 2>/dev/null | grep -v -i beta | sort -V | tail -1 || true)
elif [ -n "${1:-}" ] && [ -f "$1" ]; then
  # a job without the workload uses the Xcode the build job recorded (dist/xcode.txt)
  xcode=$(cat "$1"); required="(recorded) $xcode"
else
  echo "::error::no Apple workload installed and no recorded Xcode"; exit 1
fi
if [ -z "$xcode" ]; then
  echo "::error::The workload requires Xcode $required, which this runner image does not have:"; ls -d /Applications/Xcode_*.app; exit 1
fi
echo "Workload requires Xcode $required; using $xcode"
sudo xcode-select -s "$xcode"
if [ -n "${2:-}" ]; then mkdir -p "$(dirname "$2")"; echo "$xcode" > "$2"; fi
