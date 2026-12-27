#!/bin/bash
# Claude Check: shows what a Mac app like Claude can find out about you without asking for any permission.
#
#   bash claude-check.sh        builds "Claude Check" on this Mac, puts it in your Applications folder and opens it
#
# After that, open it like any app. It changes nothing on your Mac and keeps nothing. To see your address the way others see
# it, it asks claude.ai, 1.1.1.1, Amazon and myip.ipip.net, and nothing else is sent. Not made by Anthropic.
#
# Parts of the network check are from Loupe by Mysk, https://github.com/mysk-research/loupe:
#
#   MIT License. Copyright (c) 2026 Mysk
#
#   Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
#   documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
#   rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
#   persons to whom the Software is furnished to do so, subject to the following conditions:
#
#   The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
#   Software.
#
#   THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
#   WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
#   COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
#   OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
set -euo pipefail
[ "$(uname -s)" = Darwin ] || { echo "This is for macOS." >&2; exit 1; }
xcrun --find swiftc >/dev/null 2>&1 || { xcode-select --install 2>/dev/null || true
  echo "This needs Apple's free command line tools. Choose Install in the window that opened, and run this again when it is done." >&2; exit 1; }

to="${1:-$HOME/Applications}"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
app="$tmp/Claude Check.app"; mkdir -p "$to" "$app/Contents/MacOS"
cat > "$tmp/ClaudeCheck.swift" <<'SWIFT'
import AppKit
import Carbon
import CoreWLAN
import IOKit
import Network
import Security
import SwiftUI
import SystemConfiguration

// ---------- what a finding is ----------
enum Level: Int, CaseIterable {
    case real, hint, fine
    var title: String {
        switch self {
        case .real: return "Gives away your real internet connection"
        case .hint: return "Says something about you or where you live"
        case .fine: return "Harmless, or the same for every app"
        }
    }
    var symbol: String { switch self { case .real: return "exclamationmark.octagon.fill"; case .hint: return "eye.fill"; case .fine: return "checkmark.circle.fill" } }
    var color: Color { switch self { case .real: return .red; case .hint: return .orange; case .fine: return .green } }
}
struct Finding: Identifiable {
    let id = UUID()
    let level: Level, title: String, value: String, why: String
    let short: String      // for the report, without what is private
    init(_ level: Level, _ title: String, _ value: String, _ why: String, short: String) {
        self.level = level; self.title = title; self.value = value; self.why = why; self.short = short
    }
}

// ---------- network cards and their addresses (after Loupe's IfAddrsHelper) ----------
struct CardAddress { let card: String, address: String, six: Bool }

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
        found.append(CardAddress(card: String(cString: node.pointee.ifa_name), address: String(cString: text), six: family == AF_INET6))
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

