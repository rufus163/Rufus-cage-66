#!/bin/bash
# Experiments on a test Mac: which rules really stop listening, and what network paths tell
export LC_ALL=C; cd "$(dirname "$0")/../.."; en=$(route -n get default | awk '/interface:/{print $2}'); me=$(ipconfig getifaddr $en)
say() { printf '\n=== %s\n' "$*"; }
box() { sandbox-exec -f "$1" -D HOME="$HOME" -D FOLDER="$PWD" -D SELF="$PWD/onlyvpn.sh" "${@:2}"; }
printf '#!/bin/bash\n[ "$1" = -p ] && printf "%%s" "$2" > /tmp/wall.sb; echo works\n' > /tmp/dump; chmod +x /tmp/dump; SANDBOX_EXEC=/tmp/dump bash onlyvpn.sh check claude >/dev/null 2>&1; sw_vers -productVersion

cat > /tmp/l.c <<'C'
// binds, listens and waits 4 s: says what was refused and what arrived
#include <stdio.h>
#include <string.h>
#include <errno.h>
#include <unistd.h>
#include <poll.h>
#include <sys/socket.h>
#include <netinet/in.h>
#include <arpa/inet.h>
int n; struct pollfd p[9]; const char *name[9];
void go(const char *what, int fam, int kind, const char *a, int port, const char *group) {
  int s = socket(fam, kind, 0), yes = 1; if (s < 0) { printf("[%s: socket %s] ", what, strerror(errno)); return; } setsockopt(s, SOL_SOCKET, SO_REUSEADDR, &yes, 4); setsockopt(s, SOL_SOCKET, SO_REUSEPORT, &yes, 4);
  struct sockaddr_in f = { sizeof f, AF_INET, htons(port) }; struct sockaddr_in6 x = { sizeof x, AF_INET6, htons(port) }; inet_pton(fam, a, fam == AF_INET ? (void *)&f.sin_addr : (void *)&x.sin6_addr);
  if (bind(s, fam == AF_INET ? (void *)&f : (void *)&x, fam == AF_INET ? sizeof f : sizeof x)) { printf("[%s: bind %s] ", what, errno == EPERM ? "refused" : strerror(errno)); return; }
  if (kind == SOCK_STREAM && listen(s, 5)) { printf("[%s: listen %s] ", what, errno == EPERM ? "refused" : strerror(errno)); return; }
  if (group) { struct ip_mreq m = { { inet_addr(group) }, { 0 } }; if (setsockopt(s, IPPROTO_IP, IP_ADD_MEMBERSHIP, &m, sizeof m)) printf("[%s: join %s] ", what, errno == EPERM ? "refused" : strerror(errno)); }
  p[n].fd = s; p[n].events = POLLIN; name[n++] = what; }
int main(void) { setvbuf(stdout, 0, _IONBF, 0);
  go("TCP any", AF_INET6, SOCK_STREAM, "::", 45001, 0); go("TCP this Mac", AF_INET, SOCK_STREAM, "127.0.0.1", 45002, 0); go("UDP any", AF_INET, SOCK_DGRAM, "0.0.0.0", 45003, 0); go("announcements", AF_INET, SOCK_DGRAM, "0.0.0.0", 5353, "224.0.0.251"); go("announcements, not joined", AF_INET6, SOCK_DGRAM, "::", 5353, 0);
  printf("ready "); int got[9] = { 0 }; for (int t = 0; t < 40; t++) { poll(p, n, 100); for (int i = 0; i < n; i++) if (p[i].revents) { char b[4000]; struct sockaddr_storage a; socklen_t l = sizeof a; long r = strncmp(name[i], "TCP", 3) ? recvfrom(p[i].fd, b, sizeof b, 0, (void *)&a, &l) : accept(p[i].fd, (void *)&a, &l); if (r >= 0) got[i]++; else if (errno != EAGAIN) { got[i] -= 1000; p[i].fd = -1; } } }
  for (int i = 0; i < n; i++) printf("{%s: %s} ", name[i], got[i] > 0 ? "ARRIVED" : got[i] < 0 ? "arrived, but refused" : "nothing"); puts(""); }
