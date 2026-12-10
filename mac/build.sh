#!/bin/bash
# Builds "bin/Remote Computer ID.app" (universal: Apple silicon + Intel) and a
# zip of it for releases. Needs only the Xcode Command Line Tools:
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

echo "Built: $APP"
du -sh "$APP" "$OUT/RemoteComputerID-mac.zip"