/// Tunnels that macOS names in its proxy settings, which is how apps tell that a VPN is on (after Loupe's vpnStatus)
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
/// How Claude's own servers see this Mac, by the way an ordinary app goes
func seenByClaude() async -> (address: String, country: String)? {
    let settings = URLSessionConfiguration.ephemeral; settings.timeoutIntervalForRequest = 10
    guard let (data, _) = try? await URLSession(configuration: settings).data(from: URL(string: "https://claude.ai/cdn-cgi/trace")!) else { return nil }
    let text = String(decoding: data, as: UTF8.self); guard let ip = field("ip", of: text) else { return nil }
    return (ip, field("loc", of: text) ?? "?")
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
        func finish(_ text: String?) { guard open else { return }; open = false; connection.cancel(); done.resume(returning: text) }
        func read() {
            connection.receive(minimumIncompleteLength: 1, maximumLength: 65536) { data, _, end, error in
                if let data { got.append(data) }
                if end || error != nil || got.count > 65536 { finish(got.isEmpty ? nil : String(decoding: got, as: UTF8.self)) } else { read() }
            }
        }
        connection.stateUpdateHandler = { state in
            if case .ready = state {
                connection.send(content: Data("GET \(path) HTTP/1.1\r\nHost: \(name)\r\nUser-Agent: curl/8\r\nAccept: */*\r\nConnection: close\r\n\r\n".utf8), completion: .contentProcessed { _ in }); read()
            } else if case .failed = state { finish(nil) }
        }
        connection.start(queue: queue); queue.asyncAfter(deadline: .now() + 7) { finish(got.isEmpty ? nil : String(decoding: got, as: UTF8.self)) }
    }
}
/// The address this Mac has when a connection goes around the VPN
func aroundVPN(_ card: NWInterface) async -> String? {
    let body = { (t: String?) -> String? in t?.range(of: "\r\n\r\n").map { String(t![$0.upperBound...]) } }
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
func keyboards() -> [String] {
    let want = [kTISPropertyInputSourceCategory as String: kTISCategoryKeyboardInputSource as Any] as CFDictionary
    let list = TISCreateInputSourceList(want, false)?.takeRetainedValue() as? [TISInputSource] ?? []
    return list.compactMap { TISGetInputSourceProperty($0, kTISPropertyLocalizedName).map { Unmanaged<CFString>.fromOpaque($0).takeUnretainedValue() as String } }
}
func gitIdentity() -> String? {
    guard let text = try? String(contentsOfFile: NSHomeDirectory() + "/.gitconfig", encoding: .utf8) else { return nil }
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
struct ClaudeApp { let version: String, sandboxed: Bool }
func claudeApp() -> ClaudeApp? {
    guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.anthropic.claudefordesktop") else { return nil }
    var code: SecStaticCode?, info: CFDictionary?
    SecStaticCodeCreateWithPath(url as CFURL, [], &code)
    if let code { SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSRequirementInformation), &info) }
    let rights = (info as? [String: Any])?[kSecCodeInfoEntitlementsDict as String] as? [String: Any]
    return ClaudeApp(version: Bundle(url: url)?.infoDictionary?["CFBundleShortVersionString"] as? String ?? "?", sandboxed: rights?["com.apple.security.app-sandbox"] as? Bool ?? false)
}

