#!/bin/bash
# Does Claude feel the same behind the wall as without it? A small app of the same kind does what a person does all day, once opened
# the normal way and once by the engine in Claude's place, and both are laid side by side. Then the way on which Claude's quick
# dictation goes online, what the real Claude app writes into its log, and what else that way opens. For throwaway Macs only
cd "$(dirname "$0")/../.."; bad=0; no() { echo "FAIL  $*"; bad=1; }; yes() { echo "ok    $*"; }; here="$PWD/claude-guard/test"
A="/Applications/Claude Guard.app/Contents"; export ONLYVPN_GUARD="$A/MacOS/ClaudeGuard"; W="$A/Resources/onlyvpn.sh"; T=/Applications/Feel.app; C=~/.config/onlyvpn
shot() { screencapture -x /tmp/s.png; sips -Z 1400 -s format jpeg -s formatOptions 60 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $1 $(base64 -i /tmp/s.jpg | tr -d '\n')"; }
# The engine, which takes another app for Claude
as() { sed "s/  claude) find_app Claude ;;/  claude) find_app \"$1\" ;;/; s/ elif \[ -d \"\$APP\/Contents\/Frameworks\/Electron Framework.framework\" \]; then/ elif true; then/; s/  elif \[ -d \"\$APP\/Contents\/Frameworks\/Electron Framework.framework\" \]; then/  elif true; then/; s/-ge 15 \]/-ge 0 ]/" "$W" > /tmp/as.sh; grep -q "find_app \"$1\" ;;" /tmp/as.sh && grep -q 'elif true' /tmp/as.sh || no "the engine could not be told to take $1 for Claude"; }
sudo pkill -f test/tunnel.py; sleep 1; sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 2; bash /tmp/confirm; rm -f $C/stop $C/protect

echo "=== the app"
mkdir -p /tmp/el && cd /tmp/el && npm init -y > /dev/null && npm i --silent electron@45.8.2 > /tmp/npm 2>&1 || tail -3 /tmp/npm; node node_modules/electron/install.js 2>&1 | tail -1; cd - > /dev/null
rm -rf $T; ditto /tmp/el/node_modules/electron/dist/Electron.app $T; rm -f $T/Contents/Resources/default_app.asar; ditto "$here/feel" $T/Contents/Resources/app; P=$T/Contents/Info.plist
set_() { /usr/libexec/PlistBuddy -c "Set :$1 $2" $P 2>/dev/null || /usr/libexec/PlistBuddy -c "Add :$1 string $2" $P; }; set_ CFBundleIdentifier local.claudeguard.feel; set_ CFBundleName Feel; set_ CFBundleDisplayName Feel; set_ NSMicrophoneUsageDescription test; set_ NSCameraUsageDescription test
/usr/libexec/PlistBuddy -c 'Add :CFBundleURLTypes array' -c 'Add :CFBundleURLTypes:0 dict' -c 'Add :CFBundleURLTypes:0:CFBundleURLName string Feel' -c 'Add :CFBundleURLTypes:0:CFBundleURLSchemes array' -c 'Add :CFBundleURLTypes:0:CFBundleURLSchemes:0 string feel' $P
codesign --force --deep --sign - $T 2>&1 | tail -1; /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f $T
[ -d /Volumes/Extern ] || { hdiutil create -quiet -size 60m -fs APFS -volname Extern /tmp/extern.dmg && hdiutil attach -quiet /tmp/extern.dmg; }; mkdir -p /Volumes/Extern/work
# What a person allows once, when macOS asks. It counts for the app, however it was started
now=$(date +%s); for db in "$HOME/Library/Application Support/com.apple.TCC/TCC.db" "/Library/Application Support/com.apple.TCC/TCC.db"; do for s in SystemPolicyDocumentsFolder SystemPolicyDesktopFolder SystemPolicyDownloadsFolder SystemPolicyRemovableVolumes SystemPolicyAppData Microphone Camera ScreenCapture FileProviderDomain Ubiquity; do
  $([ "${db#/Lib}" = "$db" ] || echo sudo) sqlite3 "$db" "INSERT OR REPLACE INTO access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier, flags, last_modified) VALUES ('kTCCService$s', 'local.claudeguard.feel', 0, 2, 3, 1, 'UNUSED', 0, $now);" 2>&1 | head -1; done; done | sort | uniq -c

# What a person does outside of the app, when it asks for that
person() {
  local out="$1" last=0 id what rest a
  while [ ! -e "$out.over" ]; do [ -s "$out.ask" ] && read -r id what rest < "$out.ask" || { sleep 0.1; continue; }; [ "${id:-0}" != "$last" ] || { sleep 0.1; continue; }; last="$id"; a=done
    case "$what" in
      folder) osascript -e 'tell application "System Events" to keystroke "g" using {command down, shift down}' 2>&1; sleep 1.2; osascript -e "tell application \"System Events\" to keystroke \"$rest\"" 2>&1; sleep 1; shot "${out##*.}folder"; osascript -e 'tell application "System Events" to key code 36' 2>&1; sleep 1.2; osascript -e 'tell application "System Events" to key code 36' 2>&1 ;;
      return) osascript -e 'tell application "System Events" to key code 36' 2>&1 ;;
      browser) sleep 3; a="$(pgrep -fl 'Safari.app/Contents/MacOS|Google Chrome.app/Contents/MacOS/Google Chrome$|firefox' | head -1 | sed 's/.*MacOS.//')"; a="${a:+a browser is open}" ;;
      textedit) sleep 2; a="$(pgrep -x TextEdit > /dev/null && echo 'in its app' || echo 'no app')" ;;
      finder) sleep 2; a="$(osascript -e 'tell application "Finder" to get name of (item 1 of (get selection as list))' 2>&1 | tail -1)" ;;
      trash) a="$(osascript -e 'tell application "Finder" to exists item "to throw away.txt" of trash' 2>&1 | tail -1)"; [ "$a" = true ] && a='in the trash' ;;
      link) open 'feel://signed-in' ;;
      icon) open -a $T; sleep 1; a="$(pgrep -f "^$T/Contents/MacOS/" | wc -l | tr -d ' ')" ;;
      dark|light) osascript -e "tell application \"System Events\" to tell appearance preferences to set dark mode to $([ "$what" = dark ] && echo true || echo false)" 2>&1; sleep 1; [ "$what" != dark ] || shot "${out##*.}dark" ;;
      awake) a="$(pmset -g assertions | grep -cE 'pid [0-9]+\((Feel|Electron)\)' | sed 's/^0$/no word of it/; s/^[0-9]*$/macOS stays awake for it/')" ;;
      caffeinate) a="$(pmset -g assertions | grep -q 'caffeinate' && echo 'macOS stays awake for it' || echo 'no word of it')" ;;
      shortcut) osascript -e 'tell application "Finder" to activate' 2>&1; sleep 0.7; osascript -e 'tell application "System Events" to keystroke "k" using {command down, option down, shift down}' 2>&1 ;;
      paste) a="$(pbpaste)" ;;
      victim) /bin/sleep 555 > /dev/null 2>&1 & a=$!; disown ;;
    esac > "$out.done" 2>&1; grep '^PICTURE' "$out.done"; grep -v '^PICTURE' "$out.done" | grep . | head -2; echo "$a" > "$out.answer.$id.new"; mv "$out.answer.$id.new" "$out.answer.$id"
  done
}
clean() { osascript -e 'tell application "TextEdit" to quit saving no' > /dev/null 2>&1; pkill -x Safari; pkill -x 'Google Chrome'; osascript -e 'tell application "Finder" to empty trash' > /dev/null 2>&1; pkill -f UserNotificationCenter; }
go() { rm -f /tmp/feel.$1*; person /tmp/feel.$1 & local me=$! i; shift; "$@" > /tmp/feel.said 2>&1 & for i in $(seq 900); do grep -q '"step":"end"' $out 2>/dev/null && break; sleep 0.5; done; sleep 2; touch $out.over; wait $me; }
clean; echo "=== opened the normal way"; out=/tmp/feel.plain; ( for i in $(seq 100); do sleep 1; [ ! -e $out.over ] || exit; [ -s $out ] || [ $i != 40 ] || shot stuck; done ) & go plain open -n -W -a $T --args --out=$out; pkill -f "^$T/Contents/MacOS/"
clean; sleep 2; echo "=== behind the wall, in Claude's place"; as Feel; bash /tmp/confirm; out=/tmp/feel.wall; go wall bash /tmp/as.sh claude --out=$out; cat /tmp/feel.said; tail -5 ~/Library/Logs/onlyvpn.log | cut -c1-300
echo "--- how long opening takes, twice each"; opening() { rm -f /tmp/feel.o; "$@" > /dev/null 2>&1 & local me=$! i; for i in $(seq 120); do grep -q '"end"' /tmp/feel.o 2>/dev/null && break; sleep 0.5; done; head -1 /tmp/feel.o; wait $me; sleep 1; }
for i in 1 2; do echo "plain $(opening open -n -W -a $T --args --out=/tmp/feel.o --only=)"; echo "wall  $(opening bash /tmp/as.sh claude --out=/tmp/feel.o --only=)"; done
echo "--- it starts itself anew, as Claude does after some changes in its settings"; (bash /tmp/as.sh claude --out=/tmp/feel.again --again > /tmp/again.said 2>&1; echo "engine ended $?" >> /tmp/again.said) &
for i in $(seq 160); do grep -q '"second"' /tmp/feel.again 2>/dev/null && break; sleep 0.25; done; sleep 1; cat /tmp/feel.again; new="$(sed -nE 's/.*"second","said":"([0-9]+) .*/\1/p' /tmp/feel.again)"
grep -q '"second","said":"[0-9]* 200"' /tmp/feel.again && yes "the new one goes online through the gate" || no "the new one is not online"
[ "$(cut -f1 $C/state)" = running ] && ! grep -q 'engine ended' /tmp/again.said && yes "the watch goes on" || no "the watch has ended ($(cat $C/state))"
sudo pkill -f test/tunnel.py; for i in $(seq 40); do case "$(ps -o stat= -p "${new:-0}")" in T*) break ;; esac; sleep 0.1; done; case "$(ps -o stat= -p "${new:-0}")" in T*) yes "without the VPN, the new one is frozen as well" ;; *) no "the new one is not frozen: $(cat $C/state)" ;; esac
sudo python3 claude-guard/test/tunnel.py > /tmp/tun 2>&1 & sleep 4; echo stop > $C/stop; for i in $(seq 60); do grep -q 'engine ended' /tmp/again.said && break; sleep 0.25; done; pgrep -fl "^$T/" && no "something of it is left" || yes "Stop has ended the new one"; bash /tmp/confirm
echo "--- starting with the Mac: which part of macOS it goes through"; launchctl print system 2>/dev/null | grep -oE 'com\.apple\.[A-Za-z.]*(smd|backgroundtask|servicemanagement)[A-Za-z.]*' | sort -u | paste -sd' ' -; launchctl print "gui/$(id -u)" 2>/dev/null | grep -oE 'com\.apple\.[A-Za-z.]*(smd|backgroundtask|sharedfilelist|loginitem)[A-Za-z.]*' | sort -u | paste -sd' ' -
for n in com.apple.xpc.smd com.apple.backgroundtaskmanagement com.apple.coreservices.sharedfilelistd none; do NAME=$n perl -pe 'if (/xpc\.smd"\) \(global-name-prefix/) { $_ = "(deny mach-lookup (global-name-prefix \"$ENV{NAME}\"))\n" }' /tmp/as.sh > /tmp/as1.sh; opening bash /tmp/as1.sh claude --out=/tmp/feel.o --only='start with the Mac' > /dev/null; echo "closing only $n: $(sed -n 2p /tmp/feel.o)"; done
python3 - <<'P'
import json, sys
def read(p):
    r = {}
    try:
        for l in open(p): d = json.loads(l); r[d['step']] = d
    except OSError: pass
    return r
