#!/bin/bash
# Clicks through both apps on a real Mac against test/fake-cage, with a picture at every step.   ui.sh APPS PICTURES
set -uo pipefail
cd "$(dirname "$0")/.."; apps="$1"; out="$2"; export FAKE=/tmp/fake-cage; D=$FAKE; mkdir -p "$out" "$D/shared/Downloads"; bad=0; P=ClaudeCageNative
python3 -c '
import http.server
page = open("test/page.html", "rb").read()
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(s):
        if s.path.startswith("/sent"): open("/tmp/fake-cage/sent", "a").write(s.path[6:] + "\n"); s.send_response(204); s.end_headers(); return
        s.send_response(200); s.send_header("Content-Type", "text/html"); s.end_headers(); s.wfile.write(page)
    def log_message(s, *a): pass
http.server.ThreadingHTTPServer(("127.0.0.1", 3900), H).serve_forever()' & web=$!
shot() { sleep "${2:-0.7}"; screencapture -x "$out/$1.png"; }
ok() { if eval "$2" >/dev/null 2>&1; then echo "PASS  $1"; else echo "FAIL  $1"; bad=1; fi; }
soon() { local i; for i in $(seq "${T:-40}"); do eval "$1" >/dev/null 2>&1 && return 0; sleep 0.25; done; return 1; }       # up to ten seconds
ui() { osascript -e "tell application \"System Events\" to tell process \"$P\"
$1
end tell" 2>&1; }
at() { [ "$P" = ClaudeCageNative ] && echo "splitter group 1 of window 1" || echo "window 1"; }
press() { ui "click (first button of ${2:-$(at)} whose name contains \"$1\")" | grep -v "^button" || true; }
menu() { ui "click menu item \"$2\" of menu 1 of menu bar item \"$1\" of menu bar 1" | grep -v "^menu item" || true; }
side() { ui "set r to first row of table 1 of scroll area 1 of splitter group 1 of window 1 whose name of static text 1 of UI element 1 is \"$1\"
select r" | grep -i error || true; }
key() { ui "keystroke \"$1\" using {$2}" | grep -i error || true; }
shown() { ui "get name of every static text of $(at)" | grep -q "$1"; }
from() { printf '%s\n' "$1" >> $D/say; }
heard() { grep -q -- "$1" $D/heard; }
sheet() { ui 'exists sheet 1 of window 1' | grep -q true; }
goto() { sleep 0.6; key g "command down, shift down"; sleep 0.9; ui "keystroke \"$1\"" >/dev/null; sleep 0.6; ui 'key code 36' >/dev/null; sleep 0.9; }

native() {
echo ask > $D/gate; rm -f ~/Downloads/report*.pdf ~/Downloads/from-chrome.zip
mine=~/work-folder; mkdir -p $mine/src; echo 'print("one")' > $mine/src/main.py; echo 'SECRET=1' > $mine/.env; echo "# notes, in $HOME/x" > $mine/README.md; git -C $mine init -q
open "$apps/Claude Cage Native.app"
ok "asks whether this is your VPN" 'soon "shown \"Is this your VPN\""'; shot 01-ask
press "Yes, That Is My VPN"; ok "ready after a yes" 'soon "shown \"Claude Cage is ready\""'; shot 02-ready; ok "the yes was saved" "grep -q '^vpn yes AS20473 US' $D/calls"
press "Show all"; osascript -e 'tell application "System Events" to tell appearance preferences to set dark mode to true'; shot 03-dark 1.2; osascript -e 'tell application "System Events" to tell appearance preferences to set dark mode to false'
ok "Claude is not started by itself" '! heard open'
press "Claude"; ok "the tile opens Claude" 'soon "heard open.*claude"'; shot 04-claude 1.5
from '{"dialog":1,"kind":"open","title":"Open","folder":false,"many":true,"kinds":[{"name":"Images","match":["*.[jJ][pP][gG]","image/png"]}],"names":[],"at":""}'
ok "a file dialog is the Mac's own" 'soon sheet'; shot 05-dialog; cp test/photo.jpg /tmp/holiday.jpg; goto /tmp/holiday.jpg; press Open "sheet 1 of window 1"
ok "the file goes in as a copy" 'soon "heard \"holiday.jpg\""'; f="$(find $D/shared/Uploads -name holiday.jpg | head -1)"
ok "without the place it was taken" 'python3 -c "import sys; b = open(sys.argv[1], \"rb\").read(); sys.exit(b\"\\x88\\x25\\x00\\x04\" in b or b\"\\x25\\x88\\x04\\x00\" in b or len(b) < 1000)" "$f"'
from '{"dialog":2,"kind":"open","title":"Open","folder":true,"many":false,"kinds":[],"names":[],"at":""}'; soon sheet; goto $mine; press Choose "sheet 1 of window 1"
ok "a folder is asked about first" 'soon "ui \"get value of every static text of sheet 1 of window 1\" | grep -q \"Let Claude work\""'; shot 06-connect; press Connect "sheet 1 of window 1"
ok "Claude gets its own copy of the folder" 'soon "heard Projects..work-folder"'; c=$D/shared/Projects/work-folder
ok "but no passwords, and no .git" "[ -f $c/src/main.py ] && [ ! -e $c/.env ] && [ ! -e $c/.git ]"
echo 'print("two")' > $c/src/main.py; echo new > $c/added.txt; mkdir -p $c/.vscode; echo '{}' > $c/.vscode/tasks.json
ok "what Claude changes arrives in yours" "soon 'grep -q two $mine/src/main.py && [ -f $mine/added.txt ]'"; ok "but nothing that runs by itself" "[ ! -e $mine/.vscode/tasks.json ]"
side work-folder; shot 07-folder 1.5; ok "says which file names you" 'soon "shown \"Your account name is written in README.md\""'; ui 'click radio button 2 of radio group 1 of splitter group 1 of window 1' | grep -i error; shot 08-kept; ui 'click radio button 1 of radio group 1 of splitter group 1 of window 1' | grep -i error
ui 'set b to every button of UI element 1 of (first row of table 1 of scroll area 2 of splitter group 1 of window 1 whose name of static text 1 of UI element 1 contains "main.py")
click item 1 of b' | grep -i error; ok "undo" "soon 'grep -q one $mine/src/main.py && grep -q one $c/src/main.py'"
side Claude; sleep 0.5; from '{"dialog":3,"kind":"save","title":"Save","folder":false,"many":false,"kinds":[],"names":["report.pdf"],"at":""}'; soon sheet; shot 09-save; press Save "sheet 1 of window 1"; soon "heard report.pdf"
r="$(grep -o '/workspace[^"]*report.pdf' $D/heard | sed 's/\\//g' | tail -1)"; mkdir -p "$(dirname "$D/shared/${r#/workspace/}")"; echo pdf > "$D/shared/${r#/workspace/}"
ok "saving puts it where you said" "soon '[ -f ~/Downloads/report.pdf ]'"; ok "marked as downloaded" "xattr -p com.apple.quarantine ~/Downloads/report.pdf | tee /dev/stderr | grep -q 'Claude.*Cage'"; xattr -p com.apple.quarantine ~/Downloads/report.pdf
echo zip > $D/shared/Downloads/from-chrome.zip.crdownload; sleep 0.5; mv $D/shared/Downloads/from-chrome.zip.crdownload $D/shared/Downloads/from-chrome.zip; ok "a download lands in your Downloads" "soon '[ -f ~/Downloads/from-chrome.zip ]'"
: > $D/sent; osascript -e 'set the clipboard to (POSIX file "/tmp/holiday.jpg")'; key v "command down"; ok "Cmd-V with a file from Finder" 'soon "heard paste && grep -q 65507 $D/sent"'
osascript -e 'set the clipboard to "plain"'
echo "closed offline||||" > $D/state; ok "covered at once when the VPN goes" 'soon "shown Paused"'; shot 10-paused 0.3; echo "open|203.0.113.7|AS20473 US|" > $D/state; ok "goes on by itself" 'soon "! shown Paused"'; shot 11-back 0.5
echo leak > $D/gate; echo "closed changed||||" > $D/state; ok "another place: checked again, and locked" 'soon "shown Locked"'; shot 12-locked; echo open > $D/gate; press "Check Again"; soon "! shown Locked && ! shown Checking"; shot 13-again 1
from '{"notify":5,"app":"Claude","title":"Claude is done","text":"The report is ready."}'; sleep 0.5
inside() { printf '%s\n' "$1" >> $D/linux; }; answered() { grep -q -- "$1" $D/linux.out; }
menu File "Claude Works in All My Files"; soon sheet; shot 14-all; press "Let Claude" "sheet 1 of window 1"; ok "all your files, once you say so" 'soon "pgrep -x cage-files" && grep -q "^mac on" $D/calls'; sleep 1; side "My Mac"
ok "a page for your files" 'soon "shown \"Claude works in your real files\""'; shot 14-mymac; inside $'write\twork-folder/src/main.py\tprint("direct")'; ok "Claude writes straight into them" "soon 'grep -q direct $mine/src/main.py'"; ok "and it is on the page" 'soon "ui \"get name of static text of every UI element of every row of table 1 of scroll area 2 of splitter group 1 of window 1\" | grep -q main.py"'; shot 14-changed 1
side Claude; sleep 0.8; inside $'read\twork-folder/.env'; ok "a file with passwords is kept back" 'soon "answered refused.13"'; ok "and you are told" 'soon "shown \"was kept from Claude\""'; shot 14-kept 0.2; press Decide "splitter group 1 of window 1"; ok "on the page for it" 'soon "shown \"My Mac\""'; shot 14-decide
from '{"dialog":4,"kind":"open","title":"Open","folder":true,"many":false,"kinds":[],"names":[],"at":""}'; sleep 1; ok "no dialog while you look at something else" '! sheet'; side Claude; sleep 0.8
from '{"dialog":5,"kind":"open","title":"Open","folder":true,"many":false,"kinds":[],"names":[],"at":""}'; soon sheet; goto $mine; press Choose "sheet 1 of window 1"; ok "a folder is used where it is, without a question" 'soon "heard \"home..me..work-folder\""'
from '{"dialog":6,"kind":"save","title":"Save","folder":false,"many":false,"kinds":[],"names":["report.pdf"],"at":""}'; ok "a download goes to Downloads without asking, beside the older one" 'soon "heard \"home..me..Downloads..report (1).pdf\"" && ! sheet'
inside $'write\tDownloads/report (1).pdf\t%PDF'; ok "and is there" "soon '[ -s ~/Downloads/report\ \(1\).pdf ]'"; ok "and the window says so" 'soon "shown \"is in your Downloads folder\""'; shot 14-saved 0.2; ok "marked as downloaded too" "xattr -p com.apple.quarantine ~/Downloads/report\ \(1\).pdf | grep -q Cage"
menu File "Ask Where to Save"; from '{"dialog":7,"kind":"save","title":"Save","folder":false,"many":false,"kinds":[],"names":["other.pdf"],"at":""}'; ok "or asks, if you like that better" 'soon sheet'; press Cancel "sheet 1 of window 1"; menu File "Ask Where to Save"
mkdir -p /tmp/up/claude-cage-9.9/app; echo 'echo "$CAGE_APP_PID" > /tmp/fake-cage/installed; echo Installing the new one' > /tmp/up/claude-cage-9.9/install.sh; touch /tmp/up/claude-cage-9.9/claudecage; sed 's/<string>1\.[0-9.]*</<string>9.9</' app/Info.plist > /tmp/up/claude-cage-9.9/app/Info.plist; (cd /tmp/up && ditto -ck --keepParent claude-cage-9.9 claude-cage-9.9.zip)
was=$(pgrep -x ClaudeCageNative); (menu "Claude Cage Native" "Install Update…" &) ; sleep 1.5; goto /tmp/up/claude-cage-9.9.zip; shot 14-update-file 0.2; ui 'click (first button of window 1 whose name is "Install")' | grep -i error; sleep 1; shot 15-update; ui 'click (first button of window 1 whose name is "Install")' | grep -i error
ok "an update runs its installer" "soon '[ \"\$(cat $D/installed)\" = \"$was\" ]'"; ok "and the app opens itself again" "T=60 soon 'n=\$(pgrep -x ClaudeCageNative) && [ \$n != $was ]'"; soon "shown \"Claude Cage is ready\""; shot 16-reopened
mkdir -p /tmp/code; echo 'sleep 60; true' > /tmp/code/claudecage; bash /tmp/code/claudecage -p default claude & code=$!
(key q "command down" &); ok "asks first when Claude Code is at work" 'soon "ui \"get value of every static text of window 1\" | grep -q \"still running in Terminal\""'; shot 17-quit 0.2; ui 'click (first button of window 1 whose name is "Cancel")' | grep -i error; kill $code; pkill -f "sleep 60"; pgrep -x ClaudeCageNative >/dev/null || echo "FAIL  Cancel"
key q "command down"; ok "quitting ends it" 'soon "! pgrep -x ClaudeCageNative"'; ok "and stops the cage" "tail -2 $D/calls | grep -q '^stop'"; ok "and leaves nothing running" 'soon "! pgrep -x cage-files && ! pgrep -f cage-sync && ! pgrep -f \"bash.*fake-cage\""'
}
desktop() {
P=ClaudeCage; echo open > $D/gate; : > $D/heard; open "$apps/Claude Cage.app"; ok "Claude Cage: ready page" 'soon "shown \"Claude Cage is ready\""'; shot 20-desktop-ready
ok "your files are brought in here too" 'soon "pgrep -x cage-files"'; ok "and folders are looked after" 'soon "pgrep -f \"cage-sync.*serve\""'
press "Open Desktop"; shot 21-desktop 1.5; menu Desktop "Safety Page"; ok "back to the page" 'soon "shown \"Claude Cage is ready\""'; echo own > $D/gate; menu Desktop "Check Again"; ok "locked again" 'soon "shown Locked"'; shot 22-desktop-locked
press "But That Is My VPN"; ok "a wrong no can be put right" 'soon "shown \"Claude Cage is ready\""'
open "$apps/Claude Cage Native.app"; soon "shown \"Open in Claude Cage Native\""; P=ClaudeCageNative; ok "one app at a time: Native has it now" 'soon "shown \"Claude Cage is ready\""'; press Claude; sleep 1; P=ClaudeCage; ok "the desktop steps aside" 'soon "shown \"Open in Claude Cage Native\""'; shot 23-both
press "Show It Here"; ok "and takes it back" 'soon "shown \"Claude Cage is ready\""'; P=ClaudeCageNative; ok "then Native steps aside" 'soon "shown \"Open in Claude Cage\""'; osascript -e 'tell application "System Events" to set frontmost of process "ClaudeCageNative" to true'
n=$(grep -c '^stop' $D/calls); key q "command down"; ok "Native quits" 'soon "! pgrep -x ClaudeCageNative"'; ok "without stopping the cage under the other" "[ $n = \$(grep -c '^stop' $D/calls) ]"; P=ClaudeCage; osascript -e 'tell application "System Events" to set frontmost of process "ClaudeCage" to true'
n=$(grep -c '^stop' $D/calls); key q "command down"; ok "quitting" 'soon "! pgrep -x ClaudeCage"'; ok "leaves the desktop running" "[ $n = \$(grep -c '^stop' $D/calls) ]"
}
native; desktop; kill $web; echo; echo "--- what the app said to the cage"; cut -c1-200 $D/heard; echo "--- commands"; uniq -c $D/calls; ls ~/Library/Logs/DiagnosticReports 2>/dev/null | grep -i claude && { bad=1; cat ~/Library/Logs/DiagnosticReports/ClaudeCage* | head -c 6000; }
exit $bad
