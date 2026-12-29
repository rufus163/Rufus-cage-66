// Claude Guard: choose what is protected, see what Claude could still find out, then start Claude. The wall is onlyvpn.sh, which
// is inside this app. So are the sources of Claude Check: the same program, started behind the wall, makes the report.
import AppKit
import SwiftUI
import SystemConfiguration
import UserNotifications

// ---------- what can be protected ----------
struct Protection: Identifiable {
    enum Part { case ban, privacy }
    let id: String, part: Part, symbol: String, title: String, text: String, off: String
    var outside = false      // opens a program outside the wall, so it can only be off while nothing there could show the real address
}
let allProtections: [Protection] = [
    Protection(id: "vpn", part: .ban, symbol: "lock.shield", title: "Only through my VPN", text: "Every connection of Claude and of all it starts has to go through your VPN, also calls and name lookups. Everything else is blocked. No VPN, no internet for Claude.", off: "Claude can go around your VPN, so its servers could see your real address."),
    Protection(id: "address", part: .ban, symbol: "eye.slash", title: "Hide my real IPv6 and IPv4 address", text: "Claude cannot read this Mac's addresses, your router or your hardware addresses. This also holds while IPv6 is switched on.", off: "Claude can read them, as any app can."),
    Protection(id: "freeze", part: .ban, symbol: "snowflake", title: "Freeze Claude when my VPN drops", text: "It stops at once and its connections are cut. It goes on by itself when the VPN is back. It also stops if Claude's servers see an address that you have not confirmed, and no new connection leaves before that was checked in the last 3 seconds.", off: "Claude keeps running, and nobody notices if your VPN sends it out by another address."),
    Protection(id: "zone", part: .ban, symbol: "clock", title: "Always show Los Angeles time", text: "Claude is told the time zone of your home, wherever you are. The clock of your Mac stays as it is, so times in Claude can differ from it. While your Mac is set to another time zone, extensions go by UTC, as Claude does not tell them the time zone.", off: "Claude sees the time zone of the place you are in."),
    Protection(id: "region", part: .ban, symbol: "globe.americas", title: "Always show the United States as region", text: "Claude is told the region of your home, wherever you are.", off: "Claude sees the region that is set on this Mac."),
    Protection(id: "language", part: .ban, symbol: "character.bubble", title: "Always show English (US) as language", text: "Claude is told that this is your only language, whatever this Mac is set to. So the menus of Claude are in English too. You can still write to Claude in any language.", off: "Claude sees the languages that are set on this Mac. While the region above is on, English (UK) still becomes English (US)."),
    Protection(id: "location", part: .ban, symbol: "location.slash", title: "Hide my location and Wi-Fi", text: "The location service, the names of Wi-Fi networks you have used, and what Maps, Weather and Find My remember. It is not certain that this matters for a ban, so it is on.", off: "Wi-Fi names are on public maps, so they can show where you are."),
    Protection(id: "cowork", part: .privacy, symbol: "shippingbox", title: "Block Cowork", text: "Cowork's small virtual machine cannot start.", off: "Cowork works. Its machine goes online through Claude, so through your VPN. Should it ever get a connection of its own, it is ended at once."),
    Protection(id: "private", part: .privacy, symbol: "envelope.badge.shield.half.filled", title: "Keep Messages, Mail and Photos closed", text: "Also Safari, contacts, calendars, calls and what other apps keep in folders of their own. Extensions for these do not work then.", off: "macOS asks you before Claude opens them, as always."),
    Protection(id: "keys", part: .privacy, symbol: "key", title: "Hide keys, logins and browser data", text: "SSH keys, saved logins, Terminal history, and the data of Chrome and other browsers. While this is on, SSH and the logins of GitHub, npm and Docker do not work in Claude.", off: "Claude can work with your logins, and read them."),
    Protection(id: "serial", part: .privacy, symbol: "number", title: "Hide serial number and hardware ID", text: "Claude is told that it may not read them, nor the serial number of the disk. That is unusual for a Mac, so you wanted them to stay visible.", off: "Claude can read them, as on any Mac."),
    Protection(id: "apps", part: .privacy, symbol: "macwindow.on.rectangle", title: "Keep Claude out of other apps", text: "No clicking, typing or AppleScript in other programs.", off: "What Claude opens or controls connects by itself, outside the wall: a browser, or a Terminal with Claude Code. This opens the most.", outside: true),
    Protection(id: "chrome", part: .privacy, symbol: "globe", title: "Keep Claude out of my browser", text: "Claude in Chrome does not work.", off: "The extension talks to Anthropic from your browser, outside the wall, and tells it the time zone and languages of this Mac.", outside: true),
    Protection(id: "docker", part: .privacy, symbol: "cube.box", title: "Block Docker", text: "Claude cannot start containers.", off: "Containers connect by themselves, outside the wall.", outside: true),
]

// ---------- what the check says, handed from behind the wall to the window ----------
struct Answer: Codable {
    struct Line: Codable { let category: String, level: Int, title: String, value: String, why: String, fix: String?, command: String?, page: String?, tags: [String], short: String }
    let lines: [Line], tried: [String: Int], open: [String: [String]]      // for each protection: how many ways were tried, and those that worked
    init(_ f: Facts) {
        lines = findings(f).map { x in
            var command: String?, page: String?; switch x.action { case .copy(let c)?: command = c; case .open(let p)?: page = p; case nil: break }
            return Line(category: x.category.rawValue, level: x.level.rawValue, title: x.title, value: x.value, why: x.why, fix: x.fix, command: command, page: page, tags: x.tags, short: x.short)
        }
        var tried: [String: Int] = [:], open: [String: [String]] = [:]
        for w in f.ways { let door = w.door == "files" ? "keys" : w.door ?? "always"; tried[door, default: 0] += 1; if w.open { open[door, default: []].append(w.name) } }
        self.tried = tried; self.open = open
    }
    var findings_: [Finding] {
        lines.compactMap { l in
            guard let c = Category(rawValue: l.category), let level = Level(rawValue: l.level) else { return nil }
            return Finding(category: c, level: level, title: l.title, value: l.value, why: l.why, fix: l.fix, action: l.command.map(Action.copy) ?? l.page.map(Action.open), tags: l.tags, short: l.short)
        }
    }
}

