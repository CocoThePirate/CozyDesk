#!/bin/bash
# Builds the Mac test app and zips it. Runs on an Apple silicon Mac with the .NET 10 SDK and Xcode's command line tools.
set -euo pipefail
cd "$(dirname "$0")/.."
out=dist/mac
app="$out/CozyDesk Mac Test.app"
rm -rf "$out"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish src/CozyDesk.Mac -c Release -o "$out/publish"
cp "$out/publish/CozyDeskMacTest" "$app/Contents/MacOS/"
cp src/CozyDesk.Mac/Info.plist "$app/Contents/"
cp LICENSE "$app/Contents/Resources/"
# An "ad hoc" signature: it proves the app is undamaged, not who made it. Apple silicon runs nothing without one.
codesign --force --sign - "$app"
codesign --verify --strict "$app"
ditto -c -k --keepParent "$app" "$out/CozyDesk-Mac-Test.zip"
vtool -show-build "$app/Contents/MacOS/CozyDeskMacTest" | grep -E "minos|platform" # the oldest macOS it can run on
ls -l "$out" "$app/Contents/MacOS"
