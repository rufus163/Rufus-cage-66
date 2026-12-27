// What a Mac app like Claude can find out without asking for any permission.
// `Facts` is what this Mac answers; `findings` says what it means, and is tested with made-up Macs (see Tests.swift).
// cardAddresses and vpnSigns are from Loupe by Mysk (MIT, see LICENSE-Loupe.txt), changed for the Mac.
import AppKit
import Carbon
import CoreWLAN
import IOKit
import Network
import Security
import SwiftUI
import SystemConfiguration

// ---------- what a finding is ----------
enum Level: Int, CaseIterable, Comparable {
    case real, hint, fine
    static func < (a: Level, b: Level) -> Bool { a.rawValue < b.rawValue }
    var title: String {
        switch self {
        case .real: return "Gives away your real connection"
        case .hint: return "Says something about you"
        case .fine: return "Harmless"
        }
    }
    var symbol: String { switch self { case .real: return "exclamationmark.octagon.fill"; case .hint: return "eye.fill"; case .fine: return "checkmark.circle.fill" } }
    var color: Color { switch self { case .real: return .red; case .hint: return .orange; case .fine: return .green } }
}
enum Category: String, CaseIterable, Identifiable {
    case connection, network, place, person, files, apps, mac, claude
    var id: String { rawValue }
    var title: String {
        switch self {
        case .connection: return "Internet Address"; case .network: return "Network & VPN"; case .place: return "Language & Region"; case .person: return "Name & Accounts"
        case .files: return "Private Files"; case .apps: return "Installed Apps"; case .mac: return "This Mac"; case .claude: return "The Claude App"
        }
    }
    var subtitle: String {
        switch self {
        case .connection: return "Your real address, and ways around your VPN"; case .network: return "Network cards, VPN signs, Wi-Fi and name servers"
        case .place: return "Hints of where you live"; case .person: return "Your name and e-mail addresses"; case .files: return "Files that macOS does not ask about"
        case .apps: return "What is in your Applications folder"; case .mac: return "Serial number, model and system"; case .claude: return "What it may do on this Mac"
        }
    }
    var symbol: String {
        switch self {
        case .connection: return "globe"; case .network: return "network"; case .place: return "character.bubble"; case .person: return "person.crop.circle"
        case .files: return "lock.open"; case .apps: return "square.grid.3x3"; case .mac: return "laptopcomputer"; case .claude: return "app.badge"
        }
    }
}
struct Finding: Identifiable {
    let category: Category, level: Level, title: String, value: String, why: String
    let short: String      // for the report, without what is private
    var tags: [String] = []
    var id: String { "\(category.rawValue)/\(title)/\(value)" }
}

