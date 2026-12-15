#!/bin/bash
# Builds CozyDesk.app and puts it in a disk image. Runs on an Apple silicon Mac with the .NET 10 SDK and Xcode's command line tools.
set -euo pipefail
cd "$(dirname "$0")/.."
out=dist/mac
app="$out/CozyDesk.app"
rm -rf "$out"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
version=$(dotnet msbuild src/CozyDesk.Mac -getProperty:Version)
dotnet publish src/CozyDesk.Mac -c Release -o "$out/publish"
cp "$out/publish/CozyDesk" "$app/Contents/MacOS/"
sed "s/__VERSION__/$version/g" src/CozyDesk.Mac/Info.plist > "$app/Contents/Info.plist"
cp src/CozyDesk.Mac/CozyDesk.icns LICENSE "$app/Contents/Resources/"
# An "ad hoc" signature: it proves the app is undamaged, not who made it. Apple silicon runs nothing without one.
codesign --force --sign - "$app"
codesign --verify --strict "$app"
vtool -show-build "$app/Contents/MacOS/CozyDesk" | grep -E "minos|platform" # the oldest macOS it can run on

# The disk image opens to the app and a shortcut to Applications, to drag it onto.
stage="$out/stage"
mkdir -p "$stage"
cp -R "$app" "$stage/"
ln -s /Applications "$stage/Applications"
hdiutil create -volname CozyDesk -srcfolder "$stage" -ov -format UDZO "$out/CozyDesk-Mac.dmg" >/dev/null
rm -rf "$stage"
ditto -c -k --keepParent "$app" "$out/CozyDesk-Mac.zip"
ls -l "$out" "$app/Contents/MacOS"
