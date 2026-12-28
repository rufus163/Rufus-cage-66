// Asks this Mac about its owner, its keys and Claude. Private files are only looked at to count things: what is in them is
// never shown, kept or sent.
import AppKit
import Carbon
import CoreWLAN
import IOKit
import Security
import SystemConfiguration

let home = NSHomeDirectory()
func text(_ path: String, most: Int = 4 << 20) -> String? {
    guard let file = FileHandle(forReadingAtPath: path.hasPrefix("/") ? path : home + "/" + path) else { return nil }
    defer { try? file.close() }; return (try? file.read(upToCount: most)).map { String(decoding: $0, as: UTF8.self) }
}
func json(_ path: String) -> [String: Any]? { text(path, most: 64 << 20).flatMap { try? JSONSerialization.jsonObject(with: Data($0.utf8)) as? [String: Any] } }
func run(_ program: String, _ arguments: String...) -> String { run(program, arguments) }
func run(_ program: String, _ arguments: [String]) -> String {
    let p = Process(), out = Pipe(); p.executableURL = URL(fileURLWithPath: program); p.arguments = arguments; p.standardOutput = out; p.standardError = out
    guard (try? p.run()) != nil else { return "" }
    DispatchQueue.global().asyncAfter(deadline: .now() + 5) { if p.isRunning { p.terminate() } }
    let said = out.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit(); return String(decoding: said, as: UTF8.self)
}
/// Whether macOS refuses to open a file or folder. One that is not there is not refused
func barred(_ path: String) -> Bool { let f = open(path.hasPrefix("/") ? path : home + "/" + path, O_RDONLY); if f >= 0 { close(f); return false }; return errno == EPERM || errno == EACCES }
/// The names of all Wi-Fi networks that this Mac has joined, which any app gets without asking
func wifiNames() -> [String] {
    let said = run("/usr/sbin/networksetup", "-listpreferredwirelessnetworks", CWWiFiClient.shared().interface()?.interfaceName ?? "en0").split(whereSeparator: \.isNewline)
    return said.first?.hasPrefix("Preferred networks") == true ? said.dropFirst().map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty } : []
}
/// Asks macOS itself, not the program: is it refused this? Nil if macOS cannot say
func refuses(_ program: Int32, _ what: String, _ kind: Int32 = 0, _ which: String = "") -> Bool? {
    guard let found = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "sandbox_check") else { return nil }
    // The last one is one of a varying number, which arm64 wants behind the first eight and Intel right after the others
    #if arch(arm64)
    typealias Ask = @convention(c) (Int32, UnsafePointer<CChar>, Int32, Int, Int, Int, Int, Int, UnsafePointer<CChar>) -> Int32
    return unsafeBitCast(found, to: Ask.self)(program, what, kind, 0, 0, 0, 0, 0, which) == 1
    #else
    typealias Ask = @convention(c) (Int32, UnsafePointer<CChar>, Int32, UnsafePointer<CChar>) -> Int32
    return unsafeBitCast(found, to: Ask.self)(program, what, kind, which) == 1
    #endif
}
/// Whether a program is refused what the wall refuses. An ordinary app is not
func isWalled(_ program: Int32) -> Bool {
    [("file-read-data", 1, home + "/.config/onlyvpn"), ("file-read-data", 1, "/Library/Preferences/SystemConfiguration/preferences.plist"), ("mach-lookup", 2, "com.apple.SystemConfiguration.configd"), ("mach-lookup", 2, "com.apple.nsurlsessiond")]
        .allSatisfy { refuses(program, $0.0, Int32($0.1), $0.2) == true }
}
func bluetoothNames() -> [String] {
    let said = (try? JSONSerialization.jsonObject(with: Data(run("/usr/sbin/system_profiler", "-json", "SPBluetoothDataType").utf8))) as? [String: Any]
    let lists = (said?["SPBluetoothDataType"] as? [[String: Any]] ?? []).flatMap { part in ["device_connected", "device_not_connected"].flatMap { part[$0] as? [[String: Any]] ?? [] } }
    return unique(lists.flatMap { Array($0.keys) }).sorted()
}
let downloadList = "Library/Preferences/com.apple.LaunchServices.QuarantineEventsV2"
func filesIn(_ folder: String) -> [String] { (try? FileManager.default.contentsOfDirectory(atPath: folder.hasPrefix("/") ? folder : home + "/" + folder)) ?? [] }
func sysctl(_ name: String) -> String? {
    var size = 0; guard sysctlbyname(name, nil, &size, nil, 0) == 0, size > 0 else { return nil }
    var text = [CChar](repeating: 0, count: size); return sysctlbyname(name, &text, &size, nil, 0) == 0 ? String(cString: text) : nil
}
func platform(_ key: String) -> String? {
    let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPlatformExpertDevice")); guard service != 0 else { return nil }
    defer { IOObjectRelease(service) }
    return IORegistryEntryCreateCFProperty(service, key as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue() as? String
}
func keyboardNames() -> [String] {
    let want = [kTISPropertyInputSourceCategory as String: kTISCategoryKeyboardInputSource as Any] as CFDictionary
    let list = TISCreateInputSourceList(want, false)?.takeRetainedValue() as? [TISInputSource] ?? []
    return unique(list.compactMap { TISGetInputSourceProperty($0, kTISPropertyLocalizedName).map { Unmanaged<CFString>.fromOpaque($0).takeUnretainedValue() as String } })
}
func appleAccount() -> String? {
    let file = NSDictionary(contentsOfFile: home + "/Library/Preferences/MobileMeAccounts.plist")
    let accounts = (file?["Accounts"] as? [[String: Any]] ?? []).compactMap { a -> String? in
        let parts = [a["DisplayName"] as? String, a["AccountID"] as? String].compactMap { $0 }; return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }
    return accounts.isEmpty ? nil : accounts.joined(separator: "; ")
}
// ---------- Claude ----------
func claudeHere() -> Claude? {
    var c = Claude(); let id = "com.anthropic.claudefordesktop"
    if let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: id) {
        c.app = true; var code: SecStaticCode?, info: CFDictionary?, rule: SecRequirement?
        if SecStaticCodeCreateWithPath(url as CFURL, [], &code) == 0, let code {
            SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSSigningInformation | kSecCSRequirementInformation), &info)
            let said = info as? [String: Any] ?? [:], signer = (said[kSecCodeInfoCertificates as String] as? [SecCertificate])?.first.flatMap { SecCertificateCopySubjectSummary($0) as String? }
            SecRequirementCreateWithString("anchor apple generic and certificate leaf[field.1.2.840.113635.100.6.1.13]" as CFString, [], &rule)      // a developer that Apple knows
            c.genuine = rule != nil && SecStaticCodeCheckValidity(code, SecCSFlags(rawValue: kSecCSDoNotValidateResources), rule) == 0 && signer?.contains("Anthropic") == true
            c.sandboxed = (said[kSecCodeInfoEntitlementsDict as String] as? [String: Any])?["com.apple.security.app-sandbox"] as? Bool ?? false
        }
        let about = Bundle(url: url)?.infoDictionary ?? [:]; c.version = about["CFBundleShortVersionString"] as? String ?? "?"
        c.mayAsk = about.keys.filter { $0.hasPrefix("NS") && $0.hasSuffix("UsageDescription") }.map { key in      // NSMicrophoneUsageDescription: Microphone
            key.dropFirst(2).dropLast(16).replacingOccurrences(of: "([a-z])([A-Z])", with: "$1 $2", options: .regularExpression)
        }.sorted()
        c.running = !NSRunningApplication.runningApplications(withBundleIdentifier: id).isEmpty
        if c.running {
            c.links = openConnections(); let parts = run("/usr/bin/pgrep", "-f", "^" + NSRegularExpression.escapedPattern(for: url.path) + "/Contents/").split(whereSeparator: \.isNewline).compactMap { Int32($0) }
            c.parts = parts.count
            // Claude's helpers have small sandboxes of their own at any time, so the main program decides
            c.walled = NSRunningApplication.runningApplications(withBundleIdentifier: id).allSatisfy { isWalled($0.processIdentifier) } ? parts.filter(isWalled).count : 0
        }
    }
    let desktop = json("Library/Application Support/Claude/claude_desktop_config.json"), code = json(".claude.json"), settings = json(".claude/settings.json")
    let projects = (code?["projects"] as? [String: Any] ?? [:]).values.compactMap { $0 as? [String: Any] }
    for servers in ([desktop, code].compactMap { $0 } + projects).compactMap({ $0["mcpServers"] as? [String: Any] }) {
        for (name, server) in servers {
            let server = server as? [String: Any] ?? [:], kept = (server["env"] as? [String: Any] ?? [:]).merging(server["headers"] as? [String: Any] ?? [:]) { a, _ in a }; c.tools.append(name)
            if kept.contains(where: { $0.key.range(of: "KEY|TOKEN|SECRET|PASS|AUTH", options: [.regularExpression, .caseInsensitive]) != nil && !"\($0.value)".contains("${") }) { c.toolsWithKeys.append(name) }
        }
    }
    c.tools = unique(c.tools + filesIn("Library/Application Support/Claude/Claude Extensions").filter { !$0.hasPrefix(".") }).sorted(); c.toolsWithKeys = unique(c.toolsWithKeys).sorted()
    c.code = code != nil || settings != nil; let rules = settings?["permissions"] as? [String: Any]
    c.noQuestions = rules?["defaultMode"] as? String == "bypassPermissions"; c.projectTools = settings?["enableAllProjectMcpServers"] as? Bool == true
    c.free = (rules?["allow"] as? [String] ?? []).filter { ["Bash", "Bash(*)", "Bash(:*)", "Read", "Read(*)", "Read(/**)", "Read(//**)", "WebFetch", "*"].contains($0) }
    if let all = FileManager.default.enumerator(atPath: home + "/.claude/projects") { c.chats = all.reduce(0) { $0 + (($1 as? String)?.hasSuffix(".jsonl") == true ? 1 : 0) } }
    for (name, folder) in [("Chrome", "Google/Chrome"), ("Edge", "Microsoft Edge"), ("Brave", "BraveSoftware/Brave-Browser"), ("Arc", "Arc/User Data")]
        where filesIn("Library/Application Support/\(folder)/NativeMessagingHosts").contains(where: { $0.contains("anthropic") || $0.contains("claude") }) { c.browsers.append(name) }
    return c.app || c.code ? c : nil
}
/// Where the Claude app is connected to right now. macOS tells any program of the same user
func openConnections() -> [Link] { linksIn(run("/usr/sbin/lsof", "-nP", "-iTCP", "-sTCP:ESTABLISHED", "-iUDP", "-a", "-c", "Claude", "-F", "cn")) }