// ---------- the wall ----------
enum Wall {
    static let script = Bundle.main.path(forResource: "onlyvpn", ofType: "sh") ?? "", folder = home + "/.config/onlyvpn", log = home + "/Library/Logs/claude-guard.log"
    private static func process(_ what: [String]) -> Process {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/bin/bash"); p.arguments = [script] + what; p.standardInput = FileHandle.nullDevice
        var set = ProcessInfo.processInfo.environment; set["ONLYVPN_GUARD"] = Bundle.main.executablePath; for name in ["ONLYVPN_PORT", "ONLYVPN_OPEN", "ONLYVPN_VPN"] { set[name] = nil }
        p.environment = set; return p
    }
    /// Runs it to its end. each: every line, as it comes
    static func ask(_ what: String..., each: (@Sendable (String) -> Void)? = nil) async -> (good: Bool, said: String) { await ask(what, each: each) }
    static func ask(_ what: [String], each: (@Sendable (String) -> Void)? = nil, begun: ((Process) -> Void)? = nil) async -> (good: Bool, said: String) {
        let p = process(what), out = Pipe(); p.standardOutput = out; p.standardError = out; begun?(p)
        return await withCheckedContinuation { done in
            DispatchQueue.global().async {
                guard (try? p.run()) != nil else { done.resume(returning: (false, "macOS did not start the wall.")); return }
                var all = Data(), rest = Data()
                while true {
                    let some = out.fileHandleForReading.availableData; if some.isEmpty { break }
                    all.append(some); rest.append(some)
                    while let end = rest.firstIndex(where: { $0 == 10 || $0 == 13 }) { each?(String(decoding: rest[rest.startIndex..<end], as: UTF8.self)); rest = Data(rest[rest.index(after: end)...]) }
                }
                p.waitUntilExit(); done.resume(returning: (p.terminationStatus == 0, String(decoding: all, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)))
            }
        }
    }
    /// Starts Claude behind it. It goes on even if this app ends, so that Claude is never without its watch
    static func startClaude(ended: @escaping @Sendable (Int32) -> Void) -> Bool {
        FileManager.default.createFile(atPath: log, contents: nil); guard let to = FileHandle(forWritingAtPath: log) else { return false }
        let p = process(["claude"]); p.standardOutput = to; p.standardError = to; p.terminationHandler = { ended($0.terminationStatus) }
        return (try? p.run()) != nil
    }
    static func file(_ name: String) -> String? { (try? String(contentsOfFile: folder + "/" + name, encoding: .utf8))?.trimmingCharacters(in: .whitespacesAndNewlines) }
    /// Every watch, also those over Claude Code in a Terminal. Its number alone is not enough: another program could have it by now
    static func watches() -> [Int32] {
        ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []).filter { $0.hasPrefix("gate.") && $0.hasSuffix(".watch") }.compactMap(file).compactMap(Int32.init).filter { $0 > 1 && words(of: $0).contains { $0.hasSuffix("onlyvpn.sh") } }
    }
    /// What the watches over Claude Code in a Terminal say: how it is, and why
    static func sessions() -> [[String]] {
        ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []).filter { $0.hasPrefix("gate.") && $0.hasSuffix(".state") }.compactMap { note in
            guard let w = file(String(note.dropLast(5)) + "watch").flatMap(Int32.init), w > 1, words(of: w).contains(where: { $0.hasSuffix("onlyvpn.sh") }) else { return nil }
            return file(note)?.components(separatedBy: "\t")
        }
    }
    static func wake() { for w in watches() { kill(w, SIGUSR1) } }
    /// Just before this Mac sleeps, and once it is really awake: in between nothing of Claude moves. macOS waits with sleeping until this returns
    static func asleep(_ yes: Bool) {
        let note = folder + "/asleep"
        if !yes { try? FileManager.default.removeItem(atPath: note); wake(); return }
        guard !watches().isEmpty, (try? "\(getpid())\n".write(toFile: note, atomically: true, encoding: .utf8)) != nil else { return }
        wake(); let main = file("state") != nil
        for _ in 0..<25 { usleep(100_000); if main, file("state")?.hasPrefix("paused") == true { break } }
    }
    /// Claude Code in a Terminal, behind the same wall
    static func terminal(in place: URL) -> Bool {
        func quoted(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }
        let path = folder + "/Claude Code.command", text = "#!/bin/zsh -il\nclear; cd \(quoted(place.path)) && export ONLYVPN_GUARD=\(quoted(Bundle.main.executablePath ?? "")) && exec /bin/bash \(quoted(script)) code\n"
        guard (try? text.write(toFile: path, atomically: true, encoding: .utf8)) != nil, chmod(path, 0o700) == 0 else { return false }
        return NSWorkspace.shared.open(URL(fileURLWithPath: path))
    }
    /// The process that watches over Claude, if there is one. Its number alone is not enough: another program could have it by now
    static func watch() -> Int32? {
        guard let pid = file("watch").flatMap(Int32.init), pid > 1, run("/bin/ps", "-o", "command=", "-p", "\(pid)").contains("onlyvpn.sh") else { return nil }
        return pid
    }
}

// ---------- what the window shows ----------
@MainActor final class Guard: ObservableObject {
    enum Step: Int, CaseIterable { case choose, check, launch }
    enum Claude: Equatable { case off, starting, running, paused(String), new, stopping }
    struct Question: Equatable { let own: Bool, address: String, country: String }
    static let shared = Guard()

    @Published var step = Step.choose
    @Published var on = Set<String>()
    @Published private(set) var loaded = false
    struct Reason: Identifiable, Equatable { let text: String, fix: String, command: String; var id: String { text }; var sentence: String { text.prefix(1).uppercased() + String(text.dropFirst()) + "." } }
    @Published private(set) var outside: [Reason]?      // why programs outside the wall could show the real address. Empty: they could not. Nil: not known yet
    @Published private(set) var looking = false
    @Published private(set) var ready = Set<String>()      // what was set up once: servers, terminal
    @Published private(set) var checking = false
    @Published private(set) var doing = ""
    @Published private(set) var answer: Answer?
    @Published private(set) var problem: String?
    @Published private(set) var question: Question?
    @Published private(set) var claude = Claude.off
    @Published private(set) var address = ""
    @Published private(set) var parts = (behind: 0, all: 0)
    @Published private(set) var ended: String?      // why it is over, if you did not end it
    @Published private(set) var left: [String] = []      // what was still there after Stop
    @Published private(set) var sessions = (behind: 0, outside: 0)      // Claude Code, not counting what belongs to the app
    @Published private(set) var codeFrozen: String?      // why Claude Code in a Terminal does not go on
    @Published private(set) var codeAsks: Question?      // and whether that is for an address that you have not confirmed
    @Published private(set) var ending = false
    @Published private(set) var updating = false
    @Published private(set) var updateSaid: String?
    @Published private(set) var needsLeave = false      // macOS has not allowed yet that this app updates others
    @Published private(set) var mute = false      // you have switched the notifications of this app off
    @Published private(set) var setUpSaid: String?
    @Published private(set) var justOn = false      // the lines for the Terminal were written just now
    private var leftOut = Set<Int32>()      // those that macOS will not open again by itself after a restart
    private var trusted = ("", Date.distantPast)      // the watch needs a moment until it knows
    private func asks(_ said: [String]) -> Question? { let a = said[safe: 2] ?? ""; return a == trusted.0 && Date().timeIntervalSince(trusted.1) < 15 ? nil : Question(own: false, address: a, country: said[safe: 3] ?? "?") }
    var closed = false, quitting = false      // its window was closed while Claude runs; you are quitting this app
    @Published private(set) var newer: String?      // the number of a newer Claude, if there is one
    @Published var keepNew = UserDefaults.standard.object(forKey: "keepNew") as? Bool ?? true { didSet { UserDefaults.standard.set(keepNew, forKey: "keepNew") } }
    private var updater: Process?, openAfter = false, allowing = false, looksForNewer: Task<Void, Never>?
    private var watch: Int32?, store: SCDynamicStore?, mine = false, following = false, lostWatch = false, awake: NSObjectProtocol?, sleepers: [NSObjectProtocol] = []

