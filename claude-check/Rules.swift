// What the answers mean: is it a risk, why, and what helps? Tested with made-up Macs in Tests.swift.
import Foundation

/// Whether a list from lsof (p: number of a program, R: number of the one that started it) has others than this app and its own helpers
func otherPrograms(_ list: String, me: Int32) -> Bool {
    var last = "", other = false, mine = false
    for line in list.split(whereSeparator: \.isNewline).map(String.init) + ["p"] {
        if line.hasPrefix("p") { if !last.isEmpty && !mine { other = true }; last = String(line.dropFirst()); mine = last == String(me) } else if line == "R\(me)" { mine = true }
    }
    return other
}

func quoted(_ name: String) -> String { "\"" + name.replacingOccurrences(of: #"([\\"$`])"#, with: #"\\$1"#, options: .regularExpression) + "\"" }
func turnOffSix(_ names: [String]) -> Action { .copy(names.map { "sudo networksetup -setv6off \(quoted($0))" }.joined(separator: "; ")) }
let everyday: Set<String> = ["local", "lan", "home", "home.arpa", "localdomain", "localhost", "internal", "router", "fritz.box", "workgroup"]

func hasVPN(_ f: Facts) -> Bool { !f.tunnels.isEmpty || f.proxy != nil || f.cards.contains { isTunnel($0.card) && kind($0.address) != .near } }

/// Your home, as in onlyvpn.sh
let homeZone = "America/Los_Angeles", homeRegion = "US"
func findings(_ f: Facts) -> [Finding] {
    var all: [Finding] = []
    func add(_ category: Category, _ level: Level, _ title: String, _ value: String, _ why: String, fix: String? = nil, action: Action? = nil, short: String, tags: [String] = []) {
        all.append(Finding(category: category, level: level, title: title, value: value, why: why, fix: fix, action: action, tags: tags, short: short))
    }
    func list(_ s: [Seen]) -> String { unique(s.map { "\($0.address)\($0.country.isEmpty ? "" : "  (\($0.country))")  \($0.site)" }).joined(separator: "\n") }
    func count(_ n: Int, _ one: String, _ many: String) -> String { n == 1 ? "1 \(one)" : "\(n) \(many)" }

    // ---------- which addresses are certainly yours? ----------
    let vpn = hasVPN(f)
    let own = f.cards.filter { isOwn($0.address) && !isTunnel($0.card) }, six = own.filter(\.six), four = own.filter { !$0.six }
    let router = f.routerSays.flatMap { isOwn($0) ? $0 : nil }
    func among(_ a: String, _ these: [String]) -> Bool { these.contains { sameHome($0, a) } }
    let ordinary = f.claudeSees + f.othersSee + [f.six].compactMap { $0.map { Seen(site: "IPv6", address: $0, country: "") } }
    // A connection tied to the card got another address than the same site gives the ordinary way: that one went around the VPN
    let around = !vpn ? [] : unique(f.around.filter { a in
        among(a.address, own.map(\.address)) || a.address == router || (ordinary.first { $0.site == a.site }.map { $0.address != a.address } ?? !ordinary.contains { $0.address == a.address })
    }.map(\.address))
    let yours = own.map(\.address) + [router].compactMap { $0 } + f.before + around
    func mine(_ a: String) -> Bool { among(a, yours) }

    // ---------- your real address ----------
    let enforce = "In your VPN app, make every connection use the VPN. In Shadowrocket: Settings > Tunnel > Enforce Routes, then switch the VPN off and on."
    if f.claudeSees.isEmpty { add(.connection, .fine, "What Claude's servers see", "no answer", "There is no connection to them right now.", short: "no answer") }
    else {
        let bad = f.claudeSees.filter { mine($0.address) }, land = unique(f.claudeSees.map(\.country).filter { !$0.isEmpty }).joined(separator: ", ")
        let comparable = f.claudeSees.allSatisfy { s in yours.contains { $0.contains(":") == s.address.contains(":") } }
        if !vpn { add(.connection, .real, "What Claude's servers see", list(f.claudeSees), "No VPN is on here, so this is your own address, unless your router has a VPN.", fix: "Switch your VPN on. This looks again by itself.", short: "no VPN, \(land)") }
        else if !bad.isEmpty { add(.connection, .real, "What Claude's servers see", list(f.claudeSees), "\(bad.count == f.claudeSees.count ? "This is" : "One of these is") your own address, so Claude goes past your VPN.", fix: "In your VPN app, send claude.ai, claude.com and anthropic.com through the VPN.", short: "own address, \(land)") }
        else if f.wall, f.claudeSees.allSatisfy({ f.confirmed.contains($0.address) }) { add(.connection, .fine, "What Claude's servers see", list(f.claudeSees), "The address of your VPN, as you confirmed it. Your own could not be found out from in here.", short: "VPN, \(land)") }
        else if comparable { add(.connection, .fine, "What Claude's servers see", list(f.claudeSees), "Not your own address, so your VPN does its work.", short: "VPN, \(land)") }
        else { add(.connection, .hint, "What Claude's servers see", list(f.claudeSees), "Probably your VPN's address, but your own could not be found out to compare.", fix: "To be sure, switch the VPN off, wait for this to look again, and switch it back on. Quit Claude first, or it sees your address meanwhile. Yours is only remembered until you close this.", short: "probably VPN, \(land)") }
    }
    if six.isEmpty { add(.connection, .fine, "Public IPv6 address", "none", "No network card has one, so no app can read one.", short: "none") }
    else {
        let services = unique(f.services.filter { s in six.contains { $0.card == s.card } }.map(\.name))
        add(.connection, .real, "Public IPv6 address", six.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"),
            "Yours alone, and any app can read it, VPN or not. It names your internet provider and roughly where you live.\(six.contains { hardwareInside($0.address) } ? " The hardware address of your network card is inside it too." : "")",
            fix: services.isEmpty ? nil : "Switch IPv6 off with this command. It lasts, and other apps then use IPv4. Undo it with -setv6automatic in place of -setv6off.", action: services.isEmpty ? nil : turnOffSix(services),
            short: "\(six.count) on \(unique(six.map(\.card)).joined(separator: ", "))")
    }
    let open = f.services.filter { s in s.six && !six.contains { $0.card == s.card } }.map(\.name)
    if f.denied.contains("Whether IPv6 is switched on") { }      // then an empty list means nothing
    else if !open.isEmpty {
        add(.connection, .hint, "IPv6 is still switched on", open.joined(separator: ", "), "These have no public IPv6 address now, but get one as soon as a network offers it, such as at a friend's or over a phone.",
            fix: "Switch it off for them too.", action: turnOffSix(open), short: count(open.count, "connection", "connections"), tags: open)
    } else if six.isEmpty, !f.services.isEmpty { add(.connection, .fine, "IPv6 is switched off", "for every connection", "No network can give this Mac an IPv6 address, so it stays that way.", short: "everywhere") }
    if !four.isEmpty { add(.connection, .real, "Public IPv4 address", four.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"), "This Mac is on the internet without a router in between, and any app can read its address.", short: "\(four.count)") }
    let tied = f.ways.filter { $0.name.hasPrefix("tied to") }, asked = f.ways.first { $0.name == "asking your router" }
    if vpn {
        if !around.isEmpty { add(.connection, .real, "Your address around the VPN", around.joined(separator: "\n"), "An app can tie a connection to your network card, \(f.card ?? "?"). It then skips the VPN and learns your real address. A website cannot do this, and an app has to do it on purpose.", fix: enforce, short: "reachable over \(f.card ?? "?")") }
        else if f.card == nil, !tied.isEmpty {      // behind the wall nobody tells which cards there are, so each was tried
            let open = tied.filter(\.open).map(\.name)
            add(.connection, open.isEmpty ? .fine : .real, "Your address around the VPN", open.isEmpty ? "not reachable" : open.joined(separator: ", "), open.isEmpty ? "A connection tied to a network card is refused." : "A connection tied to a network card gets out, past the VPN.", short: open.isEmpty ? "not reachable" : "reachable")
        } else if f.card != nil { add(.connection, .fine, "Your address around the VPN", "not reachable", f.around.isEmpty ? "A connection tied to your network card gets no answer." : "Also a connection tied to your network card goes through the VPN.", short: "not reachable") }
        if let s = f.six {
            if mine(s) { add(.connection, .real, "IPv6 goes past the VPN", s, "Your VPN only takes IPv4, so a server that Claude reaches over IPv6 sees your real address.", fix: "Switch IPv6 off, as above.", short: "yes") }
            else { add(.connection, .fine, "IPv6 through the VPN", s, "IPv6 connections leave with your VPN's address.", short: "yes") }
        } else { add(.connection, .fine, "IPv6 past the VPN", "nothing gets out", "No server can be reached over IPv6, so none learns your address that way.", short: "nothing gets out") }
        let sites = f.othersSee.filter { o in !f.claudeSees.contains { $0.address == o.address } }, bad = sites.filter { mine($0.address) }
        if !bad.isEmpty { add(.connection, .real, "Some sites see your real address", list(bad), "Your VPN lets some sites through directly, often those of one country. An app only has to ask one of them.", fix: "In your VPN app, send everything through the VPN. In Shadowrocket: Global Routing > Proxy. Sites from home may then be slower.", short: bad.map(\.site).joined(separator: ", ")) }
        else if !sites.isEmpty, !f.claudeSees.isEmpty { add(.connection, .hint, "Some sites see another address", list(sites), "Not the one that Claude sees. It is another server of your VPN, or your own address if your VPN lets some sites through directly.", fix: "If you do not know it, send everything through the VPN. In Shadowrocket: Global Routing > Proxy.", short: sites.map(\.site).joined(separator: ", ")) }
        if let router { add(.connection, .real, "Your router tells your address", router, "Any app can ask your router for the address you have on the internet, and it answers, VPN or not.", fix: "In your router's settings, switch off UPnP and NAT-PMP. Some games and file sharing then connect less well. Nothing on the Mac can stop it.", short: "yes") }
        else if f.card == nil, let asked, !asked.open { add(.connection, .fine, "Your router tells your address", "no", "An app gets no answer from it.", short: "no") }
        else if f.card != nil { add(.connection, .fine, "Your router tells your address", "no", f.routerSays == nil ? "It does not answer when an app asks." : "It has no public address itself.", short: "no") }
        let calls = f.calls.filter(mine), strange = f.calls.filter { c in !ordinary.contains { $0.address == c } }
        if !calls.isEmpty { add(.connection, .real, "Calls go past the VPN", calls.joined(separator: "\n"), "Voice and video use another kind of connection (UDP), and your VPN lets it out directly. Pages with calls learn your real address this way.", fix: "In your VPN app, send UDP through the VPN or block it. In Shadowrocket: switch on UDP for your server, and in the config file under [General] set udp-policy-not-supported-behaviour = REJECT.", short: "yes") }
        else if !strange.isEmpty { add(.connection, .hint, "Address of calls", strange.joined(separator: "\n"), "Voice and video leave with another address than the one Claude sees. It is probably another server of your VPN.", short: "another address") }
        else { add(.connection, .fine, "Calls past the VPN", f.calls.isEmpty ? "nothing gets out" : "no", f.calls.isEmpty ? "The kind of connection that voice and video use gets no answer." : "Voice and video leave with your VPN's address too.", short: f.calls.isEmpty ? "nothing gets out" : "no") }
    }

    // ---------- every address, one by one ----------
    func order(_ card: String) -> Int { card.hasPrefix("en") ? 0 : isTunnel(card) ? 1 : card == "lo0" ? 3 : 2 }
    for a in f.cards.sorted(by: { (order($0.card), $0.card) < (order($1.card), $1.card) }) {
        let tunnel = isTunnel(a.card), k = kind(a.address), level: Level, what: String, why: String
        let name = f.names[a.card] ?? (!tunnel ? nil : f.tunnels.contains(a.card) ? "your VPN" : k == .near ? "a tunnel" : "another VPN")
        switch k {
        case .own where !tunnel: (level, what, why) = (.real, "public", "Public, and only you have it. It leads to your internet provider and roughly to where you live.")
        case .own where among(a.address, own.map(\.address)): (level, what, why) = (.real, "public, from your home", "It is in your tunnel, but has the same first half as your home's addresses.")
        case .own: (level, what, why) = (.hint, "public, from a VPN", "Belongs to your VPN, not to your home. If your VPN gives each customer an address of their own, it can recognise you.")
        case .near where hardwareInside(a.address): (level, what, why) = (.hint, "only next to you, with the hardware address", "Only works between devices next to each other, and does not say where you are. But the hardware address of the card is inside, which never changes, so it can recognise this Mac.")
        case .near: (level, what, why) = (.fine, "only next to you", "Only works between devices right next to each other. It is made up, and no server ever sees it.")
        case .inside where a.six && !tunnel: (level, what, why) = (.hint, "only at home", "Private, and does not say where you are. But its first half is the same for all devices in your home and in no other, so it can recognise your home network.")
        case .inside: (level, what, why) = (.fine, tunnel ? "only inside the tunnel" : "only at home", tunnel ? "Private: it only exists between this Mac and your VPN." : "Private: millions of homes use the same ones.")
        case .itself: (level, what, why) = (.fine, "this Mac to itself", "The same on every computer.")
        case .other: (level, what, why) = (.fine, "special", "Not an address that leads to you.")
        }
        add(.cards, level, "\(a.card) \(a.six ? "IPv6" : "IPv4")\(name.map { ", \($0)" } ?? "")", a.address, why, fix: level == .hint && k == .inside ? "Goes away when IPv6 is switched off for this connection." : nil, short: what)
    }

    if f.wall, f.cards.isEmpty { add(.cards, .fine, "Every address", "cannot be read", "macOS refuses to list the network cards behind the wall, so en0, utun4 and the others are not there for Claude.", short: "cannot be read") }

    // ---------- VPN and router ----------
    if vpn {
        let signs = f.tunnels + f.vpnNames + [f.proxy].compactMap { $0 }
        add(.network, .hint, "VPN is on", signs.joined(separator: ", "), "Any app can see this, so it knows that the address the servers see is probably not your home's. It does not learn your real one from it. An ordinary app cannot be kept from seeing it.",
            short: (f.tunnels + [f.proxy].compactMap { $0 }).joined(separator: ", "), tags: signs)
    }
    if !f.dns.isEmpty {
        let home = f.dns.filter(mine), provider = f.dns.filter { isOwn($0) && !publicNameServers.contains($0) }
        if !home.isEmpty { add(.network, .real, "Name servers", f.dns.joined(separator: ", "), "\(home[0]) is your router's public address, so it leads to your home like your own.", fix: "Goes away when IPv6 is switched off.", short: "your router's public address", tags: f.dns) }
        else if !provider.isEmpty { add(.network, .hint, "Name servers", f.dns.joined(separator: ", "), "\(provider.joined(separator: " and ")) may belong to your internet provider, which says which one you have.", fix: "System Settings > Wi-Fi > Details > DNS: enter one that many people use, such as 1.1.1.1.", short: "\(provider.count) maybe of a provider", tags: f.dns) }
        else { add(.network, .fine, "Name servers", f.dns.joined(separator: ", "), "Your router, your VPN app or a service that many people use.", short: "\(f.dns.count), none of a provider", tags: f.dns) }
    }
    let domains = f.domains.filter { !everyday.contains($0.lowercased()) }
    if !domains.isEmpty { add(.network, .hint, "Name of your network", domains.joined(separator: ", "), "Your router hands this name out. It often names a provider, a company or a school.", short: "readable") }
    if !f.gateways.isEmpty {
        let tells = f.gateways.filter(hardwareInside), level: Level = f.gateways.contains(where: isOwn) ? .real : tells.isEmpty ? .fine : .hint
        add(.network, level, "Address of your router at home", f.gateways.joined(separator: ", "), level == .real ? "It is public, so it leads to your home." : level == .hint ? "It has your router's hardware address inside. Such numbers are nearly the same as the one your Wi-Fi sends out, and there are maps of those. An app would have to look it up on purpose." : "Only works in your home, and millions of homes use the same. Apple's network functions tell it to every app.",
            fix: level == .hint ? "Goes away behind the wall, or when IPv6 is switched off." : nil, short: level == .real ? "public" : level == .hint ? "with its hardware address inside" : "private")
    }
    if let hardware = f.routerHardware { add(.network, .hint, "Hardware address of your router", hardware, "Often nearly the same as the number that your Wi-Fi sends out, and there are maps of those numbers. An app would have to look it up on purpose.", short: "readable") }
    if let name = f.wifiName { add(.network, .hint, "Wi-Fi name", name, "Wi-Fi names are on public maps, so a name can lead to a home.", short: "readable") }
    else if f.hasWifi { add(.network, .fine, "Wi-Fi name", "hidden by macOS", "Apps only get it if you allow them your location.", short: "hidden") }
    if !f.knownWifi.isEmpty { add(.network, .hint, "Wi-Fi networks you have used", "\(f.knownWifi.count)", "macOS gives any app the names of all networks this Mac has joined. Such names are on public maps, so together they can show where you live, work and travel.", fix: "System Settings > Wi-Fi > Advanced: remove the ones you no longer use.", short: "\(f.knownWifi.count) names", tags: f.knownWifi) }
    if let country = f.wifiCountry, !country.isEmpty { add(.network, .hint, "Wi-Fi country", country, "The country your Wi-Fi is set to, which it takes from the routers around you.", short: country) }

    // ---------- every way, tried one by one ----------
    for group in Way.Group.allCases {
        let tried = f.ways.filter { $0.group == group && !($0.door == "servers" && $0.open && f.opened.contains("servers")) }; if tried.isEmpty { continue }
        if group == .doors, f.ways.contains(where: { $0.door == "servers" && $0.open }), f.wall, f.opened.contains("servers") {
            add(.wall, .mine, "Servers on this Mac", "opened by me", "Claude may start servers on this Mac, such as for a website it builds. \(f.opened.contains("vpn") ? "\"Only through my VPN\" is off, so your network may reach them, as with any other app." : "macOS's own firewall turns away whatever comes from your network for them.")", short: f.opened.contains("vpn") ? "opened by me, also for your network" : "opened by me, not for your network") }
        let mine = f.wall ? tried.filter { $0.open && $0.door.map(f.opened.contains) == true }.map(\.name) : [], open = tried.filter(\.open).map(\.name).filter { !mine.contains($0) }, title = mine.isEmpty ? group.rawValue : "\(group.rawValue), opened"
        if !mine.isEmpty { add(.wall, .mine, title, "\(mine.count) of \(tried.count) opened by me", group == .files ? "Claude may work with your files, so it can read these too. None of them leads past the VPN." : group == .doors ? "You switched this on. These programs are outside the wall, so through them Claude could learn what the wall hides. It is only possible while IPv6 is off and Enforce Routes is on." : "You switched this protection off, so all of this works for Claude, as for any other app.", fix: group == .files ? nil : "To close it again, switch the protection on.", short: "\(mine.count) of \(tried.count): \(mine.joined(separator: ", "))", tags: mine)
            if open.isEmpty && mine.count == tried.count { continue } }
        let shut = tried.filter { !$0.open }.map(\.name), all = mine.isEmpty ? "all \(shut.count) closed" : "the other \(shut.count) closed"
        if open.isEmpty { add(.wall, .fine, group.rawValue, all, f.wall ? "Each of these was tried from behind the wall, and refused: \(shut.joined(separator: ", "))." : "Each of these was tried, and none worked: \(shut.joined(separator: ", ")).", short: all) }
        else if f.wall { add(.wall, .real, group.rawValue, "\(open.count) of \(tried.count) still open", "The wall has a gap here: these worked from behind it.", fix: "Do not start Claude this way until this is repaired.", short: "OPEN: \(open.joined(separator: ", "))", tags: open) }
        else { add(.wall, .hint, group.rawValue, "\(open.count) of \(tried.count) open", "Normal for an app that is not behind a wall, so the Claude app can use them too.", short: "\(open.count) of \(tried.count) open, no wall", tags: open) }
    }

    // ---------- Claude ----------
    if let c = f.claude {
        if c.app {
            if c.genuine { add(.claude, .fine, "The Claude app", "\(c.version), genuine", "Signed by Anthropic.", short: "\(c.version), genuine") }
            else { add(.claude, .real, "The Claude app", "\(c.version), not signed by Anthropic", "This may not be the real Claude app, or something has changed it.", fix: "Do not use it. Delete it and get it again from Anthropic.", action: .open("https://claude.com/download"), short: "not signed by Anthropic") }
            let tunnels = f.cards.filter { isTunnel($0.card) }.map(\.address)
            let past = c.links.filter { l in kind(l.from) != .itself && !among(l.from, tunnels) && !tunnels.contains(l.from) && isOwn(l.to) }, through = c.links.filter { l in tunnels.contains(l.from) || (kind(l.from) == .itself && f.proxy?.hasSuffix(":\(l.toPort)") == true) }
            let title = "How Claude is connected now"
            if !c.running { add(.claude, .fine, title, "not running", "Open Claude and click Check Again to see whether it uses your VPN.", short: "not running") }
            else if past.isEmpty && through.isEmpty { add(.claude, .fine, title, "no open connection", "Nothing to see at this moment.", short: "no open connection") }
            else if !vpn { add(.claude, .hint, title, "without a VPN", "No VPN is on, so Claude's servers see your own address.", short: "without a VPN") }
            else if past.isEmpty { add(.claude, .fine, title, "through your VPN, \(count(through.count, "connection", "connections"))", "All connections that the Claude app has open go through your VPN.", short: "through the VPN") }
            else { add(.claude, .real, title, "\(past.count) of \(past.count + through.count) go past your VPN\n" + unique(past.map { "\($0.from) to \($0.to)" }).prefix(4).joined(separator: "\n"), "These leave straight from your network card, so the other side sees your real address. They may be from before the VPN was on.", fix: "Quit Claude with Command-Q and open it again while the VPN is on. If this stays red: \(enforce)", short: "\(past.count) of \(past.count + through.count) past the VPN") }
            if c.running && !f.wall {
                let title = "The wall around Claude now", all = c.walled == c.parts && c.parts > 0
                if all { add(.claude, .fine, title, "holds, around all \(c.parts) parts of it", "This was asked of macOS about the running Claude app itself: it is refused the network settings and every way past your VPN app. So Claude cannot read your addresses, your router or your Wi-Fi names, whatever is shown here.", short: "holds, around all \(c.parts) parts") }
                else if c.walled > 0 && c.walled < c.parts { add(.claude, .hint, title, "around \(c.walled) of \(c.parts) parts of it", "Asked of macOS about the running Claude app. Its main program is behind the wall, but something else started another part of Claude outside it, such as Chrome with the Claude extension.", fix: "Quit Claude and that browser, then start Claude with the launcher.", short: "\(c.walled) of \(c.parts) parts") }
                else { add(.claude, .hint, title, "none", "Asked of macOS about the running Claude app: it was started the normal way, so nothing is refused.", fix: "For the wall, quit Claude and start it with the launcher.", short: "none, started the normal way") }
            }
            if f.wall { add(.claude, .fine, "App sandbox", "the wall stands in for it", "The Claude app has none of its own. The wall is macOS's sandbox too, put around the app from outside before it starts.", short: "the wall stands in for it") }
            else if c.sandboxed { add(.claude, .fine, "App sandbox", "on", "Apple's app sandbox limits the app, so it can read less than this shows.", short: "on") }
            else { add(.claude, .hint, "App sandbox", "off", "Usual for apps from outside the App Store. It means that the Claude app can read all that is shown here without asking.", short: "off") }
            if !f.wall, c.mayAsk.contains(where: { $0.hasPrefix("Location") }) { add(.claude, .hint, "Location", "look for yourself", "macOS does not let this app see what you have allowed Claude. Your location would give away more than anything else here.", fix: "See that Claude is off in this list, or not in it.", action: locationPage, short: "to look at by hand") }
            if !c.mayAsk.isEmpty { add(.claude, .fine, "May ask you for", c.mayAsk.joined(separator: ", "), "It gets these only if you choose Allow. With Local Network it could also talk to your router and other devices at home.", fix: "See what you have allowed.", action: privacyPage, short: c.mayAsk.joined(separator: ", "), tags: c.mayAsk) }
        }
        if !c.tools.isEmpty { add(.claude, .hint, "Extensions and tools", c.tools.joined(separator: ", "), "Each is a program that Claude can use on this Mac or a service it sends things to. They are as trustworthy as who made them.", fix: "Remove the ones you do not use, in Claude under Settings > Extensions and Developer, or with: claude mcp remove NAME", short: "\(c.tools.count)", tags: c.tools) }
        if !c.toolsWithKeys.isEmpty { add(.claude, .hint, "Keys in Claude's settings", c.toolsWithKeys.joined(separator: ", "), "These tools have a password or key in a plain settings file, which any app can open.", short: "\(c.toolsWithKeys.count)", tags: c.toolsWithKeys) }
        if !c.browsers.isEmpty { add(.claude, .hint, "Way into your browser", c.browsers.joined(separator: ", "), "Claude has set up a link to these browsers. It only does something if you add the Claude extension there, which then works in your browser as you, signed in everywhere.", short: c.browsers.joined(separator: ", "), tags: c.browsers) }
        if c.code {
            if c.noQuestions { add(.claude, .real, "Claude Code asks before it acts", "never", "It may run any command and change any file on this Mac without asking. Anthropic advises this only inside a container or virtual machine.", fix: "In ~/.claude/settings.json, delete the line with bypassPermissions.", action: .copy("open -e ~/.claude/settings.json"), short: "never") }
            else if !c.free.isEmpty { add(.claude, .hint, "Claude Code asks before it acts", "not for \(c.free.joined(separator: ", "))", "You have allowed these for everything, so it does not ask any more.", fix: "Allow single commands instead, in ~/.claude/settings.json under allow.", action: .copy("open -e ~/.claude/settings.json"), short: "not for \(c.free.joined(separator: ", "))") }
            else { add(.claude, .fine, "Claude Code asks before it acts", "yes", "Your settings allow nothing for everything.", short: "yes") }
            if c.projectTools { add(.claude, .hint, "Tools that a project brings", "started without asking", "Claude Code starts the tools (MCP servers) that a downloaded project names, without asking you.", fix: "In ~/.claude/settings.json, delete the line with enableAllProjectMcpServers.", action: .copy("open -e ~/.claude/settings.json"), short: "started without asking") }
            if c.chats > 0 { add(.claude, .hint, "Claude Code chats on this Mac", "\(c.chats)", "Plain files with all that was said and read, keys and passwords too. Any app can open them. Claude Code deletes them after 30 days unless you changed that.", short: "\(c.chats)") }
        }
    } else { add(.claude, .fine, "Claude", "not installed", "Neither the Claude app nor Claude Code is here. Any ordinary Mac app can read what the other pages show.", short: "not installed") }

    // ---------- files ----------
    if !f.openKeys.isEmpty { add(.files, .hint, "SSH keys without a passphrase", f.openKeys.joined(separator: ", "), "Whoever copies such a file can use it at once, to get into your servers or GitHub.", fix: "Give each a passphrase. The key stays the same.", action: .copy(f.openKeys.map { "ssh-keygen -p -f ~/.ssh/\(quoted($0))" }.joined(separator: "; ")), short: "\(f.openKeys.count)", tags: f.openKeys) }
    if f.secretLines > 0 { add(.files, .hint, "Passwords in your Terminal history", count(f.secretLines, "line looks like one", "lines look like one"), "Every command you type is kept in a plain file. This only counted them; it does not show or keep them.", fix: "Delete those lines with this command, and change those passwords.", action: .copy("open -e ~/.zsh_history"), short: "\(f.secretLines) lines") }
    else if f.history { add(.files, .fine, "Terminal history", "readable", "Nothing in it looks like a password or key.", short: "nothing that looks like a password") }
    if !f.shellKeys.isEmpty { add(.files, .hint, "Keys in your Terminal settings", f.shellKeys.joined(separator: ", "), "They stand in a plain file such as .zshrc, and every program you start in Terminal gets them, Claude Code too.", short: "\(f.shellKeys.count)", tags: f.shellKeys) }
    if !f.logins.isEmpty { add(.files, .hint, "Saved logins", f.logins.joined(separator: ", "), "Files with which these programs sign in. Some hold a key that works anywhere.", short: f.logins.joined(separator: ", "), tags: f.logins) }
    if !f.browsing.isEmpty { add(.files, .hint, "Browser history", f.browsing.joined(separator: ", "), "macOS asks before an app opens your Documents or Photos, but not for these.", short: f.browsing.joined(separator: ", "), tags: f.browsing) }
    if f.downloads { add(.files, .hint, "List of your downloads", "readable", "macOS keeps a list of the files you downloaded and the websites they came from. An app does not have to ask for it.", short: "readable") }
    if !f.surroundings.isEmpty { add(.files, .hint, "Keys that every app gets", f.surroundings.joined(separator: ", "), "They stand in the settings that macOS hands to each app when it starts.", short: "\(f.surroundings.count)", tags: f.surroundings) }
    if f.clipboard { add(.files, .hint, "Clipboard", "readable", "An app can read what you copied last, such as a password. macOS may ask you first. Claude needs it for pasting, so the wall leaves it alone.", short: "readable") }

    // ---------- you and this Mac ----------
    if let apple = f.apple { add(.person, .hint, "Apple Account", apple, "The name and e-mail address of your iCloud account are in a file that an ordinary app can open.", short: "readable") }
    add(.person, .hint, "Your name on this Mac", "\(f.fullName)  (\(f.userName))", "Also part of the path of every file that you give Claude.", short: "readable")
    if let git = f.git { add(.person, .hint, "Name and e-mail in Git", git, "From .gitconfig in your home folder. Claude Code puts them into your commits.", short: "readable") }
    if !f.bluetooth.isEmpty { add(.person, .hint, "Names of your Bluetooth devices", f.bluetooth.joined(separator: ", "), "Headphones and phones often have their owner's name in theirs.", short: "\(f.bluetooth.count)", tags: f.bluetooth) }
    let owner = f.fullName.split(separator: " ").contains { $0.count > 2 && f.computer.localizedCaseInsensitiveContains($0) }
    add(.person, owner ? .hint : .fine, "Name of the Mac", f.computer, owner ? "Your own name is in it." : "Your own name is not in it.", fix: owner ? "System Settings > General > About > Name." : nil, short: owner ? "has your name in it" : "does not have your name in it")
    // Behind the wall Claude is always shown those of your home, unless you switched that off
    func atHome(_ title: String, _ shown: String, _ home: String, _ door: String, _ otherwise: String) {
        if !f.wall || shown.isEmpty { add(.place, .hint, title, shown, otherwise, short: shown) }
        else if f.opened.contains(door) { add(.place, .mine, title, shown, "The one that is set on this Mac. You switched off that Claude is shown the one of your home.", short: "\(shown), opened by me") }
        else if shown == home { add(.place, .fine, title, shown, "The one of your home, which Claude is always shown, wherever you are. What is set on this Mac is closed to it.", short: shown) }
        else { add(.place, .real, title, shown, "Claude should be shown \(home), the one of your home, but it is shown this one.", fix: "Do not start Claude this way until this is repaired.", short: "shows \(shown)") }
    }
    atHome("Time zone", f.zone, homeZone, "zone", "Follows where your Mac is, unless you set it by hand. Websites get it too.")
    atHome("Region", f.region, homeRegion, "region", "From System Settings > General > Language & Region.")
    add(.place, .hint, "Languages", f.languages.joined(separator: ", "), "In your order of preference. Websites get them too.", short: f.languages.joined(separator: ", "), tags: f.languages)
    if !f.keyboards.isEmpty { add(.place, .hint, "Keyboards", f.keyboards.joined(separator: ", "), "Which languages you type in.", short: f.keyboards.joined(separator: ", "), tags: f.keyboards) }
    let ids = [f.serial, f.hardware].compactMap { $0 }
    if !ids.isEmpty { add(.mac, .hint, "Serial number and hardware ID", ids.joined(separator: "\n"), "They never change, so they recognise this Mac also with another account, another VPN or after a new installation. They do not say who or where you are.\(f.wall ? " The wall lets Claude see the real ones, as you chose." : "")", short: "readable") }
    if !f.apps.isEmpty { add(.mac, .hint, "Apps you have", "\(f.apps.count)", "The list says a lot about a person, and names your VPN app.", short: "\(f.apps.count)", tags: f.apps) }
    if !f.programs.isEmpty { add(.mac, .hint, "Programs that are running", "\(f.programs.count)", "Any app can see what else is open, your VPN app too.", short: "\(f.programs.count)", tags: f.programs) }
    add(.mac, .fine, "Model", f.model, "The same as on very many other Macs.", short: f.model)
    add(.mac, .fine, "System", "macOS \(f.system)", "The same as on very many other Macs.", short: f.system)

    // Behind the wall, what Claude may read because you want it to work with your files is not a warning, but it is marked
    if f.wall && f.opened.contains("files") { all = all.map { a in
        guard a.level == .hint && (a.category == .files || ["Serial number and hardware ID", "Apple Account"].contains(a.title)) else { return a }
        return Finding(category: a.category, level: .mine, title: a.title, value: a.value, why: a.why + (a.category == .mac ? "" : " You opened this, so that Claude can work with your files and logins."), fix: a.fix, action: a.action, tags: a.tags, short: a.short)
    } }

    // ---------- no check may vanish ----------
    // A check that found nothing, or was refused, says so. Otherwise nobody can tell it from one that is gone
    for check in checklist where !all.contains(where: { check.titles.contains($0.title) }) && check.applies(f, vpn) {
        let no = f.denied.contains(check.name)
        all.append(Finding(category: check.category, level: .fine, title: check.name, value: no ? "cannot be read" : check.nothing, why: no ? (f.wall ? "This was tried, and macOS refused it because of the wall." : "This was tried, and macOS refused it.") : check.why, short: no ? "cannot be read" : check.nothing))
    }
    return Category.allCases.flatMap { c in all.filter { $0.category == c } }
}
/// Checks that have a row of their own even when there is nothing to tell. titles: the rows that count as an answer
struct Check { let category: Category, name: String, titles: [String], nothing: String, why: String; var applies: (Facts, Bool) -> Bool = { _, _ in true } }
let checklist: [Check] = {
    func check(_ c: Category, _ name: String, _ nothing: String, _ why: String, also: [String] = [], if applies: @escaping (Facts, Bool) -> Bool = { _, _ in true }) -> Check { Check(category: c, name: name, titles: [name] + also, nothing: nothing, why: why, applies: applies) }
    let app: (Facts, Bool) -> Bool = { f, _ in f.claude?.app == true }, any: (Facts, Bool) -> Bool = { f, _ in f.claude != nil }, vpn: (Facts, Bool) -> Bool = { _, vpn in vpn }
    return [
        check(.connection, "Public IPv4 address", "none", "No network card has a public one that could be read."),
        check(.connection, "Whether IPv6 is switched on", "only where shown above", "No other connection has it switched on.", also: ["IPv6 is still switched on", "IPv6 is switched off"]),
        check(.connection, "Your address around the VPN", "no answer", "There is no network card in use to try it with.", if: vpn),
        check(.connection, "Your router tells your address", "no answer", "There is no router to ask right now.", if: vpn),
        check(.connection, "Some sites see another address", "no", "The other websites that were asked see the same address as Claude, or did not answer.", also: ["Some sites see your real address"], if: vpn),
        check(.network, "Name servers", "none found", "macOS names none right now."),
        check(.network, "Name of your network", "nothing special", "Your router gives it no name, or one that very many homes have."),
        check(.network, "Address of your router at home", "not told", "Apple's network functions do not name it right now, as the VPN stands in between."),
        check(.network, "Hardware address of your router", "not told", "macOS keeps it back."),
        check(.network, "Wi-Fi name", "no Wi-Fi", "This Mac has no Wi-Fi card."),
        check(.network, "Wi-Fi country", "not told", "macOS keeps it back, or Wi-Fi is off."),
        check(.network, "Wi-Fi networks you have used", "none", "macOS names none."),
        check(.claude, "Location", "not asked for", "The Claude app has no way to ask you for it.", if: app),
        check(.claude, "Extensions and tools", "none", "You have added none to Claude.", if: any),
        check(.claude, "Keys in Claude's settings", "none", "No tool there has a password or key in a plain file.", if: any),
        check(.claude, "Way into your browser", "none", "Claude has set up no link to a browser.", if: any),
        check(.claude, "Claude Code asks before it acts", "Claude Code is not used here", "There are no settings of Claude Code on this Mac.", if: any),
        check(.files, "SSH keys without a passphrase", "none", "There is none in the usual folder."),
        check(.files, "Terminal history", "none", "There is no such file.", also: ["Passwords in your Terminal history"]),
        check(.files, "Keys in your Terminal settings", "none", "There is none in the usual files, such as .zshrc."),
        check(.files, "Saved logins", "none", "None of the usual files is there."),
        check(.files, "Browser history", "none", "There is none of Chrome, Edge, Brave or Firefox in the usual places."),
        check(.files, "List of your downloads", "none", "There is no such list."),
        check(.files, "Keys that every app gets", "none", "None of the settings that macOS hands to each app looks like one."),
        check(.files, "Clipboard", "empty", "Nothing is copied right now."),
        check(.person, "Apple Account", "not told", "It is not in the file where apps could find it on older versions of macOS."),
        check(.person, "Name and e-mail in Git", "none", "There is no .gitconfig with a name in it."),
        check(.person, "Names of your Bluetooth devices", "none", "macOS names none."),
        check(.place, "Keyboards", "not told", "macOS names none."),
        check(.mac, "Serial number and hardware ID", "not told", "macOS keeps them back."),
        check(.mac, "Apps you have", "none", "The Applications folder looks empty."),
        check(.mac, "Programs that are running", "not told", "macOS names none."),
    ]
}()
