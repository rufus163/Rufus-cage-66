// Asks this Mac, its router and a few servers about its addresses. cardAddresses and vpnSigns are from Loupe by Mysk
// (MIT, see LICENSE-Loupe.txt), changed for the Mac.
import CFNetwork
import Foundation
import Network
import SystemConfiguration
import dnssd

/// Set by onlyvpn.sh when it starts this behind its wall: the port that leads to the VPN app, the addresses that were
/// confirmed, and what is open: files and servers always, the rest if it was switched on
let wallHere: (port: Int, confirmed: [String], opened: Set<String>)? = {
    let set = ProcessInfo.processInfo.environment
    return set["ONLYVPN_PORT"].flatMap(Int.init).map { ($0, (set["ONLYVPN_VPN"] ?? "").split(separator: ",").map(String.init), Set((set["ONLYVPN_OPEN"] ?? "").split(separator: " ").map(String.init))) }
}()

func cardAddresses() -> [CardAddress] {
    var head: UnsafeMutablePointer<ifaddrs>?
    guard getifaddrs(&head) == 0 else { return [] }
    defer { freeifaddrs(head) }
    var found: [CardAddress] = [], cursor = head
    while let node = cursor {
        cursor = node.pointee.ifa_next
        guard let sa = node.pointee.ifa_addr, Int32(node.pointee.ifa_flags) & IFF_UP != 0 else { continue }
        let family = Int32(sa.pointee.sa_family); guard family == AF_INET || family == AF_INET6 else { continue }
        var text = [CChar](repeating: 0, count: Int(NI_MAXHOST))
        guard getnameinfo(sa, socklen_t(sa.pointee.sa_len), &text, socklen_t(text.count), nil, 0, NI_NUMERICHOST) == 0 else { continue }
        found.append(CardAddress(card: String(cString: node.pointee.ifa_name), address: String(cString: text)))
    }
    return found
}
/// The connections of System Settings > Network that have a card, and whether IPv6 is on there
func networkServices() -> [Service] {
    let tool = "/usr/sbin/networksetup"
    return servicesIn(run(tool, "-listnetworkserviceorder")).filter { !$0.card.isEmpty }.map { s in Service(name: s.name, card: s.card, six: run(tool, "-getinfo", s.name).range(of: #"(?m)^IPv6: (Automatic|Manual)"#, options: .regularExpression) != nil) }
}
/// Tunnels that macOS names in its proxy settings, which is how apps tell that a VPN is on
func vpnSigns() -> (tunnels: [String], proxy: String?) {
    let all = CFNetworkCopySystemProxySettings()?.takeRetainedValue() as? [String: Any] ?? [:]
    let scoped = (all["__SCOPED__"] as? [String: Any] ?? [:]).keys.filter { key in ["tap", "tun", "ppp", "ipsec"].contains { key.contains($0) } }
    var proxy: String?
    for kind in ["HTTPS", "SOCKS", "HTTP"] where all[kind + "Enable"] as? Int == 1 {
        proxy = "\(all[kind + "Proxy"] as? String ?? "?"):\(all[kind + "Port"] as? Int ?? 0)"; break
    }
    return (scoped.sorted(), proxy)
}

// ---------- what macOS keeps about the network ----------
func stored(_ pattern: String) -> [(key: String, value: [String: Any])] {
    (SCDynamicStoreCopyKeyList(nil, pattern as CFString) as? [String] ?? []).sorted().compactMap { key in (SCDynamicStoreCopyValue(nil, key as CFString) as? [String: Any]).map { (key, $0) } }
}
func namesOfCards() -> [String: String] {
    var names = ["lo0": "this Mac to itself", "awdl0": "AirDrop", "llw0": "AirPlay and Continuity", "bridge0": "Thunderbolt", "ap1": "Wi-Fi sharing"]
    for card in SCNetworkInterfaceCopyAll() as? [SCNetworkInterface] ?? [] {
        if let bsd = SCNetworkInterfaceGetBSDName(card) as String?, let name = SCNetworkInterfaceGetLocalizedDisplayName(card) as String? { names[bsd] = name }
    }
    return names
}
func namesOfVPNs() -> [String] {
    let kinds = stored("Setup:/Network/Service/[^/]+/Interface").filter { ["VPN", "PPP", "IPSec"].contains($0.value["Type"] as? String ?? "") }
    return unique(kinds.compactMap { SCDynamicStoreCopyValue(nil, String($0.key.dropLast("/Interface".count)) as CFString) as? [String: Any] }.compactMap { $0["UserDefinedName"] as? String })
}

// ---------- the address others see ----------
/// Hands over the first answer, or nothing when time is up
final class Once<T>: @unchecked Sendable {
    private let lock = NSLock(); private var done: CheckedContinuation<T?, Never>?
    init(_ done: CheckedContinuation<T?, Never>) { self.done = done }
    func give(_ value: T?) { lock.lock(); let d = done; done = nil; lock.unlock(); d?.resume(returning: value) }
}
func within<T>(_ seconds: Double, _ start: @escaping (Once<T>) -> Void) async -> T? {
    await withCheckedContinuation { done in
        let once = Once<T>(done); DispatchQueue.global().async { start(once) }
        DispatchQueue.global().asyncAfter(deadline: .now() + seconds) { once.give(nil) }
    }
}
/// How a website sees this Mac, by the way an ordinary app goes
func seen(by site: String, path: String = "/cdn-cgi/trace") async -> Seen? {
    let text: String
    if let port = wallHere?.port {      // as Claude is told to. Apple's own functions do not work here: they would tell the address of the router too
        text = await withCheckedContinuation { done in DispatchQueue.global().async { done.resume(returning: run("/usr/bin/curl", "-s", "-m", "6", "--noproxy", "", "-x", "http://127.0.0.1:\(port)", "https://\(site)\(path)")) } }
    } else {
        let settings = URLSessionConfiguration.ephemeral; settings.timeoutIntervalForRequest = 9; settings.timeoutIntervalForResource = 9
        guard let url = URL(string: "https://\(site)\(path)"), let (data, _) = try? await URLSession(configuration: settings).data(from: url) else { return nil }
        text = String(decoding: data, as: UTF8.self)
    }
    guard let ip = field("ip", of: text) ?? firstAddress(in: text) else { return nil }
    return Seen(site: site, address: ip, country: field("loc", of: text) ?? "")
}
/// The Wi-Fi or Ethernet card that is in use, under any VPN
func realCard() async -> NWInterface? {
    let monitor = NWPathMonitor(); defer { monitor.cancel() }
    return await within(2) { once in
        monitor.pathUpdateHandler = { path in once.give(path.availableInterfaces.first { $0.type == .wifi || $0.type == .wiredEthernet }) }
        monitor.start(queue: DispatchQueue(label: "path"))
    }
}
/// The addresses of the router, which Apple's network functions tell every app
func routerAddresses() -> [String] {
    let path = NWPathMonitor(); path.start(queue: DispatchQueue(label: "gateways")); usleep(300_000); defer { path.cancel() }
    return unique(path.currentPath.gateways.compactMap {
        guard case .hostPort(let host, _) = $0 else { return nil }
        switch host {      // from the bytes: as text it can be just "?" behind the wall, though the bytes tell it all
        case .ipv4(let a): return a.rawValue.map(String.init).joined(separator: ".")
        case .ipv6(let a): var b = [UInt8](a.rawValue), text = [CChar](repeating: 0, count: 64); return inet_ntop(AF_INET6, &b, &text, 64) == nil ? nil : String(cString: text)
        default: return "\(host)" }
    })
}
/// One web page. With a card, over that card only: any app may ask for this, and many VPN apps let it through
func fetch(_ host: String, name: String, path: String, over card: NWInterface?) async -> String? {
    let tls = NWProtocolTLS.Options(); sec_protocol_options_set_tls_server_name(tls.securityProtocolOptions, name)
    let how = NWParameters(tls: tls, tcp: NWProtocolTCP.Options()); how.preferNoProxies = true; if let card { how.requiredInterface = card }
    let connection = NWConnection(host: NWEndpoint.Host(host), port: 443, using: how); defer { connection.cancel() }
    let page: String? = await within(7) { once in
        final class Got { var data = Data() }
        let got = Got()
        func read() {
            connection.receive(minimumIncompleteLength: 1, maximumLength: 65536) { data, _, end, error in
                if let data { got.data.append(data) }
                if end || error != nil || got.data.count > 65536 { once.give(got.data.isEmpty ? nil : String(decoding: got.data, as: UTF8.self)) } else { read() }
            }
        }
        connection.stateUpdateHandler = { state in
            if case .ready = state {
                connection.send(content: Data("GET \(path) HTTP/1.1\r\nHost: \(name)\r\nUser-Agent: curl/8\r\nAccept: */*\r\nConnection: close\r\n\r\n".utf8), completion: .contentProcessed { _ in }); read()
            } else if case .failed = state { once.give(nil) }
        }
        connection.start(queue: DispatchQueue(label: "fetch"))
    }
    return page.flatMap { t in t.range(of: "\r\n\r\n").map { String(t[$0.upperBound...]) } }
}
/// The addresses this Mac has when a connection is tied to its network card. If they differ from the ordinary ones, that is a way around the VPN
func seenOver(_ card: NWInterface) async -> [Seen] {
    async let a = fetch("1.1.1.1", name: "one.one.one.one", path: "/cdn-cgi/trace", over: card), b = fetch("checkip.amazonaws.com", name: "checkip.amazonaws.com", path: "/", over: card)
    async let c = fetch("myip.ipip.net", name: "myip.ipip.net", path: "/", over: card), d = fetch("2606:4700:4700::1111", name: "one.one.one.one", path: "/cdn-cgi/trace", over: card)
    async let e = fetch("ipinfo.io", name: "ipinfo.io", path: "/ip", over: card)
    let (w, x, y, z, i) = await (a, b, c, d, e)
    return [("1.1.1.1", field("ip", of: w)), ("checkip.amazonaws.com", firstAddress(in: x)), ("ipinfo.io", firstAddress(in: i)), ("myip.ipip.net", firstAddress(in: y)), ("IPv6", field("ip", of: z))].compactMap { site, ip in ip.map { Seen(site: site, address: $0, country: "") } }
}
/// What video calls and websites with calls use to learn an address
func callAddress(_ host: String, _ port: UInt16) async -> String? {
    let connection = NWConnection(host: NWEndpoint.Host(host), port: NWEndpoint.Port(rawValue: port)!, using: .udp); defer { connection.cancel() }
    return await within(4) { once in
        connection.stateUpdateHandler = { state in
            guard case .ready = state else { return }
            connection.receiveMessage { data, _, _, _ in once.give(data.flatMap { mappedAddress([UInt8]($0)) }) }
            let ask = Data([0, 1, 0, 0, 0x21, 0x12, 0xa4, 0x42] + (0..<12).map { _ in UInt8.random(in: 0...255) })
            for _ in 0..<2 { connection.send(content: ask, completion: .contentProcessed { _ in }) }
        }
        connection.start(queue: DispatchQueue(label: "call"))
    }
}
/// Many routers tell any device at home the address they have on the internet. macOS asks on an app's behalf
func askRouter(_ card: String) async -> String? {
    final class Asked { var ref: DNSServiceRef?; let once: Once<String>; init(_ o: Once<String>) { once = o } }
    return await within(4) { once in
        let asked = Asked(once), queue = DispatchQueue(label: "router"), context = Unmanaged.passRetained(asked).toOpaque()
        let error = DNSServiceNATPortMappingCreate(&asked.ref, 0, if_nametoindex(card), 0, 0, 0, 0, { _, _, _, error, address, _, _, _, _, context in
            guard error == 0, address != 0, let context else { return }
            Unmanaged<Asked>.fromOpaque(context).takeUnretainedValue().once.give(String(cString: inet_ntoa(in_addr(s_addr: address))))
        }, context)
        guard error == 0, let ref = asked.ref else { once.give(nil); return }
        DNSServiceSetDispatchQueue(ref, queue)
        queue.asyncAfter(deadline: .now() + 4.5) { DNSServiceRefDeallocate(ref); Unmanaged<Asked>.fromOpaque(context).release() }
    }
}