    // ---------- page 1 ----------
    func load() async {
        guard !loaded else { return }
        on = Set(await Wall.ask("protected").said.split(separator: " ").map(String.init)).intersection(allProtections.map(\.id)); loaded = true
        if Wall.watch() != nil { claude = .running; step = .launch; follow() }      // Claude is still running from before
        listen(); watchSleep()
        async let looked: Void = lookOutside(); ready = Set(await Wall.ask("ready").said.split(whereSeparator: \.isWhitespace).map(String.init)); await looked
    }
    /// Asks anew whether a program outside the wall could show the real address. Until the answer is there, the last one counts
    func lookOutside() async {
        guard !looking else { return }; looking = true; defer { looking = false }
        let l = await Wall.ask("condition")
        guard l.good else { outside = [Reason(text: "it could not be found out whether a program outside the wall could show your real address", fix: "Look again in a moment", command: "")]; return }
        let lines: [[String]] = l.said.components(separatedBy: "\n").map { $0.components(separatedBy: "\t") }
        outside = lines.filter { !$0[0].isEmpty }.map { Reason(text: $0[0], fix: $0[safe: 1] ?? "", command: $0[safe: 2] ?? "") }
    }
    /// Switched on for now, as it cannot be off
    func locked(_ p: Protection) -> Bool { p.outside && outside?.isEmpty != true }
    func isOn(_ p: Protection) -> Bool { on.contains(p.id) || locked(p) }
    func setUpServers() {
        var error: NSDictionary?; func quoted(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }
        let command = "HOME=/var/root /bin/bash \(quoted(Wall.script)) guard-setup \(quoted(NSUserName()))"
        NSAppleScript(source: "do shell script \"\(command.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\""))\" with administrator privileges")?.executeAndReturnError(&error)
        Task { ready = Set(await Wall.ask("ready").said.split(whereSeparator: \.isWhitespace).map(String.init)) }
    }
    func setUp(_ what: String...) { Task { let done = await Wall.ask(what); setUpSaid = done.good ? nil : done.said; justOn = done.good && what == ["terminal"]; ready = Set(await Wall.ask("ready").said.split(whereSeparator: \.isWhitespace).map(String.init)) } }

    // ---------- page 2 ----------
    func next() async {
        step = .check; answer = nil; let chosen = allProtections.map(\.id).filter(on.contains)
        let p = await Wall.ask(["protect"] + chosen); if !p.good { problem = p.said; return }
        await check()
    }
    func check() async {
        guard !checking else { return }
        checking = true; problem = nil; question = nil; doing = "Asking Claude's servers which address they see"; defer { checking = false }
        let who = await Wall.ask("who"), said = (who.said.split(separator: "\n").last ?? "").split(separator: " ").map(String.init)
        guard who.good, said.count >= 2 else { answer = nil; problem = who.said.isEmpty ? "Your VPN could not be found." : who.said; return }
        address = said.dropFirst().joined(separator: ", ")
        if said[0] != "known" { answer = nil; question = Question(own: said[0] == "own", address: said[1], country: said.count > 2 ? said[2] : "?"); return }
        doing = "Putting up the wall"
        let found = await Wall.ask("guardcheck", each: { line in
            guard !line.hasPrefix("@@"), !line.isEmpty else { return }
            Task { @MainActor in self.doing = line.contains("cannot be read") || line.contains("router") ? "Trying every way to your real address, one by one" : "Testing the wall" }
        })
        if let data = found.said.split(separator: "\n").last(where: { $0.hasPrefix("@@DATA ") })?.dropFirst(7), let a = try? JSONDecoder().decode(Answer.self, from: Data(data.utf8)) { answer = a; lookForNewer() }
        else { answer = nil; let bad = found.said.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }; problem = bad.first { $0.hasPrefix("FAIL") }.map { String($0.dropFirst(4)).trimmingCharacters(in: .whitespaces) } ?? bad.last ?? "The check did not answer." }
    }
    func trust(_ q: Question) async { trusted = (q.address, Date()); _ = await Wall.ask("trust", q.address); question = nil; codeAsks = nil; if step == .check { await check() } else { nudge() } }

    enum Verdict: Equatable { case safe, less(String), no(String) }
    var verdict: Verdict? {
        if checking { return nil }
        if let problem { return .no(problem) }
        if let q = question { return .no("Claude's servers see \(q.address), which you have not confirmed as your VPN") }
        guard let answer else { return nil }
        if let red = answer.findings_.first(where: { $0.level == .real && !$0.repeated }) { return .no("\(red.title): \(red.short)") }
        let off = allProtections.filter { $0.part == .ban && !on.contains($0.id) }.map { "\"\($0.title)\"" }
        return off.isEmpty ? .safe : .less("\(off.joined(separator: " and ")) \(off.count == 1 ? "is" : "are") off")
    }
    var mayLaunch: Bool { switch verdict { case .safe?, .less?: return true; default: return false } }
    var openWithoutUs: Bool { claude == .off && !NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp).isEmpty }
    let claudeApp = "com.anthropic.claudefordesktop"

    // ---------- page 3 ----------
    func quitTheOther() async {
        for a in NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp) { a.terminate() }
        for _ in 0..<40 { if NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp).isEmpty { break }; try? await Task.sleep(nanoseconds: 200_000_000) }
        left = await Task.detached { end(.app) }.value      // and what it left behind
    }
    /// Ends everything of Claude, wherever it runs
    func endAll() async { guard !ending else { return }; ending = true; left = await Task.detached { end(.all) }.value; await count(); ending = false }
    func count() async {
        sessions = await Task.detached {
            let all = programs(), app = Set(claudes(.app, in: all).map(\.pid)), h = held(all.filter { !app.contains($0.pid) && isCode($0) }); return (h.behind, h.outside.count) }.value
    }
    /// The Claude app has a page that says how it is. Claude Code in a Terminal only has this
    func lookAtCode() {
        let all = Wall.sessions(), new = all.first { $0[0] == "new" }, ask = new.flatMap(asks); if window != nil { closed = false }
        let why = new != nil ? "its servers would now see another address" : all.first { $0[0] == "paused" }.map { $0[safe: 1] ?? "" }
        if codeAsks != ask { codeAsks = ask }; if codeFrozen != why { codeFrozen = why }
    }
    func startCode() {
        let ask = NSOpenPanel(); ask.canChooseDirectories = true; ask.canChooseFiles = false; ask.canCreateDirectories = true; ask.prompt = "Open Claude Code Here"; ask.message = "Which folder should Claude Code work in?"
        guard ask.runModal() == .OK, let place = ask.url else { return }; if !Wall.terminal(in: place) { ended = "The Terminal could not be opened." }
    }
    /// While you read the report: is there a newer Claude?
    private func lookForNewer() {
        guard claude == .off, looksForNewer == nil, option("--drive") == nil else { return }
        looksForNewer = Task { let said = await Wall.ask("update", "look").said.split(separator: "\n").last?.split(separator: " ").map(String.init) ?? []
            if said.count == 2, said[0] == "new" { newer = said[1] } else if said.count == 2, said[0] == "none" { newer = nil; updateSaid = "Claude \(said[1]) is the newest one." }
            looksForNewer = nil }
    }
    /// The app updates itself while you use it. Behind the wall it cannot, so it is done here, before Claude opens
    func updateFirst() async { await looksForNewer?.value; if newer != nil, keepNew, !needsLeave, claude == .off, !openWithoutUs { await update() } }
    func openNow() { openAfter = true; updater?.terminate() }
    /// The new one is fetched through the VPN, and only taken if it is genuine and newer
    func update() async {
        guard claude == .off, !updating else { return }
        updating = true; openAfter = false; needsLeave = false; updateSaid = "Asking Anthropic for a newer Claude..."
        defer { updating = false; updater = nil; if openAfter { openAfter = false; launch() } }
        let got = await Wall.ask(["update", "app"], each: { line in
            guard let part = line.split(separator: " ").last, part.hasSuffix("%"), let done = Double(part.dropLast()) else { return }
            Task { @MainActor in if self.updating { self.updateSaid = "Getting Claude \(self.newer ?? ""): \(Int(done)) %" } }
        }, begun: { self.updater = $0 })
        if openAfter { updateSaid = "Not updated yet."; return }
        let lines = got.said.components(separatedBy: CharacterSet(charactersIn: "\r\n")).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty && !$0.contains("%") && !$0.contains("#") }
        updateSaid = lines.last ?? "Anthropic did not answer."; needsLeave = updateSaid?.contains("App Management") == true; if !needsLeave { newer = nil }
    }
    func wentToSettings() { allowing = needsLeave }
    func askLeave() { NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_AppBundles")!) }
    /// You come back to this app: perhaps you have just allowed something in System Settings
    func back() async {
        mute = await UNUserNotificationCenter.current().notificationSettings().authorizationStatus == .denied
        lookAtCode()
        // Claude may be open, or another page: then it is tried the next time that you are on the last one
        if allowing { allowing = false; if needsLeave { if step == .launch, claude == .off { await update() } else { needsLeave = false; updateSaid = nil } } }
    }
    func launch() {
        guard claude == .off, !updating else { return }
        claude = .starting; ended = nil; left = []; mine = true; parts = (0, 0); for old in ["state", "watch", "left"] { try? FileManager.default.removeItem(atPath: Wall.folder + "/" + old) }      // nothing left over from a run that was cut short
        let started = Wall.startClaude { code in Task { @MainActor in self.over(code) } }
        if started { follow() } else { over(1) }
    }
    private func over(_ code: Int32) {
        let wanted = claude == .stopping, lost = lostWatch; claude = .off; mine = false; watch = nil; parts = (0, 0); question = nil; lostWatch = false
        if let awake { ProcessInfo.processInfo.endActivity(awake) }; awake = nil
        let last = ((try? String(contentsOfFile: Wall.log, encoding: .utf8)) ?? "").split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }
        if wanted { left = (Wall.file("left") ?? "").split(separator: "\n").map(String.init) }
        ended = wanted ? (left.isEmpty ? "Stopped. Nothing of Claude is running any more, also not in the background." : nil) : lost ? "The watch over Claude had stopped, so Claude was closed." : code == 0 ? "Claude was closed, so the protection has ended." : last.first { $0.hasPrefix("FAIL") }.map { String($0.dropFirst(4)).trimmingCharacters(in: .whitespaces) } ?? last.last ?? "Claude did not start."
        // Its window was closed meanwhile, so nobody would see that. All is as it should be: this app goes too. If not, the window comes back
        guard closed else { return }; closed = false
        guard !quitting, window == nil else { return }
        if wanted ? left.isEmpty : !lost && code == 0 { NSApplication.shared.terminate(nil) } else { show() }
    }
    private var window: NSWindow? { NSApplication.shared.windows.first { $0.canBecomeMain && ($0.isVisible || $0.isMiniaturized) } }
    func show() {
        if let w = window { NSApplication.shared.activate(ignoringOtherApps: true); w.deminiaturize(nil); w.makeKeyAndOrderFront(nil) }
        else { NSWorkspace.shared.openApplication(at: Bundle.main.bundleURL, configuration: NSWorkspace.OpenConfiguration()) }
    }
    /// Reads what the watch says, and wakes it at once when anything about the network changes
    private func follow() {
        listen(); guard !following else { return }; following = true
        // macOS slows down apps whose window is not in front. Not this one while it watches: it tells the watch at once when the network changes
        if awake == nil { awake = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "Watching over Claude") }
        Task {
            var turn = 0, gone = 0
            while claude != .off {
                // Each time: is the watch still there? Every 30 seconds: is it still the same program?
                if watch == nil || turn % 60 == 0 || kill(watch ?? 1, 0) != 0 { watch = await Task.detached { Wall.watch() }.value }
                if let line = Wall.file("state") {
                    let said = line.components(separatedBy: "\t"); if said.count > 3, !said[2].isEmpty { address = "\(said[2]), \(said[3])" }
                    if claude != .stopping { switch said[0] {
                        case "running": claude = .running; question = nil
                        case "paused": claude = .paused(said[safe: 1] ?? ""); question = nil
                        case "new": claude = .new; question = asks(said)
                        default: break } }
                    // The watch is gone while Claude runs: nothing would freeze Claude any more, so it is closed. The gate cuts its internet by itself
                    if watch == nil, claude != .starting, claude != .stopping, claude != .off { gone += 1; if gone == 4, !NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp).isEmpty { lost() } } else { gone = 0 }
                } else if claude == .starting, watch == nil, Wall.file("watch") != nil, !NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp).isEmpty { gone += 1; if gone == 8 { lost() }      // it ended before it could say anything
                } else if !mine, watch == nil { over(0) }      // started by an earlier run of this app, and over now
                if turn % (NSApplication.shared.isActive || parts.all == 0 ? 6 : 30) == 0, claude != .starting {
                    for a in NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp) where !leftOut.contains(a.processIdentifier) { leftOut.insert(a.processIdentifier); reopens(a.processIdentifier, not: true) }
                    parts = await Task.detached {
                        let h = held(programs().filter { $0.path.hasPrefix("/Applications/Claude.app/Contents/") }, isWalled); return (h.behind, h.behind + h.outside.count) }.value
                }
                turn += 1; try? await Task.sleep(nanoseconds: 500_000_000)
            }
            following = false
        }
    }
    private func lost() {
        lostWatch = true; for a in NSRunningApplication.runningApplications(withBundleIdentifier: claudeApp) { a.forceTerminate() }
        Task {
            try? await Task.sleep(nanoseconds: 5_000_000_000); guard lostWatch, claude != .off else { return }
            _ = await Task.detached { end(.app) }.value; over(1)
        }
    }
    private func listen() {
        guard store == nil else { return }
        store = SCDynamicStoreCreate(nil, "Claude Guard" as CFString, { _, _, _ in Task { @MainActor in Guard.shared.nudge() } }, nil); guard let store else { return }
        SCDynamicStoreSetNotificationKeys(store, nil, ["State:/Network/Interface", "State:/Network/Interface/.*/(IPv4|IPv6|Link)", "State:/Network/Global/.*", "State:/Network/Service/.*"] as CFArray)
        SCDynamicStoreSetDispatchQueue(store, .main)
    }
    func nudge() { Wall.wake() }
    private func watchSleep() {
        let from = NSWorkspace.shared.notificationCenter; try? FileManager.default.removeItem(atPath: Wall.folder + "/asleep")
        sleepers = [from.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: nil) { _ in Wall.asleep(true) }, from.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: nil) { _ in Wall.asleep(false) }]
    }
    /// Ends the protection, and everything of Claude with it: the engine does that, and is only helped if it does not answer
    func stop() async {
        guard claude != .off, claude != .stopping else { return }
        let early = claude == .starting && Wall.file("watch") == nil      // the wall is still being tested, and nobody listens yet
        claude = .stopping; FileManager.default.createFile(atPath: Wall.folder + "/stop", contents: nil); nudge()
        for _ in 0..<(early ? 0 : 100) { if claude == .off { await count(); return }; try? await Task.sleep(nanoseconds: 200_000_000) }
        let still = await Task.detached { end(.all) }.value
        for _ in 0..<15 { if claude == .off { break }; try? await Task.sleep(nanoseconds: 200_000_000) }
        if claude != .off { over(0) }; left = still; await count()
    }
}

