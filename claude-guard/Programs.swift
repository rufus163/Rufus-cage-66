// Every program of Claude on this Mac: the app with all its parts, Claude Code in a Terminal or another app, and all that these have
// started, also what goes on in the background. And how all of it ends, so that nothing is left.
import Darwin
import Foundation

struct Program: Equatable { let pid, parent: Int32, began: UInt64, path: String; var name: String { (path as NSString).lastPathComponent } }

/// The programs of this user. One that has ended and only waits to be cleaned away does not count
func programs() -> [Program] {
    var pids = [Int32](repeating: 0, count: 16384); let count = Int(proc_listallpids(&pids, Int32(pids.count * 4)))
    return pids.prefix(max(0, count)).compactMap { pid in
        var i = proc_bsdinfo(); let size = Int32(MemoryLayout<proc_bsdinfo>.size)
        guard pid > 1, proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &i, size) == size, i.pbi_uid == getuid(), i.pbi_status != 5 else { return nil }
        var room = [CChar](repeating: 0, count: 4096); let path = proc_pidpath(pid, &room, 4096) > 0 ? String(cString: room) : words(of: pid).first ?? ""      // its file may be gone, as after an update
        return Program(pid: pid, parent: Int32(i.pbi_ppid), began: i.pbi_start_tvsec * 1_000_000 + i.pbi_start_tvusec, path: path)
    }
}
/// How it was started: the program, then what it was given
func words(of pid: Int32) -> [String] {
    var name = [CTL_KERN, KERN_PROCARGS2, pid], size = 0; guard sysctl(&name, 3, nil, &size, nil, 0) == 0, size > 4 else { return [] }
    var room = [UInt8](repeating: 0, count: size); guard sysctl(&name, 3, &room, &size, nil, 0) == 0, size > 4 else { return [] }
    let count = Int(room[0]) | Int(room[1]) << 8 | Int(room[2]) << 16; var at = 4, found: [String] = []
    while at < size, room[at] != 0 { at += 1 }; while at < size, room[at] == 0 { at += 1 }      // the file comes first, then the words
    while found.count < count, at < size { let end = room[at..<size].firstIndex(of: 0) ?? size; found.append(String(decoding: room[at..<end], as: UTF8.self)); at = end + 1 }
    return found
}
/// Whether macOS holds it behind the wall for Claude, and behind the one of that start. The wall refuses a service by this name, and
/// any other wall, as around apps from the App Store, would refuse the second one too. None of them exists
func isBehind(_ pid: Int32, start: Int32? = nil) -> Bool {
    let name = "local.claudeguard.wall", global: Int32 = 2      // how macOS numbers names of this kind
    return refuses(pid, "mach-lookup", global, name + (start.map { "-\($0)" } ?? "")) == true && refuses(pid, "mach-lookup", global, name + ".open") == false
}
/// Is it still the same program, and not one that has ended? Many live only for a moment
func isThere(_ p: Program) -> Bool {
    var i = proc_bsdinfo(); let size = Int32(MemoryLayout<proc_bsdinfo>.size)
    return proc_pidinfo(p.pid, PROC_PIDTBSDINFO, 0, &i, size) == size && i.pbi_status != 5 && i.pbi_start_tvsec * 1_000_000 + i.pbi_start_tvusec == p.began
}
/// How many of them the wall holds, and which it does not. macOS says of one that has just ended that nothing holds it: those do not count
func held(_ some: [Program], _ holds: (Int32) -> Bool = { isBehind($0) }) -> (behind: Int, outside: [Program]) {
    let not = some.filter { !holds($0.pid) }; return (some.count - not.count, not.filter(isThere))
}
/// What puts Claude or Claude Code behind the wall, and may still be busy with that
func isEngine(_ p: Program) -> Bool { guard p.name == "bash" else { return false }; let w = words(of: p.pid); return w.count > 2 && w[1].hasSuffix("onlyvpn.sh") && ["claude", "code", "run"].contains(w[2]) }
func isApp(_ p: Program) -> Bool { p.path.contains("/Claude.app/Contents/") || p.path.contains("/Library/Application Support/Claude/") || p.path.contains("/Library/Caches/com.anthropic.") }
/// The program whose permissions count for another one
func responsible(for pid: Int32) -> Int32 {
    guard let found = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "responsibility_get_pid_responsible_for_pid") else { return -1 }
    return unsafeBitCast(found, to: (@convention(c) (Int32) -> Int32).self)(pid)
}
/// After a restart macOS opens by itself what was open before: Claude, too, and without its wall. An app can ask macOS to be left out,
/// with NSApplication.disableRelaunchOnLogin. This asks the same for another one. Returns whether macOS would open it, nil if it does not say
@discardableResult func reopens(_ pid: Int32, not leaveOut: Bool = false) -> Bool? {
    guard let ls = dlopen("/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/LaunchServices", RTLD_NOW), let key = dlsym(ls, "_kLSPersistenceSuppressRelaunchAtLoginKey")?.load(as: CFString?.self),
          let named = dlsym(ls, "_LSASNCreateWithPid"), let set = dlsym(ls, "_LSSetApplicationInformationItem"), let get = dlsym(ls, "_LSCopyApplicationInformationItem") else { return nil }
    guard let app = unsafeBitCast(named, to: (@convention(c) (CFAllocator?, Int32) -> Unmanaged<CFTypeRef>?).self)(nil, pid)?.takeRetainedValue() else { return nil }
    let session: Int32 = -2      // the one of this user
    if leaveOut { _ = unsafeBitCast(set, to: (@convention(c) (Int32, CFTypeRef, CFString, CFTypeRef, UnsafeMutableRawPointer?) -> Int32).self)(session, app, key, kCFBooleanTrue, nil) }
    guard let said = unsafeBitCast(get, to: (@convention(c) (Int32, CFTypeRef, CFString) -> Unmanaged<CFTypeRef>?).self)(session, app, key)?.takeRetainedValue() else { return nil }
    return (said as? NSNumber)?.boolValue != true
}
/// Cowork's virtual machine. macOS runs it, outside the wall, on behalf of Claude
func machines(in all: [Program] = programs()) -> [Program] {
    let some = all.filter { $0.name == "com.apple.Virtualization.VirtualMachine" }; if some.isEmpty { return [] }
    let app = Set(all.filter(isApp).map(\.pid)); return some.filter { app.contains(responsible(for: $0.pid)) }
}
/// Claude Code is one file named claude or after its version, or, in older ones, a script that Node or Bun runs
func isCode(_ p: Program) -> Bool {
    if ["claude", "claude.exe"].contains(p.name) || p.path.contains("/share/claude/versions/") { return true }
    guard ["node", "bun"].contains(p.name) else { return false }
    let w = words(of: p.pid); return w.first?.trimmingCharacters(in: .whitespaces) == "claude" || w.dropFirst().prefix(3).contains { $0.contains("/@anthropic-ai/claude-code/") || $0.hasSuffix("/bin/claude") }
}

