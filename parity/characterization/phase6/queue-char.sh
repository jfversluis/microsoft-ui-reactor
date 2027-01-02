#!/usr/bin/env bash
# Waits for the eight originals' builds, then runs the characterization under the device lock.
J=~/.cache/devruns/6-progress.md
until grep -q 'char build weathertwentyone net11.0-ios' $J; do sleep 60; done
exec ~/.cache/devruns/lockrun.sh 6 75 "6: phase-6 characterization (4 originals on Mac Catalyst + emulator-5560)" -- bash ~/.cache/devruns/6/char.sh
