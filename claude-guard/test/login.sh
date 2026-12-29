#!/bin/bash
# After a restart macOS opens again what was open, by itself and so without the wall. Claude has to be left out of that. And when the
# Mac logs out, Claude Guard ends Claude without a question. A program that does not want to quit stops the logout in the end
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; A="/Applications/Claude Guard.app"; G="$A/Contents/MacOS/ClaudeGuard"; export ONLYVPN_GUARD="$G"; sw_vers -productVersion
app() {  # app NAME CODE: a small app that says yes or no when it is asked to quit
  mkdir -p "/tmp/$1.app/Contents/MacOS"; printf '<?xml version="1.0"?><plist version="1.0"><dict><key>CFBundleIdentifier</key><string>com.example.%s</string><key>CFBundleExecutable</key><string>%s</string><key>CFBundlePackageType</key><string>APPL</string><key>NSPrincipalClass</key><string>NSApplication</string></dict></plist>' "$1" "$1" > "/tmp/$1.app/Contents/Info.plist"
  cat > "/tmp/$1.swift" <<S
import AppKit
final class D: NSObject, NSApplicationDelegate {
  var w: NSWindow?
  func applicationDidFinishLaunching(_ n: Notification) { w = NSWindow(contentRect: NSRect(x: 50, y: 50, width: 200, height: 90), styleMask: [.titled], backing: .buffered, defer: false); w?.title = "$1"; w?.makeKeyAndOrderFront(nil); $2 }
  func applicationShouldTerminate(_ a: NSApplication) -> NSApplication.TerminateReply { print("asked to quit"); fflush(stdout); return $3 }
}
let d = D(); NSApplication.shared.setActivationPolicy(.regular); NSApplication.shared.delegate = d; NSApplication.shared.run()
S
  swiftc "/tmp/$1.swift" -o "/tmp/$1.app/Contents/MacOS/$1" 2>&1 | grep error; codesign -f -s - "/tmp/$1.app" 2>/dev/null; }
app Stays '' .terminateCancel & app Plain '' .terminateNow & app Never 'NSApp.disableRelaunchOnLogin()' .terminateNow & wait
r() { "$G" --reopens "$@"; }; pid() { ps -axo pid,comm | awk -v n="$1" 'index($0, n) && $2 !~ /Helper/ {print $1; exit}'; }; runs() { pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' > /dev/null; }
open /tmp/Stays.app; open /tmp/Plain.app; open /tmp/Never.app; sleep 4; p=$(pgrep -x Plain); n=$(pgrep -x Never)
# macOS 26 notes "yes" for an ordinary app, macOS 27 notes nothing until somebody asks to be left out
o="$(r $p)"; case "$o" in yes|"not known") [ "$(r $n)" = no ] ;; *) false ;; esac && yes "macOS notes which app it is not to open again (an ordinary one: $o)" || no "an ordinary app: $o, one that asked not to be: $(r $n)"
r $p not > /dev/null; [ "$(r $p)" = no ] && yes "and another program can ask for it" || no "still: $(r $p)"
open /Applications/Claude.app; sleep 14; echo "note  Claude, opened the normal way: $(r $(pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude$' | head -1))"; osascript -e 'quit app "Claude"'; sleep 4; pkill -f '^/Applications/Claude.app'
echo "--- Claude, started in Claude Guard"; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm; open "$A"; sleep 7; bash claude-guard/test/allow.sh > /dev/null; osascript -e 'tell application "Claude Guard" to activate'; sleep 1
/tmp/click in "Claude Guard" -60 -28 > /dev/null; seen=''; for i in $(seq 90); do sleep 1; pgrep -f 'ClaudeGuard --data' > /dev/null && seen=1; [ "$seen" = 1 ] && ! pgrep -f 'onlyvpn.sh guardcheck' > /dev/null && break; done; sleep 2; /tmp/click in "Claude Guard" -70 -28 > /dev/null; sleep 4; for i in $(seq 200); do pgrep -f "onlyvpn.sh update" > /dev/null || break; sleep 1; done; sleep 2; bash /tmp/confirm; /tmp/click in "Claude Guard" -80 -28 > /dev/null
for i in $(seq 90); do sleep 1; runs && break; done; sleep 12; c=$(pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' | head -1); [ -n "$c" ] || no "Claude does not run"; [ "$(r $c)" = no ] && yes "macOS would not open Claude again after a restart" || no "macOS would open Claude again: $(r $c)"
echo "--- the Mac logs out"; osascript -e 'tell application "loginwindow" to «event aevtrlgo»' 2>&1 | head -2; for i in $(seq 40); do sleep 0.5; runs || pgrep -f 'MacOS/ClaudeGuard$' > /dev/null || break; done
runs && no "Claude is still open" || yes "Claude is closed, after $i half seconds"; pgrep -f 'MacOS/ClaudeGuard$' > /dev/null && no "Claude Guard is still open, perhaps with a question" || yes "Claude Guard has gone without a question"; x="$("$G" --running)"; [ -z "$x" ] && yes "nothing of Claude is left" || no "left: $x"; pgrep -x Stays > /dev/null || echo "note  the logout went on"
exit $bad      # Stays keeps running: without it the logout would go on, and end the test Mac before it has told its result
