#!/bin/bash
# Stop Protection ends everything of Claude and nothing else, and nothing goes out while the Mac sleeps or just after it
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }
A="/Applications/Claude Guard.app/Contents"; G="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; C=~/.config/onlyvpn; export ONLYVPN_GUARD="$G"
now() { python3 -c 'import time;print(time.time())'; }; since() { python3 -c "import time;print(round(time.time()-$1,1))"; }; st() { cut -f1 $C/state 2>/dev/null; }
mains() { ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1}'; }
door() { cut -d' ' -f1 "$(grep -l "$(cat $C/watch)" $C/gate.*.watch | sed 's/watch$/door/')"; }; through() { curl -s -m "${1:-6}" -o /dev/null -w '%{http_connect}' --noproxy '' -x "http://127.0.0.1:$(door)" https://claude.ai/cdn-cgi/trace; }
moves() { for p in $("$G" --running | awk '$2 == "behind"{print $1}'); do ps -o stat=,comm= -p $p; done | grep -v '^T'; }
drive() { rm -f /tmp/d; ("$G" --drive "$@" > /tmp/d 2>&1 &); for i in $(seq 160); do grep -q ' running ' /tmp/d && break; sleep 0.5; done; [ -n "$(mains)" ] || { no "Claude does not run"; cat /tmp/d; }; }
ended() { for i in $(seq 200); do pgrep -f 'ClaudeGuard --drive' > /dev/null || break; sleep 0.5; done; }
sudo pkill -f test/tunnel.py; sleep 1; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm; rm -f $C/stop

echo "--- things of Claude that could stay behind, and things of others that have to stay"
npm i -g --silent @anthropic-ai/claude-code > /tmp/npm 2>&1 || tail -3 /tmp/npm; ls -l "$(command -v claude)"; mkdir -p /tmp/bg/versions /tmp/other
# One that does not listen when it is asked to end, starts a child, and has a session of its own
printf '#include <signal.h>\n#include <unistd.h>\nint main(int c, char **v) { signal(SIGTERM, SIG_IGN); signal(SIGHUP, SIG_IGN); if (c > 1) { if (fork()) return 0; setsid(); } if (fork() == 0) for (;;) sleep(1); for (;;) sleep(1); }\n' > /tmp/stay.c
clang -o /tmp/bg/claude /tmp/stay.c; cp /tmp/bg/claude /tmp/bg/server; cp /tmp/bg/claude /tmp/other/mine
all() { /tmp/other/mine & disown; open -g -a Calculator; launchctl submit -l com.example.other -- /bin/sleep 990; launchctl submit -l com.anthropic.waiting -- /bin/sleep 991      # one that macOS starts again whenever it ends
  /tmp/bg/claude & disown; (script -q /dev/null claude > /tmp/cc0 2>&1 &); (cd /tmp/bg && script -q /dev/null bash "$W" code > /tmp/cc1 2>&1 &); }
all; drive --for=70; sleep 1
# started from behind the wall, and cut loose from it
"$G" --own /usr/bin/true; (bash "$W" run /tmp/bg/server loose > /tmp/w2 2>&1 &); for i in $(seq 60); do [ "$("$G" --running | grep -c 'behind other /private/tmp/bg/server')" -ge 2 ] && [ "$("$G" --running | grep -c 'behind code')" -ge 1 ] && break; sleep 0.5; done; sleep 2
"$G" --running | sed 's|/Users/[^/]*|~|' | sort -k3 | cut -c1-150; n() { "$G" --running | grep -c "$1"; }
[ "$(n 'behind app')" -ge 5 ] && yes "Claude's app is listed" || no "Claude's app is not listed"; [ "$(n 'behind code')" -ge 1 ] && yes "Claude Code behind the wall is listed" || { no "Claude Code behind the wall is not listed"; tail -5 /tmp/cc1; }
[ "$(n 'outside code')" -ge 2 ] && yes "Claude Code without the wall is listed" || no "Claude Code without the wall is not listed"; [ "$(n 'behind other /private/tmp/bg/server')" = 2 ] && yes "what was started behind the wall and cut loose is listed" || no "what was cut loose is not listed: $(n server)"
"$G" --running | grep -E "other/mine|Calculator|^$(pgrep -f '/bin/sleep 990' | head -1) " && no "something is listed that is not Claude's"
for p in $(pgrep -f bg/server | head -1) $(mains | head -1) $(pgrep -f other/mine | head -1) $(pgrep -x Calculator); do echo "asked about $(ps -o comm= -p $p | tail -c 40): $("$G" --asks $p)"; done
i=0; for w in $C/gate.*.watch; do i=$((i + 1)); done; echo "$i watches run"; for i in $(seq 200); do grep -q stopping /tmp/d && break; sleep 0.5; done; t="$(now)"; ended; tail -2 /tmp/d; echo "stopped after $(since "$t") seconds"
grep -q 'off, Claude is closed, left: nothing' /tmp/d && yes "Claude Guard says that nothing is left" || no "Claude Guard says that something is left"
for wait in 0 15; do sleep $wait; x="$("$G" --running)$(pgrep -fl 'bg/claude|bg/server|/bin/sleep 991|Claude\.app|claude-code')"; [ -z "$x" ] && yes "nothing of Claude runs, $wait seconds later" || no "still running: $x"; done
sleep 3; x="$(pgrep -fl 'onlyvpn.sh|sandbox-exec|ClaudeGuard' ; pgrep -fl 'perl.*Listen')"; [ -z "$x" ] && yes "nothing of the protection keeps running either" || no "still running: $x"; ls $C | grep -E '^(gate|run|state|watch|stop|asleep)' && no "notes are left behind"
[ "$(pgrep -f other/mine | wc -l | tr -d ' ')" = 2 ] && pgrep -x Calculator > /dev/null && pgrep -f '/bin/sleep 990' > /dev/null && yes "other programs were left alone" || no "another program was ended"
launchctl list | grep com.anthropic && no "macOS would start something of it again"; launchctl remove com.example.other; pkill -KILL -f other/mine; pkill -x Calculator

echo "--- quit in Claude itself, with something in the background"
drive --for=60; sleep 16; osascript -e 'quit app "Claude"' 2>&1 | head -2; ended; tail -1 /tmp/d; x="$("$G" --running)"; [ -z "$x" ] && yes "nothing is left" || no "left: $x"

echo "--- the Mac sleeps for 14 seconds, and afterwards Claude's servers see another address"
cp $C/addresses /tmp/addresses; drive --for=75 --nap=18,14; for i in $(seq 100); do grep -q WillSleep /tmp/d && break; sleep 0.2; done; sleep 0.3; echo "$(tr '\t' ' ' < $C/state)"
[ "$(st)" = paused ] && [ -z "$(moves)" ] && yes "everything of Claude is frozen before the Mac sleeps" || no "still moves: $(moves)"; r="$(through 3)"; [ "$r" != 200 ] && yes "no connection gets through" || no "a connection gets through"
sleep 5; [ "$(st)" = paused ] && [ -z "$(moves)" ] && yes "and it stays so, also when macOS wakes for a moment" || no "it moves while the Mac sleeps"; echo 192.0.2.1 > $C/addresses
for i in $(seq 100); do grep -q DidWake /tmp/d && break; sleep 0.1; done; r="$(through 3)"; [ "$r" != 200 ] && [ -z "$(moves)" ] && yes "awake: nothing goes out while the address is another one (answer: $r)" || no "awake: something goes out: $r $(moves)"; sleep 2; [ "$(st)" = new ] && yes "Claude Guard asks about the address" || no "state is $(st)"
cp /tmp/addresses $C/addresses; bash /tmp/confirm; kill -USR1 $(cat $C/watch); for i in $(seq 30); do [ "$(st)" = running ] && break; sleep 0.2; done; [ "$(st)" = running ] && [ "$(through)" = 200 ] && yes "once it is confirmed, Claude goes on" || no "Claude does not go on: $(st)"; ended

echo "--- the same without a word from macOS: everything stands still for 17 seconds"
drive --for=75; sleep 6; echo 192.0.2.1 > $C/addresses; w=$(cat $C/watch); g=$(cut -d' ' -f2 $C/gate.*.door); a=$(pgrep -f 'ClaudeGuard --drive'); b=$("$G" --running | awk '{print $1}'); kill -STOP $b $w $g $a; sleep 17; kill -CONT $b $g; r="$(through 2)"; kill -CONT $w $a
[ "$r" != 200 ] && yes "Claude and the gate wake first: nothing goes out (answer: $r)" || no "a connection gets through before anything was looked at"; r="$(through 4)"; [ "$r" != 200 ] && yes "nor after the watch is awake (answer: $r)" || no "a connection gets through with another address"; sleep 1; [ "$(st)" = new ] && [ -z "$(moves)" ] && yes "frozen" || no "state $(st), moves: $(moves)"
cp /tmp/addresses $C/addresses; ended; tail -1 /tmp/d; exit $bad
