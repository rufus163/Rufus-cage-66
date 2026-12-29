#!/bin/bash
# After a restart macOS opens again what was open, by itself and so without the wall. Is Claude on that list when it was started by
# Claude Guard, and can it be kept off it? A program that does not want to quit stops the logout, once macOS has made its list
cd "$(dirname "$0")/../.."; A="/Applications/Claude Guard.app/Contents"; G="$A/MacOS/ClaudeGuard"; export ONLYVPN_GUARD="$G"; sw_vers -productVersion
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
list() {  # what macOS has written down to open again
  for f in ~/Library/Preferences/ByHost/com.apple.loginwindow.*.plist ~/Library/Preferences/com.apple.loginwindow.plist; do [ -e "$f" ] && { echo "$(basename "$f" | cut -c1-28), changed $(($(date +%s) - $(stat -f %m "$f"))) seconds ago:"; plutil -p "$f" | grep -vi 'uuid' | cut -c1-160 | head -60; }; done
  echo "other places:"; sudo grep -rlaE 'com\.example\.plain' -i ~/Library/Preferences "$HOME/Library/Application Support" ~/Library/Saved* /Library/Preferences /private/var/db/com.apple.* /private/var/folders/*/*/0/com.apple.l* 2>/dev/null | head; }
key() { echo "$1: $(lsappinfo info -only LSPersistenceSuppressRelaunchAtLogin "$2")"; }
defaults -currentHost write com.apple.loginwindow TALLogoutSavesState -bool true; defaults write com.apple.loginwindow TALLogoutSavesState -bool true
echo "--- before"; list
open /tmp/Stays.app; open /tmp/Plain.app; open /tmp/Never.app; sleep 4; for n in Plain Never; do key $n "$(lsappinfo find bundleid=com.example.$n | grep -oE "ASN:0x[0-9a-f]+-0x[0-9a-f]+" | head -1)"; done
echo "--- Claude, started by Claude Guard"; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm; ("$G" --drive --for=400 > /tmp/d 2>&1 &); for i in $(seq 160); do grep -q ' running ' /tmp/d && break; sleep 0.5; done; sleep 12; tail -2 /tmp/d
p="$(ps -axo pid,comm | awk '/Claude.app\/Contents\/MacOS\/Claude$/{print $1; exit}')"; asn="$(lsappinfo find pid=$p | grep -oE "ASN:0x[0-9a-f]+-0x[0-9a-f]+" | head -1)"; echo "pid $p, $asn"; key Claude $asn
logout() { osascript -e 'tell application "loginwindow" to «event aevtrlgo»' 2>&1 | head -2; sleep "$1"; list; echo "still there: $(pgrep -x Stays >/dev/null && echo Stays) $(pgrep -x Plain >/dev/null && echo Plain) $(pgrep -x Never >/dev/null && echo Never) $(pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' >/dev/null && echo Claude)"; }
cat > /tmp/set.swift <<'S'
import Foundation
// set PID: says so to macOS about another program, without lsappinfo
let ls = dlopen("/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/LaunchServices", RTLD_NOW)!
func f<T>(_ n: String, _ t: T.Type) -> T? { dlsym(ls, n).map { unsafeBitCast($0, to: t) } }
let key = dlsym(ls, "_kLSPersistenceSuppressRelaunchAtLoginKey").map { $0.load(as: CFString.self) }; print("key:", key as Any)
let byPid = f("_LSASNCreateWithPid", (@convention(c) (CFAllocator?, Int32) -> CFTypeRef?).self), set = f("_LSSetApplicationInformationItem", (@convention(c) (Int32, CFTypeRef, CFString, CFTypeRef, UnsafeMutableRawPointer?) -> Int32).self)
guard let key, let set, let asn = byPid?(nil, Int32(CommandLine.arguments[1])!) else { print("not found"); exit(1) }
print("asn", asn, "code", set(-2, asn, key, kCFBooleanTrue, nil))
S
swiftc /tmp/set.swift -o /tmp/set 2>&1 | grep error:
if [ "${1:-}" = before ]; then echo "--- a logout, with nothing set"; else echo "--- set, then a logout"; lsappinfo setinfo $asn LSPersistenceSuppressRelaunchAtLogin=true; echo "code $?"; key Claude $asn; /tmp/set "$p"; key Claude $asn; fi
logout 12; tail -3 /tmp/d; pkill -x Stays; pkill -f 'ClaudeGuard --drive'
