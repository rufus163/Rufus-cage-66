#!/bin/bash
# Builds Claude Check for Apple silicon and Intel with Apple's own tools: build.sh FOLDER
# Leaves the app and a disk image with it in FOLDER.
set -euo pipefail
cd "$(dirname "$0")"; to="$1"; mkdir -p "$to"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
app="$tmp/disk/Claude Check.app"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
for chip in arm64 x86_64; do xcrun swiftc -swift-version 5 -O -parse-as-library -target "$chip-apple-macos13.0" -module-name ClaudeCheck Findings.swift Addresses.swift Rules.swift Network.swift Machine.swift Ways.swift App.swift Tests.swift -o "$tmp/$chip" & done
xcrun swift icon.swift "$tmp/AppIcon.iconset" && iconutil -c icns "$tmp/AppIcon.iconset" -o "$app/Contents/Resources/AppIcon.icns"
for job in $(jobs -p); do wait "$job"; done
lipo -create "$tmp/arm64" "$tmp/x86_64" -output "$app/Contents/MacOS/ClaudeCheck"; strip -x "$app/Contents/MacOS/ClaudeCheck"
cp Info.plist "$app/Contents/"; cp LICENSE-Loupe.txt "$app/Contents/Resources/"; plutil -lint -s "$app/Contents/Info.plist"
codesign --force --sign - "$app" 2>/dev/null; codesign --verify --strict "$app"
ln -s /Applications "$tmp/disk/Applications"
for try in 1 2 3; do hdiutil create -quiet -ov -volname "Claude Check" -srcfolder "$tmp/disk" -format UDZO "$to/Claude Check.dmg" && break; sleep 2; done
[ -s "$to/Claude Check.dmg" ] || { echo "The disk image could not be made." >&2; exit 1; }
rm -rf "$to/Claude Check.app"; mv "$app" "$to/"; ls -lh "$to"