// ---------- network cards and their addresses ----------
struct CardAddress: Equatable { let card: String, address: String; var six: Bool { address.contains(":") } }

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
/// An address that is yours alone on the internet, rather than one that every home network uses
func isPublic(_ address: String) -> Bool {
    if address.contains(":") {
        guard let first = UInt16(address.split(separator: ":", omittingEmptySubsequences: false)[0], radix: 16) else { return false }
        return first & 0xe000 == 0x2000
    }
    let n = address.split(separator: ".").compactMap { Int($0) }; guard n.count == 4 else { return false }
    switch (n[0], n[1]) {
    case (0, _), (10, _), (127, _), (169, 254), (192, 168), (172, 16...31), (100, 64...127), (198, 18...19), (224..., _): return false
    default: return true
    }
}
func isTunnel(_ card: String) -> Bool { ["utun", "tun", "tap", "ppp", "ipsec"].contains { card.hasPrefix($0) } }
func order(_ card: String) -> Int { card.hasPrefix("en") ? 0 : isTunnel(card) ? 1 : 2 }
func meaning(_ a: CardAddress) -> String {
    let near = a.address.lowercased().hasPrefix("fe80")
    if a.card.hasPrefix("lo") { return "Your Mac talking to itself. The same on every Mac." }
    if isTunnel(a.card) { return near ? "Made up by macOS for one of its own tunnels." : isPublic(a.address) ? "Given to you by your VPN." : "Made up by your VPN app. It shows that a VPN is on, and nothing about you." }
    if near { return "Only works between devices right next to each other." }
    return "Only works inside your home. Many homes use the same numbers."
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

// ---------- the address others see ----------
func field(_ name: String, of text: String?) -> String? {
    text?.split(whereSeparator: \.isNewline).first { $0.hasPrefix(name + "=") }.map { String($0.dropFirst(name.count + 1)) }
}
func firstAddress(in text: String?) -> String? {
    guard let text, let r = text.range(of: #"(?<![\d.])(\d{1,3}\.){3}\d{1,3}(?![\d.])"#, options: .regularExpression) else { return nil }
    return String(text[r])
}
struct Seen { let address: String, country: String }
/// How Claude's own servers see this Mac, by the way an ordinary app goes
func seenByClaude() async -> Seen? {
    let settings = URLSessionConfiguration.ephemeral; settings.timeoutIntervalForRequest = 10
    guard let (data, _) = try? await URLSession(configuration: settings).data(from: URL(string: "https://claude.ai/cdn-cgi/trace")!) else { return nil }
    let text = String(decoding: data, as: UTF8.self); guard let ip = field("ip", of: text) else { return nil }
    return Seen(address: ip, country: field("loc", of: text) ?? "?")
}
/// The Wi-Fi or Ethernet card that is in use, under any VPN
func realCard() async -> NWInterface? {
    await withCheckedContinuation { done in
        let monitor = NWPathMonitor(), queue = DispatchQueue(label: "path"); var open = true
        func finish(_ card: NWInterface?) { guard open else { return }; open = false; monitor.cancel(); done.resume(returning: card) }
        monitor.pathUpdateHandler = { path in finish(path.availableInterfaces.first { $0.type == .wifi || $0.type == .wiredEthernet }) }
        monitor.start(queue: queue); queue.asyncAfter(deadline: .now() + 2) { finish(nil) }
    }
}
/// One web page, fetched over that card only. Any app may ask for this, and most VPN apps let it through
func fetch(_ host: String, name: String, path: String, over card: NWInterface) async -> String? {
    let tls = NWProtocolTLS.Options(); sec_protocol_options_set_tls_server_name(tls.securityProtocolOptions, name)
    let how = NWParameters(tls: tls, tcp: NWProtocolTCP.Options()); how.requiredInterface = card; how.preferNoProxies = true
    let connection = NWConnection(host: NWEndpoint.Host(host), port: 443, using: how), queue = DispatchQueue(label: "fetch")
    return await withCheckedContinuation { done in
        var open = true, got = Data()
        func finish() { guard open else { return }; open = false; connection.cancel(); done.resume(returning: got.isEmpty ? nil : String(decoding: got, as: UTF8.self)) }
        func read() {
            connection.receive(minimumIncompleteLength: 1, maximumLength: 65536) { data, _, end, error in
                if let data { got.append(data) }
                if end || error != nil || got.count > 65536 { finish() } else { read() }
            }
        }
        connection.stateUpdateHandler = { state in
            if case .ready = state {
                connection.send(content: Data("GET \(path) HTTP/1.1\r\nHost: \(name)\r\nUser-Agent: curl/8\r\nAccept: */*\r\nConnection: close\r\n\r\n".utf8), completion: .contentProcessed { _ in }); read()
            } else if case .failed = state { finish() }
        }
        connection.start(queue: queue); queue.asyncAfter(deadline: .now() + 7) { finish() }
    }
}
/// The address this Mac has when a connection goes around the VPN
func aroundVPN(_ card: NWInterface) async -> String? {
    let body = { (t: String?) -> String? in t.flatMap { t in t.range(of: "\r\n\r\n").map { String(t[$0.upperBound...]) } } }
    async let a = fetch("1.1.1.1", name: "one.one.one.one", path: "/cdn-cgi/trace", over: card)
    async let b = fetch("checkip.amazonaws.com", name: "checkip.amazonaws.com", path: "/", over: card)
    async let c = fetch("myip.ipip.net", name: "myip.ipip.net", path: "/", over: card)
    let (x, y, z) = await (a, b, c)
    return field("ip", of: body(x)) ?? firstAddress(in: body(y)) ?? firstAddress(in: body(z))
}

// ---------- small questions to macOS ----------
func sysctl(_ name: String) -> String? {
    var size = 0; guard sysctlbyname(name, nil, &size, nil, 0) == 0, size > 0 else { return nil }
    var text = [CChar](repeating: 0, count: size); return sysctlbyname(name, &text, &size, nil, 0) == 0 ? String(cString: text) : nil
}
func platform(_ key: String) -> String? {
    let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPlatformExpertDevice")); guard service != 0 else { return nil }
    defer { IOObjectRelease(service) }
    return IORegistryEntryCreateCFProperty(service, key as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue() as? String
}
func nameServers() -> [String] {
    var all: [String] = []
    for key in SCDynamicStoreCopyKeyList(nil, "State:/Network/(Global|Service/[^/]+)/DNS" as CFString) as? [String] ?? [] {
        let entry = SCDynamicStoreCopyValue(nil, key as CFString) as? [String: Any]
        for address in entry?["ServerAddresses"] as? [String] ?? [] where !all.contains(address) { all.append(address) }
    }
    return all
}
func keyboardNames() -> [String] {
    let want = [kTISPropertyInputSourceCategory as String: kTISCategoryKeyboardInputSource as Any] as CFDictionary
    let list = TISCreateInputSourceList(want, false)?.takeRetainedValue() as? [TISInputSource] ?? []
    return list.compactMap { TISGetInputSourceProperty($0, kTISPropertyLocalizedName).map { Unmanaged<CFString>.fromOpaque($0).takeUnretainedValue() as String } }
}
func gitIdentity(_ text: String?) -> String? {
    guard let text else { return nil }
    let parts = ["name", "email"].compactMap { key in
        text.split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) }
            .first { $0.range(of: "^\(key)\\s*=", options: [.regularExpression, .caseInsensitive]) != nil }?
            .split(separator: "=", maxSplits: 1).last.map { $0.trimmingCharacters(in: .whitespaces) }
    }
    return parts.isEmpty ? nil : parts.joined(separator: ", ")
}
func appleAccount() -> String? {
    let file = NSDictionary(contentsOfFile: NSHomeDirectory() + "/Library/Preferences/MobileMeAccounts.plist")
    let accounts = (file?["Accounts"] as? [[String: Any]] ?? []).compactMap { a -> String? in
        let parts = [a["DisplayName"] as? String, a["AccountID"] as? String].compactMap { $0 }; return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }
    return accounts.isEmpty ? nil : accounts.joined(separator: "; ")
}
/// Looks whether they could be opened, and does not open them
func openFiles() -> [String] {
    [("SSH folder", ".ssh"), ("AWS login", ".aws/credentials"), ("GitHub login", ".config/gh/hosts.yml"), ("Terminal history", ".zsh_history"), ("Terminal history (bash)", ".bash_history"),
     ("Chrome history", "Library/Application Support/Google/Chrome/Default/History"), ("Edge history", "Library/Application Support/Microsoft Edge/Default/History"),
     ("Brave history", "Library/Application Support/BraveSoftware/Brave-Browser/Default/History"), ("Firefox profiles", "Library/Application Support/Firefox/Profiles")]
        .filter { access(NSHomeDirectory() + "/" + $0.1, R_OK) == 0 }.map(\.0)
}
struct ClaudeApp { let version: String, sandboxed: Bool, mayAsk: [String] }
func claudeApp() -> ClaudeApp? {
    guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.anthropic.claudefordesktop") else { return nil }
    var code: SecStaticCode?, info: CFDictionary?
    SecStaticCodeCreateWithPath(url as CFURL, [], &code)
    if let code { SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSRequirementInformation), &info) }
    let rights = (info as? [String: Any])?[kSecCodeInfoEntitlementsDict as String] as? [String: Any], about = Bundle(url: url)?.infoDictionary ?? [:]
    let asks = about.keys.filter { $0.hasPrefix("NS") && $0.hasSuffix("UsageDescription") }.map { key in      // NSMicrophoneUsageDescription: Microphone
        key.dropFirst(2).dropLast(16).replacingOccurrences(of: "([a-z])([A-Z])", with: "$1 $2", options: .regularExpression)
    }
    return ClaudeApp(version: about["CFBundleShortVersionString"] as? String ?? "?", sandboxed: rights?["com.apple.security.app-sandbox"] as? Bool ?? false, mayAsk: asks.sorted())
}

