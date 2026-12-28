// What kind of address is it, and what does it say? And reading the answers of other programs and servers. Needs no Windows.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

/// Yours alone on the internet; only next to you; only in your home or a tunnel; the PC to itself
enum Kind { Own, Near, Inside, Itself, Other }

static class Answers {
    public static byte[] Bytes(string address) {
        IPAddress a; if (string.IsNullOrEmpty(address) || !IPAddress.TryParse(address.Split('%')[0], out a)) return null;
        var b = a.GetAddressBytes(); return b.Length == 4 && address.Count(c => c == '.') != 3 ? null : b;      // "1" would be read as 0.0.0.1
    }
    public static Kind KindOf(string address) {
        var b = Bytes(address); if (b == null) return Kind.Other;
        if (b.Length == 16) {
            if ((b[0] & 0xe0) == 0x20) return Kind.Own;
            if (b[0] == 0xfe && (b[1] & 0xc0) == 0x80) return Kind.Near;
            if ((b[0] & 0xfe) == 0xfc) return Kind.Inside;
            return b.Take(15).All(x => x == 0) && b[15] == 1 ? Kind.Itself : Kind.Other;
        }
        if (b[0] == 127) return Kind.Itself;
        if (b[0] == 169 && b[1] == 254) return Kind.Near;
        if (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 100 && b[1] >= 64 && b[1] < 128 || b[0] == 198 && (b[1] == 18 || b[1] == 19) || b[0] == 192 && b[1] == 0 && b[2] == 0) return Kind.Inside;
        return b[0] == 0 || b[0] >= 224 ? Kind.Other : Kind.Own;
    }
    public static bool IsOwn(string address) { return KindOf(address) == Kind.Own; }
    public static bool IsSix(string address) { return address != null && address.Contains(":"); }
    /// The first half of an IPv6 address belongs to the home, the second to the device
    public static bool SameHome(string a, string b) {
        var x = Bytes(a); var y = Bytes(b); if (x == null || y == null || x.Length != y.Length) return false;
        return x.Take(x.Length == 16 ? 8 : 4).SequenceEqual(y.Take(y.Length == 16 ? 8 : 4));
    }
    /// Whether the network card's real hardware address is inside, as in an older kind of IPv6 address
    public static bool HardwareInside(string address) {
        var b = Bytes(address); return b != null && b.Length == 16 && b[11] == 0xff && b[12] == 0xfe && (b[8] & 2) == 2;      // that bit is turned round in the address: 1 is a maker's own, 0 a made-up one
    }
    /// Teredo and 6to4, two ways of Windows to get IPv6, write your real IPv4 address into the IPv6 one
    public static string FourInside(string address) {
        var b = Bytes(address); if (b == null || b.Length != 16) return null; byte[] four = null;
        if (b[0] == 0x20 && b[1] == 1 && b[2] == 0 && b[3] == 0) four = b.Skip(12).Select(x => (byte)~x).ToArray();
        else if (b[0] == 0x20 && b[1] == 2) four = b.Skip(2).Take(4).ToArray();
        string text = four == null ? null : new IPAddress(four).ToString(); return IsOwn(text) ? text : null;
    }
    /// Name servers that very many people use, so they say nothing about a provider
    public static readonly HashSet<string> PublicNameServers = new HashSet<string> { "1.1.1.1", "1.0.0.1", "8.8.8.8", "8.8.4.4", "9.9.9.9", "149.112.112.112", "208.67.222.222", "208.67.220.220", "223.5.5.5", "223.6.6.6", "119.29.29.29", "114.114.114.114",
        "114.114.115.115", "180.76.76.76", "94.140.14.14", "94.140.15.15", "2606:4700:4700::1111", "2606:4700:4700::1001", "2001:4860:4860::8888", "2001:4860:4860::8844", "2620:fe::fe", "2620:fe::9", "2400:3200::1", "2400:3200:baba::1" };