// ---------- the window ----------
struct GuardWindow: View {
    @ObservedObject var g: Guard
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                ForEach([("1", "Protections"), ("2", "Check"), ("3", "Launch")], id: \.0) { n, name in
                    let here = Int(n)! - 1 == g.step.rawValue, done = Int(n)! - 1 < g.step.rawValue
                    HStack(spacing: 6) {
                        Text(n).font(.caption.bold()).foregroundColor(here || done ? .white : .secondary).frame(width: 20, height: 20).background(Circle().fill(here ? Color.accentColor : done ? .green : Color.secondary.opacity(0.2)))
                        Text(name).font(.callout.weight(here ? .semibold : .regular)).foregroundColor(here ? .primary : .secondary)
                    }
                    if n != "3" { Rectangle().fill(.quaternary).frame(width: 36, height: 1) }
                }
            }.padding(.vertical, 12).frame(maxWidth: .infinity).accessibilityElement(children: .combine)
            Divider()
            switch g.step { case .choose: ChoosePage(g: g); case .check: CheckPage(g: g); case .launch: LaunchPage(g: g) }
        }.frame(minWidth: 640, minHeight: 560).onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in Task { await g.back() } }
            .task { while !Task.isCancelled { g.lookAtCode(); try? await Task.sleep(nanoseconds: NSApplication.shared.isActive ? 2_000_000_000 : 15_000_000_000) } }
    }
}
struct Footer<Content: View>: View {
    @ViewBuilder let content: Content
    var body: some View { Divider(); HStack(spacing: 10) { content }.padding(.horizontal, 20).padding(.vertical, 14) }
}

