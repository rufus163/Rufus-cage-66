#!/bin/bash
# The watch over Claude: the gate lets nothing through once the watch is stopped, no connection leaves on a look that is older than a
# few seconds, Claude Guard closes Claude when its watch is gone, and what all of this costs while Claude sits idle
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }
A="/Applications/Claude Guard.app/Contents"; G="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; C=~/.config/onlyvpn
mains() { ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1}'; }; now() { python3 -c 'import time;print(time.time())'; }; since() { python3 -c "import time;print(round(time.time()-$1,1))"; }
tun() { sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 1.5; }; untun() { sudo pkill -f test/tunnel.py; }
door() { cut -d' ' -f1 $C/gate.*.door | head -1; }; gate() { cut -d' ' -f2 $C/gate.*.door | head -1; }; st() { cut -f1 $C/state 2>/dev/null; }
through() { curl -s -m "${1:-6}" -o /dev/null -w '%{http_connect}' --noproxy '' -x "http://127.0.0.1:$(door)" https://claude.ai/cdn-cgi/trace; }
timed() { local t r; t="$(now)"; r="$(through 12)"; echo "$r $(since "$t")"; }
relays() { pgrep -P "$(gate)" | paste -sd, -; }      # the gate has one process for each connection that it passes on
held() { local k; k="$(relays)"; [ -n "$k" ] || { echo 0; return; }; lsof -nP -iTCP -a -p "$k" 2>/dev/null | grep -c ESTABLISHED; }
cpu() { ps -o time= -p "$1" 2>/dev/null | awk -F'[:.]' '{ print ($1 * 60 + $2) * 100 + $3 }'; }      # in hundredths of a second
ended() { for i in $(seq 160); do pgrep -f 'ClaudeGuard --drive' > /dev/null || break; sleep 0.5; done; }
untun 2>/dev/null; sleep 1; tun; bash /tmp/confirm; rm -f $C/stop

echo "--- the watch is stopped while a program runs behind the wall"
(bash "$W" run /bin/sleep 70 > /tmp/w1 2>&1 &); for i in $(seq 80); do pgrep -f '^/bin/sleep 70' > /dev/null && ls $C/gate.*.beat > /dev/null 2>&1 && break; sleep 0.5; done; sleep 2
watch="$(cat $C/gate.*.watch)"; echo "watch $watch, gate $(gate), door $(door)"; ps -o command= -p "$watch" | grep -q onlyvpn.sh || no "that is not the watch"
[ "$(through)" = 200 ] && yes "with the watch, the gate lets a connection through" || no "the gate lets nothing through: $(through)"
rm -f /tmp/held; (curl -s -m 70 --limit-rate 100k -o /dev/null --noproxy '' -x "http://127.0.0.1:$(door)" "https://speed.cloudflare.com/__down?bytes=90000000"; echo "curl ended with $?" > /tmp/held) > /dev/null 2>&1 &
sleep 4; n="$(held)"; kids="$(relays)"; long=0; [ "$n" -ge 1 ] && [ ! -e /tmp/held ] && { long=1; yes "a download runs through the gate (relay $kids)"; } || echo "note  no long download could be started ($n, $(cat /tmp/held 2>/dev/null)), so cutting it cannot be shown"
sleep 4; kill -KILL "$watch"; t="$(now)"; sleep 1.5; r="$(through 3)"      # the last look is more than 3 seconds old by now, and nobody looks again
[ "$r" != 200 ] && yes "2 seconds after the watch was stopped, no new connection gets through (answer: ${r:-none})" || no "a new connection still gets through without the watch"
[ $long = 0 ] || [ ! -e /tmp/held ] || { long=0; echo "note  the download ended by itself"; }
for i in $(seq 40); do r="$(through 2)"; [ "$r" = 502 ] && break; sleep 0.5; done
[ "$r" = 502 ] && yes "$(since "$t") seconds after it, the gate refuses at once and by itself" || no "the gate still answers ${r:-nothing}"
sleep 1; n="$(held)"; [ -z "$(relays)" ] && [ "$n" = 0 ] && yes "and it has ended every connection that it was passing on" || no "$n connections are still open, by $(relays)"
if [ $long = 1 ]; then c="$(pgrep -f 'curl.*speed.cloudflare.com' | head -1)"; up() { [ -n "$c" ] && lsof -nP -iTCP -a -p "$c" 2>/dev/null | grep -q ESTABLISHED; }      # it may still be reading what had arrived before
  for i in $(seq 20); do [ -e /tmp/held ] || ! up && break; sleep 0.5; done; [ -e /tmp/held ] || ! up && yes "the download that was running is cut: $(cat /tmp/held 2>/dev/null || lsof -nP -iTCP -a -p "$c" 2>/dev/null | awk 'NR == 2{print $NF}')" || no "the download still runs"; pkill -f 'curl.*speed.cloudflare.com'; fi; pkill -f '^/bin/sleep 70'; sleep 2

echo "--- what it costs while Claude sits idle"
rm -f /tmp/cost; (ONLYVPN_COST=/tmp/cost "$G" --drive --for=88 > /tmp/d3 2>&1 &); for i in $(seq 120); do grep -q ' running ' /tmp/d3 && break; sleep 0.5; done; t="$(now)"; sleep 14
[ -n "$(mains)" ] || { no "Claude does not run"; cat /tmp/d3; exit 1; }
app="$(pgrep -f 'ClaudeGuard --drive' | head -1)"; g="$(gate)"; cl="$(pgrep -f '^/Applications/Claude.app/Contents/')"; sum() { local s=0 p; for p in "$@"; do s=$((s + $(cpu $p || echo 0) + 0)); done; echo $s; }
a1=$(cpu $app); g1=$(cpu $g); c1=$(sum $cl); sleep 30; a2=$(cpu $app); g2=$(cpu $g); c2=$(sum $cl)
echo "in 30 seconds: the window's program $((a2 - a1)), the gate $((g2 - g1)), Claude itself $((c2 - c1)) hundredths of a second of processor time"
for i in $(seq 160); do [ -s /tmp/cost ] && break; sleep 0.5; done; life="$(since "$t")"; ended; tail -3 /tmp/d3; cat /tmp/cost
# What the watch and all it started used, from bash's own count, against the time it ran
python3 - "$life" <<'PY' || bad=1
import re, sys
life = float(sys.argv[1]) + 2; used = sum(float(m) * 60 + float(s) for m, s in re.findall(r"(\d+)m([\d.]+)s", open("/tmp/cost").read())); share = used / life * 100
print(("ok    " if 0 < share < 15 else "FAIL  ") + "the watch used %.2f seconds of processor time in %.0f seconds: %.1f %% of one core" % (used, life, share)); raise SystemExit(not 0 < share < 15)
PY

echo "--- a new connection waits until it is known what Claude's servers see; the regular look is 300 seconds away"
bash /tmp/confirm; (ONLYVPN_EVERY=300 "$G" --drive --for=125 > /tmp/d4 2>&1 &); for i in $(seq 120); do grep -q ' running ' /tmp/d4 && break; sleep 0.5; done; sleep 12; main="$(mains)"
ls $C/gate.*.ok > /dev/null 2>&1 && yes "the gate asks for a fresh look" || no "the gate does not ask for a fresh look: $(ls $C)"
sleep 7; set -- $(timed); [ "$1" = 200 ] && yes "after a pause, a connection gets through once it was looked: it waited $2 seconds" || no "after a pause nothing gets through: $*"
set -- $(timed); [ "$1" = 200 ] && yes "the next one right after it does not wait: $2 seconds" || no "the next one does not get through: $*"
sleep 7; cp $C/addresses /tmp/addresses.keep; : > $C/addresses; t="$(now)"; r="$(through 12)"      # now Claude's servers would see an address that is not confirmed
[ "$r" != 200 ] && yes "with another address, the first connection is not let through (answer: ${r:-none})" || no "the first connection went out by the other address"
for i in $(seq 120); do [ "$(st)" = new ] && break; sleep 0.1; done; [ "$(st)" = new ] && yes "frozen $(since "$t") seconds after that connection was tried" || no "not noticed: $(cat $C/state)"
case "$(ps -o state= -p "$main" | tr -d ' ')" in T*) yes "Claude does not move" ;; *) no "Claude still runs" ;; esac
cp /tmp/addresses.keep $C/addresses; kill -USR1 "$(cat $C/watch)"; for i in $(seq 100); do [ "$(st)" = running ] && break; sleep 0.1; done; [ "$(st)" = running ] && yes "goes on once the address is confirmed" || no "still $(cat $C/state)"

echo "--- the watch over Claude is stopped"
kill -KILL "$(cat $C/watch)"; t="$(now)"; for i in $(seq 150); do [ -z "$(mains)" ] && break; sleep 0.1; done; [ -z "$(mains)" ] && yes "Claude Guard closed Claude $(since "$t") seconds later" || no "Claude still runs without its watch"
ended; tail -3 /tmp/d4; grep -q 'over: The watch over Claude had stopped' /tmp/d4 && yes "and says why" || no "it does not say why"
sleep 1; [ -z "$(pgrep -f '^/Applications/Claude.app/Contents/')" ] && yes "nothing of Claude is left" || no "parts of Claude are left"; ls $C; untun; exit $bad
