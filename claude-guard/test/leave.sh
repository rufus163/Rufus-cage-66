#!/bin/bash
# The update in Claude Guard's own window, on a Mac that has not allowed it yet to change other apps. Opened as a person opens it, as
# macOS then holds the app itself responsible, and not what runs this test
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; v() { defaults read /Applications/Claude.app/Contents/Info CFBundleShortVersionString; }
shot() { screencapture -x /tmp/s.png; sips -Z 1300 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
T="/Library/Application Support/com.apple.TCC/TCC.db"; tcc() { sudo sqlite3 "$T" "$@" 2>&1; }; leave() { tcc "select client, auth_value, auth_reason, length(csreq) from access where service = 'kTCCServiceSystemPolicyAppBundles'"; }
bash claude-guard/test/older.sh; was="$(v)"; echo "an older one: $was"; echo "allowed so far:"; leave
# Used once, as macOS looks after an app from then on
open -a Claude; sleep 12; osascript -e 'quit app "Claude"' > /dev/null 2>&1; sleep 3; pkill -f '^/Applications/Claude.app'; pkill -x "Claude Guard"; pkill -x ClaudeGuard; sleep 1
pgrep -f test/tunnel.py > /dev/null || { sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 1.5; }; pgrep -f 'proxy.py 1082' > /dev/null || (python3 claude-guard/test/proxy.py 1082 /tmp/hosts > /dev/null 2>&1 &); sleep 1
(while :; do bash /tmp/confirm; sleep 5; done) & confirming=$!
page() { # from the first page to the last one
  open -a "Claude Guard"; sleep 6; /tmp/click in "Claude Guard" -60 -28 > /dev/null; seen=''; for i in $(seq 90); do sleep 1; pgrep -f 'ClaudeGuard --data' > /dev/null && seen=1; [ "$seen" = 1 ] && ! pgrep -f 'onlyvpn.sh guardcheck' > /dev/null && break; done; sleep 2; /tmp/click in "Claude Guard" -70 -28 > /dev/null; }
quiet() { for i in $(seq 240); do pgrep -f 'onlyvpn.sh update' > /dev/null || break; sleep 1; done; sleep 1.5; }
echo "--- not allowed yet"; page; sleep 4; quiet; shot leave; [ "$(v)" = "$was" ] && yes "Claude is as it was" || echo "updated at once: $(v)"; leave
/usr/bin/log show --last 3m --predicate 'process == "tccd" && eventMessage CONTAINS "AppBundles"' --style compact 2>/dev/null | cut -c1-260 | tail -6
if [ "$(v)" = "$was" ]; then
  echo "--- Open Settings"; /tmp/click in "Claude Guard" -80 -200 > /dev/null; sleep 5; shot settings
  tcc "update access set auth_value = 2 where service = 'kTCCServiceSystemPolicyAppBundles' and client = 'local.claudeguard'"; leave; sudo pkill -x tccd; pkill -x tccd; sleep 2
  osascript -e 'quit app "System Settings"'; osascript -e 'tell application "Claude Guard" to activate' 2>/dev/null || open -a "Claude Guard"; sleep 4; quiet; shot allowed; [ "$(v)" != "$was" ] && yes "once allowed, it updates by itself when you come back: $(v)" || no "not updated"
fi
codesign --verify --deep --strict -R='anchor apple generic and certificate leaf[subject.OU] = "Q6L2SF6YDW"' /Applications/Claude.app && yes "genuine"; ls /Applications/Claude.app; ls ~/.config/onlyvpn/previous
osascript -e 'quit app "Claude Guard"' 2>/dev/null; kill $confirming; exit $bad