struct ChoosePage: View {
    @ObservedObject var g: Guard
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                if let q = g.codeAsks { FrozenCode(); AskAddress(q: q, g: g).padding(.bottom, 8) }
                OpenWithoutUs(g: g)
                Text("What should be protected?").font(.title.bold())
                Text("This only affects Claude. Your other apps, your router and this Mac's settings stay as they are.").foregroundColor(.secondary).padding(.bottom, 6)
                part("A. Against a ban", "What Claude's servers see of your connection and of where you are. One steady address raises less suspicion than one that jumps or leaks. No app can promise that an account is never banned.", allProtections.filter { $0.part == .ban })
                part("B. Only for your privacy", "These have nothing to do with a ban, and each one costs you something in Claude. So they are off until you want them.", allProtections.filter { $0.part == .privacy && !$0.outside })
                Text("Three features that leave the wall").font(.headline).padding(.top, 10)
                Text("Leave these on unless you need the feature. With one switched off, Claude can use programs that run outside the wall, where nothing is hidden. So they can only be off while nothing out there could show your real address.").font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
                if g.loaded { LockNote(g: g) }
                rows(allProtections.filter(\.outside))
                if g.loaded { SetUp(g: g).padding(.top, 8) }
            }.padding(20)
        }.onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in if g.loaded { Task { await g.lookOutside() } } }      // you may have changed a setting meanwhile
        Footer {
            Spacer()
            Button("Next") { Task { await g.next() } }.keyboardShortcut(.defaultAction).controlSize(.large).disabled(!g.loaded)
        }
    }
    @ViewBuilder private func part(_ title: String, _ text: String, _ all: [Protection]) -> some View {
        Text(title).font(.title3.bold()).padding(.top, 8)
        Text(text).font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
        rows(all)
    }
    private func rows(_ all: [Protection]) -> some View {
        VStack(spacing: 0) {
            ForEach(all) { p in Row(p: p, g: g); if p.id != all.last?.id { Divider().padding(.leading, 60) } }
        }.background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous)).overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.quaternary))
    }
}
/// Why the three switches for programs outside the wall cannot be switched off right now, and what would change that
struct LockNote: View {
    @ObservedObject var g: Guard
    @State private var copied = ""
    var body: some View {
        let open = g.outside?.isEmpty == true
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Image(systemName: open ? "lock.open.fill" : "lock.fill").foregroundColor(open ? .green : .orange).accessibilityHidden(true)
                Text(g.outside == nil ? "Looking whether these can be switched off..." : open ? "You can switch these off now" : "Locked on for now").font(.headline)
                Spacer(); if g.looking { ProgressView().controlSize(.small) }
                Button("Look Again") { Task { await g.lookOutside() } }.disabled(g.looking)
            }
            if open { Text("IPv6 is off, and a connection that tries to skip your VPN goes through it all the same. If that changes while Claude runs, Claude is frozen.").font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true) }
            else if let reasons = g.outside {
                Text("Nothing is wrong: the three switches below stay on, and Claude is protected and works. They unlock when this is solved:").font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
                ForEach(reasons) { r in
                    VStack(alignment: .leading, spacing: 3) {
                        Text(r.sentence).font(.callout.weight(.semibold)).fixedSize(horizontal: false, vertical: true)
                        if !r.fix.isEmpty { Text(r.fix + ".").font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true) }
                        if !r.command.isEmpty {
                            HStack { Text(r.command).font(.system(.callout, design: .monospaced)).textSelection(.enabled)
                                Button(copied == r.command ? "Copied" : "Copy") { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(r.command, forType: .string); copied = r.command } }
                        }
                    }
                }
                Text("Claude Guard looks again by itself each time you come back to this window.").font(.caption).foregroundColor(.secondary)
            }
        }.padding(14).frame(maxWidth: .infinity, alignment: .leading).background((open ? Color.green : .orange).opacity(0.1), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}
struct Row: View {
    let p: Protection; @ObservedObject var g: Guard
    var body: some View {
        let on = g.isOn(p)
        HStack(alignment: .top, spacing: 12) {
            Tile(symbol: p.symbol, color: on ? .green : p.part == .ban ? .orange : .gray)
            VStack(alignment: .leading, spacing: 3) {
                Text(p.title).font(.headline)
                Text(p.text).font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
                if !on { Label("Off: \(p.off)", systemImage: p.part == .ban ? "exclamationmark.triangle" : "info.circle").font(.callout).foregroundColor(p.part == .ban ? .orange : .secondary).fixedSize(horizontal: false, vertical: true) }
            }
            Spacer(minLength: 12)
            if g.locked(p) { Image(systemName: "lock.fill").foregroundColor(.secondary).help("Locked on for now. The reason is above these three.").accessibilityLabel("Locked on") }
            Toggle(p.title, isOn: Binding(get: { on }, set: { if $0 { g.on.insert(p.id) } else { g.on.remove(p.id) } })).toggleStyle(.switch).labelsHidden().disabled(!g.loaded || g.locked(p)).accessibilityLabel(p.title)
        }.padding(14)
    }
}
struct SetUp: View {
    @ObservedObject var g: Guard
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Set up once").font(.headline)
            if g.mute { row("notifications", "The notifications of Claude Guard are off. Allow them, so that it can tell you when Claude is frozen, and why.", "Open Settings") { NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.Notifications-Settings.extension?id=local.claudeguard")!) } }
            row("terminal", "For your Terminal: type claude as usual, and Claude Code starts behind the wall by itself. Links and SSH of commands then work in Claude too. This adds a few lines to the settings of your Terminal and of SSH.", "Turn On") { g.setUp("terminal") }
            if g.ready.contains("terminal") { HStack { Label("claude in a Terminal starts behind the wall.", systemImage: "checkmark.circle").font(.callout).foregroundColor(.secondary); Spacer(); Button("Turn Off") { g.setUp("terminal", "off") } } }
            if g.justOn { Label("Terminal windows that are open now do not know this yet. Close them, and use new ones.", systemImage: "exclamationmark.triangle").font(.callout).foregroundColor(.orange).fixedSize(horizontal: false, vertical: true) }
            if let said = g.setUpSaid { Label(said, systemImage: "exclamationmark.triangle").font(.callout).foregroundColor(.orange).fixedSize(horizontal: false, vertical: true) }
            row("servers", "Optional, for your privacy: keep your network away from the servers that Claude starts on this Mac, such as for a website it builds. macOS's own firewall does that. It takes your password once.", "Set Up...") { g.setUpServers() }
        }
    }
    @ViewBuilder private func row(_ name: String, _ text: String, _ button: String, _ does: @escaping () -> Void) -> some View {
        if !g.ready.contains(name) { HStack(alignment: .firstTextBaseline) { Text(text).font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true); Spacer(); Button(button, action: does) } }
    }
}

