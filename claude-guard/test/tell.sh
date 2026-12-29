#!/bin/bash
# Claude Guard's icon as macOS shows it, and its notifications: who macOS says that they come from, and what is in them
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; A="/Applications/Claude Guard.app"; G="$A/Contents/MacOS/ClaudeGuard"; W="$A/Contents/Resources/onlyvpn.sh"
shot() { screencapture -x /tmp/s.png; sips -Z "${2:-1400}" -s format jpeg -s formatOptions 65 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
LS=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister; $LS -f "$A"
echo "--- the icon"; ls -l "$A/Contents/Resources"; cat > /tmp/icon.swift <<'S'
import AppKit
let i = NSWorkspace.shared.icon(forFile: CommandLine.arguments[1]), sheet = NSImage(size: NSSize(width: 1000, height: 540)); sheet.lockFocus(); NSColor(white: 0.62, alpha: 1).setFill(); NSRect(x: 0, y: 0, width: 1000, height: 540).fill()
var x = 10.0; for s in [512.0, 256, 128, 64, 32, 16] { i.draw(in: NSRect(x: x, y: 14, width: s, height: s)); x += s * 0.96 }
sheet.unlockFocus(); try! NSBitmapImageRep(data: sheet.tiffRepresentation!)!.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: CommandLine.arguments[2]))
S
swift /tmp/icon.swift "$A" /tmp/icon.png && sips -s format jpeg -s formatOptions 85 /tmp/icon.png --out /tmp/icon.jpg > /dev/null && echo "PICTURE icon $(base64 -i /tmp/icon.jpg | tr -d '\n')"
echo "--- the first start asks once"; "$G" --told; open "/Applications/Claude Guard.app"; sleep 7; "$G" --told; shot asks; csrutil status
echo "--- answered"; bash claude-guard/test/allow.sh; "$G" --told | tee /tmp/told; grep -q 'allowed: yes' /tmp/told && yes "notifications are allowed" || no "notifications are not allowed"
echo "--- one of ours, while the window is in front and while it is not"; "$G" --tell "Claude is paused" "Your VPN is not connected." claude; echo "code $?"; sleep 1.5; shot banner; "$G" --told
osascript -e 'tell application "Finder" to activate'; sleep 5; "$G" --tell "Claude goes on" "All is well again." claude; echo "code $?"; sleep 1.5; shot bannertwo; "$G" --told | tee /tmp/told; [ "$(grep -c '|' /tmp/told)" = 1 ] && grep -q 'goes on' /tmp/told && yes "it takes the place of the last one" || no "not in place of the last one"
/tmp/click 0.92 0.019; sleep 2; shot list; /tmp/click 0.5 0.5
echo "--- from the watch itself, over Claude: the window is closed, the VPN goes away, and a click on the notification brings the window back"
sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 1.5; bash /tmp/confirm; w() { osascript -e 'tell application "System Events" to count windows of process "Claude Guard"' 2>&1; }; runs() { pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' > /dev/null; }
osascript -e 'tell application "Claude Guard" to activate'; sleep 1; /tmp/click in "Claude Guard" -60 -28 > /dev/null; seen=''; for i in $(seq 90); do sleep 1; pgrep -f 'ClaudeGuard --data' > /dev/null && seen=1; [ "$seen" = 1 ] && ! pgrep -f 'onlyvpn.sh guardcheck' > /dev/null && break; done; sleep 2; shot check; /tmp/click in "Claude Guard" -70 -28 > /dev/null; sleep 4; for i in $(seq 200); do pgrep -f "onlyvpn.sh update" > /dev/null || break; sleep 1; done; sleep 2; bash /tmp/confirm; shot launch; /tmp/click in "Claude Guard" -80 -28 > /dev/null
for i in $(seq 90); do sleep 1; runs && break; done; sleep 12; runs && yes "Claude runs" || no "Claude does not run"
osascript -e 'tell application "Claude Guard" to activate'; sleep 1; osascript -e 'tell application "System Events" to tell process "Claude Guard" to click (first button of window 1 whose subrole is "AXCloseButton")' > /dev/null 2>&1; sleep 2; shot closed; [ "$(w)" = 0 ] && pgrep -f 'MacOS/ClaudeGuard$' > /dev/null && runs && yes "the window can be closed, and the protection goes on" || no "after closing the window: $(w) windows, $(pgrep -fl 'MacOS/ClaudeGuard$')"
bash /tmp/confirm; sudo pkill -f test/tunnel.py; sleep 4; shot paused; "$G" --told | tee /tmp/told; grep -q 'Claude is paused | Your VPN is not connected.' /tmp/told && yes "it says that Claude is paused, and why" || no "nothing said"
/tmp/click 0.92 0.019; sleep 2; shot listtwo; /tmp/click 0.87 0.13; sleep 4; shot clicked; echo "windows after the click: $(w)"; [ "$(w)" = 0 ] && { open "/Applications/Claude Guard.app"; sleep 2; }; [ "$(w)" = 1 ] && yes "the window is back" || no "the window does not come back"
sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & for i in $(seq 30); do sleep 1; "$G" --told | grep -q 'goes on' && break; done; "$G" --told | tee /tmp/told; grep -q 'Claude goes on' /tmp/told && ! grep -q paused /tmp/told && yes "and that it goes on, in place of the first one" || no "not said that it goes on"
osascript -e 'tell application "Claude Guard" to activate'; sleep 1; /tmp/click in "Claude Guard" -80 -28 > /dev/null; sleep 8; runs && no "Claude is still there" || yes "Stop Protection ends Claude"; osascript -e 'tell application "System Events" to tell process "Claude Guard" to click (first button of window 1 whose subrole is "AXCloseButton")' > /dev/null 2>&1; sleep 2; pgrep -f 'MacOS/ClaudeGuard$' > /dev/null && no "Claude Guard is still open" || yes "without Claude, closing the window ends Claude Guard too"
echo "--- Claude Code alone, and the VPN gets another address: the window asks about it"
C=~/.config/onlyvpn; mkdir -p /tmp/cc; printf '#include <unistd.h>\nint main() { for (;;) sleep(1); }\n' > /tmp/cc/c.c; clang -o /tmp/cc/claude /tmp/cc/c.c; bash /tmp/confirm; (PATH="/tmp/cc:$PATH" ONLYVPN_GUARD="$G" script -q /dev/null bash "$W" code > /tmp/cc/said 2>&1 &)
for i in $(seq 60); do sleep 1; [ -n "$(cat $C/gate.*.state 2>/dev/null)" ] && break; done; cut -f1 $C/gate.*.state; cc() { ps -axo state=,command= | grep '[/]tmp/cc/claude' | grep -v sandbox-exec | cut -c1; }; open "$A"; sleep 5; cp $C/addresses /tmp/addresses; echo 192.0.2.1 > $C/addresses; kill -USR1 $(cat $C/gate.*.watch); sleep 7; shot codeasks
"$G" --told | tee /tmp/told; grep -q 'Claude Code is paused | .*confirm it in Claude Guard' /tmp/told && [ "$(cc | sort -u)" = T ] && yes "Claude Code is frozen, and it says where to confirm the address" || no "not told, or not frozen: $(cc) $(tail -3 /tmp/cc/said)"
press() { osascript -e 'tell application "System Events" to tell process "Claude Guard"
  repeat with e in (entire contents of window 1)
    try
      if role of e is "AXButton" and (name of e is "'"$1"'" or description of e is "'"$1"'" or title of e is "'"$1"'") then
        click e
        return "pressed"
      end if
    end try
  end repeat
end tell
return "no such button"'; }
osascript -e 'tell application "Claude Guard" to activate'; sleep 3; press "Yes, That Is My VPN"; for i in $(seq 20); do sleep 0.5; [ "$(cc | sort -u)" = T ] || break; done; [ -n "$(cc)" ] && ! cc | grep -q T && yes "after the click on Yes, it goes on" || no "it does not go on: $(cc)"; shot codegoes; cp /tmp/addresses $C/addresses; pkill -f /tmp/cc/claude; sleep 3; ls $C | grep -E '^gate' && no "notes are left behind" || yes "and its notes are gone after it"
echo "--- the window is closed, and then Claude is quit in Claude"
osascript -e 'tell application "Claude Guard" to activate'; sleep 1; bash /tmp/confirm; /tmp/click in "Claude Guard" -60 -28 > /dev/null; seen=''; for i in $(seq 90); do sleep 1; pgrep -f 'ClaudeGuard --data' > /dev/null && seen=1; [ "$seen" = 1 ] && ! pgrep -f 'onlyvpn.sh guardcheck' > /dev/null && break; done; sleep 2; /tmp/click in "Claude Guard" -70 -28 > /dev/null; sleep 4; for i in $(seq 200); do pgrep -f "onlyvpn.sh update" > /dev/null || break; sleep 1; done; sleep 2; bash /tmp/confirm; /tmp/click in "Claude Guard" -80 -28 > /dev/null
for i in $(seq 90); do sleep 1; runs && break; done; sleep 12; osascript -e 'tell application "Claude Guard" to activate'; sleep 1; osascript -e 'tell application "System Events" to tell process "Claude Guard" to click (first button of window 1 whose subrole is "AXCloseButton")' > /dev/null 2>&1; sleep 2; runs && [ "$(w)" = 0 ] || no "Claude does not run, or the window is still there"; osascript -e 'quit app "Claude"'; for i in $(seq 30); do sleep 0.5; pgrep -f 'MacOS/ClaudeGuard$' > /dev/null || break; done
runs && no "Claude is still there"; pgrep -f 'MacOS/ClaudeGuard$' > /dev/null && no "Claude Guard stays open and unseen" || yes "Claude Guard goes too, after $i half seconds, and does not look as if it still protected"
echo "--- who sent what, as macOS has noted it"; for f in ~/Library/Group\ Containers/group.com.apple.usernoted/db2/db "$(getconf DARWIN_USER_DIR)com.apple.notificationcenter/db2/db"; do sudo sqlite3 "$f" 'select app.identifier, count(*) from record join app on app.app_id = record.app_id group by 1' 2>&1 | head; done
sudo sqlite3 ~/Library/Group\ Containers/group.com.apple.usernoted/db2/db 'select app.identifier from record join app on app.app_id = record.app_id' 2>/dev/null | grep -i scripteditor && no "something came from Script Editor" || yes "nothing came from Script Editor"
exit $bad
