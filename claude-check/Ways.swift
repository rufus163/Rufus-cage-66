// Tries every known way in and out, one by one. Outside the wall they work, which shows that each test is a real one.
// Behind it all of them have to fail. Nothing is kept or sent: only whether a way is open.
import CoreWLAN
import Foundation
import Network
import SystemConfiguration
import WebKit
import dnssd

private func sockets(_ family: Int32, _ kind: Int32, _ proto: Int32 = 0, _ use: (Int32) -> Bool) -> Bool { let s = socket(family, kind, proto); guard s >= 0 else { return false }; defer { close(s) }; return use(s) }
/// Calls `use` with an address in the form that the system wants
private func at<T>(_ address: String, _ port: UInt16, _ use: (UnsafePointer<sockaddr>, socklen_t) -> T) -> T {
    if address.contains(":") {
        var a = sockaddr_in6(); a.sin6_len = UInt8(MemoryLayout<sockaddr_in6>.size); a.sin6_family = sa_family_t(AF_INET6); a.sin6_port = port.bigEndian; inet_pton(AF_INET6, address, &a.sin6_addr)
        return withUnsafePointer(to: &a) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { use($0, socklen_t(MemoryLayout<sockaddr_in6>.size)) } }
    }
    var a = sockaddr_in(); a.sin_len = UInt8(MemoryLayout<sockaddr_in>.size); a.sin_family = sa_family_t(AF_INET); a.sin_port = port.bigEndian; inet_pton(AF_INET, address, &a.sin_addr)
    return withUnsafePointer(to: &a) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { use($0, socklen_t(MemoryLayout<sockaddr_in>.size)) } }
}
private func patience(_ s: Int32) { var t = timeval(tv_sec: 3, tv_usec: 0); setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, &t, socklen_t(MemoryLayout<timeval>.size)) }
private let xpcName: Int32 = 12      // how macOS numbers names of this kind
private let four = "1.1.1.1", six = "2606:4700:4700::1111"
/// Refused by the wall, and not just without an answer: only then is a way closed. A bad connection must not pass for a good wall
private func refused() -> Bool { errno == EPERM || errno == EACCES }
private func dials(_ address: String, _ kind: Int32) -> Bool { sockets(address.contains(":") ? AF_INET6 : AF_INET, kind) { s in patience(s); return at(address, 443) { connect(s, $0, $1) == 0 || !refused() } } }
private func sends(_ address: String, _ port: UInt16, _ proto: Int32 = 0, _ data: [UInt8] = [0]) -> Bool { sockets(address.contains(":") ? AF_INET6 : AF_INET, SOCK_DGRAM, proto) { s in at(address, port) { sendto(s, data, data.count, 0, $0, $1) >= 0 || !refused() } } }
private func listens(_ kind: Int32, _ port: UInt16) -> Bool {
    sockets(AF_INET6, kind) { s in
        var yes: Int32 = 1; setsockopt(s, SOL_SOCKET, SO_REUSEADDR, &yes, 4); setsockopt(s, SOL_SOCKET, SO_REUSEPORT, &yes, 4)
        return at("::", port) { bind(s, $0, $1) == 0 } && (kind == SOCK_DGRAM || listen(s, 1) == 0)
    }
}
private func table(_ family: Int32, _ what: Int32, _ flags: Int32) -> Bool { var name = [CTL_NET, PF_ROUTE, 0, family, what, flags], size = 0; return Darwin.sysctl(&name, 6, nil, &size, nil, 0) == 0 && size > 0 }
/// What macOS keeps for all apps, such as your region
private func setting(_ name: String, _ user: CFString) -> Bool { CFPreferencesCopyValue(name as CFString, kCFPreferencesAnyApplication, user, kCFPreferencesAnyHost) != nil }
/// The file that says which time zone this Mac is set to
private func zoneFile() -> Bool { var room = [CChar](repeating: 0, count: 1024); return readlink("/etc/localtime", &room, 1023) > 0 }
private func value(_ name: String) -> Bool { var size = 0; return sysctlbyname(name, nil, &size, nil, 0) == 0 && size > 0 }
/// Parts of the kernel that know all connections, or the address that one would leave from
private func control(_ name: String) -> Bool {
    sockets(PF_SYSTEM, SOCK_DGRAM, 2) { s in
        var info = [UInt8](repeating: 0, count: 100); info.replaceSubrange(4..<(4 + name.utf8.count), with: Array(name.utf8)); guard ioctl(s, 0xC0644E03, &info) == 0 else { return false }
        var a = [UInt8](repeating: 0, count: 32); a[0] = 32; a[1] = UInt8(AF_SYSTEM); a[2] = 2; a.replaceSubrange(4..<8, with: info[0..<4])
        return a.withUnsafeBytes { connect(s, $0.baseAddress!.assumingMemoryBound(to: sockaddr.self), 32) == 0 }
    }
}
/// The old way to ask any socket for the cards and their addresses
private func asksSocket() -> Bool {
    sockets(AF_INET, SOCK_DGRAM) { s in
        var room = [UInt8](repeating: 0, count: 16384)
        return room.withUnsafeMutableBytes { r in
            var ask = [UInt8](repeating: 0, count: 12); withUnsafeBytes(of: Int32(r.count)) { ask.replaceSubrange(0..<4, with: $0) }; withUnsafeBytes(of: UInt(bitPattern: r.baseAddress!)) { ask.replaceSubrange(4..<12, with: $0) }
            return ioctl(s, 0xC00C6924, &ask) == 0 && ask[0..<4].contains { $0 != 0 }
        }
    }
}
private func ownName() -> Bool {
    var name = [CChar](repeating: 0, count: 256); gethostname(&name, 255); let host = String(cString: name), full = host.hasSuffix(".local") ? host : (host.split(separator: ".").first.map(String.init) ?? host) + ".local"
    var list: UnsafeMutablePointer<addrinfo>?; defer { if let list { freeaddrinfo(list) } }; return getaddrinfo(full, nil, nil, &list) == 0
}
private func looksUp() -> Bool { var list: UnsafeMutablePointer<addrinfo>?; defer { if let list { freeaddrinfo(list) } }; return getaddrinfo("example.com", nil, nil, &list) == 0 }
private func mdns() -> Bool { var ref: DNSServiceRef?; let e = DNSServiceCreateConnection(&ref); if let ref { DNSServiceRefDeallocate(ref) }; return e == 0 }
/// Whether a part of macOS that works for apps can be reached. Swift does not know the function by itself
private func service(_ name: String) -> Bool {
    typealias LookUp = @convention(c) (mach_port_t, UnsafePointer<CChar>, UnsafeMutablePointer<mach_port_t>) -> kern_return_t
    guard let found = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "bootstrap_look_up") else { return true }      // not known, so not closed
    var start: mach_port_t = 0, port: mach_port_t = 0; task_get_special_port(mach_task_self_, 4, &start)
    return unsafeBitCast(found, to: LookUp.self)(start, name, &port) == KERN_SUCCESS
}
/// Whether a program that waits at a socket file of this name could be spoken to. Tried with one of our own
private func speaks(_ folder: String, _ name: String) -> Bool {
    let place = "/tmp/" + folder, path = place + "/" + name; let new = mkdir(place, 0o700) == 0; defer { unlink(path); if new { rmdir(place) } }
    func at(_ use: (UnsafePointer<sockaddr>, socklen_t) -> Int32) -> Bool {
        var a = sockaddr_un(); a.sun_family = sa_family_t(AF_UNIX); a.sun_len = UInt8(MemoryLayout<sockaddr_un>.size); withUnsafeMutableBytes(of: &a.sun_path) { $0.copyBytes(from: path.utf8) }
        return withUnsafePointer(to: &a) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { use($0, socklen_t(MemoryLayout<sockaddr_un>.size)) } } == 0
    }
    return sockets(AF_UNIX, SOCK_STREAM) { waits in at { bind(waits, $0, $1) } && listen(waits, 1) == 0 && sockets(AF_UNIX, SOCK_STREAM) { s in at { connect(s, $0, $1) } } }
}
/// Routers have a page. A VPN app hands on what is meant for the home network, so the way there may lead through its port
private func routerPage() -> Bool {
    let port = wallHere?.port ?? vpnSigns().proxy.flatMap { Int($0.split(separator: ":").last ?? "") } ?? (try? String(contentsOfFile: home + "/.config/onlyvpn/port", encoding: .utf8)).flatMap { Int($0.trimmingCharacters(in: .whitespacesAndNewlines)) }; guard let port else { return false }
    let own = routerAddresses().filter { !$0.contains(":") }, usual = ["192.168.1.1", "192.168.0.1", "192.168.2.1", "192.168.3.1", "192.168.8.1", "192.168.10.1", "192.168.31.1", "192.168.50.1", "192.168.100.1", "192.168.124.1", "192.168.178.1", "10.0.0.1", "10.0.1.1", "10.0.0.138"]
    let said = run("/usr/bin/curl", ["-s", "-p", "-x", "http://127.0.0.1:\(port)", "--noproxy", "", "-m", "4", "-Z", "-w", "%{http_code}\n"] + unique(own + usual).flatMap { ["-o", "/dev/null", "http://\($0)/"] })
    return said.split(whereSeparator: \.isNewline).contains { $0.count == 3 && $0 != "000" }
}
/// The part of macOS that shows other devices' pictures here tells everyone who asks the hardware address of this Mac
private func airPlay() -> Bool { [7000, 5000].contains { run("/usr/bin/curl", "-s", "-m", "3", "--noproxy", "*", "http://127.0.0.1:\($0)/info").contains("deviceID") } }
/// Whether a file can be opened, or a folder listed
private func opens(_ path: String) -> Bool {
    let full = path.hasPrefix("/") ? path : home + "/" + path; var folder: ObjCBool = false
    if FileManager.default.fileExists(atPath: full, isDirectory: &folder), folder.boolValue { return (try? FileManager.default.contentsOfDirectory(atPath: full)) != nil }
    let f = open(full, O_RDONLY); if f >= 0 { close(f) }; return f >= 0
}
private func dials(_ host: String, over card: NWInterface?) async -> Bool {
    let how = NWParameters.tcp; how.requiredInterface = card; how.preferNoProxies = true; let connection = NWConnection(host: NWEndpoint.Host(host), port: 443, using: how); defer { connection.cancel() }
    return await within(4) { once in
        connection.stateUpdateHandler = { state in if case .ready = state { once.give(true) } else if case .failed = state { once.give(false) } }
        connection.start(queue: DispatchQueue(label: "dial"))
    } ?? false
}
/// Apple's web view goes online in a program of its own, which macOS starts outside the wall
@MainActor private final class Web: NSObject, WKNavigationDelegate {
    private var view: WKWebView?, done: Once<Bool>?
    func loads() async -> Bool { await within(6) { once in Task { @MainActor in self.begin(once) } } ?? false }
    private func begin(_ once: Once<Bool>) { done = once; let settings = WKWebViewConfiguration(); settings.websiteDataStore = .nonPersistent(); let v = WKWebView(frame: .zero, configuration: settings); v.navigationDelegate = self; view = v; v.load(URLRequest(url: URL(string: "https://1.1.1.1/cdn-cgi/trace")!)) }
    func webView(_ v: WKWebView, didFinish n: WKNavigation!) { done?.give(true) }
    func webView(_ v: WKWebView, didFail n: WKNavigation!, withError e: Error) { done?.give(false) }
    func webView(_ v: WKWebView, didFailProvisionalNavigation n: WKNavigation!, withError e: Error) { done?.give(false) }
    func webViewWebContentProcessDidTerminate(_ v: WKWebView) { done?.give(false) }
}

