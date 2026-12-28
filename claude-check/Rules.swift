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
    if f.wall { }      // behind the wall it does not matter whether IPv6 is on
    else if !open.isEmpty {
        add(.connection, .hint, "IPv6 is still switched on", open.joined(separator: ", "), "These have no public IPv6 address now, but get one as soon as a network offers it, such as at a friend's or over a phone.",
            fix: "Switch it off for them too.", action: turnOffSix(open), short: count(open.count, "connection", "connections"), tags: open)
    } else if six.isEmpty, !f.services.isEmpty { add(.connection, .fine, "IPv6 is switched off", "for every connection", "No network can give this Mac an IPv6 address, so it stays that way.", short: "everywhere") }
    if !four.isEmpty { add(.connection, .real, "Public IPv4 address", four.map { "\($0.address)  (\($0.card))" }.joined(separator: "\n"), "This Mac is on the internet without a router in between, and any app can read its address.", short: "\(four.count)") }
    if vpn {
        if !around.isEmpty { add(.connection, .real, "Your address around the VPN", around.joined(separator: "\n"), "An app can tie a connection to your network card, \(f.card ?? "?"). It then skips the VPN and learns your real address. A website cannot do this, and an app has to do it on purpose.", fix: enforce, short: "reachable over \(f.card ?? "?")") }
        else if f.card != nil { add(.connection, .fine, "Your address around the VPN", "not reachable", f.around.isEmpty ? "A connection tied to your network card gets no answer." : "Also a connection tied to your network card goes through the VPN.", short: "not reachable") }
        if let s = f.six {
            if mine(s) { add(.connection, .real, "IPv6 goes past the VPN", s, "Your VPN only takes IPv4, so a server that Claude reaches over IPv6 sees your real address.", fix: "Switch IPv6 off, as above.", short: "yes") }
            else { add(.connection, .fine, "IPv6 through the VPN", s, "IPv6 connections leave with your VPN's address.", short: "yes") }
        } else { add(.connection, .fine, "IPv6 past the VPN", "nothing gets out", "No server can be reached over IPv6, so none learns your address that way.", short: "nothing gets out") }
        let sites = f.othersSee.filter { o in !f.claudeSees.contains { $0.address == o.address } }, bad = sites.filter { mine($0.address) }
        if !bad.isEmpty { add(.connection, .real, "Some sites see your real address", list(bad), "Your VPN lets some sites through directly, often those of one country. An app only has to ask one of them.", fix: "In your VPN app, send everything through the VPN. In Shadowrocket: Global Routing > Proxy. Sites from home may then be slower.", short: bad.map(\.site).joined(separator: ", ")) }
        else if !sites.isEmpty, !f.claudeSees.isEmpty { add(.connection, .hint, "Some sites see another address", list(sites), "Not the one that Claude sees. It is another server of your VPN, or your own address if your VPN lets some sites through directly.", fix: "If you do not know it, send everything through the VPN. In Shadowrocket: Global Routing > Proxy.", short: sites.map(\.site).joined(separator: ", ")) }
        if let router { add(.connection, .real, "Your router tells your address", router, "Any app can ask your router for the address you have on the internet, and it answers, VPN or not.", fix: "In your router's settings, switch off UPnP and NAT-PMP. Some games and file sharing then connect less well. Nothing on the Mac can stop it.", short: "yes") }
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
    if let country = f.wifiCountry, !country.isEmpty { add(.network, .hint, "Wi-Fi country", country, "The country your Wi-Fi is set to, which it takes from the routers around you.", short: country) }

    // ---------- every way, tried one by one ----------
    for group in Way.Group.allCases {
        let tried = f.ways.filter { $0.group == group }, open = tried.filter(\.open).map(\.name); if tried.isEmpty { continue }
        if open.isEmpty { add(.wall, .fine, group.rawValue, "all \(tried.count) closed", f.wall ? "Each of these was tried from behind the wall, and refused: \(tried.map(\.name).joined(separator: ", "))." : "Each of these was tried, and none worked: \(tried.map(\.name).joined(separator: ", ")).", short: "all \(tried.count) closed") }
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
            if f.wall { }      // the wall does this work, and refuses the location service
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
    if !all.contains(where: { $0.category == .files }) { add(.files, .fine, "Keys and private files", "none found", "None of the usual ones are there.", short: "none") }

    // ---------- you and this Mac ----------
    if let apple = f.apple { add(.person, .hint, "Apple Account", apple, "The name and e-mail address of your iCloud account are in a file that an ordinary app can open.", short: "readable") }
    add(.person, .hint, "Your name on this Mac", "\(f.fullName)  (\(f.userName))", "Also part of the path of every file that you give Claude.", short: "readable")
    if let git = f.git { add(.person, .hint, "Name and e-mail in Git", git, "From .gitconfig in your home folder. Claude Code puts them into your commits.", short: "readable") }
    let owner = f.fullName.split(separator: " ").contains { $0.count > 2 && f.computer.localizedCaseInsensitiveContains($0) }
    add(.person, owner ? .hint : .fine, "Name of the Mac", f.computer, owner ? "Your own name is in it." : "Your own name is not in it.", fix: owner ? "System Settings > General > About > Name." : nil, short: owner ? "has your name in it" : "does not have your name in it")
    add(.place, .hint, "Time zone", f.zone, "Follows where your Mac is, unless you set it by hand. Websites get it too.", short: f.zone)
    add(.place, .hint, "Region", f.region, "From System Settings > General > Language & Region.", short: f.region)
    add(.place, .hint, "Languages", f.languages.joined(separator: ", "), "In your order of preference. Websites get them too.", short: f.languages.joined(separator: ", "), tags: f.languages)
    if !f.keyboards.isEmpty { add(.place, .hint, "Keyboards", f.keyboards.joined(separator: ", "), "Which languages you type in.", short: f.keyboards.joined(separator: ", "), tags: f.keyboards) }
    let ids = [f.serial, f.hardware].compactMap { $0 }
    if !ids.isEmpty { add(.mac, .hint, "Serial number and hardware ID", ids.joined(separator: "\n"), "They never change, so they recognise this Mac also with another account, another VPN or after a new installation. They do not say who or where you are. An ordinary app cannot be kept from reading them.", short: "readable") }
    if !f.apps.isEmpty { add(.mac, .hint, "Apps you have", "\(f.apps.count)", "The list says a lot about a person, and names your VPN app.", short: "\(f.apps.count)", tags: f.apps) }
    add(.mac, .fine, "Model", f.model, "The same as on very many other Macs.", short: f.model)
    add(.mac, .fine, "System", "macOS \(f.system)", "The same as on very many other Macs.", short: f.system)
    return all
}
