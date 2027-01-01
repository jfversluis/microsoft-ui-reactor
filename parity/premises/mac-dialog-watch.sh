#!/usr/bin/env bash
# V-6 (spec 909 §9.6): watches the hosted macOS runner's desktop for a system prompt about local network access and
# records its owner (the process and window that show it, and the requester named in its text). ACTION=observe only
# records; ACTION=allow or ACTION=deny also answers it once (each answer is a ledgered dismissal, PK3/PK5) — and only
# a prompt whose text names the runner agent ("hosted-compute-", S11): an app-named prompt is never answered (rev 3.1, H3).
# usage: mac-dialog-watch.sh <out-dir>   (runs until killed)
OUT=${1:?out dir}; ACTION=${ACTION:-observe}; mkdir -p "$OUT"
LOG="$OUT/dialog-watch.jsonl"
while :; do
  r=$(osascript <<'OSA' 2>&1
set out to ""
tell application "System Events"
  repeat with p in (every process)
    try
      repeat with w in (windows of p)
        set t to ""
        try
          set t to (value of every static text of w) as text
        end try
        if t contains "local network" or t contains "Local Network" then
          set out to out & (name of p) & "||" & (name of w) & "||" & t & linefeed
        end if
      end repeat
    end try
  end repeat
end tell
return out
OSA
)
  ts=$(date -u +%FT%TZ)
  if [[ -n "$r" && "$r" != *"execution error"* ]]; then
    n=$(ls "$OUT"/dialog-*.png 2>/dev/null | wc -l | tr -d ' ')
    screencapture -x "$OUT/dialog-$n.png" 2>/dev/null
    printf '{"t":"%s","kind":"seen","action":"%s","raw":%s}\n' "$ts" "$ACTION" "$(printf '%s' "$r" | python3 -c 'import json,sys; print(json.dumps(sys.stdin.read()))')" >> "$LOG"
    if [[ $ACTION != observe ]]; then
      btn=$([[ $ACTION == allow ]] && echo "Allow" || echo "Don’t Allow")
      res=$(BTN="$btn" osascript <<'OSA' 2>&1
set btnName to system attribute "BTN"
set done to "none"
tell application "System Events"
  repeat with p in (every process)
    try
      repeat with w in (windows of p)
        set t to ""
        try
          set t to (value of every static text of w) as text
        end try
        if (t contains "local network" or t contains "Local Network") and t contains "hosted-compute-" then
          click button btnName of w
          set done to (name of p) & "||" & btnName
        end if
      end repeat
    end try
  end repeat
end tell
return done
OSA
)
      printf '{"t":"%s","kind":"answered","button":"%s","result":%s}\n' "$(date -u +%FT%TZ)" "$btn" "$(printf '%s' "$res" | python3 -c 'import json,sys; print(json.dumps(sys.stdin.read()))')" >> "$LOG"
    fi
  elif [[ "$r" == *"execution error"* ]]; then
    printf '{"t":"%s","kind":"osascript-error","raw":%s}\n' "$ts" "$(printf '%s' "$r" | python3 -c 'import json,sys; print(json.dumps(sys.stdin.read()))')" >> "$LOG"
    sleep 20
  fi
  sleep 3
done