a, b = read('/tmp/feel.plain'), read('/tmp/feel.wall')
print('=== side by side')
for s in list(a) + [x for x in b if x not in a]:
    if s == 'end': continue
    x, y = a.get(s, {}), b.get(s, {}); same = x.get('said') == y.get('said'); t = ' '.join('%5s' % (d.get('ms') if d.get('ms') is not None else '') for d in (x, y))
    print('%s %-44s %s  %s' % ('same  ' if same else 'DIFFERS', s, t, (y.get('said') or '-')[:110] if same else 'without: %s | with: %s' % ((x.get('said') or '-')[:110], (y.get('said') or '-')[:150])))
print('%d steps, %d the same' % (len(a), sum(a[s].get('said') == b.get(s, {}).get('said') for s in a)))
P
grep -q '"step":"end"' /tmp/feel.wall && yes "went through all of it behind the wall" || no "it did not get to the end behind the wall"; for x in 'start with the Mac (has to stay off)","said":"off"' 'another device at home (has to stay closed)","said":"not reached"'; do grep -qF "$x" /tmp/feel.wall && yes "${x%%\"*}" || no "${x%%\"*}"; done
echo "--- refused to it"; log show --last 240s --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(Electron|Feel)[^)]*\([0-9]+\) deny.*' | sed -E 's/\([0-9]+\)//g' | sort | uniq -c | sort -rn | head -40 | cut -c1-190

