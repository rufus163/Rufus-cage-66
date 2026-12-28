#!/bin/bash
# Experiment on a test Mac: can a server on this Mac be kept from the network, and what does "localhost" cover?
export LC_ALL=C; cd "$(dirname "$0")/../.."; say() { printf '\n=== %s\n' "$*"; }
en=$(route -n get default | awk '/interface:/{print $2}'); me=$(ipconfig getifaddr $en); sw_vers -productVersion
B='(version 1)(allow default)(deny network*)(allow network-bind (local unix-socket (subpath "/")))(allow network-inbound (local unix-socket (subpath "/")))(allow network-outbound (remote unix-socket (subpath "/")))(allow network-outbound (remote ip "localhost:1082"))'
say "words that the sandbox knows"
cat > /tmp/w.c <<'C'
#include <dlfcn.h>
#include <stdio.h>
#include <string.h>
#include <ctype.h>
#include <mach-o/dyld.h>
#include <mach-o/getsect.h>
int main(void) { dlopen("/usr/lib/libsandbox.1.dylib", RTLD_NOW); for (unsigned i = 0; i < _dyld_image_count(); i++) { if (!strstr(_dyld_get_image_name(i), "libsandbox")) continue; const struct mach_header_64 *h = (void *)_dyld_get_image_header(i);
  const char *seg[] = { "__TEXT", "__TEXT", "__DATA_CONST", "__DATA" }, *sec[] = { "__cstring", "__const", "__const", "__data" };
  for (int k = 0; k < 4; k++) { unsigned long n = 0; const char *d = (void *)getsectiondata(h, seg[k], sec[k], &n); for (unsigned long p = 0; d && p < n; ) { unsigned long l = 0; while (p + l < n && isprint((unsigned char)d[p + l])) l++; if (l > 3 && l < 120) printf("%.*s\n", (int)l, d + p); p += l + 1; } } } }
C
clang -w /tmp/w.c -o /tmp/w && /tmp/w | sort -u > /tmp/words; wc -l < /tmp/words; grep -iE 'network|socket|bind|accept|inbound|local|remote|addr|port|interface|tcp|udp|necp|listen|open|gvisor|vmnet' /tmp/words | tr '\n' '|' | cut -c1-6000; echo
grep -rhoE '\((local|remote)[a-z0-9-]* [^)]*\)' /System/Library/Sandbox/Profiles /usr/share/sandbox 2>/dev/null | sort | uniq -c | sort -rn | head -40

say "servers"
port=8200; L='(local tcp "localhost:*")'; R='(remote tcp "localhost:*")'; G="$B(allow network-bind $L)(allow network-inbound $L)"
server() { local where run="$3"; for where in ${4:-127.0.0.1 0.0.0.0 ::}; do port=$((port+1)); $run sandbox-exec -p "$2" /usr/bin/python3 -m http.server $port --bind $where > /tmp/s.log 2>&1 & local p=$!; for i in $(seq 25); do nc -z 127.0.0.1 $port 2>/dev/null && break; kill -0 $p 2>/dev/null || break; sleep 0.1; done
  printf '%-52s %-10s here: %-4s neighbour: %-20s %s\n' "$1" "$where" "$(curl -s -m 3 -o /dev/null -w '%{http_code}' http://127.0.0.1:$port/)" "$(sudo python3 claude-guard/test/outsider.py $port 2>&1 | tail -1)" "$(grep -m1 -E 'Error|unbound|invalid' /tmp/s.log | cut -c1-80)"; sudo pkill -f "http.server $port"; wait $p 2>/dev/null; done; }
server "as it was" "$G" "" 0.0.0.0
for r in '(deny network-inbound (remote tcp "*:*"))' '(deny network-inbound (remote ip "*:*"))' '(deny network-inbound (require-not (remote tcp "localhost:*")))' '(deny network-inbound (require-not (remote ip "localhost:*")))' '(deny network-inbound (local tcp "*:*"))(allow network-inbound (local tcp "localhost:*"))' '(deny network-bind (require-not (local ip "localhost:*")))' '(deny network-inbound)(allow network-inbound (local tcp4 "localhost:*"))' '(deny network-inbound (remote tcp4 "*:*"))'; do server "$r" "$G$r" "" "127.0.0.1 0.0.0.0"; done

