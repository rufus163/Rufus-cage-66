#!/bin/bash
# Builds "Claude Cage.app" with Apple's own compiler.   build.sh /path/to/goldcage "/path/to/Claude Cage.app"
set -euo pipefail
cd "$(dirname "$0")"
cli="$1"; out="$2"; tmp="$(mktemp -d)/Claude Cage.app"
mkdir -p "$tmp/Contents/MacOS" "$tmp/Contents/Resources" "$(dirname "$out")"
xcrun clang -O2 -fobjc-arc -mmacosx-version-min=13.0 -framework Cocoa -framework WebKit -framework AVFoundation -framework CoreServices main.m -o "$tmp/Contents/MacOS/ClaudeCage"
esc="$(printf '%s' "$cli" | sed 's/&/\&amp;/g; s/</\&lt;/g')"
C="$esc" awk '{ i = index($0, "__COMMAND__"); if (i) print substr($0, 1, i - 1) ENVIRON["C"] substr($0, i + 11); else print }' Info.plist > "$tmp/Contents/Info.plist"
cp page.js AppIcon.icns "$tmp/Contents/Resources/"
plutil -lint -s "$tmp/Contents/Info.plist"
codesign --force --sign - "$tmp"
if [ -d "$out" ]; then   # replace only what is really this app
  [ "$(defaults read "$out/Contents/Info" CFBundleIdentifier 2>/dev/null)" = local.goldcage.app ] || { echo "$out is something else; leaving it alone" >&2; exit 1; }
  mv "$out" "$(dirname "$tmp")/old.app"
fi
mv "$tmp" "$out"