C
clang -w -o /tmp/l /tmp/l.c
W="$(cat /tmp/wall.sb)"; D='(version 1)(allow default)'
listen() { printf '%s' "$2" > /tmp/x.sb; rm -f /tmp/l.log; box /tmp/x.sb /tmp/l > /tmp/l.log 2>&1 & local w=$!; for i in $(seq 30); do grep -qE 'ready|rror' /tmp/l.log 2>/dev/null && break; sleep 0.1; done
  for a in "$me 45001" "2001:db8:77:88::1234 45001" "127.0.0.1 45002"; do nc -z -G 1 -w 1 $a 2>/dev/null; done; echo hi | nc -u -w 1 $me 45003 2>/dev/null; dns-sd -R "test$RANDOM" _http._tcp local 80 >/dev/null 2>&1 & local d=$!; sleep 1.5; kill $d 2>/dev/null; wait $w; printf '%-34s %s\n' "$1" "$(cat /tmp/l.log)"; }
say "listening"
listen "no rule" "$D"
listen "deny bind" "$D(deny network-bind)"
listen "deny inbound" "$D(deny network-inbound)"
listen "deny network*" "$D(deny network*)"
listen "deny bind, local ip *" "$D(deny network-bind (local ip \"*:*\"))"
listen "the wall" "$W"
listen "wall, no allow for ip at all" "$(printf '%s' "$W" | grep -vE '^\(allow network-(bind|inbound) \(local ip')"
listen "wall, only TCP on localhost" "$(printf '%s' "$W" | sed -E 's/^\(allow network-(bind|inbound) \(local ip /(allow network-\1 (local tcp /')"
listen "wall, deny inbound from others" "$W"'(deny network-inbound (remote ip "*:*"))(allow network-inbound (remote ip "localhost:*"))'
listen "wall, deny joining" "$W"'(deny socket-option-set)'
listen "wall, deny port 5353" "$W"'(deny network-bind (local udp "*:5353"))(deny network-inbound (local udp "*:5353"))'

say "network paths"
cat > /tmp/p.swift <<'S'
import Foundation
import Network
func show(_ p: NWPath) -> String { "status \(p.status) cards \(p.availableInterfaces.map(\.name)) gateways \(p.gateways) from \(String(describing: p.localEndpoint)) dns \(p.supportsDNS)" }
let m = NWPathMonitor(); m.start(queue: DispatchQueue(label: "m")); usleep(500_000); print("monitor:", show(m.currentPath))
for (h, how) in [("1.1.1.1", NWParameters.tcp), ("2606:4700:4700::1111", .tcp), ("2606:4700:4700::1111", .udp), ("2001:db8:77:88::1", .udp)] {
  let c = NWConnection(host: NWEndpoint.Host(h), port: 443, using: how); c.start(queue: DispatchQueue(label: "c")); usleep(800_000); print("to \(h):", c.state, c.currentPath.map(show) ?? "no path") }
S
xcrun swiftc -swift-version 5 /tmp/p.swift -o /tmp/p 2>&1 | grep error
paths() { printf '%s' "$2" > /tmp/x.sb; echo "--- $1"; box /tmp/x.sb /tmp/p 2>&1 | cut -c1-330; }
paths "no wall" "$D"; paths "the wall" "$W"; paths "wall, no necp op" "$W(deny necp-client-open)"; paths "wall, no necp calls" "$W(deny syscall-unix (syscall-number SYS_necp_open) (syscall-number SYS_necp_client_action))"
paths "wall, no nehelper, networkd, symptoms" "$W"'(deny mach-lookup (global-name "com.apple.nehelper") (global-name "com.apple.networkd") (global-name "com.apple.symptomsd") (global-name-prefix "com.apple.networkd") (global-name "com.apple.usymptomsd") (global-name-prefix "com.apple.nesession"))'
paths "wall, no mach at all" "$W(deny mach-lookup)"
