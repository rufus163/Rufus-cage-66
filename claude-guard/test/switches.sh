#!/bin/bash
# The four switches: refused while this Mac leaks, allowed when it does not, marked in Claude Check, and paused when that ends
cd "$(dirname "$0")/../.."; good=0; no() { echo "FAIL  $*"; good=1; }; yes() { echo "ok    $*"; }
say() { expect claude-guard/test/yes.exp bash onlyvpn.sh allow "$1" 2>&1 | tr -d "\r"; }
ways() { cp onlyvpn.sh /tmp/g.sh; sed -i '' 's/-ge 15 ]/-ge 0 ]/' /tmp/g.sh; bash /tmp/confirm; bash /tmp/g.sh claudecheck --ways > /tmp/said 2>&1; cat ~/Library/Logs/onlyvpn.log; }
bash claude-guard/test/leaky.sh > /dev/null 2>&1; rm -f ~/.config/onlyvpn/open; bash onlyvpn.sh switches
for s in cowork chrome apps docker; do say $s | grep -q 'Not switched on' && yes "$s: refused while this Mac leaks" || no "$s was switched on although this Mac leaks"; done
bash claude-guard/test/leaky.sh tight; bash onlyvpn.sh switches | tail -1
say chrome | tail -3; [ "$(cat ~/.config/onlyvpn/open)" = chrome ] && yes "chrome: on" || no "chrome is not on"; ways > /tmp/w1; grep -E '^(mine|OPEN)' /tmp/w1 | grep -v ' files /'; [ "$(grep '^mine' /tmp/w1 | grep -vc ' files /')" = 2 ] || no "not only the browser is open"
for s in cowork apps docker; do say $s > /dev/null; done; ways > /tmp/w2; grep -E '^(mine|OPEN)' /tmp/w2 | grep -v ' files /'; [ "$(grep '^mine' /tmp/w2 | grep -vc ' files /')" = 7 ] || no "not all six are marked as opened by me"; grep -q '^OPEN' /tmp/w2 && no "a gap"
bash /tmp/g.sh claudecheck --text > /dev/null; grep -A12 'Opened by me' ~/Library/Logs/onlyvpn.log; grep 'Nothing gives away' ~/Library/Logs/onlyvpn.log || no "the report is not clean"
echo "--- the Claude app with links on, the rest off"; for s in cowork chrome apps docker; do bash onlyvpn.sh forbid $s > /dev/null; done; bash /tmp/confirm; (bash onlyvpn.sh claude > /tmp/guard.log 2>&1 &); sleep 30; cat /tmp/guard.log; main=$(ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1}'); /tmp/probe ask $(pgrep -f '^/Applications/Claude.app/Contents/') > /tmp/asked || no "a part of Claude is not behind the wall"; cat /tmp/asked
grep "^  $main:" /tmp/asked | grep -q 'links allowed' && yes "Claude itself may open links" || no "Claude cannot open links"; grep -v "^  $main:" /tmp/asked | grep -q 'links allowed' && no "a helper may open things" || yes "what runs inside it may not"
ps -o gid=,comm= -p $main; echo "browser before: $(pgrep -f 'Safari.app/Contents/MacOS|Google Chrome.app/Contents/MacOS/Google Chrome$' | wc -l)"
/tmp/click 0.5 0.734; sleep 8; /tmp/click 0.5 0.308; sleep 9; b="$(pgrep -lf 'Safari.app/Contents/MacOS|Google Chrome.app/Contents/MacOS/Google Chrome$' | head -2)"; [ -n "$b" ] && yes "signing in opened the browser: $b" || no "signing in did not open the browser"
screencapture -x /tmp/s.png; sips -Z 1500 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE links $(base64 -i /tmp/s.jpg | tr -d '\n')"; pkill -x Claude; sleep 3; for s in chrome; do say $s > /dev/null; done
echo "--- IPv6 comes back while it runs"; bash /tmp/confirm; (ONLYVPN_EVERY=3 bash onlyvpn.sh run sleep 90 > /tmp/run.log 2>&1 &); sleep 14; ps -o state= -p "$(pgrep -f '^/bin/sleep 90')"; bash claude-guard/test/leaky.sh > /dev/null 2>&1; sleep 25; st="$(ps -o state= -p "$(pgrep -f '^/bin/sleep 90')")"; case "$st" in T*) yes "paused: $st" ;; *) no "not paused: $st"; tail -5 /tmp/run.log ;; esac
bash claude-guard/test/leaky.sh tight; sleep 25; st="$(ps -o state= -p "$(pgrep -f '^/bin/sleep 90')")"; case "$st" in T*|'') no "still paused: $st" ;; *) yes "goes on: $st" ;; esac; pkill -f '^/bin/sleep 90'
bash claude-guard/test/leaky.sh > /dev/null 2>&1; ways > /tmp/w3; grep -E '^(mine|OPEN)' /tmp/w3 | grep -v ' files /' && no "still open although this Mac leaks again" || yes "all closed again, although switched on"; grep -i 'stays off' /tmp/said
for s in cowork chrome apps docker; do bash onlyvpn.sh forbid $s > /dev/null; done; [ -s ~/.config/onlyvpn/open ] && no "still on" || yes "all off"; exit $good
