// What kind of address is it, and what does it say? And reading the answers of other programs and servers.
import Foundation

/// The 16 or 4 bytes of an address
func bytes(_ address: String) -> [UInt8]? {
    let bare = address.split(separator: "%").first.map(String.init) ?? ""
    var six = in6_addr(), four = in_addr()
    if inet_pton(AF_INET6, bare, &six) == 1 { return withUnsafeBytes(of: &six) { Array($0) } }
    if inet_pton(AF_INET, bare, &four) == 1 { return withUnsafeBytes(of: &four) { Array($0) } }
    return nil
}
enum Kind { case own, near, inside, itself, other }      // yours alone on the internet; only next to you; only in your home or a tunnel; the Mac to itself
func kind(_ address: String) -> Kind {
    guard let b = bytes(address) else { return .other }
    if b.count == 16 {
        if b[0] & 0xe0 == 0x20 { return .own }
        if b[0] == 0xfe, b[1] & 0xc0 == 0x80 { return .near }
        if b[0] & 0xfe == 0xfc { return .inside }
        return b.dropLast().allSatisfy { $0 == 0 } && b[15] == 1 ? .itself : .other
    }
    switch (b[0], b[1]) {
    case (127, _): return .itself
    case (169, 254): return .near
    case (10, _), (192, 168), (172, 16...31), (100, 64...127), (198, 18...19): return .inside
    case (192, 0) where b[2] == 0: return .inside      // what macOS uses itself where a network has IPv6 only
    case (0, _), (224..., _): return .other
    default: return .own
    }
}
func isOwn(_ address: String) -> Bool { kind(address) == .own }
func isTunnel(_ card: String) -> Bool { ["utun", "tun", "tap", "ppp", "ipsec"].contains { card.hasPrefix($0) } }
/// The first half of an IPv6 address belongs to the home, the second to the device
func sameHome(_ a: String, _ b: String) -> Bool {
    guard let x = bytes(a), let y = bytes(b), x.count == y.count else { return false }
    return x.count == 16 ? x.prefix(8) == y.prefix(8) : x == y
}
/// Whether the real hardware address of the network card is inside, as in an older kind of IPv6 address
func hardwareInside(_ address: String) -> Bool {
    guard let b = bytes(address), b.count == 16 else { return false }
    return b[11] == 0xff && b[12] == 0xfe && b[8] & 2 == 2      // that bit is turned round in the address: 1 is a maker's own, 0 a made-up one
}
/// Name servers that very many people use, so they say nothing about a provider
let publicNameServers: Set<String> = ["1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9", "149.112.112.112", "208.67.222.222", "208.67.220.220", "223.5.5.5", "223.6.6.6", "119.29.29.29", "114.114.114.114", "114.114.115.115", "180.76.76.76", "94.140.14.14", "94.140.15.15",
    "2606:4700:4700::1111", "2606:4700:4700::1001", "2001:4860:4860::8888", "2001:4860:4860::8844", "2620:fe::fe", "2620:fe::9", "2400:3200::1", "2400:3200:baba::1"]

