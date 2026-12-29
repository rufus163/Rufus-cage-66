#!/bin/bash
# What went wrong once in a test, many times in a row: a message that did not come, and Claude Code that did not end after the VPN had been away
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; A="/Applications/Claude Guard.app"; G="$A/Contents/MacOS/ClaudeGuard"; W="$A/Contents/Resources/onlyvpn.sh"; C=~/.config/onlyvpn; export ONLYVPN_GUARD="$G" SHELL=/bin/zsh
now() { perl -MTime::HiRes=time -e 'printf "%.1f\n", time'; }; since() { perl -MTime::HiRes=time -e 'printf "%.1f", time - $ARGV[0]' "$1"; }; w() { osascript -e "tell application \"$1\" to activate"; sleep 1; }
came() { local s="$(now)" i; for i in $(seq 30); do "$G" --told | grep -q "$1" && { since "$s"; return; }; sleep 0.3; done; echo LOST; }      # came WORDS: how many seconds it took until macOS lists it
what() { log show --last 25s --style compact --predicate 'process == "usernoted" OR process == "ClaudeGuard" OR process == "NotificationCenter"' 2>/dev/null | grep -i 'claudeguard' | cut -c1-260 | tail -45; }
sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm; open "$A"; sleep 7; bash claude-guard/test/allow.sh > /dev/null; "$G" --told
for front in "Claude Guard" Finder; do
  echo "--- a message by itself, 30 times, with $front in front"; w "$front"; lost=0; all=''; for i in $(seq 30); do "$G" --tell "Round $front $i." "text" code > /tmp/x; c=$?; t="$(came "Round $front $i[.]")"; all="$all $c/$t$(tr '\n' ' ' < /tmp/x)"; [ "$t" != LOST ] || { lost=$((lost + 1)); [ $lost -gt 1 ] || what; }; done; echo "code/seconds:$all"
  [ $lost = 0 ] && yes "all 30 came" || no "$lost of 30 did not come"
done
echo "--- Claude Code, and another address, 15 times, with Claude Guard in front"
mkdir -p /tmp/cc; printf '#include <unistd.h>\nint main() { for (;;) sleep(1); }\n' > /tmp/cc/c.c; clang -o /tmp/cc/claude /tmp/cc/c.c; (PATH="/tmp/cc:$PATH" script -q /dev/null bash "$W" code > /tmp/cc/said 2>&1 &)
for i in $(seq 60); do sleep 1; [ -n "$(cat $C/gate.*.state 2>/dev/null)" ] && break; done; cc() { ps -axo state=,command= | grep '[/]tmp/cc/claude' | grep -v sandbox-exec | cut -c1 | sort -u; }; cp $C/addresses /tmp/addresses; w "Claude Guard"; lost=0; all=''
for i in $(seq 15); do echo 192.0.2.1 > $C/addresses; s="$(now)"; kill -USR1 $(cat $C/gate.*.watch); for j in $(seq 100); do [ "$(cc)" = T ] && break; sleep 0.1; done; f="$(since "$s")"; t="$(came 'Claude Code is paused')"; [ "$t" != LOST ] || { lost=$((lost + 1)); cat $C/gate.*.state; [ $lost -gt 1 ] || what; }
  cp /tmp/addresses $C/addresses; kill -USR1 $(cat $C/gate.*.watch); for j in $(seq 100); do [ "$(cc)" != T ] && break; sleep 0.1; done; g="$(came 'Claude Code goes on')"; [ "$g" != LOST ] || { lost=$((lost + 1)); [ $lost -gt 1 ] || what; }; all="$all $f/$t/$g"; done
echo "frozen/told/told that it goes on:$all"; [ $lost = 0 ] && yes "all 30 came" || no "$lost of 30 did not come"; pkill -f /tmp/cc/claude; sleep 3; pkill -x ClaudeGuard; sudo pkill -f test/tunnel.py; sleep 1
echo "--- the same, 8 times, each time with Claude Code and Claude Guard just opened"; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; lost=0; all=''
for i in $(seq 8); do rm -f $C/gate.*.state; (PATH="/tmp/cc:$PATH" script -q /dev/null bash "$W" code > /tmp/cc/said 2>&1 &); for j in $(seq 60); do sleep 1; [ -n "$(cat $C/gate.*.state 2>/dev/null)" ] && break; done; open "$A"; sleep 5
  echo 192.0.2.1 > $C/addresses; s="$(now)"; kill -USR1 $(cat $C/gate.*.watch); for j in $(seq 200); do [ "$(cc)" = T ] && break; sleep 0.1; done; f="$(since "$s")"; t="$(came 'Claude Code is paused')"; [ "$t" != LOST ] || { lost=$((lost + 1)); cat $C/gate.*.state; what; }; all="$all $f/$t"
  cp /tmp/addresses $C/addresses; pkill -f /tmp/cc/claude; pkill -x ClaudeGuard; "$G" --tell "Done $i" "text" code; sleep 3; done; echo "frozen/told:$all"; [ $lost = 0 ] && yes "all 8 came" || no "$lost of 8 did not come"; sudo pkill -f test/tunnel.py; sleep 1
echo "--- Claude Code, the VPN away for a moment, an answer, and out with Ctrl-C twice"
mkdir -p /tmp/term ~/.local/bin; curl -s -o /tmp/term/claude https://downloads.claude.ai/claude-code-releases/2.1.358/darwin-arm64/claude; chmod +x /tmp/term/claude; ln -sf /tmp/term/claude ~/.local/bin/claude; grep -q local/bin ~/.zshrc 2>/dev/null || echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zshrc; bash "$W" terminal > /dev/null
python3 -u claude-guard/test/term.py "$G" /tmp/term/claude 12 || bad=1
exit $bad
