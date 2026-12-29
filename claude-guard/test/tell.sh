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
echo "--- the first start asks once"; "$G" --told; open -a "Claude Guard"; sleep 7; "$G" --told; shot asks; csrutil status
for p in NotificationCenter UserNotificationCenter; do echo "$p:"; osascript -e "tell application \"System Events\" to get entire contents of every window of process \"$p\"" 2>&1 | cut -c1-900; done
echo "--- answered"; bash claude-guard/test/allow.sh; "$G" --told | tee /tmp/told; grep -q 'allowed: yes' /tmp/told && yes "notifications are allowed" || no "notifications are not allowed"
echo "--- one of ours, while the window is in front and while it is not"; "$G" --tell "Claude is paused" "Your VPN is not connected." start-1; echo "code $?"; sleep 1.5; shot banner; "$G" --told
osascript -e 'tell application "Finder" to activate'; sleep 5; "$G" --tell "Claude goes on" "All is well again." start-1; echo "code $?"; sleep 1.5; shot bannertwo; "$G" --told | tee /tmp/told; [ "$(grep -c '|' /tmp/told)" = 1 ] && grep -q 'goes on' /tmp/told && yes "it takes the place of the last one" || no "not in place of the last one"
/tmp/click 0.93 0.012; sleep 2; shot list; /tmp/click 0.5 0.5
echo "--- the window may be closed while the app is needed, and a click on a notification brings it back"; n() { osascript -e 'tell application "System Events" to count windows of process "Claude Guard"' 2>&1; }; echo "windows: $(n)"
echo "--- who sent what, as macOS has noted it"; for f in ~/Library/Group\ Containers/group.com.apple.usernoted/db2/db "$(getconf DARWIN_USER_DIR)com.apple.notificationcenter/db2/db"; do sudo sqlite3 "$f" 'select app.identifier, count(*) from record join app on app.app_id = record.app_id group by 1' 2>&1 | head; done
exit $bad
