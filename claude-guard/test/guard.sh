#!/bin/bash
# The app Claude Guard, with IPv6 on and Enforce Routes off: the check, starting Claude, the VPN going away and coming back, stopping
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }
A="/Applications/Claude Guard.app/Contents"; G="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; mains() { ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1}'; }
state() { ps -o state= -p "$1" 2>/dev/null | tr -d ' '; }; now() { python3 -c 'import time;print(time.time())'; }
tun() { sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 1.5; cat /tmp/tun; }; untun() { sudo pkill -f test/tunnel.py; }
"$G" --test | tail -1; sudo /bin/sh -c "HOME=/var/root /bin/bash '$W' guard-setup $(id -un)" && [ "$(bash "$W" ready | grep -c servers)" = 1 ] && yes "local servers are set up" || no "local servers are not set up"
bash "$W" ssh; tun; rm -f ~/.config/onlyvpn/addresses
echo "--- the first check: the address is new"; "$G" --drive | tee /tmp/d1; grep -q 'asks about' /tmp/d1 && yes "asks about a new address" || no "did not ask"; grep -q 'verdict: safe' /tmp/d1 && yes "safe, although IPv6 is on and Enforce Routes is off" || no "not safe"
bash /tmp/confirm; echo "--- starting Claude"; ("$G" --drive --for=75 > /tmp/d2 2>&1 &)
for i in $(seq 120); do grep -q ' running ' /tmp/d2 && break; sleep 0.5; done; sleep 9; cat /tmp/d2; main="$(mains)"; [ -n "$main" ] || { no "Claude does not run"; cat ~/Library/Logs/claude-guard.log; exit 1; }
/tmp/probe ask $(pgrep -f '^/Applications/Claude.app/Contents/') > /tmp/asked && yes "all $(pgrep -f '^/Applications/Claude.app/Contents/' | wc -l | tr -d ' ') parts are behind the wall" || { no "a part of Claude is not behind the wall"; cat /tmp/asked; }
[ "$("$G" --responsible "$main")" = "$main" ] && yes "Claude has its own permissions" || no "permissions of $("$G" --responsible "$main") count for Claude $main"
watch="$(cat ~/.config/onlyvpn/watch)"; bash "$W" run /bin/sh -c "kill -USR2 $watch && echo reached; kill -0 \$\$ && echo itself; sleep 5 & kill \$! && echo child" > /tmp/k 2>&1; grep -q reached /tmp/k && no "the watch can be stopped from inside"; grep -q itself /tmp/k && grep -q child /tmp/k && yes "nothing inside can stop the watch, but its own programs" || { no "programs cannot stop their own"; tail -5 /tmp/k; }
echo "--- the VPN goes away"; untun; t="$(now)"; for i in $(seq 100); do case "$(state "$main")" in T*) break ;; esac; sleep 0.05; done; case "$(state "$main")" in T*) yes "frozen after $(python3 -c "import time;print(round(time.time()-$t,2))") seconds" ;; *) no "not frozen: $(state "$main")" ;; esac
sleep 1.5; for p in $(pgrep -f '^/Applications/Claude.app/Contents/'); do case "$(state $p)" in T*) ;; *) no "part $p still moves" ;; esac; done; lsof -nP -iTCP -a -c perl 2>/dev/null | grep ESTABLISHED && no "a connection is still open" || yes "no connection is left"; cat ~/.config/onlyvpn/state
sleep 5; tun; t="$(now)"; for i in $(seq 200); do case "$(state "$main")" in T*) sleep 0.1 ;; *) break ;; esac; done; case "$(state "$main")" in T*) no "still frozen"; cat ~/.config/onlyvpn/state ;; *) yes "goes on $(python3 -c "import time;print(round(time.time()-$t,1))") seconds after the VPN is back" ;; esac
for i in $(seq 120); do pgrep -f 'ClaudeGuard --drive' > /dev/null || break; sleep 0.5; done; echo "--- what the app said"; cat /tmp/d2; sleep 1; [ -z "$(pgrep -f '^/Applications/Claude.app/Contents/')" ] && yes "stopping has closed all of Claude" || no "Claude is still there"; ls ~/.config/onlyvpn
exit $bad
