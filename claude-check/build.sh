#!/bin/bash
# Builds Claude Check for Apple silicon and Intel with Apple's own tools: build.sh FOLDER
# Claude Guard, which has Claude Check and the wall inside: build.sh FOLDER guard
# Leaves the app and a disk image with it in FOLDER.
set -euo pipefail
cd "$(dirname "$0")"; to="$1"; name="Claude Check"; bin=ClaudeCheck; more=(); list=Info.plist
if [ "${2:-}" = guard ]; then name="Claude Guard"; bin=ClaudeGuard; more=(-D GUARD ../claude-guard/Guard.swift ../claude-guard/Programs.swift); list=../claude-guard/Info.plist; fi; mkdir -p "$to"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
app="$tmp/disk/$name.app"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
for chip in arm64 x86_64; do xcrun swiftc -swift-version 5 -O -parse-as-library -target "$chip-apple-macos13.0" -module-name $bin ${more[@]+"${more[@]}"} Findings.swift Addresses.swift Rules.swift Network.swift Machine.swift Ways.swift App.swift Tests.swift -o "$tmp/$chip" & done
if [ $bin = ClaudeCheck ]; then xcrun swift icon.swift "$tmp/AppIcon.iconset" && iconutil -c icns "$tmp/AppIcon.iconset" -o "$app/Contents/Resources/AppIcon.icns"
else      # Claude Guard's icon is in Apple's layered format, which needs Xcode 26: Assets.car for macOS 26 and later, AppIcon.icns for those before
  xcrun actool "$PWD/../claude-guard/AppIcon.icon" --compile "$app/Contents/Resources" --platform macosx --minimum-deployment-target 13.0 --app-icon AppIcon --output-partial-info-plist "$tmp/icon.plist" --output-format human-readable-text --warnings --errors > "$tmp/icon.log" 2>&1 || true
  [ -s "$app/Contents/Resources/Assets.car" ] && [ -s "$app/Contents/Resources/AppIcon.icns" ] || { cat "$tmp/icon.log" >&2; echo "The icon could not be made." >&2; exit 1; }
fi
for job in $(jobs -p); do wait "$job"; done
lipo -create "$tmp/arm64" "$tmp/x86_64" -output "$app/Contents/MacOS/$bin"; strip -x "$app/Contents/MacOS/$bin"
cp "$list" "$app/Contents/Info.plist"; [ $bin = ClaudeCheck ] || cp ../onlyvpn.sh "$app/Contents/Resources/"; cp LICENSE-Loupe.txt "$app/Contents/Resources/"; plutil -lint -s "$app/Contents/Info.plist"
if [ $bin = ClaudeGuard ]; then      # what looks from behind the wall: the same program, but macOS shows no icon in the Dock for it
  look="$app/Contents/Helpers/Check.app"; mkdir -p "$look/Contents/MacOS"; cp "$app/Contents/MacOS/$bin" "$look/Contents/MacOS/"; cp "$app/Contents/Info.plist" "$look/Contents/"
  plutil -replace CFBundleIdentifier -string local.claudeguard.check "$look/Contents/Info.plist"; plutil -insert LSUIElement -bool true "$look/Contents/Info.plist"; codesign --force --sign - "$look" 2>/dev/null
fi
codesign --force --sign - "$app" 2>/dev/null; codesign --verify --strict "$app"
ln -s /Applications "$tmp/disk/Applications"
for try in 1 2 3; do hdiutil create -quiet -ov -volname "$name" -srcfolder "$tmp/disk" -format UDZO "$to/$name.dmg" && break; sleep 2; done
[ -s "$to/$name.dmg" ] || { echo "The disk image could not be made." >&2; exit 1; }
rm -rf "$to/$name.app"; mv "$app" "$to/"; ls -lh "$to"
