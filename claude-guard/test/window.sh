#!/bin/bash
# Clicks through the window of Claude Guard as a person would, with pictures
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }
shot() { screencapture -x /tmp/s.png; sips -Z 1300 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 1.5; bash /tmp/confirm; pkill -f UserNotificationCenter; open -a "Claude Guard"; sleep 14; shot choose; /tmp/click in "Claude Guard" -60 -28
for i in $(seq 90); do sleep 1; pgrep -f 'ClaudeGuard --data' > /dev/null && seen=1; [ "${seen:-}" = 1 ] && ! pgrep -f 'onlyvpn.sh guardcheck' > /dev/null && break; done; sleep 2; shot check; /tmp/click in "Claude Guard" -70 -28; sleep 2; shot launch; /tmp/click in "Claude Guard" -80 -28
for i in $(seq 90); do sleep 1; pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' > /dev/null && break; done; sleep 12; pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' > /dev/null && yes "Launch Claude has opened Claude" || no "Claude did not open"
osascript -e 'tell application "Claude Guard" to activate' 2>/dev/null || open -a "Claude Guard"; sleep 2; shot running; sudo pkill -f test/tunnel.py; sleep 3; shot frozen; /tmp/click in "Claude Guard" -80 -28; sleep 10; [ -z "$(pgrep -f '^/Applications/Claude.app/Contents/')" ] && yes "Stop Protection has closed Claude, also while it was frozen" || no "Claude is still open"; shot stopped
osascript -e 'quit app "Claude Guard"' 2>/dev/null; exit $bad
