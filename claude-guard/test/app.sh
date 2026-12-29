#!/bin/bash
# The real Claude app behind the wall: does it open, is every part of it behind the wall, whom does it ask, what is refused?
cd "$(dirname "$0")/../.."; CC="/Applications/Claude Check.app/Contents/MacOS/ClaudeCheck"
shot() { screencapture -x /tmp/s.png; sips -Z 1500 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
mains() { ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1}'; }; good=0
bash /tmp/confirm; (bash onlyvpn.sh claudecheck > /tmp/check.log 2>&1 &) ; sleep 25; shot check; cat /tmp/check.log; pkill -x ClaudeCheck; sleep 2; : > /tmp/hosts
mkdir -p ~/Library/Application\ Support/Claude; echo '{"mcpServers":{"demo":{"command":"python3","args":["'"$PWD"'/claude-guard/test/mcp.py"]}}}' > ~/Library/Application\ Support/Claude/claude_desktop_config.json
bash /tmp/confirm; (bash onlyvpn.sh claude > /tmp/guard.log 2>&1 &) ; sleep 35; shot claude; cat /tmp/guard.log; head -30 ~/Library/Logs/onlyvpn.log | cut -c1-300
ps -axo pid,ppid,comm | grep -i '[C]laude' | cut -c1-150; pgrep -f 'Claude Helper .Renderer' > /dev/null || { echo "NO WINDOW"; good=1; }
echo "--- macOS about each part of the running Claude app"; /tmp/probe ask $(pgrep -f '^/Applications/Claude.app/Contents/') || good=1; "$CC" --text | grep 'wall around' | grep 'holds, around all' || good=1
echo "--- a link back to Claude, as after signing in"; was="$(mains)"; open 'claude://claude.ai/new'; sleep 6; echo "main programs before: $was, after: $(mains | tr '\n' ' ')"; /tmp/probe ask $(mains) || good=1
echo "--- asked the VPN for"; sort /tmp/hosts | uniq -c; echo "--- connections"; lsof -nP -iTCP -a -c Claude 2>/dev/null | awk '{print $9}' | sed -E 's/^127.0.0.1:[0-9]+->//' | sort | uniq -c
echo "--- refused"; log show --last 60s --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(Claude|node|disclaimer)[^ ]*\([0-9]+\) deny.*' | sed -E 's/\([0-9]+\)//g' | sort | uniq -c | sort -rn | head -60 | cut -c1-200
pkill -x Claude; sleep 4; open /Applications/Claude.app; sleep 12; echo "--- the same, started the normal way"; /tmp/probe ask $(mains) | tail -1; "$CC" --text | grep 'wall around' | grep 'none, started the normal way' || good=1; pkill -x Claude; exit $good
