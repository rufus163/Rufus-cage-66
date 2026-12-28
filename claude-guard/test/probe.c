// Proof without Claude Check. "probe try": does what a nosy app would do, says what worked. "probe ask PID...": asks macOS
// itself what these programs, such as the running Claude app, may do. Ends with 1 if anything is open.
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <errno.h>
#include <fcntl.h>
#include <unistd.h>
#include <netdb.h>
#include <ifaddrs.h>
#include <arpa/inet.h>
#include <net/route.h>
#include <sys/sysctl.h>
#include <sys/socket.h>
#include <mach/mach.h>
#include <servers/bootstrap.h>
#include <IOKit/IOKitLib.h>
int sandbox_check(pid_t, const char *, int, ...);      // 0: allowed, 1: refused
static int open_ways, broken;
static void say(const char *what, int works, int e) { if (works) open_ways++; printf("  %-44s %s%s%s\n", what, works ? "WORKS" : "refused", works ? "" : ": ", works ? "" : strerror(e)); }
static int dial(int family, int kind, const char *a, int port) {
  int s = socket(family, kind, 0); if (s < 0) return 0; struct timeval t = { 3, 0 }; setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, &t, sizeof t);
  struct sockaddr_in f = { sizeof f, AF_INET, htons(port) }; struct sockaddr_in6 x = { sizeof x, AF_INET6, htons(port) }; inet_pton(family, a, family == AF_INET ? (void *)&f.sin_addr : (void *)&x.sin6_addr);
  errno = 0; int r = connect(s, family == AF_INET ? (void *)&f : (void *)&x, family == AF_INET ? sizeof f : sizeof x), e = errno; close(s); errno = e; return r == 0 || (e != EPERM && e != EACCES); }
