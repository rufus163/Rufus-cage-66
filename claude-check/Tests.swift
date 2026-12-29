// Made-up Macs, to see that each is judged rightly. ClaudeCheck --test runs this, --demo shows the first one in the window.
import Foundation

let demo: Facts = {
    var f = Facts()
    f.cards = [("lo0", "127.0.0.1"), ("lo0", "::1"), ("lo0", "fe80::1%lo0"), ("en0", "fe80::a:1%en0"), ("en0", "2001:db8:10:20:1a2b:3c4d:5e6f:7081"), ("en0", "2001:db8:10:20:a1b2:c3d4:e5f6:708"), ("en0", "fd12:3456:789a::5"),
               ("en0", "192.168.1.20"), ("en5", "fe80::a2b3:c4ff:fed5:e6f7%en5"), ("awdl0", "fe80::b:1%awdl0"), ("utun0", "fe80::c:1%utun0"), ("utun4", "198.18.0.1"), ("utun4", "fd00:aaaa::1")].map { CardAddress(card: $0.0, address: $0.1) }
    f.names = ["en0": "Wi-Fi", "en5": "USB LAN", "awdl0": "AirDrop", "lo0": "this Mac to itself"]; f.services = [Service(name: "Wi-Fi", card: "en0", six: true), Service(name: "USB LAN", card: "en5", six: true)]; f.card = "en0"
    f.claudeSees = [Seen(site: "claude.ai", address: "203.0.113.7", country: "NL"), Seen(site: "api.anthropic.com", address: "203.0.113.7", country: "NL")]
    f.othersSee = [Seen(site: "1.1.1.1", address: "203.0.113.7", country: "NL"), Seen(site: "checkip.amazonaws.com", address: "203.0.113.7", country: ""), Seen(site: "myip.ipip.net", address: "198.51.100.24", country: "")]
    f.around = [Seen(site: "1.1.1.1", address: "198.51.100.24", country: ""), Seen(site: "myip.ipip.net", address: "198.51.100.24", country: "")]; f.routerSays = "198.51.100.24"; f.calls = ["203.0.113.7"]
    f.knownWifi = ["Example Home", "Example Hotel"]; f.downloads = true; f.bluetooth = ["Alex's Headphones"]; f.programs = ["Claude", "Example VPN", "Finder"]; f.clipboard = true
    f.dns = ["198.18.0.2", "192.168.1.1"]; f.domains = ["lan"]; f.routerHardware = "a0:b1:c2:0:0:1"; f.tunnels = ["utun4"]; f.proxy = "127.0.0.1:7890"; f.vpnNames = ["Example VPN"]; f.hasWifi = true; f.wifiCountry = "DE"
    f.zone = "Europe/Berlin"; f.region = "DE"; f.languages = ["de-DE", "en-US"]; f.keyboards = ["German", "ABC"]
    f.apple = "Alex Example, alex@example.com"; f.fullName = "Alex Example"; f.userName = "alex"; f.computer = "Alex's MacBook Pro"
    f.openKeys = ["id_ed25519"]; f.secretLines = 3; f.history = true; f.shellKeys = ["EXAMPLE_API_KEY"]; f.logins = ["GitHub login"]; f.browsing = ["Chrome"]
    f.apps = ["Claude", "Discord", "Firefox", "Google Chrome", "Numbers", "Signal", "Slack", "Spotify", "Steam", "VLC", "Visual Studio Code", "Xcode"]
    f.serial = "X0EXAMPLE1"; f.hardware = "00000000-0000-0000-0000-000000000000"; f.model = "Mac16,1"; f.system = "Version 26.2"
    f.claude = Claude(app: true, version: "1.0", genuine: true, mayAsk: ["Camera", "Location", "Microphone"], running: true, links: [Link(from: "198.18.0.1", to: "203.0.113.200", toPort: 443), Link(from: "192.168.1.20", to: "203.0.113.200", toPort: 443)], tools: ["filesystem", "github"], toolsWithKeys: ["github"], code: true, free: ["Bash"], chats: 12, browsers: ["Chrome"])
    return f
}()