// ---------- the check ----------
@MainActor func check() async -> [Finding] {
    var all: [Finding] = []
    func add(_ level: Level, _ title: String, _ value: String, _ why: String, short: String) { all.append(Finding(level, title, value, why, short: short)) }
    let home = NSHomeDirectory(), cards = cardAddresses(), vpn = vpnSigns()

    // your connection
    let real = cards.filter { isPublic($0.address) && !isTunnel($0.card) }, six = real.filter(\.six), four = real.filter { !$0.six }
    if six.isEmpty { add(.fine, "Public IPv6 address", "none", "There is none on your network cards, so no app can read one.", short: "none") }
    else {
        add(.real, "Public IPv6 address", six.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"),
            "Yours alone, and any app can read it, VPN or not. It names your internet provider and roughly where you live.", short: "\(six.count) on \(Set(six.map(\.card)).sorted().joined(separator: ", "))")
    }
    if !four.isEmpty {
        add(.real, "Public IPv4 address", four.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"), "This Mac is on the internet without a router in between, and any app can read its address.", short: "\(four.count)")
    }
    async let claudeSees = seenByClaude()
    let card = await realCard(); var around: String?
    if let card { around = await aroundVPN(card) }
    let seen = await claudeSees
    if let seen {
        if seen.address == around || real.contains(where: { $0.address == seen.address }) {
            add(.real, "What Claude's servers see", "\(seen.address)  (\(seen.country))", "This is your own address, not a VPN's.", short: "own address, \(seen.country)")
        } else {
            add(.fine, "What Claude's servers see", "\(seen.address)  (\(seen.country))", around == nil ? "This should be your VPN's address. Your own could not be found out to compare." : "Your VPN's address, not your own.", short: "\(around == nil ? "not compared" : "VPN"), \(seen.country)")
        }
    } else { add(.fine, "What Claude's servers see", "claude.ai does not answer", "There is no connection to it right now.", short: "no answer") }
    if let around, around != seen?.address {
        add(.real, "Your address around the VPN", around, "An app can tie a connection to your \(card?.type == .wifi ? "Wi-Fi" : "network") card (\(card?.name ?? "?")). It then skips the VPN and learns your real address. Websites cannot do this. An app has to do it on purpose.", short: "reachable over \(card?.name ?? "?")")
    } else if around == nil, card != nil {
        add(.fine, "Your address around the VPN", "not reachable", "A connection tied to your network card got no answer, so an app would not learn your real address this way.", short: "not reachable")
    }
    let known: Set<String> = ["1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9", "223.5.5.5", "223.6.6.6", "119.29.29.29", "114.114.114.114", "2606:4700:4700::1111", "2001:4860:4860::8888"]
    let dns = nameServers(), provider = dns.filter { isPublic($0) && !known.contains($0) }
    if !dns.isEmpty {
        add(provider.isEmpty ? .fine : .hint, "Name servers", dns.joined(separator: "\n"),
            provider.isEmpty ? "Your router, your VPN app or a service that many people use." : "One of them probably belongs to your internet provider, so it says which one you have.", short: provider.isEmpty ? "\(dns.count), none of a provider" : "\(provider.count) probably of a provider")
    }
    if !vpn.tunnels.isEmpty || vpn.proxy != nil {
        let what = (vpn.tunnels + [vpn.proxy.map { "system proxy \($0)" }].compactMap { $0 }).joined(separator: ", ")
        add(.fine, "That you use a VPN", what, "Any app can see that a VPN is on, but not who or where you are from it. Millions of people use one for work.", short: what)
    }
    if let wifi = CWWiFiClient.shared().interface() {
        if let name = wifi.ssid() { add(.hint, "Wi-Fi name", name, "Wi-Fi names are listed on public maps, so a name can be looked up to find a home.", short: "readable") }
        else { add(.fine, "Wi-Fi name", "hidden by macOS", "Apps only get it if you allow them your location.", short: "hidden") }
        if let country = wifi.countryCode() { add(.hint, "Wi-Fi country", country, "The country your Wi-Fi is set to, which it takes from the routers around you.", short: country) }
    }

    // hints of where you live
    add(.hint, "Time zone", TimeZone.current.identifier, "Follows where your Mac is, unless you set it by hand.", short: TimeZone.current.identifier)
    let region = Locale.current.region?.identifier ?? "?"
    add(.hint, "Region and languages", "\(region); \(Locale.preferredLanguages.joined(separator: ", "))", "From System Settings. Websites get the languages too.", short: "\(region); \(Locale.preferredLanguages.joined(separator: ", "))")
    let keys = keyboards(); if !keys.isEmpty { add(.hint, "Keyboards", keys.joined(separator: ", "), "Which languages you type in.", short: keys.joined(separator: ", ")) }

    // who you are
    if let account = appleAccount() { add(.hint, "Apple Account", account, "The name and e-mail address of your iCloud account are in a file that any app like Claude can open.", short: "readable") }
    add(.hint, "Your name on this Mac", "\(NSFullUserName())  (\(NSUserName()))", "Also part of the path of every file you open in an app.", short: "readable")
    if let git = gitIdentity() { add(.hint, "Name and e-mail in Git", git, "From .gitconfig in your home folder.", short: "readable") }
    let computer = SCDynamicStoreCopyComputerName(nil, nil) as String? ?? sysctl("kern.hostname") ?? "?"
    add(.fine, "Name of the Mac", computer, "Only says something if your own name is in it.", short: "readable")
    let private_: [(String, String)] = [("SSH folder", ".ssh"), ("AWS login", ".aws/credentials"), ("GitHub login", ".config/gh/hosts.yml"), ("Terminal history", ".zsh_history"), ("Terminal history (bash)", ".bash_history"),
        ("Chrome history", "Library/Application Support/Google/Chrome/Default/History"), ("Edge history", "Library/Application Support/Microsoft Edge/Default/History"),
        ("Brave history", "Library/Application Support/BraveSoftware/Brave-Browser/Default/History"), ("Firefox profiles", "Library/Application Support/Firefox/Profiles")]
    let open = private_.filter { access(home + "/" + $0.1, R_OK) == 0 }.map(\.0)      // looks whether they could be opened, and does not open them
    if !open.isEmpty { add(.hint, "Private files without a lock", open.joined(separator: ", "), "macOS asks before an app opens Documents, Desktop or Photos, but not for these. This check has not opened them.", short: open.joined(separator: ", ")) }
    let apps = ["/Applications", home + "/Applications"].flatMap { (try? FileManager.default.contentsOfDirectory(atPath: $0)) ?? [] }.filter { $0.hasSuffix(".app") }.map { String($0.dropLast(4)) }.sorted()
    add(.hint, "Apps you have", "\(apps.count): \(apps.joined(separator: ", "))", "The list says a lot about a person. It also names your VPN app.", short: "\(apps.count)")

    // which Mac this is
    if let serial = platform("IOPlatformSerialNumber") { add(.fine, "Serial number and hardware ID", "\(serial)\n\(platform("IOPlatformUUID") ?? "")", "Never change, so they recognise this Mac, also after a new installation. They do not say who or where you are.", short: "readable") }
    add(.fine, "Kind of Mac", "\(sysctl("hw.model") ?? "?"), \(sysctl("machdep.cpu.brand_string") ?? "?"), \(ProcessInfo.processInfo.physicalMemory >> 30) GB, macOS \(ProcessInfo.processInfo.operatingSystemVersionString)",
        "The same as on very many other Macs.", short: "macOS \(ProcessInfo.processInfo.operatingSystemVersionString)")
    return all.sorted { $0.level.rawValue < $1.level.rawValue }
}
func verdict(_ all: [Finding]) -> String {
    switch all.filter({ $0.level == .real }).count {
    case 0: return "Nothing gives away your real connection"
    case 1: return "One thing gives away your real connection"
    case let n: return "\(n) things give away your real connection"
    }
}
func aboutClaude() -> String {
    guard let app = claudeApp() else { return "The Claude app is not installed. Any ordinary Mac app can read what is below." }
    return "Claude \(app.version) \(app.sandboxed ? "runs in Apple's app sandbox, so it can read less than this shows." : "does not run in Apple's app sandbox, so it can read everything below without asking.")"
}
func report(_ all: [Finding], full: Bool) -> String {
    var lines = ["Claude Check: \(verdict(all))", aboutClaude()]
    for level in Level.allCases {
        lines += ["", level.title]
        lines += all.filter { $0.level == level }.map { "  \($0.title): \(full ? $0.value.replacingOccurrences(of: "\n", with: ", ") : $0.short)" }
    }
    return lines.joined(separator: "\n")
}

// ---------- the window ----------
@MainActor final class Model: ObservableObject {
    @Published var all: [Finding] = []
    @Published var busy = false
    @Published var copied = false
    func run() async { guard !busy else { return }; busy = true; copied = false; all = await check(); busy = false }
}
struct Row: View {
    let finding: Finding
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Image(systemName: finding.level.symbol).foregroundColor(finding.level.color).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 3) {
                Text(finding.title).font(.headline)
                Text(finding.value).font(.system(.body, design: .monospaced)).textSelection(.enabled).lineLimit(6).fixedSize(horizontal: false, vertical: true)
                Text(finding.why).font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 0)
        }.padding(.vertical, 7)
    }
}
struct Page: View {
    @ObservedObject var model: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(model.all.isEmpty ? "Checking..." : verdict(model.all)).font(.title2.bold())
                    Text(aboutClaude()).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
                }
                Spacer()
                if model.busy { ProgressView().controlSize(.small) }
                Button("Check Again") { Task { await model.run() } }.disabled(model.busy)
                Button(model.copied ? "Copied" : "Copy Report") {
                    NSPasteboard.general.clearContents(); NSPasteboard.general.setString(report(model.all, full: false), forType: .string); model.copied = true
                }.disabled(model.all.isEmpty).help("Without your addresses, names and serial number")
            }.padding(18)
            Divider()
            ScrollView {
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(Level.allCases, id: \.rawValue) { level in
                        let part = model.all.filter { $0.level == level }
                        if !part.isEmpty {
                            Text(level.title).font(.title3.bold()).padding(.top, 16).padding(.bottom, 4)
                            ForEach(part) { Row(finding: $0) }
                        }
                    }
                }.frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 18).padding(.bottom, 18)
            }
            Divider()
            Text("This is what an app can read, not what Claude does read. Not made by Anthropic. Network check based on Loupe by Mysk.")
                .font(.caption).foregroundColor(.secondary).padding(.horizontal, 18).padding(.vertical, 8)
        }.frame(minWidth: 620, idealWidth: 720, minHeight: 480, idealHeight: 780)
    }
}
@MainActor final class Delegate: NSObject, NSApplicationDelegate {
    let model = Model(); var window: NSWindow!
    func applicationDidFinishLaunching(_ note: Notification) {
        let menu = NSMenu(), item = NSMenuItem(), sub = NSMenu(), edit = NSMenuItem(), editMenu = NSMenu(title: "Edit")
        sub.addItem(withTitle: "Quit Claude Check", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"); item.submenu = sub; menu.addItem(item)
        editMenu.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c"); edit.submenu = editMenu; menu.addItem(edit); NSApp.mainMenu = menu
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 720, height: 780), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = "Claude Check"; window.contentView = NSHostingView(rootView: Page(model: model)); window.center(); window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        Task { await model.run(); if let to = after("--picture") { try? await Task.sleep(nanoseconds: 800_000_000); picture(to); exit(0) } }
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ app: NSApplication) -> Bool { true }
    func picture(_ path: String) {
        guard let view = window.contentView, let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return }
        view.cacheDisplay(in: view.bounds, to: image); try? image.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path))
    }
}
func after(_ option: String) -> String? { let a = CommandLine.arguments; return a.firstIndex(of: option).flatMap { $0 + 1 < a.count ? a[$0 + 1] : nil } }

