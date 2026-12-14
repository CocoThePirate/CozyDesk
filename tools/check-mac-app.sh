#!/bin/bash
# Runs the Mac test app at a few Dock sizes, takes pictures, and compares its idea of the Dock with the real one.
cd "$(dirname "$0")/.."
run="dist/mac/CozyDesk Mac Test.app/Contents/MacOS/CozyDeskMacTest"
shots=dist/mac/shots
mkdir -p "$shots"
sw_vers
within() { perl -e 'alarm shift; exec @ARGV' "$@"; } # macOS has no "timeout"
bad=0
for tile in 36 48 64; do
  defaults write com.apple.dock tilesize -int $tile
  killall Dock; sleep 4
  echo "=== icon size $tile"
  echo -n "Real Dock (left, top, width, height): "
  within 20 osascript -e 'tell application "System Events" to tell process "Dock" to get {position, size} of list 1' || echo "not available here"
  "$run" --report 25 > "$shots/report-$tile.txt" 2>&1 &
  app=$!
  sleep 20
  echo "taking a picture"; within 15 screencapture -x "$shots/dock-$tile.png" || echo "no picture"
  for i in $(seq 15); do kill -0 $app 2>/dev/null || break; sleep 1; done
  if kill -0 $app 2>/dev/null; then
    echo "The app is stuck:"; within 20 sample $app 2 2>/dev/null | head -60
    kill -9 $app; bad=1
  fi
  wait $app || { echo "The app failed with code $?"; bad=1; }
  cat "$shots/report-$tile.txt"
done
exit $bad