struct Banner: View {
    let symbol: String, color: Color, title: String, text: String
    var body: some View {
        HStack(alignment: .top, spacing: 14) {
            Image(systemName: symbol).font(.system(size: 34)).foregroundColor(color).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 4) { Text(title).font(.title2.bold()); Text(text).foregroundColor(.secondary).textSelection(.enabled).fixedSize(horizontal: false, vertical: true) }
            Spacer(minLength: 0)
        }.padding(16).background(color.opacity(0.1), in: RoundedRectangle(cornerRadius: 14, style: .continuous))
    }
}
struct CheckPage: View {
    @ObservedObject var g: Guard
    @State private var copied = false
    @State private var harmless = false
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                switch g.verdict {
                case nil: HStack(spacing: 14) { ProgressView(); VStack(alignment: .leading) { Text("Checking...").font(.title2.bold()); Text(g.doing).foregroundColor(.secondary) }; Spacer() }.padding(16)
                case .safe?: Banner(symbol: "checkmark.shield.fill", color: .green, title: "Safe to run Claude now", text: "Your real address stays hidden, and Claude's servers see your VPN: \(g.address).")
                case .less(let why)?: Banner(symbol: "exclamationmark.shield.fill", color: .orange, title: "Safe right now, with less protection", text: "Nothing gives away your real address at the moment, but \(why).")
                case .no(let why)?: Banner(symbol: "xmark.shield.fill", color: .red, title: "Not safe to run Claude", text: why)
                }
                if let q = g.question { AskAddress(q: q, g: g) } else if let q = g.codeAsks, !g.checking { FrozenCode(); AskAddress(q: q, g: g) }
                if let a = g.answer, !g.checking {
                    Text("Your protections").font(.title3.bold()).padding(.top, 6)
                    VStack(alignment: .leading, spacing: 7) { ForEach(allProtections) { p in Status(p: p, on: g.isOn(p), tried: a.tried[p.id] ?? 0, open: a.open[p.id] ?? []) } }
                        .padding(14).frame(maxWidth: .infinity, alignment: .leading).background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    let all = a.findings_
                    ForEach([Level.real, .hint, .mine], id: \.rawValue) { level in
                        let some = all.filter { $0.level == level && !$0.repeated }
                        if !some.isEmpty { Text(level == .mine ? "Open, as you chose" : level.title).font(.title3.bold()).padding(.top, 8); ForEach(some) { Card(finding: $0, brief: true) } }
                    }
                    DisclosureGroup("Not a risk: \(all.filter { $0.level == .fine }.count) more", isExpanded: $harmless) { VStack(spacing: 10) { ForEach(all.filter { $0.level == .fine }) { Card(finding: $0, brief: true) } }.padding(.top, 8) }.padding(.top, 8)
                }
            }.padding(20)
        }
        Footer {
            Button("Back") { g.step = .choose }.disabled(g.checking)
            Button("Check Again") { Task { await g.check() } }.disabled(g.checking)
            if let a = g.answer { Button(copied ? "Copied" : "Copy Report") { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(report(a.findings_), forType: .string); copied = true; Task { try? await Task.sleep(nanoseconds: 1_500_000_000); copied = false } } }
            Spacer()
            Button("Continue") { g.step = .launch }.keyboardShortcut(.defaultAction).controlSize(.large).disabled(!g.mayLaunch)
        }
    }
}
struct Status: View {
    let p: Protection, on: Bool, tried: Int, open: [String]
    var body: some View {
        let gap = on && !open.isEmpty
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Image(systemName: gap ? "xmark.octagon.fill" : on ? "checkmark.circle.fill" : "minus.circle").foregroundColor(gap ? .red : on ? .green : p.part == .ban ? .orange : .secondary).accessibilityHidden(true)
            Text(p.title); Spacer()
            Text(gap ? "open: \(open.joined(separator: ", "))" : !on ? "off" : tried == 0 ? "on" : tried == 1 ? "tried, refused" : "\(tried) ways tried, all refused").font(.callout).foregroundColor(gap ? .red : .secondary)
        }.accessibilityElement(children: .combine)
    }
}
struct FrozenCode: View { var body: some View { Label("Claude Code is frozen until you have answered this.", systemImage: "snowflake").foregroundColor(.orange) } }
struct AskAddress: View {
    let q: Guard.Question; @ObservedObject var g: Guard
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Claude's servers see \(q.address) (\(q.country)). Is that your VPN?").font(.headline)
            Text(q.own ? "Careful: a connection that skips your VPN app gets the same address. With Enforce Routes on in your VPN app, that is as it should be. Without it, this is your real address, and the answer is no." : "Say yes only if this is your VPN's address. If your VPN is off or lets Claude through directly, it may be your real one.").foregroundColor(q.own ? .red : .secondary).fixedSize(horizontal: false, vertical: true)
            HStack { Button("Yes, That Is My VPN") { Task { await g.trust(q) } }; if g.step == .check { Button("No, Check Again") { Task { await g.check() } } } }
        }.padding(14).frame(maxWidth: .infinity, alignment: .leading).background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous)).overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.orange))
    }
}
struct OpenWithoutUs: View {
    @ObservedObject var g: Guard
    var body: some View {
        if g.openWithoutUs {
            HStack { Label("Claude is already open, without protection.", systemImage: "exclamationmark.triangle").foregroundColor(.orange); Spacer(); Button("Quit Claude") { Task { await g.quitTheOther() } } }
                .padding(14).background(Color.orange.opacity(0.1), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        }
    }
}
struct LaunchPage: View {
    @ObservedObject var g: Guard
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                switch g.claude {
                case .off where !g.left.isEmpty: Banner(symbol: "exclamationmark.shield.fill", color: .red, title: "Something of Claude is still running", text: "macOS did not end: \(g.left.joined(separator: ", ")). Restart your Mac to be sure.")
                case .off: Banner(symbol: "shield", color: .blue, title: "Ready", text: g.ended ?? "Start Claude from here, not from the Dock. Only then it is protected.")
                case .starting: Banner(symbol: "hourglass", color: .blue, title: "Starting Claude...", text: "The wall is tested once more before Claude opens. This takes a moment.")
                case .running: Banner(symbol: "checkmark.shield.fill", color: .green, title: "Claude is protected", text: "You can use Claude now. Keep this app open; you may close its window.")
                case .paused(let why): Banner(symbol: "snowflake", color: .orange, title: "Claude is frozen", text: "\(why). Nothing of Claude reaches the internet. It goes on by itself when all is well again.")
                case .new: Banner(symbol: "snowflake", color: .orange, title: "Claude is frozen", text: "Its servers would now see another address.")
                case .stopping: Banner(symbol: "hourglass", color: .blue, title: "Stopping...", text: "Everything of Claude is being closed, also in the background.")
                }
                if let q = g.claude == .new ? g.question : g.codeAsks { AskAddress(q: q, g: g) }
                OpenWithoutUs(g: g)
                VStack(alignment: .leading, spacing: 9) {
                    HStack(alignment: .firstTextBaseline) {
                        Text("Claude Code in a Terminal, behind the same wall.\(g.ready.contains("terminal") ? "" : " One that you start there yourself is not protected, unless you turn that on under Protections.")").font(.callout).foregroundColor(.secondary).fixedSize(horizontal: false, vertical: true)
                        Spacer(); Button("Open Claude Code...") { g.startCode() }
                    }
                    if let why = g.codeFrozen { Label("Claude Code is frozen: \(why).", systemImage: "snowflake").foregroundColor(.orange).fixedSize(horizontal: false, vertical: true) }
                    else if g.sessions.behind > 0 { Label("Claude Code is running in a Terminal, protected.", systemImage: "checkmark.shield").foregroundColor(.green) }
                    if g.sessions.outside > 0 { Label("Claude Code is running without protection.", systemImage: "exclamationmark.triangle").foregroundColor(.orange) }
                    if g.claude == .off, g.sessions.behind + g.sessions.outside > 0 { HStack { Spacer(); if g.ending { ProgressView().controlSize(.small) }; Button("Quit Everything of Claude") { Task { await g.endAll() } }.disabled(g.ending) } }
                }.padding(14).frame(maxWidth: .infinity, alignment: .leading).background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .task { while !Task.isCancelled { await g.count(); try? await Task.sleep(nanoseconds: NSApplication.shared.isActive ? 4_000_000_000 : 20_000_000_000) } }
                if g.claude == .off {
                    HStack(alignment: .firstTextBaseline) {
                        VStack(alignment: .leading, spacing: 4) {
                            Toggle("Keep Claude up to date", isOn: $g.keepNew)
                            Text(g.updateSaid ?? "Behind the wall, Claude cannot update itself. So a new one is fetched here before Claude opens, through your VPN, and only taken if it is really from Anthropic.").font(.callout).foregroundColor(g.needsLeave ? .orange : .secondary).fixedSize(horizontal: false, vertical: true)
                        }
                        Spacer(); if g.updating { ProgressView().controlSize(.small); Button("Open Without Updating") { g.openNow() } } else if g.needsLeave { Button("Open Settings") { g.askLeave() } } else { Button(g.newer.map { "Update to \($0)" } ?? "Look for Update") { Task { await g.update() } }.disabled(g.openWithoutUs) }
                    }.task { await g.updateFirst() }.padding(14).background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                }
                if g.claude != .off && g.claude != .starting {
                    VStack(alignment: .leading, spacing: 9) {
                        line("network", "Claude's servers see", g.address.isEmpty ? "..." : g.address)
                        line("lock.shield", "Internet", !g.on.contains("vpn") ? "not limited to your VPN, as you chose" : frozen ? "cut off" : "only through your VPN")
                        line("rectangle.inset.filled", "Behind the wall", g.parts.all == 0 ? "..." : g.parts.behind == g.parts.all ? "all \(g.parts.all) parts of Claude" : "\(g.parts.behind) of \(g.parts.all) parts of Claude")
                        line("snowflake", "If the VPN drops", g.on.contains("freeze") ? "Claude is frozen at once" : "Claude keeps running")
                    }.padding(14).frame(maxWidth: .infinity, alignment: .leading).background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                }
            }.padding(20)
        }
        Footer {
            if g.claude == .off { Button("Back") { g.step = .choose } }
            Spacer()
            if g.claude != .off { Button("Stop Protection", role: .destructive) { Task { await g.stop() } }.controlSize(.large).disabled(g.claude == .stopping).help("Quits everything of Claude, also in the background and in a Terminal") }
            if g.claude == .off { Button("Launch Claude") { g.launch() }.keyboardShortcut(.defaultAction).controlSize(.large).disabled(g.openWithoutUs || g.updating) }
        }
    }
    private var frozen: Bool { switch g.claude { case .paused, .new, .stopping: return true; default: return false } }
    private func line(_ symbol: String, _ name: String, _ value: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) { Image(systemName: symbol).frame(width: 20).foregroundColor(.secondary).accessibilityHidden(true); Text(name); Spacer(); Text(value).foregroundColor(.secondary).textSelection(.enabled) }.accessibilityElement(children: .combine)
    }
}