echo "=== the way of Apple's functions, which Claude's quick dictation takes"
mkdir -p /Applications/Voice.app/Contents/MacOS; xcrun swiftc "$here/voice.swift" -o /Applications/Voice.app/Contents/MacOS/Voice 2>&1 | grep error; printf '<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleExecutable</key><string>Voice</string><key>CFBundleIdentifier</key><string>local.claudeguard.voice</string><key>CFBundlePackageType</key><string>APPL</string><key>LSUIElement</key><true/></dict></plist>' > /Applications/Voice.app/Contents/Info.plist; codesign --force --sign - /Applications/Voice.app 2>/dev/null
echo "without the wall:"; HTTPS_PROXY=http://127.0.0.1:1082 /Applications/Voice.app/Contents/MacOS/Voice | tee /tmp/v0; as Voice; bash /tmp/confirm; bash /tmp/as.sh claude > /tmp/v.said 2>&1; echo "in Claude's place:"; grep -E '^(voice|around|knows)' ~/Library/Logs/onlyvpn.log | tee /tmp/v1 || { cat /tmp/v.said; tail -5 ~/Library/Logs/onlyvpn.log; }
[ "$(grep -c '^voice.*works' /tmp/v1)" = 2 ] && yes "it goes online through the gate, also with the kind of connection that dictation has" || no "dictation cannot go online"; grep -q '^around' /tmp/v1 && ! grep '^around.*gets out' /tmp/v1 && yes "and nothing gets around the VPN that way" || no "something gets around the VPN"
echo "--- all that Claude Check tries, in Claude's place"; as "Claude Check"; bash /tmp/confirm; bash /tmp/as.sh claude --ways > /tmp/v.said 2>&1; grep -E '^(OPEN|mine)' ~/Library/Logs/onlyvpn.log | sort; echo "closed: $(grep -c '^closed' ~/Library/Logs/onlyvpn.log)"

