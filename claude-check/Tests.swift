// Made-up Macs, to see that each is judged rightly. ClaudeCheck --test runs this, --demo shows the first one in the window.
import Foundation

let demo: Facts = {
    var f = Facts()
    f.cards = [("lo0", "127.0.0.1"), ("lo0", "::1"), ("lo0", "fe80::1%lo0"), ("en0", "fe80::a:1%en0"), ("en0", "2001:db8:10:20:1a2b:3c4d:5e6f:7081"), ("en0", "2001:db8:10:20:a1b2:c3d4:e5f6:708"),
               ("en0", "192.168.1.20"), ("awdl0", "fe80::b:1%awdl0"), ("utun0", "fe80::c:1%utun0"), ("utun4", "198.18.0.1"), ("utun4", "fd00:aaaa::1")].map { CardAddress(card: $0.0, address: $0.1) }
    f.seen = Seen(address: "203.0.113.7", country: "NL"); f.around = "198.51.100.24"; f.card = "en0"; f.wifiCard = true
    f.dns = ["198.18.0.2", "192.168.1.1"]; f.tunnels = ["utun4"]; f.proxy = "127.0.0.1:7890"; f.hasWifi = true; f.wifiCountry = "DE"
    f.zone = "Europe/Berlin"; f.region = "DE"; f.languages = ["de-DE", "en-US"]; f.keyboards = ["German", "ABC"]
    f.apple = "Alex Example, alex@example.com"; f.fullName = "Alex Example"; f.userName = "alex"; f.computer = "Alex's MacBook Pro"; f.files = ["SSH folder", "Terminal history", "Chrome history"]
    f.apps = ["Claude", "Discord", "Firefox", "Google Chrome", "Numbers", "Signal", "Slack", "Spotify", "Steam", "VLC", "Visual Studio Code", "Xcode"]
    f.serial = "X0EXAMPLE1"; f.hardware = "00000000-0000-0000-0000-000000000000"; f.model = "Mac16,1"; f.chip = "Apple M4"; f.memory = 16; f.system = "Version 26.2"
    f.claude = ClaudeApp(version: "1.0", sandboxed: false, mayAsk: ["Camera", "Microphone"])
    return f
}()

func test() -> Bool {
    var good = true
    func expect(_ what: String, _ yes: Bool) { print(yes ? "  ok    \(what)" : "  FAIL  \(what)"); good = good && yes }
    func real(_ f: Facts) -> [String] { findings(f).filter { $0.level == .real }.map(\.title) }
    for a in ["2a00::1", "2001:db8::1", "3fff::1", "8.8.8.8", "172.32.0.1", "100.63.0.1", "198.20.0.1"] { expect("\(a) is public", isPublic(a)) }
    for a in ["::1", "fe80::1%en0", "fd00:aaaa::1", "fc00::1", "127.0.0.1", "10.1.2.3", "192.168.1.20", "172.16.0.1", "172.31.9.9", "100.64.0.1", "198.18.0.1", "169.254.1.1", "224.0.0.251", ""] { expect("\"\(a)\" is not public", !isPublic(a)) }
    expect("VPN on, IPv6 and a way around it", real(demo) == ["Public IPv6 address", "Your address around the VPN"])
    var f = demo; f.cards.removeAll { $0.card == "en0" && $0.address.hasPrefix("2001") }; f.around = nil
    expect("VPN on and nothing leaks", real(f).isEmpty && verdict(findings(f)) == "Nothing gives away your real connection")
    f.cards.append(CardAddress(card: "utun4", address: "2001:db8:9::1")); expect("a public address from the VPN is not yours", real(f).isEmpty)
    f = demo; f.seen = Seen(address: "198.51.100.24", country: "DE"); expect("VPN on, but Claude goes around it", real(f) == ["What Claude's servers see", "Public IPv6 address"])
    func off(_ f: Facts) -> Facts { var f = f; f.tunnels = []; f.proxy = nil; f.cards.removeAll { $0.card == "utun4" }; return f }
    f = off(f); expect("no VPN", real(f) == ["What Claude's servers see", "Public IPv6 address"])
    f.seen = Seen(address: "198.51.100.77", country: "DE"); expect("no VPN, and a provider with several addresses", real(f) == ["What Claude's servers see", "Public IPv6 address"] && !findings(f).contains { $0.title.contains("around") })
    f.cards.append(CardAddress(card: "utun4", address: "198.18.0.1")); expect("a VPN that only shows by its tunnel", real(f).contains("Your address around the VPN"))
    f = demo; f.seen = Seen(address: "2001:db8:10:20:1a2b:3c4d:5e6f:7081", country: "DE"); f.around = nil; expect("IPv6 slips past the VPN", real(f) == ["What Claude's servers see", "Public IPv6 address"])
    f = demo; f.seen = nil; f.around = nil; f.card = nil; expect("offline", real(f) == ["Public IPv6 address"])
    f = demo; f.dns = ["203.0.113.53"]; expect("a provider's name server", findings(f).contains { $0.title == "Name servers" && $0.level == .hint })
    expect("Git identity", gitIdentity("[user]\n\tname = Alex\n\temail=a@example.com\n") == "Alex, a@example.com" && gitIdentity("[core]\n") == nil)
    expect("addresses in answers", firstAddress(in: "IP: 198.51.100.24, x 1.2") == "198.51.100.24" && field("ip", of: "fl=1\nip=2001:db8::1\nloc=DE\n") == "2001:db8::1")
    let text = report(findings(demo)); expect("the report keeps private things out", !["2001:db8", "198.51", "203.0", "Alex", "alex", "X0EX", "Discord", "0000-"].contains { text.contains($0) })
    expect("every row has its own name", Set(findings(demo).map(\.id)).count == findings(demo).count)
    return good
}
