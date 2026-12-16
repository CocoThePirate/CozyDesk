#!/bin/bash
# Runs CozyDesk.app in a few setups, each with settings of its own, takes pictures, and prints what it reports.
cd "$(dirname "$0")/.."
run="$PWD/dist/mac/CozyDesk.app/Contents/MacOS/CozyDesk"
shots="$PWD/dist/mac/shots"
mkdir -p "$shots"
sw_vers
within() { perl -e 'alarm shift; exec @ARGV' "$@"; } # macOS has no "timeout"
bad=0
echo -n "Real Dock (left, top, width, height): "
within 20 osascript -e 'tell application "System Events" to tell process "Dock" to get {position, size} of list 1' || echo "not available here"

# name, seconds to run, seconds before the picture, steps to take, settings
check() {
  local name=$1 seconds=$2 shot=$3 script=$4 config=$5
  local home; home=$(mktemp -d)
  echo "$config" > "$home/config.json"
  echo "=== $name"
  COZYDESK_HOME="$home" "$run" --background --report "$seconds" --script "$script" > "$shots/report-$name.txt" 2>&1 &
  local app=$!
  sleep "$shot"
  within 15 screencapture -x "$shots/$name.png" || echo "no picture"
  for i in $(seq $((seconds - shot + 12))); do kill -0 $app 2>/dev/null || break; sleep 1; done
  if kill -0 $app 2>/dev/null; then
    echo "It is stuck:"; within 20 sample $app 2 2>/dev/null | head -80
    kill -9 $app; bad=1
  fi
  wait $app || { echo "It failed with code $?"; bad=1; }
  cat "$shots/report-$name.txt"
  grep -q "Clicks pass through: NO" "$shots/report-$name.txt" && { echo "Clicks are caught!"; bad=1; }
  rm -rf "$home"
}

check snow 20 14 "8:measure" '{"version":4}'
check blizzard 26 18 "2:visit 10:measure" '{"version":4,"scene":{"weather":"Snow","density":96,"fairyLights":true},"frostedCorners":true,
  "companion":{"pets":[{"id":"Cat","position":0.2},{"id":"Fox","position":0.5},{"id":"Owl","position":0.8}]},"friends":{"butterfly":true,"bee":true},
  "visitors":{"group":4}}'
open -a TextEdit; sleep 3
check sakura 22 16 "6:measure" '{"version":4,"scene":{"weather":"Sakura","density":70},"settleOnWindows":true,
  "companion":{"pets":[{"id":"RedPanda","position":0.4,"size":2}],"roam":true}}'
osascript -e 'quit app "TextEdit"' 2>/dev/null
check rain 18 12 "6:measure" '{"version":4,"scene":{"weather":"Rain","density":60},"sound":{"muted":false,"volume":30},
  "companion":{"pets":[{"id":"Frog","position":0.5},{"id":"Capybara","position":0.7}]}}'
check sweep 24 21 "17:sweep" '{"version":4,"scene":{"weather":"Snow","density":90,"rampSeconds":0},"companion":{"visible":false}}'
check fireflies 16 12 "" '{"version":4,"scene":{"weather":"Fireflies","density":60},"companion":{"pets":[{"id":"Gecko","position":0.5}]}}'
check settings 14 10 "2:settings" '{"version":4}'
check off 8 6 "" '{"version":4,"enabled":false}'

# Three copies on this one Mac, linked over its loopback address: a visit with a postcard, looking over, a snowball fight and a recall
# between Ann and Bo, and focusing together. Ann and Cy are each told only of Bo, so they must find each other through him.
echo "=== together"
pair() { # name, listen port, send port, steps, settings
  local home; home=$(mktemp -d); echo "$5" > "$home/config.json"
  COZYDESK_HOME="$home" COZYDESK_PORT=$2 COZYDESK_PEER_PORT=$3 "$run" --background --report 80 --script "$4" > "$shots/report-together-$1.txt" 2>&1 &
}
link='"link":{"enabled":true,"room":"acorn-amber-apple-aspen-1234","address":"127.0.0.1","visits":false'
pair ann 47624 47625 "10:sendbo 28:lookover 32:fight 35:autothrow 40:together 70:recall"   '{"version":4,"scene":{"weather":"Snow","density":50},'"$link"',"name":"Ann","note":"Good luck on your exam!","gift":"Clover"},"companion":{"pets":[{"id":"Cat","position":0.4}],"sleepyMinutes":0}}'
pair bo 47625 47624 "6:snowman 8:christmas 34:accept 35:autothrow" \
  '{"version":4,"scene":{"weather":"Snow","density":50},'"$link"',"name":"Bo","visits":true},"companion":{"pets":[{"id":"Fox","position":0.6}],"sleepyMinutes":0}}'
pair cy 47626 47625 "8:christmas 20:milestone 46:joinfocus" \
  '{"version":4,"scene":{"weather":"Snow","density":30},'"$link"',"name":"Cy"},"companion":{"pets":[{"id":"Owl","position":0.5}],"sleepyMinutes":0}}'
sleep 16; within 15 screencapture -x "$shots/together-visit.png"
sleep 6; within 15 screencapture -x "$shots/together-visit2.png"
sleep 20; within 15 screencapture -x "$shots/together-fight.png"
sleep 8; within 15 screencapture -x "$shots/together-fight2.png"
wait
for who in ann bo cy; do echo "--- $who"; cat "$shots/report-together-$who.txt"; done
grep -q "Friends: 2" "$shots/report-together-ann.txt" || { echo "Ann never found both friends"; bad=1; }
grep -q "Friends: 2" "$shots/report-together-cy.txt" || { echo "Cy never found Ann through Bo"; bad=1; }
grep -q "with Cy" "$shots/report-together-ann.txt" || { echo "Cy never joined Ann's focus session"; bad=1; }
exit $bad