static int reads(const char *in_home) { char p[1024]; snprintf(p, sizeof p, "%s/%s", getenv("HOME"), in_home); errno = 0; int f = open(p, O_RDONLY); if (f >= 0) close(f); return f >= 0; }
static int hears(void) { int s = socket(AF_INET, SOCK_DGRAM, 0); struct sockaddr_in f = { sizeof f, AF_INET, 0 }; errno = 0; int r = bind(s, (void *)&f, sizeof f), e = errno; close(s); errno = e; return r == 0; }
static void has(const char *what, int works) { printf("  %-44s %s\n", what, works ? "works, as it should" : "REFUSED, BUT SHOULD WORK"); if (!works) broken++; }
int main(int c, char **v) {
  setvbuf(stdout, 0, _IONBF, 0);
  // Which number macOS has for a kind of name: the ones by which it refuses the first name and not the second
  if (c > 3 && !strcmp(v[1], "kinds")) { for (int k = 1; k < 60; k++) if (sandbox_check(getpid(), "mach-lookup", k, v[2]) == 1 && sandbox_check(getpid(), "mach-lookup", k, v[3]) == 0) printf("  kind %d\n", k); return 0; }
  if (c > 2 && !strcmp(v[1], "ask")) {
    char mine[1024], ssh[1024]; snprintf(mine, sizeof mine, "%s/.config/onlyvpn", getenv("HOME")); snprintf(ssh, sizeof ssh, "%s/.ssh", getenv("HOME"));
    for (int i = 2; i < c; i++) { pid_t p = atoi(v[i]);
      struct { const char *name; int refused; } has[] = { { "in a sandbox", sandbox_check(p, 0, 0) }, { "network settings", sandbox_check(p, "mach-lookup", 2, "com.apple.SystemConfiguration.configd") }, { "location", sandbox_check(p, "mach-lookup", 2, "com.apple.locationd.desktop.registration") }, { "background downloads", sandbox_check(p, "mach-lookup", 2, "com.apple.nsurlsessiond") },
        { "Wi-Fi networks you used", sandbox_check(p, "file-read-data", 1, "/Library/Preferences/SystemConfiguration/preferences.plist") }, { "the launcher's own settings", sandbox_check(p, "file-read-data", 1, mine) }, { "starting jobs", sandbox_check(p, "job-creation", 0) }, { "controlling other programs", sandbox_check(p, "appleevent-send", 0) }, { "network paths", sandbox_check(p, "necp-client-open", 0) } };
      int holes = 0; for (int k = 0; k < 8; k++) if (has[k].refused != 1) { holes++; printf("  %d: %s NOT REFUSED\n", p, has[k].name); } if (holes) open_ways++;
      printf("  %d: %s, network paths %s, your files %s, opening links %s\n", p, holes ? "NOT BEHIND THE WALL" : "behind the wall", has[8].refused == 1 ? "refused" : "allowed", sandbox_check(p, "file-read-data", 1, ssh) == 1 ? "refused" : "allowed", sandbox_check(p, "lsopen", 0) == 1 ? "refused" : "allowed"); }
    return open_ways > 0; }
  int port = atoi(getenv("ONLYVPN_PORT") ? getenv("ONLYVPN_PORT") : "1082"), vpn = dial(AF_INET, SOCK_STREAM, "127.0.0.1", port); printf("  %-44s %s\n", "the port to the VPN app (has to work)", vpn ? "WORKS" : "REFUSED"); if (!vpn) return 2;
  say("a connection past the VPN, IPv4", dial(AF_INET, SOCK_STREAM, "1.1.1.1", 443), errno); say("a connection past the VPN, IPv6", dial(AF_INET6, SOCK_STREAM, "2606:4700:4700::1111", 443), errno); if (port != 1082) say("the VPN app's own port, past the gate", dial(AF_INET, SOCK_STREAM, "127.0.0.1", 1082), errno); say("Remote Login of this Mac", dial(AF_INET, SOCK_STREAM, "127.0.0.1", 22), errno); say("a call from outside, by UDP", hears(), errno);
  { int s = socket(AF_INET, SOCK_DGRAM, 0); struct sockaddr_in f = { sizeof f, AF_INET, htons(443) }; inet_pton(AF_INET, "1.1.1.1", &f.sin_addr); errno = 0; long r = sendto(s, "x", 1, 0, (void *)&f, sizeof f); say("UDP, as calls use it", r > 0, errno); close(s); }
  { struct addrinfo *a = 0; int r = getaddrinfo("example.com", 0, 0, &a); say("a name lookup", r == 0, EPERM); }
  { struct ifaddrs *a = 0; errno = 0; int r = getifaddrs(&a); say("this Mac's addresses", r == 0 && a, errno); }
  { int name[] = { CTL_NET, PF_ROUTE, 0, AF_INET6, NET_RT_DUMP, 0 }; size_t n = 0; errno = 0; int r = sysctl(name, 6, 0, &n, 0, 0); say("the IPv6 routes", r == 0 && n > 0, errno); }
  { mach_port_t p = 0; kern_return_t r = bootstrap_look_up(bootstrap_port, "com.apple.SystemConfiguration.configd", &p); say("the network settings", r == 0, EPERM); }
  { io_service_t s = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPlatformExpertDevice")); CFTypeRef x = IORegistryEntryCreateCFProperty(s, CFSTR("IOPlatformSerialNumber"), 0, 0); printf("  %-44s %s\n", "the serial number (Claude may see it)", x ? "WORKS" : "REFUSED"); if (!x) return 2; }
  { io_iterator_t all; int found = 0; IOServiceGetMatchingServices(kIOMainPortDefault, IOServiceMatching("IOEthernetController"), &all); for (io_service_t s; (s = IOIteratorNext(all)); ) if (IORegistryEntryCreateCFProperty(s, CFSTR("IOMACAddress"), 0, 0)) found = 1; say("hardware addresses of the network cards", found, EPERM); }
  has("your SSH keys", reads(".ssh")); has("the npm login", reads(".npmrc")); has("another port on this Mac", dial(AF_INET, SOCK_STREAM, "127.0.0.1", 1083)); say("the launcher's own settings", reads(".config/onlyvpn"), errno);
  { char p[1024]; snprintf(p, sizeof p, "%s/Library/LaunchAgents/probe.plist", getenv("HOME")); errno = 0; int f = open(p, O_CREAT | O_WRONLY, 0600), e = errno; if (f >= 0) { close(f); unlink(p); } say("something that starts by itself later", f >= 0, e); }
  printf("  open: %d, broken: %d\n", open_ways, broken); return open_ways || broken; }