echo "=== the real Claude app: what its log complains about, without the wall and behind it"
L=~/Library/Logs/Claude; words() { cat $L/main*.log 2>/dev/null | grep -iE 'offline|error|warn|fail|not permitted|EPERM|denied|refused' | sed -E 's/^[0-9: .,-]+//; s/[0-9a-f]{8}-[0-9a-f-]{27}/ID/g; s/[0-9]+/N/g' | cut -c1-230 | sort | uniq -c | sort -rn; }
rm -rf $L; open -a Claude; sleep 40; shot claudewithout; words > /tmp/l0; pkill -x Claude; sleep 4; rm -rf $L; bash /tmp/confirm; (bash "$W" claude > /tmp/c.said 2>&1 &); for i in $(seq 60); do pgrep -f '^/Applications/Claude.app/Contents/MacOS/Claude' > /dev/null && break; sleep 0.5; done; sleep 40; shot claudewith; words > /tmp/l1; ls $L
echo "only without the wall:"; grep -vxF -f <(sed -E 's/^ *[0-9]+ //' /tmp/l1) <(sed -E 's/^ *[0-9]+ //' /tmp/l0) | head -15; echo "only behind it:"; grep -vxF -f <(sed -E 's/^ *[0-9]+ //' /tmp/l0) <(sed -E 's/^ *[0-9]+ //' /tmp/l1) | head -40; echo "in both: $(grep -xcF -f <(sed -E 's/^ *[0-9]+ //' /tmp/l0) <(sed -E 's/^ *[0-9]+ //' /tmp/l1))"
echo stop > $C/stop; for i in $(seq 60); do pgrep -f '^/Applications/Claude.app/Contents/' > /dev/null || break; sleep 0.5; done; exit $bad
