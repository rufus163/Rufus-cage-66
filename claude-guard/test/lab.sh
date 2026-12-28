#!/bin/bash
# Experiment on a test Mac: where Apple's network functions get the router's address from, and which rule stops that
export LC_ALL=C; cd "$(dirname "$0")/../.."; say() { printf '\n=== %s\n' "$*"; }
box() { sandbox-exec -f "$1" -D HOME="$HOME" -D FOLDER="$PWD" -D SELF="$PWD/onlyvpn.sh" "${@:2}"; }
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb; echo works\n' > /tmp/dump; chmod +x /tmp/dump; SANDBOX_EXEC=/tmp/dump bash onlyvpn.sh check claude >/dev/null 2>&1; wc -c /tmp/wall.sb; sw_vers -productVersion; csrutil status
W="$(cat /tmp/wall.sb)"; D='(version 1)(allow default)'
say "names"; for n in necp-client-open system-necp-client-action network-path system-net network-necp syscall-unix syscall-mach syscall-mig mach-message-send necp-client-action; do printf '(version 1)(allow default)(when (defined? (quote %s)) (deny process-exec))' $n > /tmp/x.sb; sandbox-exec -f /tmp/x.sb /usr/bin/true 2>/dev/null && echo "$n unknown" || echo "$n known"; done
strings -a /usr/lib/libsandbox.1.dylib 2>/dev/null | grep -i necp | sort -u | head; grep -rhoi '([^()]*necp[^()]*)' /System/Library/Sandbox/Profiles /usr/share/sandbox 2>/dev/null | sort | uniq -c | sort -rn | head -12
cat > /tmp/n.c <<'C'
#include <stdio.h>
#include <errno.h>
#include <string.h>
int syscall(int, ...);
int main(void) { errno = 0; int f = syscall(501, 0); printf("necp_open %d %s\n", f, f < 0 ? strerror(errno) : "works"); }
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
N='(deny syscall-unix (syscall-number SYS_necp_open) (syscall-number SYS_necp_client_action))'; O='(when (defined? (quote necp-client-open)) (deny necp-client-open))'
M='(deny mach-lookup (global-name "com.apple.nehelper") (global-name-prefix "com.apple.networkd") (global-name-prefix "com.apple.symptomsd") (global-name "com.apple.usymptomsd") (global-name-prefix "com.apple.nesession"))'
try() { printf '%s' "$2" > /tmp/x.sb; echo "--- $1"; box /tmp/x.sb /tmp/n 2>&1 | sed 's/^/  /'; box /tmp/x.sb /tmp/p 2>&1 | cut -c1-300; }
say "network paths"
try "no wall" "$D"; try "the wall" "$W"; try "wall + op" "$W$O"; try "wall + calls" "$W$N"; try "wall + calls + op + services" "$W$N$O$M"; try "wall + calls + op + no mach" "$W$N$O(deny mach-lookup)"; try "wall + calls + sysctl" "$W$N$O$M(deny sysctl-read (sysctl-name-prefix \"net.\"))"
try "wall + all system sockets" "$W$N$O$M(deny system-socket)"; try "wall + open syscalls by number" "$W(deny syscall-unix (syscall-number 501 502))"
say "what it calls"; printf '%s' "$W" > /tmp/x.sb
sudo dtruss /tmp/p 2>&1 | grep -E 'necp|sysctl|socket\(|ioctl|0x1F5|0x1F6|connect' | head -30
say "refused"; sleep 2; log show --last 60s --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(^| )[pn]\([0-9]+\) deny.*' | sed -E 's/\([0-9]+\)//g' | sort | uniq -c | sort -rn | head -20
