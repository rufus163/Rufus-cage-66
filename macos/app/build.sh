#!/bin/bash
# Builds the two apps and the layer between your files and the cage with Apple's own compiler.
#   build.sh /path/to/claudecage FOLDER      puts "Claude Cage.app" and "Claude Cage Native.app" into FOLDER
set -euo pipefail
cd "$(dirname "$0")"
cli="$1"; to="$2"; tmp="$(mktemp -d)"; mkdir -p "$to" "$(dirname "$cli")/bin"
esc="$(printf '%s' "$cli" | sed 's/&/\&amp;/g; s/</\&lt;/g')"

xcrun clang -std=gnu11 -O2 -mmacosx-version-min=13.0 -framework CoreServices sync.c -o "$tmp/cage-sync" & sync=$!
xcrun clang -std=gnu11 -O2 -mmacosx-version-min=13.0 -framework CoreFoundation -framework IOKit files.c -o "$tmp/cage-files" & files=$!
xcrun clang -O2 -fobjc-arc -mmacosx-version-min=13.0 -framework Cocoa -framework WebKit -framework AVFoundation -framework CoreServices \
  -framework Network -framework UniformTypeIdentifiers -framework UserNotifications -framework ImageIO -framework QuartzCore main.m home.m native.m -o "$tmp/program"
wait $sync; wait $files
seal() { codesign --force --sign - "$1" 2>"$tmp/said" || { cat "$tmp/said" >&2; return 1; }; }
for f in cage-sync cage-files; do seal "$tmp/$f"; mv "$tmp/$f" "$(dirname "$cli")/bin/$f"; done

make() {  # make NAME PROGRAM ICON ID STYLE SCHEME
  local app="$tmp/$1.app" out="$to/$1.app" was
  mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
  cp "$tmp/program" "$app/Contents/MacOS/$2"; cp page.js "$app/Contents/Resources/"; cp "$3" "$app/Contents/Resources/AppIcon.icns"
  C="$esc" N="$1" X="$2" I="$4" S="$5" U="$6" awk '
    BEGIN { split("COMMAND NAME PROGRAM ID STYLE SCHEME", k, " "); split("C N X I S U", v, " ") }
    { for (n in k) while (i = index($0, "__" k[n] "__")) $0 = substr($0, 1, i - 1) ENVIRON[v[n]] substr($0, i + length(k[n]) + 4); print }' Info.plist > "$app/Contents/Info.plist"
  plutil -lint -s "$app/Contents/Info.plist"
  seal "$app"
  if [ -d "$out" ]; then   # replace only what is really this app
    was="$(defaults read "$out/Contents/Info" CFBundleIdentifier 2>/dev/null || true)"
    [ "$was" = "$4" ] || { echo "$out is something else; leaving it alone" >&2; return 1; }
    mv "$out" "$tmp/old $1.app"
  fi
  mv "$app" "$out"
}
make "Claude Cage" ClaudeCage AppIcon.icns local.goldcage.app desktop goldcage
make "Claude Cage Native" ClaudeCageNative NativeIcon.icns local.goldcage.native native goldcage-native