final class Life: NSObject, NSApplicationDelegate, UNUserNotificationCenterDelegate {
    // macOS asks once whether this app may send notifications: now, and not when there is something to tell
    @MainActor func applicationDidFinishLaunching(_ note: Notification) {
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { note in
            if (note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)?.bundleIdentifier == "com.apple.systempreferences" { Task { @MainActor in Guard.shared.wentToSettings() } } }
        let center = UNUserNotificationCenter.current(); center.delegate = self; Task { _ = try? await center.requestAuthorization(options: [.alert, .sound]); await Guard.shared.back() }
    }
    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent note: UNNotification) async -> UNNotificationPresentationOptions { [.banner, .list] }      // also while this window is in front
    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {      // a click on one opens the window
        await Guard.shared.show()
    }
    // You may close the window while Claude runs: the protection goes on, and a click in the Dock brings the window back
    @MainActor func applicationShouldTerminateAfterLastWindowClosed(_ app: NSApplication) -> Bool { let g = Guard.shared; g.closed = g.claude != .off; return !g.closed }
    @MainActor func applicationShouldTerminate(_ app: NSApplication) -> NSApplication.TerminateReply {
        let g = Guard.shared; if g.claude == .off { return .terminateNow }
        // When the Mac logs out, restarts or shuts down, macOS says so with this word, and nobody wants to be asked again
        if NSAppleEventManager.shared().currentAppleEvent?.attributeDescriptor(forKeyword: 0x7768_793F /* why? */) == nil {
            let ask = NSAlert(); ask.messageText = "Stop the protection and quit Claude?"; ask.informativeText = "Claude only runs while it is protected."; ask.addButton(withTitle: "Stop and Quit Claude"); ask.addButton(withTitle: "Cancel")
            guard ask.runModal() == .alertFirstButtonReturn else { return .terminateCancel }
        }
        g.quitting = true; Task { @MainActor in await g.stop(); app.reply(toApplicationShouldTerminate: true) }; return .terminateLater
    }
}
struct GuardApp: App {
    @NSApplicationDelegateAdaptor(Life.self) private var life
    @StateObject private var g = Guard.shared
    var body: some Scene { Window("Claude Guard", id: "main") { GuardWindow(g: g).task { await g.load() } }.defaultSize(width: 760, height: 780).windowResizability(.contentMinSize) }
}

