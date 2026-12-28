#!/bin/bash
# Does macOS ask you for the microphone and the rest behind the wall just as without it? Each is asked for the first time, by a small
# app: opened the normal way, started as Claude is but without a wall, in a sandbox that refuses nothing, and behind the wall
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; here="$PWD/claude-guard/test"; export LC_ALL=C
A="/Applications/Claude Guard.app/Contents"; export ONLYVPN_GUARD="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; T=/Applications/Asks.app; B=$T/Contents/MacOS/Asks; P=$T/Contents/Info.plist
shot() { screencapture -x /tmp/s.png; sips -Z 1200 -s format jpeg -s formatOptions 55 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
mkdir -p $T/Contents/MacOS; xcrun swiftc "$here/asks.swift" -o $B 2>&1 | grep error:
{ echo '<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleExecutable</key><string>Asks</string><key>CFBundleIdentifier</key><string>local.claudeguard.asks</string><key>CFBundleName</key><string>Asks</string><key>CFBundlePackageType</key><string>APPL</string><key>CFBundleVersion</key><string>1</string>'
  for k in Microphone Camera SpeechRecognition Contacts CalendarsFullAccess Calendars AppleEvents DocumentsFolder; do echo "<key>NS${k}UsageDescription</key><string>test</string>"; done; echo '</dict></plist>'; } > $P; plutil -lint -s $P
codesign --force --sign - $T 2>/dev/null; /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f $T
sudo pkill -f test/tunnel.py; sleep 1; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm
# The wall for Claude, as the engine writes it, with this app in Claude's place
sed "s/  claude) find_app Claude ;;/  claude) find_app Asks ;;/; s/  elif \[ -d \"\$APP\/Contents\/Frameworks\/Electron Framework.framework\" \]; then/  elif true; then/; s/-ge 15 \]/-ge 0 ]/" "$W" > /tmp/as.sh; grep -q 'find_app Asks ;;' /tmp/as.sh || no "the engine could not be changed for this test"
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb\nexec /usr/bin/sandbox-exec "$@"\n' > /tmp/keep; chmod +x /tmp/keep
way() { case "$1" in normal) open -n $T --args "$2" "$3" ;; own) "$ONLYVPN_GUARD" --own $B "$2" "$3" ;; free) "$ONLYVPN_GUARD" --own /usr/bin/sandbox-exec -p '(version 1)(allow default)' $B "$2" "$3" ;; wall) SANDBOX_EXEC=/tmp/keep bash /tmp/as.sh claude "$2" "$3" ;; esac > /tmp/way.said 2>&1; }
try() {  # try WAY WHAT: what comes of it, in one word
  local o=/tmp/asks.$1.$2 i; tccutil reset All local.claudeguard.asks > /dev/null 2>&1; way "$1" "--what=$2" "--out=$o" & 
  for i in $(seq 100); do [ -s $o ] && break; sleep 0.3; done; for i in $(seq 12); do grep -q answer $o 2>/dev/null && break; sleep 0.4; done
  if grep -q answer $o 2>/dev/null; then said="$(grep answer $o | head -1 | sed 's/^[0-9.]* s: //' | cut -c1-90)"; elif [ -s $o ]; then said="macOS asks"; else said="did not start: $(tail -1 /tmp/way.said | cut -c1-80)"; fi
  [ "$2" != microphone ] || shot "$1"; pkill -f "^$B"; pkill -x UserNotificationCenter; sleep 1
}
for w in microphone camera speech screen notifications contacts calendar documents finder; do
  echo "=== $w"; for how in normal own free wall; do t=$(date '+%Y-%m-%d %H:%M:%S'); try $how $w; printf '  %-7s %s\n' $how "$said"; eval "said_$how=\$said"
    [ $how != wall ] || [ "$said" = "$said_normal" ] || { no "$w: not as in the normal app"; log show --start "$t" --info --debug --style compact --predicate 'process == "tccd" AND eventMessage CONTAINS "claudeguard.asks"' 2>/dev/null | cut -c1-420 | grep -iE 'prompt|den|entitle|sandbox|policy|AUTHREQ_(RESULT|ATTR|CTX|SUBJECT)' | head -14
      log show --start "$t" --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(Asks|tccd|UserNotif[a-zA-Z]*)[^)]*\([0-9]+\) deny.*' | sort | uniq -c | sort -rn | head -14 | cut -c1-170; }; done; done
exit $bad
