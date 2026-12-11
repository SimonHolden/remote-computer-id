#!/bin/bash
# Builds "bin/Remote Computer ID.app" (universal: Apple silicon + Intel), plus a
# zip (for the updater) and a disk image (for new installs) for releases. Needs only the Xcode Command Line Tools:
#   xcode-select --install
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/bin"
APP="$OUT/Remote Computer ID.app"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

for arch in arm64 x86_64; do
    echo "Compiling $arch..."
    swiftc -O -swift-version 5 -target "$arch-apple-macos12.0" \
        "$ROOT/mac/RemoteComputerID.swift" -o "$TMP/RemoteComputerID-$arch"
done
lipo -create -output "$APP/Contents/MacOS/RemoteComputerID" "$TMP"/RemoteComputerID-*
cp "$ROOT/mac/Info.plist" "$APP/Contents/Info.plist"

# App icon, drawn by the app itself.
ICONSET="$TMP/AppIcon.iconset"
mkdir -p "$ICONSET"
"$APP/Contents/MacOS/RemoteComputerID" --render-icon "$TMP/icon.png"
for s in 16 32 128 256 512; do
    sips -z $s $s "$TMP/icon.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
    sips -z $((s * 2)) $((s * 2)) "$TMP/icon.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"

# Ad-hoc signature: required to run on Apple silicon. Not notarised.
codesign --force --sign - "$APP"

rm -f "$OUT/RemoteComputerID-mac.zip"
ditto -c -k --keepParent "$APP" "$OUT/RemoteComputerID-mac.zip"

# Disk image for new installs: the app next to an Applications shortcut to drag it onto.
# (The zip stays: the in-app updater uses it.) hdiutil is sometimes busy on CI, so retry.
DMG="$OUT/RemoteComputerID.dmg"
mkdir "$TMP/dmg"
ditto "$APP" "$TMP/dmg/Remote Computer ID.app"
ln -s /Applications "$TMP/dmg/Applications"
rm -f "$DMG"
for i in 1 2 3; do
    hdiutil create -quiet -volname "Remote Computer ID" -srcfolder "$TMP/dmg" -fs HFS+ -format UDZO "$DMG" && break
    sleep 5
done
[ -f "$DMG" ] || { echo "Couldn't create $DMG" >&2; exit 1; }

echo "Built: $APP"
du -sh "$APP" "$OUT/RemoteComputerID-mac.zip" "$DMG"