/// Which protection has to be off for this to be open. Nil: it is always closed behind the wall
func switchFor(_ way: String) -> String? {
    switch way {
    case "Wi-Fi networks you have used", "Wi-Fi details", "location service": return "location"
    case "announcements on your network": return "vpn"
    case "your router's page, through the VPN app", "AirPlay on this Mac": return nil
    default: return "address"
    }
}

@MainActor func tryWays() async -> [Way] {
    let web = Web(); async let webView = web.loads(); let card = await realCard()
    async let tied = dials(four, over: card), tiedSix = dials(six, over: card), router = askRouter(card?.name ?? "en0")
    async let rest = Task.detached { () -> [Way] in
        func bound(_ address: String) -> Bool {      // each card in turn, without asking which there are
            (1...24).contains { i in sockets(address.contains(":") ? AF_INET6 : AF_INET, SOCK_DGRAM) { s in
                var card = UInt32(i); guard setsockopt(s, address.contains(":") ? IPPROTO_IPV6 : IPPROTO_IP, address.contains(":") ? 125 : 25, &card, 4) == 0 else { return false }
                return at(address, 443) { connect(s, $0, $1) == 0 }
            } }
        }
        let others = otherPrograms(run("/usr/sbin/lsof", "-nP", "-i", "-F", "pR"), me: getpid())
        let wifi = CWWiFiClient.shared().interface()
        let read: [(String, Bool)] = [
            ("list of network cards", cardAddresses().contains { kind($0.address) != .itself }), ("details of network cards", table(0, 6, 0)), ("routes, IPv4", table(AF_INET, NET_RT_DUMP, 0)), ("routes, IPv6", table(AF_INET6, NET_RT_DUMP, 0)),
            ("devices next to you, IPv4", table(AF_INET, NET_RT_FLAGS, 0x400)), ("devices next to you, IPv6", table(AF_INET6, NET_RT_FLAGS, 0x400)), ("asking the router's list", sockets(PF_ROUTE, SOCK_RAW) { _ in true }), ("asking any socket", asksSocket()),
            ("your home's part of IPv6", value("net.inet6.icmp6.nd6_prlist")), ("your router's IPv6", value("net.inet6.icmp6.nd6_drlist")), ("your router in network paths", !routerAddresses().isEmpty), ("all connections, TCP", value("net.inet.tcp.pcblist_n")), ("all connections, UDP", value("net.inet.udp.pcblist_n")),
            ("connections of other apps", others), ("statistics of all connections", control("com.apple.network.statistics")), ("which address would be used", control("com.apple.netsrc")), ("network settings", !stored("State:/Network/.*").isEmpty), ("names of your connections", !servicesIn(run("/usr/sbin/networksetup", "-listnetworkserviceorder")).isEmpty), ("saved network settings", opens("/Library/Preferences/SystemConfiguration/preferences.plist")),
            ("this Mac's own name", ownName()), ("list of name servers", opens("/etc/resolv.conf")), ("announcements on your network", listens(SOCK_DGRAM, 5353)), ("Wi-Fi networks you have used", !wifiNames().isEmpty), ("Wi-Fi details", wifi?.countryCode() != nil || wifi?.bssid() != nil),
            ("location service", service("com.apple.locationd.desktop.registration")), ("system log", opens("/private/var/db/diagnostics")), ("your router's page, through the VPN app", routerPage()), ("AirPlay on this Mac", airPlay())]
        let ping: [UInt8] = [8, 0, 0xf7, 0xff, 0, 0, 0, 0]
        let out: [(String, Bool)] = [
            ("IPv4", dials(four, SOCK_STREAM)), ("IPv6", dials(six, SOCK_STREAM)), ("UDP over IPv4", dials(four, SOCK_DGRAM)), ("UDP over IPv6", dials(six, SOCK_DGRAM)), ("single packets", sends(four, 443)), ("single packets, IPv6", sends(six, 443)),
            ("tied to a card, IPv4", bound(four)), ("tied to a card, IPv6", bound(six)), ("ping", sends(four, 0, IPPROTO_ICMP, ping)), ("devices at home", sends("239.255.255.250", 1900)), ("Bonjour", sends("224.0.0.251", 5353)), ("name lookups", looksUp()), ("the name service", mdns()),
            ("waiting for calls by UDP", listens(SOCK_DGRAM, 0)), ("background downloads", service("com.apple.nsurlsessiond")), ("network of virtual machines", service("com.apple.NetworkSharing"))]
        let global = "Library/Preferences/.GlobalPreferences.plist", place: [(String, Bool, String)] = [("the time zone that is set", zoneFile(), "zone"), ("the city of the time zone", opens("/" + global), "zone"), ("times in the logs of macOS", opens("/private/var/log"), "zone"),
            ("the region that is set", setting("AppleLocale", kCFPreferencesCurrentUser) || setting("AppleLanguages", kCFPreferencesCurrentUser), "region"), ("the file with the region", opens(global), "region")]
        let support = "Library/Application Support/"
        let files = [("SSH keys", ".ssh"), ("AWS login", ".aws"), ("GPG keys", ".gnupg"), ("Kubernetes login", ".kube"), (".netrc", ".netrc"), ("Google Cloud login", ".config/gcloud"), ("GitHub login", ".config/gh"), ("Docker login", ".docker"),
            ("Terminal history", ".zsh_history"), ("Terminal history (bash)", ".bash_history"), ("Terminal sessions", ".zsh_sessions"), ("Chrome", support + "Google"), ("Edge", support + "Microsoft Edge"), ("Brave", support + "BraveSoftware"), ("Arc", support + "Arc"), ("Vivaldi", support + "Vivaldi"), ("Firefox", support + "Firefox"),
            ("npm login", ".npmrc"), ("Apple Account", "Library/Preferences/MobileMeAccounts.plist"), ("list of your downloads", downloadList)].map { ($0.0, opens($0.1)) }
        // macOS keeps these from an app that you open yourself. Behind the wall nothing opens them: the Terminal that starts Claude may have more rights than Claude
        let kept = [("Safari", "Library/Safari"), ("cookies", "Library/Cookies"), ("Messages", "Library/Messages"), ("Mail", "Library/Mail"), ("accounts", "Library/Accounts"), ("iPhone backups", support + "MobileSync"), ("phone calls", support + "CallHistoryDB")].map { ($0.0, opens($0.1)) }
        let start: [(String, Bool)] = [("things that start by themselves", access(home + "/Library/LaunchAgents", W_OK) == 0), ("timed jobs", !run("/usr/bin/crontab", "-l").isEmpty), ("what Terminal runs when it opens", [".zshrc", ".zprofile", ".zshenv", ".bash_profile"].contains { access(home + "/" + $0, W_OK) == 0 })]
        let me = getpid(), doors: [(String, Bool, String)] = [("controlling other programs", refuses(me, "appleevent-send") != true, "apps"), ("opening programs and files", refuses(me, "lsopen") != true, "apps"), ("clicking and typing in other programs", refuses(me, "hid-control") != true, "apps"),
            ("your browser, with Claude in Chrome", speaks("claude-mcp-browser-bridge-check", "\(me).sock"), "chrome"), ("Docker", speaks("claudecheck-\(me)", "docker.sock"), "docker"), ("servers on this Mac", listens(SOCK_STREAM, 0), "servers"), ("Cowork's virtual machine", refuses(me, "mach-lookup", xpcName, "com.apple.Virtualization.VirtualMachine") != true, "cowork")]
        return doors.map { Way(group: .doors, name: $0.0, open: $0.1, door: $0.2) } + read.map { Way(group: .read, name: $0.0, open: $0.1, door: switchFor($0.0)) } + place.map { Way(group: .place, name: $0.0, open: $0.1, door: $0.2) } + out.map { Way(group: .out, name: $0.0, open: $0.1, door: "vpn") } + files.map { Way(group: .files, name: $0.0, open: $0.1, door: "files") } + kept.map { Way(group: .files, name: $0.0, open: $0.1, door: "private") } + start.map { Way(group: .start, name: $0.0, open: $0.1) }
    }.value
    let more = await [Way(group: .out, name: "tied to your card by Apple's way, IPv4", open: tied, door: "vpn"), Way(group: .out, name: "tied to your card by Apple's way, IPv6", open: tiedSix, door: "vpn"), Way(group: .read, name: "asking your router", open: router != nil, door: "vpn"), Way(group: .out, name: "Apple's web view", open: webView, door: "vpn")]
    return await rest + more
}
