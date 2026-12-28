#!/bin/bash
# Experiment on a test Mac: where Apple's network functions get the router's address from, and which rule stops that
export LC_ALL=C; cd "$(dirname "$0")/../.."; say() { printf '\n=== %s\n' "$*"; }
box() { sandbox-exec -f "$1" -D HOME="$HOME" -D FOLDER="$PWD" -D SELF="$PWD/onlyvpn.sh" "${@:2}"; }
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb; echo works\n' > /tmp/dump; chmod +x /tmp/dump; SANDBOX_EXEC=/tmp/dump bash onlyvpn.sh check claude >/dev/null 2>&1; wc -c /tmp/wall.sb; sw_vers -productVersion; csrutil status
W="$(cat /tmp/wall.sb)"; D='(version 1)(allow default)'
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
say "which form of the rule is obeyed"
for v in 1 2 3; do for r in '(allow default)(deny necp-client-open)' '(allow default)(deny system-necp-client-action)(deny necp-client-open)' '(allow default)(deny syscall-unix (syscall-number SYS_necp_open))' '(allow default)(deny necp*)' '(allow default)(deny system*)' '(deny default)(allow file* process* sysctl* mach* signal ipc*)' '(deny default)(allow file* process* sysctl* mach* signal ipc* syscall* network* system*)' '(deny default)(allow file* process* sysctl* mach* signal ipc* system*)(allow syscall-unix (require-not (syscall-number SYS_necp_open)))'; do
  printf 'v%s %-110s outside: %-46s inside: %s\n' $v "$r" "$(sandbox-exec -p "(version $v)$r" /tmp/n 2>&1 | tail -1 | cut -c1-90)" "$(/tmp/n "(version $v)$r" 2>&1 | tail -1 | cut -c1-90)"; done; done
say "the wall in other versions"; try "no wall" "$D"; for v in 2 3; do try "version $v" "$(printf '%s' "$W" | sed "s/(version 1)/(version $v)/")(deny necp-client-open)(deny system-necp-client-action)"; done
try "version 3, calls" "$(printf '%s' "$W" | sed "s/(version 1)/(version 3)/")(deny syscall-unix (syscall-number SYS_necp_open) (syscall-number SYS_necp_client_action))"
say "refused"; log show --last 40s --style compact --predicate 'eventMessage CONTAINS "deny" AND process == "kernel"' 2>/dev/null | grep -oE '(^| )(p|n)\([0-9]+\) deny.*(necp|syscall).*' | sed -E 's/\([0-9]+\)//g' | sort | uniq -c | sort -rn | head -12