say "pf, for one group only (needs admin rights once)"
sudo dscl . -create /Groups/onlyvpn PrimaryGroupID 987; sudo dscl . -create /Groups/onlyvpn RealName onlyvpn
printf 'pass in quick on lo0 all\nblock return in quick proto tcp from any to any group onlyvpn\n' | sudo pfctl -a com.apple/onlyvpn -f - 2>&1 | grep -v ALTQ | tail -2; sudo pfctl -E 2>&1 | tail -1; sudo pfctl -a com.apple/onlyvpn -sr 2>/dev/null
server "started in that group" "$G" "sudo -u $(id -un) -g onlyvpn"
server "started in another group" "$G" ""
sudo -u $(id -un) -g onlyvpn /bin/sh -c 'id; echo x > ~/groupfile; ls -l ~/groupfile; security list-keychains | head -2; launchctl managername'

say "connections to this Mac"
python3 -m http.server 8300 --bind :: >/dev/null 2>&1 & W=$!; for i in $(seq 50); do nc -z 127.0.0.1 8300 && break; sleep 0.1; done
cat > /tmp/d.py <<'P'
import socket,sys
for a in sys.argv[1:]:
    for what in ('connect','bind'):
        s=socket.socket(socket.AF_INET6 if ':' in a else socket.AF_INET); s.settimeout(2)
        try: (s.connect((a,8300)) if what=='connect' else s.bind((a,0))); r='works'
        except Exception as e: r=repr(e)
        print('   %-24s %-8s %s'%(a,what,r[:70]))
P
for r in "" "$B(allow network-outbound (remote ip \"localhost:*\"))(allow network-bind $L)" "$B(allow network-outbound (remote tcp \"localhost:*\"))(allow network-bind $L)"; do echo "--- ${r:+behind the wall} $(echo "$r" | grep -oE 'remote (ip|tcp) .localhost:\*.')"; sandbox-exec -p "${r:-(version 1)(allow default)}" /usr/bin/python3 /tmp/d.py 127.0.0.1 ::1 $me 192.168.64.250 2001:db8:77:88::1234 2001:db8:77:88::9 10.99.0.1 10.99.0.7; done; kill $W

say "a link opened while Claude runs behind the wall"
printf '%s(deny lsopen)(allow lsopen (process-path "/Applications/Claude.app/Contents/MacOS/Claude"))(allow network-outbound (remote tcp "localhost:*"))(allow network-bind %s)(allow network-inbound %s)' "$B" "$L" "$L" > /tmp/c.sb
sandbox-exec -f /tmp/c.sb /Applications/Claude.app/Contents/MacOS/Claude --no-sandbox --proxy-server=http://127.0.0.1:1082 > /tmp/c.log 2>&1 & sleep 14
list() { ps -axo pid,ppid,lstart,comm | grep 'Claude.app/Contents/MacOS/Claude$'; }
list; for i in 1 2; do open 'claude://claude.ai/new'; sleep 3; done; open -a Claude; sleep 3; echo "after two links, and one start from the Dock:"; list; lsappinfo list 2>/dev/null | grep -iA3 '"Claude"' | head -8
grep -iE 'link|url|protocol|second' ~/Library/Logs/Claude/main.log 2>/dev/null | tail -5 | cut -c1-200
osascript -e 'tell application "Claude" to quit' ; sleep 3; list; pkill -x Claude
codesign -dvv /Applications/Claude.app 2>&1 | grep -E 'Authority|Team'; codesign -dvv /tmp/claude 2>&1 | grep Team; defaults read /Applications/Claude.app/Contents/Info CFBundleShortVersionString
for u in "https://api.anthropic.com/api/desktop/darwin/universal/squirrel/update?version=1.0.0" "https://claude.ai/api/desktop/darwin/universal/squirrel/update?version=1.0.0" https://claude.ai/api/desktop/darwin/universal/dmg/latest/redirect; do printf '%s: ' "$u"; curl -s -m 9 -w ' %{http_code} %{redirect_url}\n' "$u" | head -c 400 | tr '\n' ' '; echo; done