// ---------- everything at once ----------
func vpnIsOn() -> Bool { if wallHere != nil { return true }; var f = Facts(); f.cards = cardAddresses(); (f.tunnels, f.proxy) = vpnSigns(); return hasVPN(f) }
extension Facts {
    @MainActor static func gather() async -> Facts {
        var first = Facts(); first.keyboards = keyboardNames(); first.clipboard = NSPasteboard.general.types?.isEmpty == false
        first.programs = unique(NSWorkspace.shared.runningApplications.filter { $0.activationPolicy != .prohibited }.compactMap(\.localizedName)).sorted(); let start = first      // macOS wants this one asked in the app's main part
        async let mac = Task.detached { start.withMac() }.value
        async let claude = seen(by: "claude.ai"), claude2 = seen(by: "claude.com"), api = seen(by: "api.anthropic.com")
        async let one = seen(by: "1.1.1.1"), amazon = seen(by: "checkip.amazonaws.com", path: "/"), china = seen(by: "myip.ipip.net", path: "/")
        async let six = fetch("2606:4700:4700::1111", name: "one.one.one.one", path: "/cdn-cgi/trace", over: nil), call1 = callAddress("stun.cloudflare.com", 3478), call2 = callAddress("stun.l.google.com", 19302)
        async let ways = tryWays()
        var around: [Seen] = [], router: String?; let card = await realCard()
        if let card { async let a = seenOver(card), r = askRouter(card.name); (around, router) = await (a, r) }
        var f = await mac; f.card = card?.name; f.around = around; f.routerSays = router
        f.claudeSees = await [claude, claude2, api].compactMap { $0 }; f.othersSee = await [one, amazon, china].compactMap { $0 }
        if let wall = wallHere { f.wall = true; f.confirmed = wall.confirmed; f.opened = wall.opened; f.proxy = "127.0.0.1:\(wall.port)" }
        f.ways = await ways
        f.six = field("ip", of: await six); f.calls = unique(await [call1, call2].compactMap { $0 })
        return f
    }
    func withMac() -> Facts {
        var f = self; let vpn = vpnSigns(), wifi = CWWiFiClient.shared().interface()
        f.cards = cardAddresses(); f.names = namesOfCards(); f.services = networkServices(); f.tunnels = vpn.tunnels; f.proxy = vpn.proxy; f.vpnNames = namesOfVPNs()
        let servers = stored("State:/Network/(Global|Service/[^/]+)/DNS").map(\.value)
        f.dns = unique(servers.flatMap { $0["ServerAddresses"] as? [String] ?? [] }); f.domains = unique(servers.flatMap { ($0["SearchDomains"] as? [String] ?? []) + [$0["DomainName"] as? String].compactMap { $0 } })
        if let router = stored("State:/Network/Service/[^/]+/IPv4").map(\.value).first(where: { !isTunnel($0["InterfaceName"] as? String ?? "utun") && $0["Router"] != nil })?["Router"] as? String {
            let said = run("/usr/sbin/arp", "-n", router); f.routerHardware = said.range(of: #"([0-9a-f]{1,2}:){5}[0-9a-f]{1,2}"#, options: .regularExpression).map { String(said[$0]) }.flatMap { $0.hasPrefix("2:0:0:0:") || $0.hasPrefix("02:00:00:00:") ? nil : $0 }
        }
        f.gateways = routerAddresses(); f.hasWifi = wifi != nil; f.wifiName = wifi?.ssid(); f.wifiCountry = wifi?.countryCode()
        f.zone = TimeZone.current.identifier; f.region = Locale.current.region?.identifier ?? "?"; f.languages = Locale.preferredLanguages
        f.apple = appleAccount(); f.fullName = NSFullUserName(); f.userName = NSUserName(); f.git = gitIdentity(text(".gitconfig")); f.computer = SCDynamicStoreCopyComputerName(nil, nil) as String? ?? sysctl("kern.hostname") ?? "?"
        f.openKeys = filesIn(".ssh").sorted().filter { text(".ssh/" + $0, most: 65536).flatMap(keyWithoutPassphrase) == true }
        let histories = [".zsh_history", ".bash_history"].compactMap { text($0, most: 16 << 20) }; f.history = !histories.isEmpty
        f.secretLines = histories.flatMap { $0.split(whereSeparator: \.isNewline) }.filter { looksSecret(String($0)) }.count
        f.shellKeys = unique([".zshrc", ".zprofile", ".zshenv", ".bash_profile", ".bashrc", ".profile"].compactMap { text($0) }.flatMap(keyNames)).sorted()
        func readable(_ all: [(String, String)]) -> [String] { all.filter { access(home + "/" + $0.1, R_OK) == 0 }.map(\.0) }
        f.logins = readable([("AWS", ".aws/credentials"), ("GitHub", ".config/gh/hosts.yml"), ("Google Cloud", ".config/gcloud/credentials.db"), ("Docker", ".docker/config.json"), ("npm", ".npmrc"), ("Kubernetes", ".kube/config"), (".netrc", ".netrc")])
        let support = "Library/Application Support/"
        f.browsing = readable([("Chrome", support + "Google/Chrome/Default/History"), ("Edge", support + "Microsoft Edge/Default/History"), ("Brave", support + "BraveSoftware/Brave-Browser/Default/History"), ("Firefox", support + "Firefox/Profiles")])
        f.apps = unique((filesIn("/Applications") + filesIn("Applications")).filter { $0.hasSuffix(".app") }.map { String($0.dropLast(4)) }).sorted(); f.claude = claudeHere()
        f.knownWifi = wifiNames(); f.bluetooth = bluetoothNames(); f.downloads = access(home + "/" + downloadList, R_OK) == 0
        f.surroundings = ProcessInfo.processInfo.environment.filter { $0.key.range(of: "KEY|TOKEN|SECRET|PASSW", options: .regularExpression) != nil && $0.value.count > 7 }.map(\.key).sorted()
        f.serial = platform("IOPlatformSerialNumber"); f.hardware = platform("IOPlatformUUID")
        f.model = "\(sysctl("hw.model") ?? "?"), \(sysctl("machdep.cpu.brand_string") ?? "?"), \(ProcessInfo.processInfo.physicalMemory >> 30) GB"; f.system = ProcessInfo.processInfo.operatingSystemVersionString
        // where nothing was found: was there nothing, or did macOS refuse to say?
        func no(_ check: String, _ refused: Bool) { if refused { f.denied.insert(check) } }
        let store = SCDynamicStoreCreate(nil, "claudecheck" as CFString, nil, nil) == nil
        for check in ["Name servers", "Name of your network", "Hardware address of your router"] { no(check, store) }
        no("Whether IPv6 is switched on", f.services.first.map { !run("/usr/sbin/networksetup", "-getinfo", $0.name).contains("IPv6: ") } ?? true); no("Address of your router at home", f.gateways.isEmpty && wallHere != nil); no("Wi-Fi country", f.wifiCountry == nil)
        no("Wi-Fi networks you have used", barred("/Library/Preferences/SystemConfiguration")); no("Serial number and hardware ID", f.serial == nil && f.hardware == nil)
        no("SSH keys without a passphrase", barred(".ssh")); no("Terminal history", barred(".zsh_history") || barred(".bash_history")); no("Keys in your Terminal settings", barred(".zshrc"))
        no("Saved logins", [".aws", ".config/gh", ".config/gcloud", ".docker", ".npmrc", ".kube", ".netrc"].contains(where: barred)); no("Apple Account", barred("Library/Preferences/MobileMeAccounts.plist")); no("List of your downloads", barred(downloadList))
        for check in ["Browser history", "Way into your browser"] { no(check, ["Google", "Microsoft Edge", "BraveSoftware", "Arc", "Firefox"].contains { barred(support + $0) }) }
        no("Location", wallHere != nil)
        return f
    }
}
