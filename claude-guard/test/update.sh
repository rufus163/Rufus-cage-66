#!/bin/bash
# An older genuine Claude becomes the present one, and a false one is refused
cd "$(dirname "$0")/../.."; good=0; no() { echo "FAIL  $*"; good=1; }; v() { defaults read /Applications/Claude.app/Contents/Info CFBundleShortVersionString; }
bash claude-guard/test/older.sh; was="$(v)"; echo "an older one: $was"
bash /tmp/confirm; bash onlyvpn.sh update 2>&1 | tr '\r' '\n' | tail -8; echo "now: $(v)"; [ "$(v)" != "$was" ] || no "nothing changed"; codesign --verify --deep --strict /Applications/Claude.app && echo "genuine"; old="$(ls -d ~/.config/onlyvpn/previous/*)"; echo "kept: $old"
case "$old" in *.app) no "the old one is still an app for macOS" ;; esac; /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -dump | grep -i 'onlyvpn/' && no "macOS knows the old one as an app"
bash onlyvpn.sh update 2>&1 | grep newer || no "a second time it does not say that there is nothing newer"
echo "--- a changed one"; echo x >> /Applications/Claude.app/Contents/Resources/app.asar; bash onlyvpn.sh update 2>&1 | grep 'not a genuine' || no "a changed one was not noticed"
echo "--- a false update"; rm -rf /Applications/Claude.app; ditto "$old" /Applications/Claude.app; mkdir -p /tmp/f/Claude.app/Contents; cp /Applications/Claude.app/Contents/Info.plist /tmp/f/Claude.app/Contents/; defaults write /tmp/f/Claude.app/Contents/Info CFBundleShortVersionString 99.0.0; (cd /tmp/f; ditto -ck --keepParent Claude.app /tmp/f/f.zip)
sed -e 's|/usr/bin/curl -sL -m 20 "$feed"|/bin/echo {"url":"https://x/99.0.0/f.zip"}|; s|dir="$(walled /bin/echo.*2>/dev/null)"|dir='"'"'{"url":"https://x/99.0.0/f.zip"}'"'"'|; s|walled /usr/bin/curl -fL -m 1800 --progress-bar "$url"|cat /tmp/f/f.zip|' onlyvpn.sh > /tmp/false.sh; bash /tmp/false.sh update 2>&1 | grep -i 'thrown away' || no "a false one was not refused"; echo "still: $(v)"; [ "$(v)" = "$was" ] || no "a false one came in"; exit $good
