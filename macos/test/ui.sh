#!/bin/bash
# Clicks through both apps on a real Mac against test/fake-cage, and takes a picture at every step.   ui.sh APPS PICTURES
set -uo pipefail
cd "$(dirname "$0")/.."; apps="$1"; out="$2"; export FAKE=/tmp/fake-cage; D=$FAKE; mkdir -p "$out" "$D"; bad=0
python3 - <<'E' &
import http.server, os
class H(http.server.SimpleHTTPRequestHandler):
    def do_GET(s):
        if s.path.startswith("/sent"): open("/tmp/fake-cage/sent","a").write(s.path[6:]+"\n"); s.send_response(204); s.end_headers(); return
        s.path="/test/page.html"; super().do_GET()
    def log_message(s,*a): pass
http.server.ThreadingHTTPServer(("127.0.0.1",3900),H).serve_forever()
E
web=$!
shot() { sleep "${2:-0.8}"; screencapture -x "$out/$1.png"; }
ok() { if eval "$2"; then echo "PASS  $1"; else echo "FAIL  $1"; bad=1; fi; }
ui() { osascript -e "tell application \"System Events\" to tell process \"$P\"
$1
end tell" 2>&1; }
until_() { local i; for i in $(seq 40); do eval "$1" >/dev/null 2>&1 && return 0; sleep 0.25; done; return 1; }
all() { ui 'get entire contents of window 1' ; }
says() { until_ "ui 'get value of every static text of entire contents of window 1' | grep -q \"$1\"" ; }
press() { ui "click (first button of (entire contents of window 1 whose class is button) whose name contains \"$1\")"; }
menu() { ui "click menu item \"$2\" of menu 1 of menu bar item \"$1\" of menu bar 1"; }
