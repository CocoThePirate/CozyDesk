#!/bin/bash
# Runs the Mac test app at a few Dock sizes, takes pictures, and compares its idea of the Dock with the real one.
cd "$(dirname "$0")/.."
run="dist/mac/CozyDesk Mac Test.app/Contents/MacOS/CozyDeskMacTest"
shots=dist/mac/shots
mkdir -p "$shots"
sw_vers
bad=0
for tile in 36 48 64; do
  defaults write com.apple.dock tilesize -int $tile
  killall Dock; sleep 4
  echo "=== icon size $tile"
  echo -n "Real Dock (left, top, width, height): "
  timeout 20 osascript -e 'tell application "System Events" to tell process "Dock" to get {position, size} of list 1' || echo "not available here"
  "$run" --report 25 > "$shots/report-$tile.txt" 2>&1 &
  app=$!
  sleep 20; screencapture -x "$shots/dock-$tile.png" || echo "no picture"
  wait $app || { echo "The app failed with code $?"; bad=1; }
  cat "$shots/report-$tile.txt"
done
exit $bad
