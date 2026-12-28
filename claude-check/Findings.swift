// What this Mac answered (Facts), and the groups and levels that the window shows. No Mac needed, so it can be tested anywhere.
import Foundation

enum Level: Int, CaseIterable, Comparable {
    case real, hint, mine, fine
    static func < (a: Level, b: Level) -> Bool { a.rawValue < b.rawValue }
    var title: String { switch self { case .real: return "Fix this"; case .hint: return "Might be a risk"; case .mine: return "Opened by me"; case .fine: return "Not a risk" } }
}
enum Category: String, CaseIterable, Identifiable {
    case connection, cards, network, wall, claude, files, person, place, mac
    var id: String { rawValue }
    var title: String {
        switch self {
        case .connection: return "Your Real Address"; case .cards: return "Every Network Address"; case .network: return "VPN & Router"; case .wall: return "Ways In and Out"; case .claude: return "Claude on This Mac"
        case .files: return "Keys & Private Files"; case .person: return "Name & Accounts"; case .place: return "Language & Region"; case .mac: return "This Mac"
        }
    }
    var subtitle: String {
        switch self {
        case .connection: return "Every way Claude could learn it"; case .cards: return "en0, utun, awdl0 and the rest, one by one"; case .network: return "What gives away your VPN, provider or home"
        case .wall: return "Each one tried, not just looked up"; case .claude: return "Is it genuine, and what may it do?"; case .files: return "What Claude can open without asking"; case .person: return "Your name and e-mail addresses"
        case .place: return "Ordinary settings that hint at where you are from"; case .mac: return "Serial number, model and apps"
        }
    }
}
enum Action: Equatable { case copy(String), open(String) }      // a command for Terminal, or a page of System Settings
let privacyPage = Action.open("x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension"), locationPage = Action.open("x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_LocationServices")

struct Finding: Identifiable {
    let category: Category, level: Level, title: String, value: String, why: String
    var fix: String?, action: Action?, tags: [String] = []
    let short: String      // for the report, without what is private
    var id: String { "\(category.rawValue)/\(title)/\(value)" }
    var repeated: Bool { category == .cards && level == .real }      // the same is in Your Real Address, so it counts once
}
func verdict(_ all: [Finding]) -> String {
    let red = all.filter { $0.level == .real && !$0.repeated }, address = red.allSatisfy { $0.category != .claude && $0.category != .wall }
    switch red.count {
    case 0: return "Nothing gives away your real address"
    case 1: return address ? "One thing gives away your real address" : "One thing to fix"
    default: return address ? "\(red.count) things give away your real address" : "\(red.count) things to fix"
    }
}
func report(_ all: [Finding], full: Bool = false) -> String {
    var lines = ["Claude Check 2: \(verdict(all))"]
    for level in Level.allCases {
        let part = all.filter { $0.level == level }; if part.isEmpty { continue }
        lines += ["", level.title]
        lines += unique(part.map { "  \($0.title): \(full ? ($0.tags.isEmpty ? $0.value : $0.tags.joined(separator: ", ")).replacingOccurrences(of: "\n", with: ", ") : $0.short)" })
    }
    return lines.joined(separator: "\n")
}
func unique(_ all: [String]) -> [String] { var had = Set<String>(); return all.filter { had.insert($0).inserted } }
extension Collection { subscript(safe i: Index) -> Element? { indices.contains(i) ? self[i] : nil } }

// ---------- what this Mac answers ----------
struct CardAddress: Equatable { let card: String, address: String; var six: Bool { address.contains(":") } }
struct Seen: Equatable { let site: String, address: String, country: String }
struct Service: Equatable { let name: String, card: String, six: Bool }      // one line of System Settings > Network, and whether IPv6 is on there
struct Link: Equatable { let from: String, to: String, toPort: Int }          // one open connection of the Claude app
struct Way: Equatable {      // one way to read something or to get out, and whether it worked
    enum Group: String, CaseIterable { case read = "Ways to learn your address", place = "Ways to learn where this Mac is set to be", out = "Ways online past your VPN", files = "Private files", start = "Ways to start something outside", doors = "Ways to other programs" }
    let group: Group, name: String, open: Bool; var door: String? = nil      // door: what you have to switch on for it. Without one it has to stay closed behind the wall
}
struct Claude {
    var app = false, version = "", genuine = false, sandboxed = false, mayAsk: [String] = [], running = false, links: [Link] = []
    var tools: [String] = [], toolsWithKeys: [String] = [], code = false, noQuestions = false, free: [String] = [], projectTools = false, chats = 0, browsers: [String] = []
    var parts = 0, walled = 0      // programs that the running Claude app consists of, and how many macOS holds behind the wall
}
struct Facts {
    var cards: [CardAddress] = [], names: [String: String] = [:], services: [Service] = [], card: String?
    var claudeSees: [Seen] = [], othersSee: [Seen] = [], around: [Seen] = [], before: [String] = [], six: String?, calls: [String] = [], routerSays: String?
    var routerHardware: String?, gateways: [String] = [], dns: [String] = [], domains: [String] = [], tunnels: [String] = [], proxy: String?, vpnNames: [String] = []
    var wall = false, confirmed: [String] = [], opened: Set<String> = [], ways: [Way] = []      // started behind the wall: your VPN's addresses that you confirmed, what you switched on, and every way that was tried
    var hasWifi = false, wifiName: String?, wifiCountry: String?, zone = "", region = "", languages: [String] = [], keyboards: [String] = []
    var apple: String?, fullName = "", userName = "", git: String?
    var openKeys: [String] = [], secretLines = 0, history = false, shellKeys: [String] = [], logins: [String] = [], browsing: [String] = []
    var denied: Set<String> = []      // names of checks where macOS said no, which is not the same as nothing there
    var knownWifi: [String] = [], downloads = false, surroundings: [String] = [], bluetooth: [String] = [], programs: [String] = [], clipboard = false
    var computer = "", serial: String?, hardware: String?, model = "", system = "", apps: [String] = [], claude: Claude?
}
