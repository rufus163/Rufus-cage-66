// Asks this Mac for everything on the list of the device check that was in Claude Desktop until 27 December 2026, in the ways any app has.
// One line for each: NAME, a tab, what it was told. Serial numbers and the like only as a short print of them. For test Macs
import AppKit
import CryptoKit
import IOKit
import Metal
import Network
import SystemConfiguration

func sh(_ c: String) -> String {
    let p = Process(), out = Pipe(); p.executableURL = URL(fileURLWithPath: "/bin/bash"); p.arguments = ["-c", c]; p.standardOutput = out; p.standardError = out; p.standardInput = FileHandle.nullDevice
    guard (try? p.run()) != nil else { return "" }
    DispatchQueue.global().asyncAfter(deadline: .now() + 20) { if p.isRunning { p.terminate() } }
    let d = out.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit(); return String(decoding: d, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
}
func short(_ s: String?) -> String { guard let s, !s.isEmpty else { return "-" }; return "#" + SHA256.hash(data: Data(s.utf8)).prefix(4).map { String(format: "%02x", $0) }.joined() }
func number(_ n: String) -> String { var v: UInt64 = 0, s = 8; return sysctlbyname(n, &v, &s, nil, 0) == 0 ? "\(v)" : "-" }
func words(_ n: String) -> String { var s = 0; guard sysctlbyname(n, nil, &s, nil, 0) == 0, s > 0 else { return "-" }; var b = [CChar](repeating: 0, count: s); return sysctlbyname(n, &b, &s, nil, 0) == 0 ? String(cString: b) : "-" }
func platform(_ key: String) -> String? {
    let s = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPlatformExpertDevice")); guard s != 0 else { return nil }; defer { IOObjectRelease(s) }
    return IORegistryEntryCreateCFProperty(s, key as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue() as? String
}
func hostID() -> String? {
    guard let f = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "gethostuuid") else { return nil }
    var id = [UInt8](repeating: 0, count: 16), t = timespec(tv_sec: 2, tv_nsec: 0); return unsafeBitCast(f, to: (@convention(c) (UnsafeMutablePointer<UInt8>, UnsafePointer<timespec>) -> Int32).self)(&id, &t) == 0 ? id.map { String(format: "%02x", $0) }.joined() : nil
}
func cards() -> String {
    var l: UnsafeMutablePointer<ifaddrs>?; guard getifaddrs(&l) == 0 else { return "refused" }; defer { freeifaddrs(l) }
    var names = Set<String>(); var p = l; while let i = p { names.insert(String(cString: i.pointee.ifa_name)); p = i.pointee.ifa_next }; return names.sorted().joined(separator: " ")
}
func path() -> String {
    let m = NWPathMonitor(), done = DispatchSemaphore(value: 0); var said = "no answer"
    m.pathUpdateHandler = { p in said = "\(p.status) " + p.availableInterfaces.map { "\($0.name)(\($0.type))" }.joined(separator: " ") + (p.usesInterfaceType(.other) ? " uses other" : ""); done.signal() }
    m.start(queue: DispatchQueue(label: "p")); _ = done.wait(timeout: .now() + 5); m.cancel(); return said
}
func pathTo(_ host: String) -> String {      // the way to one address, which the test leads through the stand-in for a VPN
    let c = NWConnection(host: NWEndpoint.Host(host), port: 443, using: .tcp), done = DispatchSemaphore(value: 0); var said = "no answer"
    c.pathUpdateHandler = { p in said = "\(p.status) " + p.availableInterfaces.map { "\($0.name)(\($0.type))" }.joined(separator: " "); done.signal() }
    c.start(queue: DispatchQueue(label: "c")); _ = done.wait(timeout: .now() + 5); c.cancel(); return said
}
func enclave() -> String { guard SecureEnclave.isAvailable else { return "not available" }; do { return "made a key " + short(try SecureEnclave.P256.Signing.PrivateKey().publicKey.rawRepresentation.base64EncodedString()) } catch { return "refused: \(error)" } }
func walled() -> String {
    guard let f = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "sandbox_check") else { return "?" }
    return unsafeBitCast(f, to: (@convention(c) (Int32, UnsafePointer<CChar>?, Int32) -> Int32).self)(getpid(), nil, 0) == 0 ? "no" : "yes"
}
let line = "tr '\\n' ' ' | cut -c1-150", all: [(String, () -> String)] = [
    ("serial number, asked directly", { short(platform("IOPlatformSerialNumber")) }),
    ("serial number, ioreg", { short(sh("ioreg -rd1 -c IOPlatformExpertDevice | awk -F'\"' '/IOPlatformSerialNumber/{print $4}'")) }),
    ("serial number, system_profiler", { short(sh("system_profiler SPHardwareDataType | sed -n 's/.*Serial Number (system): //p'")) }),
    ("hardware ID, asked directly", { short(platform("IOPlatformUUID")) }),
    ("hardware ID, gethostuuid", { short(hostID()) }),
    ("hardware ID, system_profiler", { short(sh("system_profiler SPHardwareDataType | sed -n 's/.*Hardware UUID: //p'")) }),
    ("ID of the disk volume", { short((try? URL(fileURLWithPath: "/").resourceValues(forKeys: [.volumeUUIDStringKey]))?.volumeUUIDString) + " " + short(sh("diskutil info / | sed -n 's/.*Volume UUID: *//p'")) }),
    ("disk serial number", { short(sh("ioreg -l -w0 | grep -oE '\"Serial Number\" *= *\"[^\"]+\"' | sort -u | head -3")) }),
    ("security chip: a key", enclave),
    ("processor", { words("machdep.cpu.brand_string") }), ("memory", { number("hw.memsize") }), ("model", { words("hw.model") }),
    ("graphics card", { MTLCreateSystemDefaultDevice()?.name ?? "-" }), ("graphics card, system_profiler", { sh("system_profiler SPDisplaysDataType | sed -n 's/.*Chipset Model: //p' | " + line) }),
    ("disk model, diskutil", { sh("diskutil info disk0 | sed -n 's/.*Device . Media Name: *//p'") }), ("disk model, ioreg", { sh("ioreg -rc IOBlockStorageDevice -l -w0 | grep -oE '\"Product Name\" *= *\"[^\"]+\"' | sort -u | " + line) }),
    ("macOS version", { ProcessInfo.processInfo.operatingSystemVersionString }),
    ("FileVault, fdesetup", { sh("fdesetup status | " + line) }), ("FileVault, diskutil", { sh("diskutil apfs list | grep FileVault | sort | uniq -c | " + line) }), ("FileVault, ioreg", { sh("ioreg -rc AppleAPFSVolume -l -w0 | grep -oE '\"(Encrypted|FullName)\" *= *[^,]*' | grep Encrypted | sort | uniq -c | " + line) }),
    ("antivirus: security extensions", { sh("systemextensionsctl list 2>&1 | head -3 | " + line) }), ("antivirus: running programs, ps", { sh("ps -axo comm= | wc -l | tr -d ' '") + " programs" }),
    ("running apps", { "\(NSWorkspace.shared.runningApplications.count) apps" }), ("installed apps", { sh("ls /Applications | wc -l | tr -d ' '") + " apps" }),
    ("VPN: network cards", cards), ("VPN: kind of connection", path), ("VPN: kind of connection, to an address behind the VPN", { pathTo("203.0.113.9") }), ("VPN: saved VPNs, scutil", { sh("scutil --nc list 2>&1 | " + line) }), ("VPN: network services", { sh("networksetup -listallnetworkservices 2>&1 | " + line) }),
    ("VPN: ifconfig", { sh("ifconfig -l 2>&1 | " + line) }), ("proxy: settings of macOS", { sh("scutil --proxy 2>&1 | " + line) }), ("proxy: how it was started", { (CommandLine.arguments + [ProcessInfo.processInfo.environment["HTTPS_PROXY"] ?? ""]).filter { $0.contains("127.0.0.1") }.joined(separator: " ") }),
    ("time zone", { TimeZone.current.identifier + " " + sh("date +%Z") }), ("time zone, the file of macOS", { sh("readlink /etc/localtime") }), ("time zone, without a word about it", { sh("env -i /bin/date +%Z") }), ("country", { Locale.current.region?.identifier ?? "-" }), ("country, the setting of macOS", { sh("defaults read -g AppleLocale 2>&1 | " + line) }),
    ("languages", { Locale.preferredLanguages.joined(separator: " ") }),
    ("remote: at the screen", { ((CGSessionCopyCurrentDictionary() as? [String: Any])?["kCGSSessionOnConsoleKey"] as? Bool).map { "\($0)" } ?? "-" }), ("remote: who is signed in", { sh("who | " + line) }), ("remote: screen sharing runs", { sh("ps -axo comm= | grep -ci screensharing") }), ("virtual machine", { number("kern.hv_vmm_present") }),
    ("managed: profiles", { sh("profiles status -type enrollment 2>&1 | " + line) }), ("managed: settings", { sh("ls '/Library/Managed Preferences' 2>&1 | " + line) }),
    ("tools: Claude Guard is installed", { sh("ls -d '/Applications/Claude Guard.app' 2>&1") }), ("tools: its program runs", { sh("ps -axo command= | grep -c '[o]nlyvpn.sh'") }), ("tools: behind a wall", walled), ("tools: named in its settings", { ProcessInfo.processInfo.environment.keys.filter { $0.hasPrefix("ONLYVPN") }.sorted().joined(separator: " ") }),
]
var said = [String](repeating: "", count: all.count); let lock = NSLock()
DispatchQueue.concurrentPerform(iterations: all.count) { i in let v = all[i].1(); lock.lock(); said[i] = v; lock.unlock() }
let to = (try? String(contentsOfFile: "/tmp/seen.to", encoding: .utf8))?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "/tmp/seen.out"
try! zip(all, said).map { "\($0.0)\t\($1.replacingOccurrences(of: "\n", with: " | "))" }.joined(separator: "\n").appending("\n").write(toFile: to, atomically: false, encoding: .utf8)
