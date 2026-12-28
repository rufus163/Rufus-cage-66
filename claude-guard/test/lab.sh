#!/bin/bash
# Experiment on a test Mac: signing in from the app behind the wall, and the app's own proxy setting (for Cowork)
export LC_ALL=C; cd "$(dirname "$0")/../.."; say() { printf '\n=== %s\n' "$*"; }
shot() { screencapture -x /tmp/s.png; sips -Z 1300 -s format jpeg -s formatOptions 55 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
cat > /tmp/click.swift <<'S'
import CoreGraphics
import Foundation
let b = CGDisplayBounds(CGMainDisplayID()), a = CommandLine.arguments, p = CGPoint(x: b.width * Double(a[1])!, y: b.height * Double(a[2])!)
for t in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: p, mouseButton: .left)?.post(tap: .cghidEventTap); usleep(120000) }
print("clicked", p, b.size)
S
xcrun swiftc /tmp/click.swift -o /tmp/click 2>/dev/null & B=$!
bash claude-guard/test/leaky.sh > /dev/null 2>&1; bash claude-guard/test/leaky.sh tight; for i in $(seq 100); do [ -d /Applications/Claude.app ] && [ -e /tmp/claude.done ] && break; sleep 1; done; wait $B
say "the app's own proxy setting, without the wall"
defaults write com.anthropic.claudefordesktop egressProxyUrl http://127.0.0.1:1099; : > /tmp/hosts2; open -a Claude; sleep 14; echo "asked at 1099:"; sort /tmp/hosts2 | uniq -c; pkill -x Claude; sleep 3; defaults delete com.anthropic.claudefordesktop egressProxyUrl; : > /tmp/hosts2
open -a Claude; sleep 12; echo "without the setting:"; sort /tmp/hosts2 | uniq -c; pkill -x Claude; sleep 3
say "signing in, behind the wall"
bash /tmp/confirm; (expect claude-guard/test/yes.exp bash onlyvpn.sh claude > /tmp/guard.log 2>&1 &); sleep 42; cat /tmp/guard.log | head -30; ps -axo pid,ppid,gid,comm | grep -i '[C]laude' | cut -c1-140
pkill -f UserNotificationCenter; /tmp/click 0.5 0.734; sleep 6; shot one; /tmp/click 0.5 0.5; sleep 5; shot two; /tmp/click 0.5 0.6; sleep 6; shot three
echo "browser: $(pgrep -lf 'Safari.app/Contents/MacOS|Google Chrome.app/Contents/MacOS|firefox' | head -3)"; tail -5 ~/Library/Logs/Claude/main.log | cut -c1-300
log show --last 60s --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(Claude|node|disclaimer)[^ ]*\([0-9]+\) deny.*' | sed -E 's/\([0-9]+\)//g' | sort | uniq -c | sort -rn | head -40 | cut -c1-200
