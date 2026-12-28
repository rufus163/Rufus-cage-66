#!/bin/bash
# Experiment on a test Mac for the less strict wall: what can macOS's sandbox tell apart?
export LC_ALL=C; cd "$(dirname "$0")/../.."; say() { printf '\n=== %s\n' "$*"; }
en=$(route -n get default | awk '/interface:/{print $2}'); me=$(ipconfig getifaddr $en); sw_vers -productVersion
B='(version 1)(allow default)(deny network*)(allow network-bind (local unix-socket (subpath "/")))(allow network-inbound (local unix-socket (subpath "/")))(allow network-outbound (remote unix-socket (subpath "/")))(allow network-outbound (remote ip "localhost:1082"))'
curl -s -o /tmp/claude https://downloads.claude.ai/claude-code-releases/2.1.358/darwin-arm64/claude && chmod +x /tmp/claude & CC=$!
(curl -LsSf https://github.com/astral-sh/uv/releases/latest/download/uv-aarch64-apple-darwin.tar.gz | tar xz -C /tmp) & UV=$!

say "servers: started here, tried from this Mac and by a neighbour"
port=8200
server() { local where; for where in 127.0.0.1 0.0.0.0 ::; do port=$((port+1)); sandbox-exec -p "$2" /usr/bin/python3 -m http.server $port --bind $where > /tmp/s.log 2>&1 & local p=$!; for i in $(seq 30); do nc -z 127.0.0.1 $port 2>/dev/null && break; kill -0 $p 2>/dev/null || break; sleep 0.1; done
  printf '%-46s %-10s here: %-4s neighbour: %-20s %s\n' "$1" "$where" "$(curl -s -m 3 -o /dev/null -w '%{http_code}' http://127.0.0.1:$port/)" "$(sudo python3 claude-guard/test/outsider.py $port 2>&1 | tail -1)" "$(grep -m1 -E 'Error' /tmp/s.log | cut -c1-80)"; kill $p 2>/dev/null; wait $p 2>/dev/null; done; }
L='(local tcp "localhost:*")'; R='(remote tcp "localhost:*")'
server "no rule" '(version 1)(allow default)'
server "bind + inbound, local" "$B(allow network-bind $L)(allow network-inbound $L)"
server "the same, others refused" "$B(allow network-bind $L)(allow network-inbound $L)(deny network-inbound (remote tcp \"*:*\"))(allow network-inbound $R)"
server "bind local, inbound remote" "$B(allow network-bind $L)(allow network-inbound $R)"
server "bind local, inbound remote ip" "$B(allow network-bind $L)(allow network-inbound (remote ip \"localhost:*\"))"
server "inbound: both" "$B(allow network-bind $L)(allow network-inbound (require-all $L $R))"

say "connections to this Mac"
python3 -m http.server 8300 --bind :: >/dev/null 2>&1 & W=$!; sleep 1
for a in 127.0.0.1 ::1 $me 2001:db8:77:88::1234 10.99.0.1; do for r in ip tcp; do sandbox-exec -p "$B(allow network-outbound (remote $r \"localhost:*\"))" nc -z -G 2 $a 8300 2>/dev/null && echo "$r localhost:* reaches $a" || echo "$r localhost:* refuses $a"; done; done; kill $W

say "opening things"
cat > /tmp/o.m <<'C'
#import <AppKit/AppKit.h>
int main(int c, char **v) { @autoreleasepool { NSError *e = nil; __block NSError *x = nil; __block int done = 0; NSWorkspaceOpenConfiguration *k = [NSWorkspaceOpenConfiguration configuration]; k.activates = NO;
  [[NSWorkspace sharedWorkspace] openURL:[NSURL fileURLWithPath:@(v[1])] configuration:k completionHandler:^(NSRunningApplication *a, NSError *y) { x = y; done = 1; }];
  for (int i = 0; i < 60 && !done; i++) [[NSRunLoop currentRunLoop] runUntilDate:[NSDate dateWithTimeIntervalSinceNow:0.1]]; printf("%s", !done ? "no answer" : x ? "refused" : "opened"); } }
C
clang -w -fobjc-arc -framework AppKit /tmp/o.m -o /tmp/plain; cp /tmp/plain /tmp/titled
printf '<?xml version="1.0" encoding="UTF-8"?><!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd"><plist version="1.0"><dict><key>com.apple.security.cs.allow-jit</key><true/></dict></plist>' > /tmp/t.ent; codesign -f -s - --entitlements /tmp/t.ent /tmp/titled 2>/dev/null; echo hi > /tmp/note.txt
codesign -d --entitlements - --xml /Applications/Claude.app 2>/dev/null | plutil -convert json -o - - 2>/dev/null | cut -c1-900; echo
for r in '' '(deny lsopen)' '(deny lsopen)(allow lsopen (require-entitlement "com.apple.security.cs.allow-jit"))' '(deny lsopen)(allow lsopen (signing-identifier "plain"))' '(deny lsopen)(allow lsopen (process-attribute is-platform-binary))' '(deny lsopen)(allow lsopen (process-path "/private/tmp/titled"))'; do
  printf '%-110s plain: %-10s titled: %-10s open: %s\n' "$r" "$(sandbox-exec -p "(version 1)(allow default)$r" /tmp/plain /tmp/note.txt 2>&1 | tail -1 | cut -c1-60)" "$(sandbox-exec -p "(version 1)(allow default)$r" /tmp/titled /tmp/note.txt 2>&1 | tail -1 | cut -c1-60)" "$(sandbox-exec -p "(version 1)(allow default)$r" /usr/bin/open -g /tmp/note.txt >/dev/null 2>&1 && echo opened || echo refused)"; done
say "names"; for n in hid-control device-microphone device-screen-capture "file-ioctl" appleevent-send lsopen job-creation; do printf "(version 1)(allow default)(when (defined? '%s) (deny process-exec))" $n > /tmp/x.sb; sandbox-exec -f /tmp/x.sb /usr/bin/true 2>/dev/null && echo "$n unknown" || echo "$n known"; done
sandbox-exec -p '(version 1)(allow default)(deny file-ioctl (ioctl-command TIOCSTI))' /bin/echo "TIOCSTI rule works" 2>&1 | tail -1
(launchctl print system; launchctl print gui/$(id -u)) 2>/dev/null | grep -oE 'com\.apple\.[A-Za-z0-9._-]*(geod|shortcut|siriaction|CoreSimulator|accessib|axserver|replayd|routined|findmy|quicklook|locationd)[A-Za-z0-9._-]*' | sort -u | tr '\n' ' '

say "uv and Claude Code without the network settings"
wait $CC $UV; N='(deny mach-lookup (global-name-prefix "com.apple.SystemConfiguration."))(deny necp-client-open)'
export HTTPS_PROXY=http://127.0.0.1:1082 HTTP_PROXY=http://127.0.0.1:1082; uv=$(ls -d /tmp/uv-*/uv)
for r in "" "$N"; do echo "--- ${r:-no such rule}"; sandbox-exec -p "$B$r(allow network-outbound (remote tcp \"localhost:*\"))" $uv --no-cache tool run --python /usr/bin/python3 cowsay -t hello 2>&1 | tail -3 | cut -c1-200; done
mkdir -p /tmp/h; printf '#!/bin/bash\necho "$0 $*" >> /tmp/browser.log\n' > /tmp/h/fake; chmod +x /tmp/h/fake; mkdir -p /tmp/h/bin; cp /tmp/h/fake /tmp/h/bin/open
cd /tmp/h; for t in "BROWSER=/tmp/h/fake" "PATH=/tmp/h/bin:$PATH"; do rm -f /tmp/browser.log; (env HOME=/tmp/h "$t" perl -e 'alarm 12; exec @ARGV' script -q /tmp/login.log sandbox-exec -p "$B$N(allow network-bind $L)(allow network-inbound $L)(allow network-outbound (remote tcp \"localhost:*\"))" /tmp/claude auth login < /dev/null > /dev/null 2>&1); echo "--- with ${t%%=*}: $(cut -c1-150 /tmp/browser.log 2>/dev/null || echo 'nobody asked')"; tail -4 /tmp/login.log | tr -d '\r\033' | cut -c1-200; done
sandbox-exec -p "$B$N(allow network-outbound (remote tcp \"localhost:*\"))" env HOME=/tmp/h ANTHROPIC_API_KEY=made-up perl -e 'alarm 25; exec @ARGV' /tmp/claude -p hi 2>&1 | tail -2 | cut -c1-200