enum Which { case all, app, start(Int32) }      // the app: with its parts and what they have started. A start: what runs behind that wall
func claudes(_ which: Which, in all: [Program] = programs()) -> [Program] {
    var ids: Set<Int32>
    switch which {
    case .start(let n): return all.filter { isBehind($0.pid, start: n) && $0.pid != getpid() }
    case .app: ids = Set((all.filter(isApp) + machines(in: all)).map(\.pid))
    case .all: ids = Set(all.filter { isApp($0) || isCode($0) || isBehind($0.pid) || isEngine($0) }.map(\.pid) + machines(in: all).map(\.pid))
    }
    while true { let more = all.filter { ids.contains($0.parent) && !ids.contains($0.pid) }; if more.isEmpty { break }; ids.formUnion(more.map(\.pid)) }
    // Not this one and what it was started by
    var up: [Int32: Int32] = [:]; for p in all { up[p.pid] = p.parent }; var me: Int32? = getpid(); while let p = me, ids.remove(p) != nil || up[p] != nil { me = up[p]; up[p] = nil }
    return all.filter { ids.contains($0.pid) }
}
/// Ends all of it: asked first, so that Claude Code can save where it was, then for good, until nothing comes back.
/// Returns the names of what is still there
@discardableResult func end(_ which: Which) -> [String] {
    // What macOS would start again by itself, such as a waiting update
    if case .start = which {} else {
        for line in run("/bin/launchctl", "list").split(separator: "\n") { if let job = line.split(whereSeparator: \.isWhitespace).last, job.hasPrefix("com.anthropic.") { _ = run("/bin/launchctl", "bootout", "gui/\(getuid())/\(job)") } }
    }
    defer {      // the notes of one that could not clean up any more
        let folder = home + "/.config/onlyvpn", notes = (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []
        for door in notes where door.hasPrefix("gate.") && door.hasSuffix(".door") {
            guard let gate = text(folder + "/" + door)?.split(whereSeparator: \.isWhitespace).last.flatMap({ Int32($0) }), kill(gate, 0) != 0 else { continue }
            for note in notes where note.hasPrefix(door.dropLast(4)) { unlink(folder + "/" + note) }
        }
    }
    var known: [Program] = []
    func left() -> [Program] { let all = programs(); let now = claudes(which, in: all); known += now.filter { !known.contains($0) }; return all.filter { a in known.contains { $0.pid == a.pid && $0.began == a.began } } }
    for p in left() { kill(p.pid, SIGTERM); kill(p.pid, SIGCONT) }      // a frozen one could not hear it
    for _ in 0..<20 { if left().isEmpty { break }; usleep(100_000) }
    var quiet = 0
    for _ in 0..<40 { let still = left(); if still.isEmpty { quiet += 1; if quiet == 3 { return [] } } else { quiet = 0; still.forEach { kill($0.pid, SIGKILL) } }; usleep(150_000) }
    return Array(Set(left().map(\.name))).sorted()
}