@main @MainActor enum Main {
    static let delegate = Delegate()
    static func main() {
        if CommandLine.arguments.contains("--text") {      // in Terminal
            Task { @MainActor in print(report(await check(), full: CommandLine.arguments.contains("--full"))); exit(0) }
            RunLoop.main.run()
        }
        let app = NSApplication.shared; app.setActivationPolicy(.regular); app.delegate = delegate; app.run()
    }
}
SWIFT
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Claude Check</string>
<key>CFBundleIdentifier</key><string>local.claudecheck</string>
<key>CFBundleExecutable</key><string>ClaudeCheck</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST

echo "Building Claude Check (about half a minute)..."
xcrun swiftc -swift-version 5 -O -parse-as-library -target "$(uname -m)-apple-macos13.0" "$tmp/ClaudeCheck.swift" -o "$app/Contents/MacOS/ClaudeCheck" 2>"$tmp/said" ||
  { grep -A3 'error:' "$tmp/said" >&2 || cat "$tmp/said" >&2; echo "It could not be built. The lines above say why." >&2; exit 1; }
codesign --force --sign - "$app" 2>/dev/null
out="$to/Claude Check.app"
if [ -d "$out" ]; then     # replace only what is really this app
  [ "$(defaults read "$out/Contents/Info" CFBundleIdentifier 2>/dev/null || true)" = local.claudecheck ] || { echo "$out is something else, so it was left alone." >&2; exit 1; }
  rm -rf "$out"
fi
mv "$app" "$out"
echo "Done. It is in $to as Claude Check."
[ -n "${NO_OPEN:-}" ] || open "$out"