// ---------- everything at once ----------
struct Facts {
    var cards: [CardAddress] = [], seen: Seen?, around: String?, card: String?, wifiCard = false, dns: [String] = [], tunnels: [String] = [], proxy: String?
    var hasWifi = false, wifiName: String?, wifiCountry: String?, zone = "", region = "", languages: [String] = [], keyboards: [String] = []
    var apple: String?, fullName = "", userName = "", git: String?, computer = "", files: [String] = [], apps: [String] = []
    var serial: String?, hardware: String?, model = "", chip = "", memory = 0, system = "", claude: ClaudeApp?

    @MainActor static func gather() async -> Facts {
        var f = Facts(); let home = NSHomeDirectory(), vpn = vpnSigns(), wifi = CWWiFiClient.shared().interface()
        async let seen = seenByClaude()
        f.cards = cardAddresses(); f.dns = nameServers(); f.tunnels = vpn.tunnels; f.proxy = vpn.proxy
        f.hasWifi = wifi != nil; f.wifiName = wifi?.ssid(); f.wifiCountry = wifi?.countryCode()
        f.zone = TimeZone.current.identifier; f.region = Locale.current.region?.identifier ?? "?"; f.languages = Locale.preferredLanguages; f.keyboards = unique(keyboardNames())
        f.apple = appleAccount(); f.fullName = NSFullUserName(); f.userName = NSUserName(); f.git = gitIdentity(try? String(contentsOfFile: home + "/.gitconfig", encoding: .utf8))
        f.computer = SCDynamicStoreCopyComputerName(nil, nil) as String? ?? sysctl("kern.hostname") ?? "?"; f.files = openFiles()
        f.apps = unique(["/Applications", home + "/Applications"].flatMap { (try? FileManager.default.contentsOfDirectory(atPath: $0)) ?? [] }.filter { $0.hasSuffix(".app") }.map { String($0.dropLast(4)) }).sorted()
        f.serial = platform("IOPlatformSerialNumber"); f.hardware = platform("IOPlatformUUID"); f.model = sysctl("hw.model") ?? "?"; f.chip = sysctl("machdep.cpu.brand_string") ?? "?"
        f.memory = Int(ProcessInfo.processInfo.physicalMemory >> 30); f.system = ProcessInfo.processInfo.operatingSystemVersionString; f.claude = claudeApp()
        if let card = await realCard() { f.card = card.name; f.wifiCard = card.type == .wifi; f.around = await aroundVPN(card) }
        f.seen = await seen
        return f
    }
}
func unique(_ all: [String]) -> [String] { var had = Set<String>(); return all.filter { had.insert($0).inserted } }

