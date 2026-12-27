#!/bin/bash
# Builds Claude Cage Native and the layer between your files and the cage with Apple's own compiler.
#   build.sh /path/to/claudecage FOLDER BIN      the app goes into FOLDER and calls that claudecage; the layer goes into BIN
set -euo pipefail
cd "$(dirname "$0")"
cli="$1"; to="$2"; bin="$3"; name="Claude Cage Native"; tmp="$(mktemp -d)"; app="$tmp/$name.app"; out="$to/$name.app"; mkdir -p "$to" "$bin" "$app/Contents/MacOS" "$app/Contents/Resources"

xcrun clang -std=gnu11 -O2 -mmacosx-version-min=13.0 -framework CoreServices sync.c -o "$tmp/cage-sync" & sync=$!
xcrun clang -std=gnu11 -O2 -mmacosx-version-min=13.0 -framework CoreFoundation -framework IOKit files.c -o "$tmp/cage-files" & files=$!
xcrun clang -O2 -fobjc-arc -mmacosx-version-min=13.0 -framework Cocoa -framework WebKit -framework AVFoundation -framework CoreServices \
  -framework Network -framework UniformTypeIdentifiers -framework UserNotifications -framework ImageIO -framework QuartzCore main.m home.m native.m -o "$app/Contents/MacOS/ClaudeCageNative"
wait $sync; wait $files
seal() { codesign --force --sign - "$1" 2>"$tmp/said" || { cat "$tmp/said" >&2; return 1; }; }
for f in cage-sync cage-files; do seal "$tmp/$f"; mv "$tmp/$f" "$bin/$f"; done

cp page.js AppIcon.icns "$app/Contents/Resources/"
C="$(printf '%s' "$cli" | sed 's/&/\&amp;/g; s/</\&lt;/g')" awk '{ if (i = index($0, "__COMMAND__")) $0 = substr($0, 1, i - 1) ENVIRON["C"] substr($0, i + 11); print }' Info.plist > "$app/Contents/Info.plist"
plutil -lint -s "$app/Contents/Info.plist"
seal "$app"
if [ -d "$out" ]; then   # replace only what is really this app
  [ "$(defaults read "$out/Contents/Info" CFBundleIdentifier 2>/dev/null || true)" = local.goldcage.native ] || { echo "$out is something else; leaving it alone" >&2; exit 1; }
  mv "$out" "$tmp/old.app"
fi
mv "$app" "$out"