func test() -> Bool {
    var good = true, count = 0
    func expect(_ what: String, _ yes: Bool) { count += 1; print(yes ? "  ok    \(what)" : "  FAIL  \(what)"); good = good && yes }
    func level(_ f: Facts, _ title: String, _ c: Category? = nil) -> Level? { findings(f).first { $0.title == title && (c == nil || $0.category == c) }?.level }
    func red(_ f: Facts) -> Set<String> { Set(findings(f).filter { $0.level == .real && !$0.repeated }.map(\.title)) }
    let seen = "What Claude's servers see", past = "Your address around the VPN", now = "How Claude is connected now"
    // addresses
    for a in ["2a00::1", "2001:db8::1", "3fff::1", "2002:c633:6418::1", "8.8.8.8", "172.32.0.1", "100.63.0.1", "198.20.0.1"] { expect("\(a) is public", isOwn(a)) }
    for a in ["::1", "::", "fe80::1%en0", "fd00:aaaa::1", "fc00::1", "ff02::fb", "127.0.0.1", "10.1.2.3", "192.168.1.20", "172.16.0.1", "172.31.9.9", "100.64.0.1", "198.18.0.1", "169.254.1.1", "192.0.0.2", "224.0.0.251", ""] { expect("\"\(a)\" is not public", !isOwn(a)) }
    expect("one home, two devices", sameHome("2001:db8:10:20::1", "2001:db8:10:20:ffff::2") && !sameHome("2001:db8:10:20::1", "2001:db8:10:21::1") && !sameHome("198.51.100.1", "198.51.100.2"))
    expect("a hardware address inside", hardwareInside("fe80::a2b3:c4ff:fed5:e6f7%en5") && !hardwareInside("fe80::a0b3:c4ff:fed5:e6f7") && !hardwareInside("2001:db8::1"))
    // each address on its own
    let cards = Dictionary(findings(demo).filter { $0.category == .cards }.map { ($0.value, $0.level) }, uniquingKeysWith: { a, _ in a })
    expect("every address is listed", cards.count == demo.cards.count)
    for (a, l) in [("2001:db8:10:20:1a2b:3c4d:5e6f:7081", Level.real), ("fe80::a:1%en0", .fine), ("fd12:3456:789a::5", .hint), ("192.168.1.20", .fine), ("fe80::a2b3:c4ff:fed5:e6f7%en5", .hint), ("fe80::b:1%awdl0", .fine), ("fe80::c:1%utun0", .fine), ("fd00:aaaa::1", .fine), ("198.18.0.1", .fine), ("::1", .fine)] { expect("\(a): \(l.title)", cards[a] == l) }
    var f = demo; f.cards.append(CardAddress(card: "utun4", address: "2001:db8:9::1")); expect("a public address of the VPN might be a risk", findings(f).first { $0.value == "2001:db8:9::1" }?.level == .hint && red(f) == red(demo))
    f.cards.append(CardAddress(card: "utun5", address: "2001:db8:10:20::9")); expect("an address of your home in a tunnel", findings(f).first { $0.value == "2001:db8:10:20::9" }?.level == .real)
    // the demo, and the same Mac after each repair
    expect("everything leaks", red(demo) == ["Public IPv6 address", past, "Some sites see your real address", "Your router tells your address", now] && verdict(findings(demo)) == "5 things to fix")
    f = demo; f.cards.removeAll { $0.six && $0.card == "en0" }; f.services = f.services.map { Service(name: $0.name, card: $0.card, six: false) }; expect("IPv6 off", level(f, "Public IPv6 address") == .fine && level(f, "IPv6 is switched off") == .fine && level(f, "IPv6 is still switched on") == nil)
    let onlyRouter = { () -> Facts in var g = f; g.around = [Seen(site: "1.1.1.1", address: "203.0.113.7", country: "")]; g.othersSee.removeLast(); g.claude!.links.removeLast(); return g }()
    expect("all connections forced into the VPN, own address known from the router", red(onlyRouter) == ["Your router tells your address"] && level(onlyRouter, seen) == .fine && level(onlyRouter, past) == .fine)
    f = onlyRouter; f.routerSays = nil; expect("the same, own address not known", red(f).isEmpty && level(f, seen) == .hint && verdict(findings(f)) == "Nothing gives away your real address")
    f.before = ["198.51.100.24"]; expect("the same, own address known from before the VPN", red(f).isEmpty && level(f, seen) == .fine)
    f.claudeSees[0] = Seen(site: "claude.ai", address: "198.51.100.24", country: "DE"); expect("Claude goes past the VPN", red(f) == [seen])
    f = onlyRouter; f.routerSays = "100.64.3.2"; expect("a router without a public address", red(f).isEmpty)
    f = onlyRouter; f.routerSays = nil; f.othersSee[1] = Seen(site: "checkip.amazonaws.com", address: "203.0.113.99", country: ""); f.around = [Seen(site: "checkip.amazonaws.com", address: "203.0.113.99", country: "")]
    expect("a VPN with several servers", red(f).isEmpty && level(f, "Some sites see another address") == .hint)
    f = onlyRouter; f.calls = ["198.51.100.24"]; expect("calls go past the VPN", red(f).contains("Calls go past the VPN")); f.calls = ["203.0.113.50"]; expect("calls over another server", level(f, "Address of calls") == .hint)
    f = demo; f.six = "2001:db8:10:20:1a2b:3c4d:5e6f:7081"; expect("IPv6 goes past the VPN", red(f).contains("IPv6 goes past the VPN")); f.six = "2001:db8:9::1"; expect("IPv6 through the VPN", level(f, "IPv6 through the VPN") == .fine)
    f = demo; f.dns = ["2001:db8:10:20::1"]; expect("the router's public address as name server", level(f, "Name servers") == .real); f.dns = ["203.0.113.53"]; expect("a provider's name server", level(f, "Name servers") == .hint); f.dns = ["2606:4700:4700::1111"]; expect("a name server for all", level(f, "Name servers") == .fine)
    // behind the wall
    f = Facts(); f.wall = true; f.languages = [homeLanguage]; f.proxy = "127.0.0.1:7890"; f.confirmed = ["203.0.113.7"]; f.claudeSees = demo.claudeSees; f.othersSee = [Seen(site: "1.1.1.1", address: "203.0.113.7", country: "NL")]
    expect("behind the wall", red(f).isEmpty && level(f, seen) == .fine && level(f, "Every address") == .fine)
    f.ways = [Way(group: .out, name: "IPv6", open: false), Way(group: .read, name: "routes", open: false)]; expect("every way closed", red(f).isEmpty && level(f, Way.Group.out.rawValue) == .fine)
    f.zone = "Asia/Singapore"; expect("another time zone than at home", red(f) == ["Time zone"]); f.opened = ["zone"]; expect("which I opened", red(f).isEmpty && level(f, "Time zone") == .mine); f.zone = homeZone; f.opened = []; expect("the one of my home", level(f, "Time zone") == .fine); f.region = "SG"; expect("another region", red(f) == ["Region"]); f.region = homeRegion; expect("the region of my home", red(f).isEmpty)
    f.languages = ["en-GB", homeLanguage]; expect("another language", red(f) == ["Languages"]); f.opened = ["language"]; expect("which I opened too", red(f).isEmpty && level(f, "Languages") == .mine); f.opened = []; f.languages = [homeLanguage]; expect("the language of my home", red(f).isEmpty && level(f, "Languages") == .fine)
    f.opened = ["files", "chrome"]; f.ways += [Way(group: .files, name: "SSH keys", open: true, door: "files"), Way(group: .doors, name: "browser", open: true, door: "chrome"), Way(group: .doors, name: "Docker", open: false, door: "docker")]
    expect("what I opened is no gap", red(f).isEmpty && level(f, "Private files, opened") == .mine && level(f, "Ways to other programs, opened") == .mine && level(f, "Ways to other programs") == .fine)
    f.ways.append(Way(group: .files, name: "Messages", open: true)); expect("what macOS keeps from apps is a gap", red(f) == ["Private files"] && level(f, "Private files, opened") == .mine); f.ways.removeLast()
    f.opened.insert("vpn"); f.ways.append(Way(group: .out, name: "UDP", open: true, door: "vpn")); expect("a protection that I switched off is no gap", red(f).isEmpty && level(f, "Ways online past your VPN, opened") == .mine); f.opened.remove("vpn"); expect("but it is one while it is on", red(f) == ["Ways online past your VPN"]); f.ways.removeLast()
    f.ways[4] = Way(group: .doors, name: "Docker", open: true, door: "docker"); expect("open without my doing is a gap", red(f) == ["Ways to other programs"] && level(f, "Ways to other programs, opened") == .mine)
    f.ways[4] = Way(group: .doors, name: "servers on this Mac", open: true, door: "servers"); expect("servers that I did not open", red(f) == ["Ways to other programs"]); f.opened.insert("servers"); expect("servers that I opened", red(f).isEmpty && level(f, "Servers on this Mac") == .mine)
    func said(_ t: String) -> String { findings(f).first { $0.title == t }?.short ?? "" }
    expect("without the firewall's rule, my network reaches them", said("Servers on this Mac").contains("also for your network")); f.opened.insert("fenced"); expect("with it, not", said("Servers on this Mac").contains("not for your network")); f.opened.remove("fenced")
    f.ways[4] = Way(group: .doors, name: "Cowork's virtual machine", open: true, door: "cowork"); f.opened.insert("cowork"); expect("Cowork is open and no gap", red(f).isEmpty && level(f, "Ways to other programs, opened") == .mine); f.opened.remove("cowork"); f.ways[4] = Way(group: .doors, name: "servers on this Mac", open: true, door: "servers")
    f.logins = ["GitHub login"]; expect("logins that I opened are marked", level(f, "Saved logins") == .mine); f.opened = []; expect("logins that I did not open", level(f, "Saved logins") == .hint); f.logins = []; f.ways = Array(f.ways.prefix(2))
    f.ways[0] = Way(group: .out, name: "IPv6", open: true); expect("a gap in the wall", red(f) == [Way.Group.out.rawValue] && verdict(findings(f)) == "One thing to fix"); f.wall = false; expect("the same without a wall", level(f, Way.Group.out.rawValue) == .hint); f.wall = true; f.ways = []; f.claudeSees[0] = Seen(site: "claude.ai", address: "198.51.100.24", country: "DE"); expect("an address that nobody confirmed", level(f, seen) == .hint)
    f = demo; f.gateways = ["192.168.1.1", "fe80::1%en0"]; expect("an ordinary router", level(f, "Address of your router at home") == .fine); f.gateways = ["fe80::a2b3:c4ff:fed5:e6f7%en0"]; expect("a router that tells its hardware address", level(f, "Address of your router at home") == .hint)
    f.gateways = ["2001:db8:10:20::1"]; expect("a router with a public address", level(f, "Address of your router at home") == .real)
    f = demo; f.wall = true; expect("a wall that lets addresses be read", red(f).contains("Public IPv6 address"))
    f = demo; f.claude!.parts = 7; f.claude!.walled = 7; expect("Claude runs behind the wall", level(f, "The wall around Claude now") == .fine); f.claude!.walled = 2; expect("a part of Claude is outside", level(f, "The wall around Claude now") == .hint); f.claude!.walled = 0; expect("Claude runs without the wall", level(f, "The wall around Claude now") == .hint)
    f.claude!.parts = 0; expect("no part found is no wall", level(f, "The wall around Claude now") == .hint)
    // no check may vanish
    func missing(_ f: Facts) -> [String] { let titles = Set(findings(f).map(\.title)); return checklist.filter { titles.isDisjoint(with: $0.titles) }.map(\.name) }
    expect("each check has a row", missing(demo).isEmpty)
    var bare = Facts(); bare.proxy = "127.0.0.1:7890"; bare.claude = Claude(app: true, genuine: true); expect("also when nothing was found", missing(bare).isEmpty && red(bare).isEmpty)
    bare.wall = true; bare.denied = Set(checklist.map(\.name)); expect("also behind the wall", missing(bare).isEmpty && findings(bare).first { $0.title == "Browser history" }?.short == "cannot be read")
    bare.ways = [Way(group: .out, name: "tied to a card, IPv4", open: false)]; expect("a way around the VPN, tried behind the wall", level(bare, past) == .fine); bare.ways = [Way(group: .out, name: "tied to a card, IPv4", open: true)]; expect("and found open", level(bare, past) == .real)
    var six = Facts(); six.wall = true; six.services = [Service(name: "Wi-Fi", card: "en0", six: false)]; six.denied = ["Whether IPv6 is switched on"]; expect("IPv6 refused is not IPv6 off", findings(six).first { $0.title == "Whether IPv6 is switched on" }?.short == "cannot be read" && level(six, "IPv6 is switched off") == nil)
    expect("nothing found is not the same as refused", findings(Facts()).first { $0.title == "Browser history" }?.short == "none")
    // no VPN, no network
    f = demo; f.tunnels = []; f.proxy = nil; f.cards.removeAll { $0.card == "utun4" }; f.claudeSees = f.claudeSees.map { Seen(site: $0.site, address: "198.51.100.24", country: "DE") }
    expect("no VPN", red(f) == [seen, "Public IPv6 address"] && level(f, "VPN is on") == nil && level(f, now) == .hint)
    f = onlyRouter; f.claudeSees = []; f.othersSee = []; f.around = []; f.calls = []; f.routerSays = nil; f.card = nil; expect("offline", red(f).isEmpty && level(f, seen) == .fine)
    // Claude
    f = onlyRouter; expect("Claude is connected through the VPN", level(f, now) == .fine); f.claude!.links = [Link(from: "127.0.0.1", to: "127.0.0.1", toPort: 7890)]; expect("Claude is connected through the proxy", findings(f).first { $0.title == now }?.short == "through the VPN")
    f.claude!.links.append(Link(from: "192.168.1.20", to: "192.168.1.1", toPort: 53)); expect("a connection at home is no leak", level(f, now) == .fine); f.claude!.genuine = false; expect("a Claude app of somebody else", red(f).contains("The Claude app") && verdict(findings(f)) == "2 things to fix")
    f = demo; f.claude!.noQuestions = true; expect("Claude Code never asks", level(f, "Claude Code asks before it acts") == .real); f.claude = nil; expect("no Claude", findings(f).filter { $0.category == .claude }.map(\.level) == [.fine])
    // reading what others answer
    expect("Git identity", gitIdentity("[user]\n\tname = Alex\n\temail=a@example.com\n") == "Alex, a@example.com" && gitIdentity("[core]\n") == nil)
    expect("addresses in answers", firstAddress(in: "IP: 198.51.100.24, x 1.2") == "198.51.100.24" && field("ip", of: "fl=1\nip=2001:db8::1\nloc=DE\n") == "2001:db8::1")
    let head: [UInt8] = [1, 1, 0, 12, 0x21, 0x12, 0xa4, 0x42] + [UInt8](repeating: 7, count: 12)
    let whole: [UInt8] = [0, 0x20, 0, 8, 0, 1, 0, 0, 198 ^ 0x21, 51 ^ 0x12, 100 ^ 0xa4, 24 ^ 0x42], cut: [UInt8] = [0, 0x20, 0, 9]
    expect("the answer to a call", mappedAddress(head + whole) == "198.51.100.24" && mappedAddress(head + cut) == nil && mappedAddress([]) == nil)
    let said = servicesIn("An asterisk (*) denotes that a network service is disabled.\n(1) USB 10/100 (left)\n(Hardware Port: USB 10/100, Device: en7)\n\n(*) Wi-Fi\n(Hardware Port: Wi-Fi, Device: en0)\n\n(3) Example VPN\n(Hardware Port: com.example.vpn, Device: )\n")
    expect("network services", said.map(\.name) == ["USB 10/100 (left)", "Wi-Fi", "Example VPN"] && said.map(\.card) == ["en7", "en0", ""])
    let links = linksIn("p1\ncClaude\nf20\nn198.18.0.1:50000->203.0.113.200:443\nf21\nn[2001:db8::1]:50001->[2001:db8:5::2]:443\nf22\nn*:5353\np2\ncClaudeCheck\nf4\nn192.168.1.20:5->203.0.113.1:443\n")
    expect("open connections", links == [Link(from: "198.18.0.1", to: "203.0.113.200", toPort: 443), Link(from: "2001:db8::1", to: "2001:db8:5::2", toPort: 443)])
    func key(_ cipher: String) -> String { "-----BEGIN OPENSSH PRIVATE KEY-----\n" + Data(Array("openssh-key-v1\0".utf8) + [0, 0, 0, UInt8(cipher.utf8.count)] + Array(cipher.utf8) + [UInt8](repeating: 0, count: 20)).base64EncodedString() + "\n-----END OPENSSH PRIVATE KEY-----\n" }
    expect("keys with and without a passphrase", keyWithoutPassphrase(key("none")) == true && keyWithoutPassphrase(key("aes256-ctr")) == false && keyWithoutPassphrase("ssh-ed25519 AAAA") == nil && keyWithoutPassphrase("-----BEGIN ENCRYPTED PRIVATE KEY-----") == false)
    let madeUp = "abcdef" + "0123456789"
    expect("what looks like a password", ["export TOKEN=" + madeUp, "curl -H 'Authorization: Bearer \(madeUp)'", "git clone https://me:\(madeUp)@example.com/x", "x --password \(madeUp)"].allSatisfy(looksSecret) && !["git status", "cd secret-project", "export TOKEN=$OTHER", "ssh me@example.com"].contains(where: looksSecret))
    expect("keys in Terminal settings", keyNames("export EXAMPLE_API_KEY=\"\(madeUp)\"\nexport PATH=/usr/bin\nexport A_TOKEN=$(cat x)\n") == ["EXAMPLE_API_KEY"])
    expect("names in commands", quoted(#"A "b" $c `d` \e"#) == #""A \"b\" \$c \`d\` \\e""#)
    // the report and the window
    let text = report(findings(demo)); expect("the report keeps private things out", !["2001:db8", "198.51", "203.0", "Alex", "alex", "X0EX", "Discord", "0000-", "a0:b1", "id_ed", "Example VPN", "EXAMPLE_API", "Example H"].contains { text.contains($0) })
    expect("every row has its own name", Set(findings(demo).map(\.id)).count == findings(demo).count)
    print("\(count) tests, \(good ? "all ok" : "NOT all ok")"); return good
}