// ---------- what it means ----------
let publicNameServers: Set<String> = ["1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9", "223.5.5.5", "223.6.6.6", "119.29.29.29", "114.114.114.114",
                                      "2606:4700:4700::1111", "2606:4700:4700::1001", "2001:4860:4860::8888", "2001:4860:4860::8844", "2400:3200::1", "2400:3200:baba::1"]
func findings(_ f: Facts) -> [Finding] {
    var all: [Finding] = []
    func add(_ category: Category, _ level: Level, _ title: String, _ value: String, _ why: String, short: String, tags: [String] = []) {
        all.append(Finding(category: category, level: level, title: title, value: value, why: why, short: short, tags: tags))
    }
    // internet address
    let own = f.cards.filter { isPublic($0.address) && !isTunnel($0.card) }, six = own.filter(\.six), four = own.filter { !$0.six }
    let vpn = !f.tunnels.isEmpty || f.proxy != nil || f.cards.contains { isTunnel($0.card) && !$0.address.lowercased().hasPrefix("fe80") }
    if let seen = f.seen {
        if !vpn {      // compared with nothing, as a provider can have several addresses for one home
            add(.connection, .real, "What Claude's servers see", "\(seen.address)  (\(seen.country))", "No VPN is on here, so this is your own address, unless your router has a VPN.", short: "no VPN, \(seen.country)")
        } else if seen.address == f.around || own.contains(where: { $0.address == seen.address }) {
            add(.connection, .real, "What Claude's servers see", "\(seen.address)  (\(seen.country))", "This is your own address, not a VPN's.", short: "own address, \(seen.country)")
        } else {
            add(.connection, .fine, "What Claude's servers see", "\(seen.address)  (\(seen.country))",
                f.around == nil && own.isEmpty ? "This should be your VPN's address. Your own could not be found out to compare." : "Not your own address, so your VPN is doing its work.", short: "\(f.around == nil && own.isEmpty ? "not compared" : "VPN"), \(seen.country)")
        }
    } else { add(.connection, .fine, "What Claude's servers see", "claude.ai does not answer", "There is no connection to it right now.", short: "no answer") }
    if six.isEmpty { add(.connection, .fine, "Public IPv6 address", "none", "There is none on your network cards, so no app can read one.", short: "none") }
    else {
        add(.connection, .real, "Public IPv6 address", six.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"),
            "Yours alone, and any app can read it, VPN or not. It names your internet provider and roughly where you live.", short: "\(six.count) on \(Set(six.map(\.card)).sorted().joined(separator: ", "))")
    }
    if !four.isEmpty { add(.connection, .real, "Public IPv4 address", four.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"), "This Mac is on the internet without a router in between, and any app can read its address.", short: "\(four.count)") }
    if !vpn { }      // nothing to go around
    else if let around = f.around, around != f.seen?.address {
        add(.connection, .real, "Your address around the VPN", around,
            "An app can tie a connection to your \(f.wifiCard ? "Wi-Fi" : "network") card, \(f.card ?? "?"). It then skips the VPN and learns your real address. A website cannot do this, and an app has to do it on purpose.", short: "reachable over \(f.card ?? "?")")
    } else if f.around == nil, f.card != nil {
        add(.connection, .fine, "Your address around the VPN", "not reachable", "A connection tied to your network card got no answer, so an app does not learn your real address this way.", short: "not reachable")
    }
    // network and VPN
    if !f.tunnels.isEmpty { add(.network, .fine, "VPN is on", f.tunnels.joined(separator: ", "), "Any app can see that a VPN is on, but not who or where you are from it.", short: f.tunnels.joined(separator: ", "), tags: f.tunnels) }
    if let proxy = f.proxy { add(.network, .fine, "System proxy", proxy, "Set by your VPN app. It shows that you use one.", short: proxy) }
    let provider = f.dns.filter { isPublic($0) && !publicNameServers.contains($0) }
    if !f.dns.isEmpty {
        add(.network, provider.isEmpty ? .fine : .hint, "Name servers", f.dns.joined(separator: ", "),
            provider.isEmpty ? "Your router, your VPN app or a service that many people use." : "\(provider.joined(separator: " and ")) probably \(provider.count == 1 ? "belongs" : "belong") to your internet provider, which says which one you have.",
            short: provider.isEmpty ? "\(f.dns.count), none of a provider" : "\(provider.count) probably of a provider", tags: f.dns)
    }
    if let name = f.wifiName { add(.network, .hint, "Wi-Fi name", name, "Wi-Fi names are listed on public maps, so a name can be looked up to find a home.", short: "readable") }
    else if f.hasWifi { add(.network, .fine, "Wi-Fi name", "hidden by macOS", "Apps only get it if you allow them your location.", short: "hidden") }
    if let country = f.wifiCountry, !country.isEmpty { add(.network, .hint, "Wi-Fi country", country, "The country your Wi-Fi is set to, which it takes from the routers around you.", short: country) }
    for a in f.cards.filter({ !own.contains($0) }).sorted(by: { (order($0.card), $0.card) < (order($1.card), $1.card) }) { add(.network, .fine, "\(a.card) \(a.six ? "IPv6" : "IPv4")", a.address, meaning(a), short: "") }
    // language and region
    add(.place, .hint, "Time zone", f.zone, "Follows where your Mac is, unless you set it by hand. Websites get it too.", short: f.zone)
    add(.place, .hint, "Region", f.region, "From System Settings > General > Language & Region.", short: f.region)
    add(.place, .hint, "Languages", f.languages.joined(separator: ", "), "In your order of preference. Websites get them too.", short: f.languages.joined(separator: ", "), tags: f.languages)
    if !f.keyboards.isEmpty { add(.place, .hint, "Keyboards", f.keyboards.joined(separator: ", "), "Which languages you type in.", short: f.keyboards.joined(separator: ", "), tags: f.keyboards) }
    // name and accounts
    if let apple = f.apple { add(.person, .hint, "Apple Account", apple, "The name and e-mail address of your iCloud account are in a file that any app like Claude can open.", short: "readable") }
    add(.person, .hint, "Your name on this Mac", "\(f.fullName)  (\(f.userName))", "Also part of the path of every file you open in an app.", short: "readable")
    if let git = f.git { add(.person, .hint, "Name and e-mail in Git", git, "From .gitconfig in your home folder.", short: "readable") }
    // files, apps, Mac
    if f.files.isEmpty { add(.files, .fine, "Private files without a lock", "none found", "None of the usual ones are there.", short: "none") }
    else { add(.files, .hint, "Private files without a lock", f.files.joined(separator: ", "), "macOS asks before an app opens Documents, Desktop or Photos, but not for these. This check has not opened them.", short: f.files.joined(separator: ", "), tags: f.files) }
    add(.apps, .hint, "Apps you have", "\(f.apps.count)", "The list says a lot about a person. It also names your VPN app.", short: "\(f.apps.count)", tags: f.apps)
    add(.mac, .fine, "Name of the Mac", f.computer, "Only says something if your own name is in it.", short: "readable")
    if let serial = f.serial { add(.mac, .fine, "Serial number", serial, "Never changes, so it recognises this Mac, also after a new installation. It does not say who or where you are.", short: "readable") }
    if let hardware = f.hardware { add(.mac, .fine, "Hardware ID", hardware, "The same as above, in another form.", short: "readable") }
    add(.mac, .fine, "Model", "\(f.model), \(f.chip), \(f.memory) GB", "The same as on very many other Macs.", short: "\(f.model)")
    add(.mac, .fine, "System", "macOS \(f.system)", "The same as on very many other Macs.", short: "\(f.system)")
    // the app
    if let app = f.claude {
        add(.claude, .fine, "Version", app.version, "The Claude app that is installed here.", short: app.version)
        if app.sandboxed { add(.claude, .fine, "App sandbox", "on", "Apple's app sandbox limits it, so it can read less than this shows.", short: "on") }
        else { add(.claude, .hint, "App sandbox", "off", "Usual for apps from outside the App Store. It means that Claude can read everything shown here without asking.", short: "off") }
        if !app.mayAsk.isEmpty { add(.claude, .fine, "May ask you for", app.mayAsk.joined(separator: ", "), "It gets these only if you choose Allow. System Settings > Privacy & Security has the list.", short: app.mayAsk.joined(separator: ", "), tags: app.mayAsk) }
    } else { add(.claude, .fine, "Claude", "not installed", "Any ordinary Mac app can read what is shown here.", short: "not installed") }
    return all
}
func verdict(_ all: [Finding]) -> String {
    switch all.filter({ $0.level == .real }).count {
    case 0: return "Nothing gives away your real connection"
    case 1: return "One thing gives away your real connection"
    case let n: return "\(n) things give away your real connection"
    }
}
func report(_ all: [Finding], full: Bool = false) -> String {
    var lines = ["Claude Check: \(verdict(all))"]
    for level in Level.allCases {
        lines += ["", level.title]
        lines += all.filter { $0.level == level && (full || !$0.short.isEmpty) }.map { "  \($0.title): \(full ? ($0.tags.isEmpty ? $0.value : $0.tags.joined(separator: ", ")).replacingOccurrences(of: "\n", with: ", ") : $0.short)" }
    }
    return lines.joined(separator: "\n")
}