// ---------- other ways to be started ----------
/// While the window of Claude Guard is in front, macOS asks it whether to show a message after all. It may also ask the short process that
/// sends it, and takes no answer for a no: then nobody would see it
final class Shows: NSObject, UNUserNotificationCenterDelegate {
    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent note: UNNotification, withCompletionHandler answer: @escaping (UNNotificationPresentationOptions) -> Void) { answer([.banner, .list]) }
}
/// A notification, for the watch. It takes the place of the last one about the same. Returns 0, or 3 if you do not want them
func tell(_ title: String, _ text: String, about: String) -> Int32 {
    let center = UNUserNotificationCenter.current(), shows = Shows(), beat = Timer.scheduledTimer(withTimeInterval: 0.05, repeats: true) { _ in }; center.delegate = shows; defer { withExtendedLifetime(shows) { beat.invalidate() } }
    var may = false, listed = false, there = false, code: Int32 = 1
    func ask(_ seconds: Double, _ what: (@escaping () -> Void) -> Void) -> Bool {      // waits for the answer, and meanwhile answers macOS itself
        let done = DispatchSemaphore(value: 0), end = Date() + seconds; what { done.signal() }
        while done.wait(timeout: .now()) != .success { if Date() > end { return false }; _ = RunLoop.main.run(mode: .default, before: Date() + 0.05) }; return true
    }
    guard ask(20, { ok in center.requestAuthorization(options: [.alert, .sound]) { yes, _ in may = yes; ok() } }), may else { return 3 }      // only asks you if it never did
    let note = UNMutableNotificationContent(), id = "\(about)-\(UUID().uuidString)"; note.title = title; note.body = text; note.threadIdentifier = about
    _ = ask(5) { ok in center.getNotificationSettings { s in listed = s.notificationCenterSetting == .enabled; ok() } }
    _ = ask(5) { ok in center.getDeliveredNotifications { old in center.removeDeliveredNotifications(withIdentifiers: old.filter { $0.request.content.threadIdentifier == about }.map(\.request.identifier)); ok() } }
    for turn in 1...3 {
        if turn > 1 { print("not in the list of macOS, sent again") }
        guard ask(10, { ok in center.add(UNNotificationRequest(identifier: id, content: note, trigger: nil)) { wrong in code = wrong == nil ? 0 : 1; if let wrong { print(wrong) }; ok() } }) else { return 1 }
        for _ in 0..<10 {      // has it arrived? If you want no list, that cannot be seen
            _ = ask(5) { ok in center.getDeliveredNotifications { all in there = all.contains { $0.request.identifier == id }; ok() } }
            if there { return code }; _ = ask(0.2) { _ in }
        }
        if !listed { break }
    }
    return listed ? 1 : code
}
/// What macOS shows of ours in its list, for tests
func told() {
    let done = DispatchSemaphore(value: 0)
    UNUserNotificationCenter.current().getNotificationSettings { s in print("allowed: \(s.authorizationStatus == .authorized ? "yes" : s.authorizationStatus == .denied ? "no" : "not asked")"); done.signal() }; _ = done.wait(timeout: .now() + 10)
    UNUserNotificationCenter.current().getDeliveredNotifications { all in all.forEach { print("\($0.request.content.title) | \($0.request.content.body)") }; done.signal() }; _ = done.wait(timeout: .now() + 10)
}
/// Becomes COMMAND, which then has its own permissions, such as for the microphone, and not those of the app that started it
func become(_ command: [String]) -> Never {
    var how: posix_spawnattr_t?; posix_spawnattr_init(&how); posix_spawnattr_setflags(&how, Int16(POSIX_SPAWN_SETEXEC))
    if let found = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "responsibility_spawnattrs_setdisclaim") {
        typealias Set = @convention(c) (UnsafeMutablePointer<posix_spawnattr_t?>, Int32) -> Int32; _ = unsafeBitCast(found, to: Set.self)(&how, 1)
    }
    var words: [UnsafeMutablePointer<CChar>?] = command.map { strdup($0) }; words.append(nil); var pid: pid_t = 0
    var set: [UnsafeMutablePointer<CChar>?] = ProcessInfo.processInfo.environment.map { strdup("\($0.key)=\($0.value)") }; set.append(nil)
    let code = posix_spawn(&pid, command[0], nil, &how, words, set)
    FileHandle.standardError.write(Data("macOS did not start \(command[0]): \(String(cString: strerror(code)))\n".utf8)); exit(71)
}
/// The same as the window does, without it, for tests: checks, starts Claude, says what happens for some seconds, and stops
@MainActor func drive() async {
    let g = Guard.shared, start = Date(); func say(_ s: String) { print(String(format: "%5.1f  ", Date().timeIntervalSince(start)) + s); fflush(stdout) }
    await g.load(); if let set = option("--set") { g.on = Set(set.split(separator: ",").map(String.init)) }
    say("on: \(allProtections.map(\.id).filter(g.on.contains).joined(separator: " ")); outside: \(g.outside.map { $0.isEmpty ? "nothing in the way" : $0.map(\.text).joined(separator: "; ") } ?? "?")"); await g.next()
    for _ in 0..<3 { if let q = g.question { say("asks about \(q.address)\(q.own ? ", the same as without the VPN" : "")"); await g.trust(q) } }
    say("verdict: \(g.verdict.map { "\($0)" } ?? "none")")
    if let a = g.answer { for p in allProtections { say("  \(p.id): \(g.isOn(p) ? "on" : "off"), \(a.tried[p.id] ?? 0) tried, open: \(a.open[p.id]?.joined(separator: ", ") ?? "none")") }; say("  always closed: \(a.tried["always"] ?? 0) tried, open: \(a.open["always"]?.joined(separator: ", ") ?? "none")") }
    guard let seconds = option("--for").flatMap(Double.init), g.mayLaunch else { exit(g.mayLaunch ? 0 : 1) }
    g.step = .launch; g.launch(); var last = ""; let until = Date().addingTimeInterval(seconds)
    // For tests: says what macOS says before it sleeps, and after so many seconds that it is awake again
    if let nap = option("--nap")?.split(separator: ",").compactMap({ Double($0) }), nap.count == 2 {
        func says(_ name: Notification.Name, after: Double) { DispatchQueue.main.asyncAfter(deadline: .now() + after) { NSWorkspace.shared.notificationCenter.post(name: name, object: NSWorkspace.shared); print("said: \(name.rawValue)"); fflush(stdout) } }
        says(NSWorkspace.willSleepNotification, after: nap[0]); says(NSWorkspace.didWakeNotification, after: nap[0] + nap[1])
    }
    while Date() < until { let now = "\(g.claude) \(g.address) \(g.parts.behind)/\(g.parts.all)"; if now != last { say(now); last = now }; if g.claude == .off { say("over: \(g.ended ?? "")"); exit(1) }; try? await Task.sleep(nanoseconds: 100_000_000) }
    say("stopping"); await g.stop(); say("\(g.claude), Claude is \(NSRunningApplication.runningApplications(withBundleIdentifier: g.claudeApp).isEmpty ? "closed" : "STILL OPEN"), left: \(g.left.isEmpty ? "nothing" : g.left.joined(separator: ", "))"); exit(0)
}

@main enum Main {
    static func main() {
        let words = CommandLine.arguments
        if words.count > 2, words[1] == "--own" { become(Array(words.dropFirst(2))) }
        if words.count > 4, words[1] == "--tell" { exit(tell(words[2], words[3], about: words[4])) }
        if words.count > 2, words[1] == "--reopens", let p = Int32(words[2]) { print(reopens(p, not: words.contains("not")).map { $0 ? "yes" : "no" } ?? "not known"); exit(0) }      // for tests
        if option("--told") != nil { told(); exit(0) }
        if let place = option("--code") { exit(Wall.terminal(in: URL(fileURLWithPath: place)) ? 0 : 1) }      // for tests: what "Open Claude Code..." does with a folder
        if words.count > 2, words[1] == "--responsible", let pid = Int32(words[2]) { print(responsible(for: pid)); exit(0) }
        if words.count > 2, words[1] == "--behind", let start = Int32(words[2]) { claudes(.start(start)).forEach { print($0.pid) }; exit(0) }
        if words.count > 2, words[1] == "--end" { let left = end(Int32(words[2]).map(Which.start) ?? .all); left.forEach { print($0) }; exit(left.isEmpty ? 0 : 1) }
        if words.count > 2, words[1] == "--asks", let p = Int32(words[2]) { print(["local.claudeguard.wall", "local.claudeguard.wall.open"].map { "\(refuses(p, "mach-lookup", 2, $0).map(String.init) ?? "?")" }.joined(separator: " "), isWalled(p)); exit(0) }
        if option("--machines") != nil { machines().forEach { print($0.pid) }; exit(0) }
        if option("--running") != nil { let all = programs(); for p in claudes(.all, in: all) { let h = held([p]); guard h.behind + h.outside.count > 0 else { continue }; print("\(p.pid) \(h.behind > 0 ? "behind" : "outside") \(isApp(p) ? "app" : isCode(p) ? "code" : "other") \(p.path)") }; exit(0) }
        if option("--test") != nil { exit(test() ? 0 : 1) }
        if option("--data") != nil {      // behind the wall
            NSApplication.shared.setActivationPolicy(.prohibited)      // no second icon in the Dock
            Task { @MainActor in let a = Answer(await Facts.gather()); if let data = try? JSONEncoder().encode(a) { print("@@DATA " + String(decoding: data, as: UTF8.self)) }; exit(0) }
            RunLoop.main.run()
        }
        if option("--drive") != nil { Task { @MainActor in await drive() }; RunLoop.main.run() }
        GuardApp.main()
    }
}
