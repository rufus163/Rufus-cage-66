#!/bin/bash
# Does macOS ask you for the microphone and the rest behind the wall just as without it? Each is asked for the first time, by a small
# app: opened the normal way, started as Claude is but without a wall, in a sandbox that refuses nothing, and behind the wall
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; here="$PWD/claude-guard/test"; export LC_ALL=C
A="/Applications/Claude Guard.app/Contents"; export ONLYVPN_GUARD="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; T=/Applications/Asks.app; B=$T/Contents/MacOS/Asks; P=$T/Contents/Info.plist
# One app for each way, as macOS remembers that an app has asked, also when nobody answered
at() { T="/Applications/Asks$1.app"; B=$T/Contents/MacOS/Asks; }
shot() { screencapture -x /tmp/s.png; sips -Z 1200 -s format jpeg -s formatOptions 55 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
mkdir -p $T/Contents/MacOS; xcrun swiftc "$here/asks.swift" -o $B 2>&1 | grep error:
{ echo '<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleExecutable</key><string>Asks</string><key>CFBundleIdentifier</key><string>local.claudeguard.asks</string><key>CFBundleName</key><string>Asks</string><key>CFBundlePackageType</key><string>APPL</string><key>CFBundleVersion</key><string>1</string>'
  for k in Microphone Camera SpeechRecognition Contacts CalendarsFullAccess Calendars AppleEvents DocumentsFolder; do echo "<key>NS${k}UsageDescription</key><string>test</string>"; done; echo '</dict></plist>'; } > $P; plutil -lint -s $P
for how in wall free own normal; do at $how; ditto /Applications/Asks.app $T; plutil -replace CFBundleIdentifier -string local.claudeguard.asks.$how $T/Contents/Info.plist; plutil -replace CFBundleName -string Asks$how $T/Contents/Info.plist
  codesign --force --sign - $T 2>/dev/null; /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f $T; done
sudo pkill -f test/tunnel.py; sleep 1; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm
# The wall for Claude, as the engine writes it, with this app in Claude's place
sed "s/  claude) find_app Claude ;;/  claude) find_app Askswall ;;/; s/  elif \[ -d \"\$APP\/Contents\/Frameworks\/Electron Framework.framework\" \]; then/  elif true; then/; s/-ge 15 \]/-ge 0 ]/" "$W" > /tmp/as.sh; grep -q 'find_app Askswall ;;' /tmp/as.sh || no "the engine could not be changed for this test"
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb\nexec /usr/bin/sandbox-exec "$@"\n' > /tmp/keep; chmod +x /tmp/keep
way() { case "$1" in normal) open -n $T --args "$2" "$3" ;; own) "$ONLYVPN_GUARD" --own $B "$2" "$3" ;; free) "$ONLYVPN_GUARD" --own /usr/bin/sandbox-exec -p '(version 1)(allow default)' $B "$2" "$3" ;; wall) SANDBOX_EXEC=/tmp/keep bash /tmp/as.sh claude "$2" "$3" ;; esac > /tmp/way.said 2>&1; }
try() {  # try WAY WHAT: what comes of it, in one word
  local o=/tmp/asks.$1.$2 i; at "$1"; tccutil reset All local.claudeguard.asks.$1 > /dev/null 2>&1; way "$1" "--what=$2" "--out=$o" & 
  for i in $(seq 100); do [ -s $o ] && break; sleep 0.3; done; for i in $(seq 12); do grep -q answer $o 2>/dev/null && break; sleep 0.4; done
  if grep -q answer $o 2>/dev/null; then said="$(grep answer $o | head -1 | sed 's/^[0-9.]* s: //' | cut -c1-90)"; elif [ -s $o ]; then said="macOS asks"; else said="did not start: $(tail -1 /tmp/way.said | cut -c1-80)"; fi
  case "$2" in microphone|notifications) shot "${2%%o*}$1" ;; esac; pkill -f "^$B"; pkill -x UserNotificationCenter; sleep 1
}
for w in notifications microphone camera speech screen contacts calendar documents finder; do
  echo "=== $w"; for how in wall free own normal; do t=$(date '+%Y-%m-%d %H:%M:%S'); try $how $w; printf '  %-7s %s\n' $how "$said"; eval "said_$how=\$said"
  done; [ "$said_wall" = "$said_normal" ] && yes "$w: as in the normal app" || no "$w: not as in the normal app"
done
exit $bad