    // ---------- answers of servers ----------
    public static string Field(string name, string text) {
        return (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith(name + "=", StringComparison.Ordinal)).Select(l => l.Substring(name.Length + 1)).FirstOrDefault();
    }
    public static string FirstAddress(string text) {
        var m = Regex.Match(text ?? "", @"(?<![\d.])(\d{1,3}\.){3}\d{1,3}(?![\d.])"); if (m.Success) return Bytes(m.Value) != null ? m.Value : null;
        return Regex.Matches(text ?? "", @"(?<![0-9A-Za-z:.])[0-9A-Fa-f]{1,4}(:[0-9A-Fa-f]{0,4}){2,7}(?![0-9A-Za-z:.])").Cast<Match>().Select(x => x.Value).FirstOrDefault(x => IsOwn(x));
    }
    /// The body of an answer over HTTP, also one that comes in chunks
    public static string Body(string answer) {
        int at = (answer ?? "").IndexOf("\r\n\r\n", StringComparison.Ordinal); if (at < 0) return null;
        string head = answer.Substring(0, at), rest = answer.Substring(at + 4); if (!Regex.IsMatch(head, @"^HTTP/1\.\d 200\b")) return null;
        if (!Regex.IsMatch(head, @"(?im)^transfer-encoding:.*chunked")) return rest;
        var all = new StringBuilder();
        for (int i = 0; ; ) {
            int end = rest.IndexOf("\r\n", i, StringComparison.Ordinal), size; if (end < 0 || !int.TryParse(rest.Substring(i, end - i).Split(';')[0].Trim(), System.Globalization.NumberStyles.HexNumber, null, out size) || size <= 0) return all.ToString();
            all.Append(rest.Substring(end + 2, Math.Min(size, rest.Length - end - 2))); i = end + 2 + size + 2; if (i >= rest.Length) return all.ToString();
        }
    }
    /// The answer of a STUN server (RFC 8489), which calls use to learn an address
    public static string Mapped(byte[] b) {
        if (b == null || b.Length < 20 || b[0] != 1 || b[1] != 1) return null;
        for (int at = 20; at + 4 <= b.Length; ) {
            int kind = b[at] << 8 | b[at + 1], size = b[at + 2] << 8 | b[at + 3], v = at + 4; if (v + size > b.Length) return null;
            if ((kind == 0x20 || kind == 1) && size >= 8) {
                int length = b[v + 1] == 2 ? 16 : 4; if (size < 4 + length) return null;
                var raw = b.Skip(v + 4).Take(length).ToArray(); if (kind == 0x20) for (int i = 0; i < length; i++) raw[i] ^= b[4 + i];
                return new IPAddress(raw).ToString();
            }
            at = v + (size + 3) / 4 * 4;
        }
        return null;
    }
    /// A question for a name server, and the addresses in its answer
    public static byte[] AskName(string name, bool six, ushort id) {
        var q = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (string part in name.Split('.')) { q.Add((byte)part.Length); q.AddRange(Encoding.ASCII.GetBytes(part)); }
        q.AddRange(new byte[] { 0, 0, (byte)(six ? 28 : 1), 0, 1 }); return q.ToArray();
    }
    public static List<string> NamedAddresses(byte[] b, ushort id) {
        var all = new List<string>(); if (b == null || b.Length < 12 || b[0] != (byte)(id >> 8) || b[1] != (byte)id || (b[2] & 0x80) == 0) return all;
        int asked = b[4] << 8 | b[5], answers = b[6] << 8 | b[7], at = 12;
        Func<bool> skip = () => { while (at < b.Length) { if (b[at] == 0) { at++; return true; } if (b[at] >= 0xc0) { at += 2; return true; } at += b[at] + 1; } return false; };
        for (int i = 0; i < asked; i++) { if (!skip()) return all; at += 4; }
        for (int i = 0; i < answers; i++) {
            if (!skip() || at + 10 > b.Length) return all;
            int kind = b[at] << 8 | b[at + 1], size = b[at + 8] << 8 | b[at + 9]; at += 10; if (at + size > b.Length) return all;
            if (kind == 1 && size == 4 || kind == 28 && size == 16) all.Add(new IPAddress(b.Skip(at).Take(size).ToArray()).ToString()); at += size;
        }
        return all;
    }

