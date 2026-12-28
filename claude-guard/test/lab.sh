#!/bin/bash
# Experiment on a test Mac: where Apple's network functions get the router's address from, and which rule stops that
export LC_ALL=C; cd "$(dirname "$0")/../.."; say() { printf '\n=== %s\n' "$*"; }
box() { sandbox-exec -f "$1" -D HOME="$HOME" -D FOLDER="$PWD" -D SELF="$PWD/onlyvpn.sh" "${@:2}"; }
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb; echo works\n' > /tmp/dump; chmod +x /tmp/dump; SANDBOX_EXEC=/tmp/dump bash onlyvpn.sh check claude >/dev/null 2>&1; wc -c /tmp/wall.sb; sw_vers -productVersion; csrutil status
W="$(cat /tmp/wall.sb)"$'\n'; D='(version 1)(allow default)'
say "names"; for n in necp-client-open system-necp-client-action network-path system-net network-necp syscall-unix syscall-mach syscall-mig mach-message-send necp-client-action; do printf '(version 1)(allow default)(when (defined? (quote %s)) (deny process-exec))' $n > /tmp/x.sb; sandbox-exec -f /tmp/x.sb /usr/bin/true 2>/dev/null && echo "$n unknown" || echo "$n known"; done
grep -rhoE "^\(version [0-9]+\)" /System/Library/Sandbox/Profiles /usr/share/sandbox 2>/dev/null | sort | uniq -c
cat > /tmp/n.c <<'C'
#include <stdio.h>
#include <errno.h>
#include <string.h>
int syscall(int, ...); int sandbox_init_with_parameters(const char *, unsigned long long, const char *const [], char **);
int main(int c, char **v) { char *e = 0; if (c > 1 && sandbox_init_with_parameters(v[1], 0, 0, &e)) { printf("rules not accepted: %s\n", e ? e : "?"); return 1; }
  errno = 0; int f = syscall(501, 0); printf("necp_open %s\n", f < 0 ? strerror(errno) : "works"); }
C
clang -w -o /tmp/n /tmp/n.c
cat > /tmp/p.swift <<'S'
import Foundation
import Network
let m = NWPathMonitor(); m.start(queue: DispatchQueue(label: "m")); usleep(700_000); let p = m.currentPath
print("  \(p.status) cards \(p.availableInterfaces.map(\.name)) gateways", p.gateways.map { g -> String in guard case .hostPort(let h, _) = g else { return "other" }; switch h { case .ipv4(let a): return a.rawValue.map(String.init).joined(separator: "."); case .ipv6(let a): return a.rawValue.map { String(format: "%02x", $0) }.joined(); default: return "name" } })
let c = URLSessionConfiguration.ephemeral; c.connectionProxyDictionary = ["HTTPSEnable": 1, "HTTPSProxy": "127.0.0.1", "HTTPSPort": 1082]; c.timeoutIntervalForRequest = 6
let done = DispatchSemaphore(value: 0); URLSession(configuration: c).dataTask(with: URL(string: "https://claude.ai/cdn-cgi/trace")!) { d, _, e in print("  URLSession through the port:", d.map { "\($0.count) bytes" } ?? "\(e!.localizedDescription)"); done.signal() }.resume(); _ = done.wait(timeout: .now() + 8)
S
xcrun swiftc -swift-version 5 /tmp/p.swift -o /tmp/p 2>&1 | grep error
try() { printf '%s' "$2" > /tmp/x.sb; echo "--- $1"; box /tmp/x.sb /tmp/n 2>&1 | sed 's/^/  /'; box /tmp/x.sb /tmp/p 2>&1 | cut -c1-300; }
A='(deny system-necp-client-action (necp-client-action NECP_CLIENT_ACTION'
say "network paths"
try "no wall" "$D" & sleep 3; wait; try "the wall" "$W"; try "canary: file reading denied" "$W(deny file-read* (literal \"/tmp/p\"))"; try "wall, no open" "$W(deny necp-client-open)"; try "wall, no result" "$W${A}_COPY_RESULT))"
try "wall, no add" "$W${A}_ADD))"; try "wall, no actions" "$W(deny system-necp-client-action)"; try "wall, no mach services" "$W"'(deny mach-lookup (global-name "com.apple.nehelper") (global-name-prefix "com.apple.networkd") (global-name-prefix "com.apple.symptomsd") (global-name-prefix "com.apple.nesession"))'
try "wall, no open, no mach services" "$W"'(deny necp-client-open)(deny mach-lookup (global-name "com.apple.nehelper") (global-name-prefix "com.apple.networkd") (global-name-prefix "com.apple.symptomsd") (global-name-prefix "com.apple.nesession"))'
say "the Claude app"; for i in $(seq 40); do [ -e /tmp/claude.done ] && break; sleep 1; done
app() { : > /tmp/hosts; printf '%s' "$2" > /tmp/y.sb; box /tmp/y.sb /Applications/Claude.app/Contents/MacOS/Claude --no-sandbox --proxy-server=http://127.0.0.1:1082 --force-webrtc-ip-handling-policy=disable_non_proxied_udp > /tmp/app.log 2>&1 & local a=$!; sleep 14; printf '%-28s %s, windows: %s, asked for: %s\n' "$1" "$(kill -0 $a 2>/dev/null && echo runs || echo ENDED)" "$(pgrep -f 'Claude Helper \(Renderer\)' | wc -l | tr -d ' ')" "$(sort -u /tmp/hosts | tr '\n' ' ' | cut -c1-200)"; screencapture -x /tmp/s.png; sips -Z 900 -s format jpeg -s formatOptions 50 /tmp/s.png --out /tmp/s.jpg >/dev/null; echo "PICTURE $3 $(base64 -i /tmp/s.jpg | tr -d '\n')"; kill $a; wait $a 2>/dev/null; sleep 1; }
app "wall, no open" "$W(deny necp-client-open)" open; app "wall, no result" "$W${A}_COPY_RESULT))" result
say "refused"; log show --last 60s --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(^| )(p|n|Claude[^ ]*)\([0-9]+\) deny.*(necp|syscall).*' | sed -E 's/\([0-9]+\)//g' | sort | uniq -c | sort -rn | head -12