// ---------- reading answers ----------
func field(_ name: String, of text: String?) -> String? {
    text?.split(whereSeparator: \.isNewline).first { $0.hasPrefix(name + "=") }.map { String($0.dropFirst(name.count + 1)) }
}
func firstAddress(in text: String?) -> String? {
    guard let text, let r = text.range(of: #"(?<![\d.])(\d{1,3}\.){3}\d{1,3}(?![\d.])"#, options: .regularExpression) else { return nil }
    return String(text[r])
}
/// Reads the answer of a STUN server (RFC 8489), which calls use to learn an address
func mappedAddress(_ b: [UInt8]) -> String? {
    guard b.count >= 20, b[0] == 1, b[1] == 1 else { return nil }
    var at = 20
    while at + 4 <= b.count {
        let kind = Int(b[at]) << 8 | Int(b[at + 1]), size = Int(b[at + 2]) << 8 | Int(b[at + 3]), v = at + 4; guard v + size <= b.count else { return nil }
        if kind == 0x20 || kind == 1, size >= 8 {
            let length = b[v + 1] == 2 ? 16 : 4; guard size >= 4 + length else { return nil }
            var raw = Array(b[(v + 4)..<(v + 4 + length)]); if kind == 0x20 { for i in raw.indices { raw[i] ^= b[4 + i] } }
            var text = [CChar](repeating: 0, count: 64)
            return inet_ntop(length == 16 ? AF_INET6 : AF_INET, &raw, &text, 64) != nil ? String(cString: text) : nil
        }
        at = v + (size + 3) / 4 * 4
    }
    return nil
}
/// "networksetup -listnetworkserviceorder": the name and the card of each network service
func servicesIn(_ text: String) -> [(name: String, card: String)] {
    var all: [(String, String)] = [], name: String?
    for line in text.split(whereSeparator: \.isNewline).map(String.init) {
        if line.hasPrefix("(Hardware Port:") {
            if let name, let r = line.range(of: "Device: ") { all.append((name, String(line[r.upperBound...].dropLast()))) }
            name = nil
        } else if let r = line.range(of: #"^\((\d+|\*)\) "#, options: .regularExpression) { name = String(line[r.upperBound...]) }
    }
    return all
}
/// "lsof -F cn": the open connections of the Claude app, but not of Claude Check
func linksIn(_ text: String) -> [Link] {
    var all: [Link] = [], claude = false
    for line in text.split(whereSeparator: \.isNewline).map(String.init) {
        if line.hasPrefix("c") { claude = !line.hasPrefix("cClaudeCheck") }
        guard claude, line.hasPrefix("n"), let arrow = line.range(of: "->") else { continue }
        func split(_ s: Substring) -> (String, Int)? {
            guard let colon = s.lastIndex(of: ":"), let port = Int(s[s.index(after: colon)...]) else { return nil }
            return (s[..<colon].trimmingCharacters(in: CharacterSet(charactersIn: "[]")), port)
        }
        if let from = split(line[line.index(after: line.startIndex)..<arrow.lowerBound]), let to = split(line[arrow.upperBound...]) { all.append(Link(from: from.0, to: to.0, toPort: to.1)) }
    }
    return all
}
func gitIdentity(_ text: String?) -> String? {
    guard let text else { return nil }
    let parts = ["name", "email"].compactMap { key in
        text.split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) }
            .first { $0.range(of: "^\(key)\\s*=", options: [.regularExpression, .caseInsensitive]) != nil }?
            .split(separator: "=", maxSplits: 1).last.map { $0.trimmingCharacters(in: .whitespaces) }
    }
    return parts.isEmpty ? nil : parts.joined(separator: ", ")
}
/// Whether a private key opens without a passphrase. nil: not a private key
func keyWithoutPassphrase(_ text: String) -> Bool? {
    guard text.contains("PRIVATE KEY-----") else { return nil }
    guard text.contains("BEGIN OPENSSH PRIVATE KEY") else { return !text.contains("ENCRYPTED") }
    let body = text.split(whereSeparator: \.isNewline).filter { !$0.hasPrefix("-----") }.joined()
    guard let data = Data(base64Encoded: body), data.count > 24 else { return nil }
    return Array(data)[15..<23].elementsEqual([0, 0, 0, 4] + Array("none".utf8))      // after "openssh-key-v1" comes the name of its cipher
}
let secret = try! NSRegularExpression(pattern: #"sk-ant-|\bsk-[A-Za-z0-9_-]{20}|gh[pousr]_[A-Za-z0-9]{20}|github_pat_|AKIA[0-9A-Z]{16}|xox[abp]-|AIza[0-9A-Za-z_-]{30}|(?i:(password|passwd|secret|token|api_?key)["']?\s*[=:]\s*["']?[^\s"'$]{6}|--password[ =][^\s$]|authorization: *(bearer|basic) +[^\s$]{8}|://[^/\s:@]+:[^/\s@$]+@)"#)
func looksSecret(_ line: String) -> Bool { secret.firstMatch(in: line, range: NSRange(line.startIndex..., in: line)) != nil }
func keyNames(_ profile: String) -> [String] {
    profile.split(whereSeparator: \.isNewline).compactMap { line in
        guard let r = line.range(of: #"^\s*(export\s+)?[A-Z0-9_]*(KEY|TOKEN|SECRET|PASSWORD)[A-Z0-9_]*=["']?[^\s"'$]{6}"#, options: .regularExpression) else { return nil }
        return line[r].split(separator: "=").first.map { $0.replacingOccurrences(of: "export", with: "").trimmingCharacters(in: .whitespaces) }
    }
}