    // ---------- files ----------
    public static string GitIdentity(string text) {
        var lines = (text ?? "").Split('\n').Select(l => l.Trim()).ToList();
        var parts = new[] { "name", "email" }.Select(k => lines.Select(l => Regex.Match(l, "^" + k + @"\s*=\s*(.+)$", RegexOptions.IgnoreCase)).Where(m => m.Success).Select(m => m.Groups[1].Value.Trim()).FirstOrDefault()).Where(x => x != null).ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
    /// Whether a private key opens without a passphrase. null: not a private key
    public static bool? OpenKey(string text) {
        if (text == null || !text.Contains("PRIVATE KEY-----")) return text != null && text.StartsWith("PuTTY-User-Key-File") ? Regex.IsMatch(text, @"(?m)^Encryption: none\s*$") : (bool?)null;
        if (!text.Contains("BEGIN OPENSSH PRIVATE KEY")) return !text.Contains("ENCRYPTED");
        try {
            var b = Convert.FromBase64String(string.Concat(text.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("-----"))));
            return b.Length < 24 ? (bool?)null : Encoding.ASCII.GetString(b, 15, 8) == "\0\0\0\u0004none";      // after "openssh-key-v1" comes the name of its cipher
        } catch (FormatException) { return null; }
    }
    static readonly Regex secret = new Regex(@"sk-ant-|\bsk-[A-Za-z0-9_-]{20}|gh[pousr]_[A-Za-z0-9]{20}|github_pat_|AKIA[0-9A-Z]{16}|xox[abp]-|AIza[0-9A-Za-z_-]{30}"
        + @"|(?i:(password|passwd|secret|token|api_?key)[""']?\s*[=:]\s*[""']?[^\s""'$]{6}|--password[ =][^\s$]|authorization: *(bearer|basic) +[^\s$]{8}|convertto-securestring\s+(-string\s+)?[""'][^\s$]|://[^/\s:@]+:[^/\s@$]+@)", RegexOptions.Compiled);
    public static bool LooksSecret(string line) { return line != null && line.Length < 20000 && secret.IsMatch(line); }
    public static bool IsKeyName(string name) { return Regex.IsMatch(name ?? "", @"(API_?KEY|_KEY$|TOKEN|SECRET|PASSWORD|PASSWD)", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, @"PUBLIC|MAX_|_TOKENS$", RegexOptions.IgnoreCase); }
    /// ROT13, which Windows uses in its list of the programs you started
    public static string Turned(string s) { return new string(s.Select(c => c >= 'a' && c <= 'z' ? (char)((c - 'a' + 13) % 26 + 'a') : c >= 'A' && c <= 'Z' ? (char)((c - 'A' + 13) % 26 + 'A') : c).ToArray()); }
    /// The texts at the end of one table of the PC's firmware (SMBIOS)
    public static Dictionary<string, string> Firmware(byte[] raw) {
        var all = new Dictionary<string, string>(); if (raw == null || raw.Length < 12) return all;
        for (int at = 8; at + 4 <= raw.Length; ) {
            int kind = raw[at], length = raw[at + 1], end = at + length; if (length < 4 || end > raw.Length) break;
            var texts = new List<string>(); int from = end;
            while (from < raw.Length && raw[from] != 0) { int to = Array.IndexOf(raw, (byte)0, from); if (to < 0) return all; texts.Add(Encoding.ASCII.GetString(raw, from, to - from).Trim()); from = to + 1; }
            int start = at; Func<int, string> text = i => { int n = i < length ? raw[start + i] : 0; return n > 0 && n <= texts.Count ? texts[n - 1] : ""; };
            if (kind == 1 && !all.ContainsKey("serial")) {
                all["maker"] = text(4); all["model"] = text(5); all["serial"] = text(7); if (length >= 24) all["id"] = new Guid(raw.Skip(at + 8).Take(16).ToArray()).ToString();
            } else if (kind == 2 && !all.ContainsKey("board")) all["board"] = text(7);
            at = from == end ? from + 2 : from + 1;
        }
        return all;
    }
    /// Makers leave such words where a serial number should be
    public static bool RealSerial(string s) { return !string.IsNullOrWhiteSpace(s) && s.Trim().Length > 3 && !Regex.IsMatch(s, @"^(0+|default string|to be filled.*|system serial.*|none|n/?a|not (applicable|specified|available)|unknown|o\.?e\.?m\.?|x+|123456789|\.+)$", RegexOptions.IgnoreCase); }

    /// The fingerprints in Microsoft's list of trusted certificates (a CTL): each is a DER string of 20 bytes
    public static List<string> Fingerprints(byte[] list) {
        var all = new List<string>(); if (list == null) return all;
        for (int i = 0; i + 22 <= list.Length; i++) if (list[i] == 4 && list[i + 1] == 20) all.Add(BitConverter.ToString(list, i + 2, 20).Replace("-", ""));
        return all;
    }
}
