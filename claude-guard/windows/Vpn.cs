// Your VPN app, as seen from this PC: on which port it takes connections, and which address websites then see.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

static class Vpn {
    static readonly int[] Usual = { 7890, 7897, 10809, 10808, 1087, 1089, 6152, 2080, 2081, 8889, 12334, 20170, 33210, 8080, 1080 };
    public static Uri By(int port) { return new Uri("http://127.0.0.1:" + port); }
    /// Which address a website sees through this port, or null
    public static Seen See(string site, int port, int seconds = 6) { return Net.Within(seconds, () => Net.SeenBy(site, By(port))).Result; }
    /// The same, with a question in between: `go` is asked when the way to the website stands, and only if it says yes is anything said to the website. It may take a while itself
    public static Seen See(string site, int port, Func<bool> go) { return go == null ? See(site, port) : Net.Within(20, () => Net.SeenBy(site, By(port), go)).Result; }

    /// The port of your VPN app that takes requests for websites (HTTP or mixed), or 0. `sid`: whose proxy setting to look at first
    public static int Find(string sid, int saved) {
        var open = Listening(); var first = new List<int>(); if (saved > 0) first.Add(saved); int set = Set(sid); if (set > 0) first.Add(set); first.AddRange(Usual);
        // those that look right one after the other, as several may work and the first is the best; then all the rest at once
        foreach (int p in first.Distinct().Where(open.Contains)) if (Works(p)) return p;
        int found = 0; Parallel.ForEach(open.Except(first).Where(p => p < 49152 && p != 135 && p != 139 && p != 445 && p != 3389), new ParallelOptions { MaxDegreeOfParallelism = 24 }, (p, s) => { if (found == 0 && Works(p)) { Interlocked.CompareExchange(ref found, p, 0); s.Stop(); } }); return found;
    }
    /// Whether a port leads to websites, and the certificate there is right. Not asked with Claude's own: the way there may be one with your real address
    public static bool Works(int port) { return Speaks(port) && Gate.Big.Any(s => See(s, port) != null); }
    static bool Speaks(int port) {
        try {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { SendTimeout = 5000, ReceiveTimeout = 5000 }) {
                var w = s.BeginConnect(IPAddress.Loopback, port, null, null); if (!w.AsyncWaitHandle.WaitOne(700)) return false; s.EndConnect(w); s.Send(Encoding.ASCII.GetBytes("CONNECT www.cloudflare.com:443 HTTP/1.1\r\nHost: www.cloudflare.com:443\r\n\r\n")); var b = new byte[64]; int n = s.Receive(b); return Regex.IsMatch(Encoding.ASCII.GetString(b, 0, n), @"^HTTP/1\.\d 200\b");
            }
        } catch (SocketException) { return false; }
    }
    /// The proxy on this PC that is set in Windows
    static int Set(string sid) {
        try { using (var k = Registry.Users.OpenSubKey(sid + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings")) { string s = k == null ? null : k.GetValue("ProxyServer") as string; if (s == null) return 0; var m = Regex.Match(s, @"(?:^|https=|http=)(?:http://)?(?:127\.0\.0\.1|localhost):(\d{1,5})"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; } } catch (Exception) { return 0; }
    }
    static HashSet<int> Listening() {
        var all = new HashSet<int>(); int size = 0; GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 3, 0); size += 4096; IntPtr p = Marshal.AllocHGlobal(size);
        try { if (GetExtendedTcpTable(p, ref size, false, 2, 3, 0) == 0) for (int i = 0, n = Marshal.ReadInt32(p); i < n; i++) { int at = 4 + i * 24, from = Marshal.ReadInt32(p, at + 4), port = Marshal.ReadByte(p, at + 8) << 8 | Marshal.ReadByte(p, at + 9); if (from == 0 || from == 0x0100007F) all.Add(port); } } finally { Marshal.FreeHGlobal(p); } return all;
    }
    /// The program behind a port
    public static int Owner(int port) {
        int size = 0; GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 3, 0); size += 4096; IntPtr p = Marshal.AllocHGlobal(size);
        try { if (GetExtendedTcpTable(p, ref size, false, 2, 3, 0) == 0) for (int i = 0, n = Marshal.ReadInt32(p); i < n; i++) { int at = 4 + i * 24; if ((Marshal.ReadByte(p, at + 8) << 8 | Marshal.ReadByte(p, at + 9)) == port) return Marshal.ReadInt32(p, at + 20); } } finally { Marshal.FreeHGlobal(p); } return 0;
    }
    /// Which programs take connections at this port right now, each with the moment it was started, or null if there is none. Two can share one: the one that names this PC's own address gets them
    public static string Behind(int port) {
        if (port <= 0) return null; var all = new List<string>();
        foreach (int family in new[] { 2, 23 }) {
            int size = 0; GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 3, 0); size += 4096; IntPtr p = Marshal.AllocHGlobal(size); int one = family == 2 ? 24 : 56, at_ = family == 2 ? 8 : 20, by = family == 2 ? 20 : 52;
            try { if (GetExtendedTcpTable(p, ref size, false, family, 3, 0) == 0) for (int i = 0, n = Marshal.ReadInt32(p); i < n; i++) { int at = 4 + i * one; if ((Marshal.ReadByte(p, at + at_) << 8 | Marshal.ReadByte(p, at + at_ + 1)) == port) { int id = Marshal.ReadInt32(p, at + by); all.Add(family + " " + (family == 2 ? "" + Marshal.ReadInt32(p, at + 4) : "") + " " + id + " " + Began(id)); } } } finally { Marshal.FreeHGlobal(p); }
        }
        return all.Any(x => x.StartsWith("2 ")) ? port + ": " + string.Join(", ", all.OrderBy(x => x, StringComparer.Ordinal)) : null;
    }
    static long Began(int id) { IntPtr h = Win.OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return 0; try { long made, x, y, z; return GetProcessTimes(h, out made, out x, out y, out z) ? made : 0; } finally { Win.CloseHandle(h); } }
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr p, out long made, out long ended, out long kernel, out long user);
    /// Other ports of the same program that lead to websites: some VPN apps have one for each way of sorting websites
    public static List<int> Siblings(int port) { int by = Owner(port); return by == 0 ? new List<int>() : Listening().Where(p => p != port && Owner(p) == by).OrderBy(p => Math.Abs(p - port)).Take(12).Where(Works).ToList(); }

    // ---------- the VPN app itself ----------
    static string PathOf(int id) { IntPtr h = Win.OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return null; try { var s = new StringBuilder(1000); int n = 1000; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; } finally { Win.CloseHandle(h); } }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int how, StringBuilder s, ref int n);
    static readonly string[] Apps = { "v2rayN", "v2rayN.Desktop", "clash-verge", "Clash Verge", "Clash for Windows", "Hiddify", "nekoray", "nekobox", "FlClash", "mihomo-party", "Clash Nyanpasu", "GUI.for.SingBox", "GUI.for.Clash", "Karing" };
    static readonly Regex Data = new Regex(@"^(\.|io\.github\.|com\.|app\.)?(v2ray.*|xray.*|.*clash.*|mihomo.*|sing-?box.*|gui\.for\..*|hiddify.*|neko(ray|box).*|shadowsocks.*|ssr.*|trojan.*|karing.*|.*wireguard.*|.*openvpn.*|nordvpn.*|.*proton ?vpn.*|mullvad.*|expressvpn.*|surfshark.*|tailscale.*|zerotier.*|windscribe.*|astrill.*|letsvpn.*|outline.*)$", RegexOptions.IgnoreCase);
    /// The program that belongs to your VPN's port, as you know it: v2rayN, say, although its port is one of a part of it
    public static string App(int port) { string exe = PathOf(Owner(port)); if (exe == null) return ""; string at = Above(exe, File.Exists); return at != null ? Path.GetFileNameWithoutExtension(at) : Path.GetFileNameWithoutExtension(exe); }
    static string Above(string exe, Func<string, bool> there) { string d = Path.GetDirectoryName(exe); for (int i = 0; i < 4 && d != null; i++, d = Path.GetDirectoryName(d)) foreach (string a in Apps) if (there(Path.Combine(d, a + ".exe"))) return Path.Combine(d, a + ".exe"); return null; }
    /// The folder that is all of the program with this file, or null if it stands in one that has other things in it too
    public static string Root(string exe, string home, Func<string, bool> there) {
        string own = Above(exe, there), d = Path.GetDirectoryName(own ?? exe); foreach (string p in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Path.Combine(home, @"AppData\Local\Programs") }) if (!string.IsNullOrEmpty(p) && d.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)) return Path.Combine(p, d.Substring(p.Length + 1).Split('\\')[0]);
        foreach (string p in new[] { home, home + @"\Desktop", home + @"\Downloads", home + @"\Documents", home + @"\AppData", home + @"\AppData\Local", home + @"\AppData\Roaming", Path.GetPathRoot(exe), Path.GetPathRoot(exe) + "Program Files" }) if (string.Equals(d.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return null;
        return d.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase) || d.StartsWith(Program.Folder, StringComparison.OrdinalIgnoreCase) ? null : d;
    }
    /// The folder of the program behind a port, or null
    public static string Home(int port, string home) { string exe = PathOf(Owner(port)); return exe == null ? null : Root(exe, home, File.Exists); }
    /// Where your VPN app is, and where it keeps its servers, passwords and logs, some with your real address in them
    public static List<string> Folders(int port, string home) {
        var all = new List<string>(); var exes = new List<string> { port == 0 ? null : PathOf(Owner(port)) }; foreach (string a in Apps) foreach (var p in System.Diagnostics.Process.GetProcessesByName(a)) exes.Add(PathOf(p.Id)); foreach (string e in exes) { string r = e == null ? null : Root(e, home, File.Exists); if (r != null) all.Add(r); }
        foreach (string d in new[] { home, home + @"\.config", home + @"\AppData\Local", home + @"\AppData\Roaming", home + @"\AppData\Local\Programs" }) try { foreach (string x in Directory.GetDirectories(d)) if (Data.IsMatch(Path.GetFileName(x)) && (d != home || Path.GetFileName(x)[0] == '.')) all.Add(x); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return all.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr p, ref int size, bool order, int family, int kind, int r);

    // ---------- what Claude must not find out ----------
    /// Your addresses, your router and your network cards, as this PC knows them. Kind and value; never written down or sent anywhere
    public static List<KeyValuePair<string, string>> Own(List<Card> cards, IEnumerable<string> around) {
        var all = new List<KeyValuePair<string, string>>(); Action<string, string> add = (k, v) => { if (!string.IsNullOrEmpty(v) && !all.Any(x => x.Value == v)) all.Add(new KeyValuePair<string, string>(k, v)); };
        foreach (var c in cards.Where(c => c.Own)) {
            foreach (var a in c.Addresses) if (Answers.IsSix(a.Text)) { if (Answers.IsOwn(a.Text)) add("IPv6", a.Text); } else if (Answers.KindOf(a.Text) != Kind.Near) add("IPv4", a.Text);
            foreach (string g in c.Gateways) add("router", g.Split('%')[0]); foreach (string d in c.Dns) if (c.Gateways.Contains(d) || Answers.KindOf(d) == Kind.Inside) add("router", d.Split('%')[0]); if (c.Mac.Length == 17 && c.Mac != "00:00:00:00:00:00") add("card", c.Mac);
        }
        foreach (string a in around) add(Answers.IsSix(a) ? "IPv6" : "IPv4", a); return all;
    }
    /// The first halves of your IPv6 addresses: your devices at home share them
    public static List<byte[]> Homes(List<Card> cards) { return cards.Where(c => c.Own).SelectMany(c => c.Addresses).Where(a => Answers.IsSix(a.Text) && Answers.IsOwn(a.Text)).Select(a => IPAddress.Parse(a.Text.Split('%')[0]).GetAddressBytes().Take(8).ToArray()).ToList(); }
}

/// Websites that your VPN app sends around the VPN by a rule of its own, as far as its settings say so in a way that can be read here: those that v2rayN writes for xray and sing-box.
/// Asking a few websites cannot find a rule for just one other
static class Exceptions {
    /// Each as "full:", "domain:" (with all that ends in it), "word:", "like:" or "list:". `json`: such settings. Nothing in them that can be read: none
    public static List<string> Read(string json) {
        var found = new List<string>(); try {
            var all = Talk.Json.DeserializeObject(json) as Dictionary<string, object>; Func<object, string, object> of = (o, k) => { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; };
            Func<object, List<string>> words = o => o is string ? new List<string> { (string)o } : o is object[] ? ((object[])o).OfType<string>().ToList() : new List<string>(); var direct = new HashSet<string>((of(all, "outbounds") as object[] ?? new object[0]).Where(o => "" + of(o, "protocol") == "freedom" || "" + of(o, "type") == "direct").Select(o => "" + of(o, "tag")));
            foreach (var r in (of(of(all, "routing"), "rules") as object[] ?? new object[0]).Concat(of(of(all, "route"), "rules") as object[] ?? new object[0])) {
                if (!direct.Contains("" + (of(r, "outboundTag") ?? of(r, "outbound"))) || of(r, "inboundTag") != null || of(r, "inbound") != null) continue; bool sing = of(r, "outbound") != null;
                foreach (string d in words(of(r, "domain")).Concat(sing ? new string[0] : words(of(r, "domains")).ToArray())) { int i = d.IndexOf(':'); string kind = i < 0 ? "" : d.Substring(0, i), rest = d.Substring(i + 1); found.Add(sing ? "full:" + d : kind == "" || kind == "keyword" ? "word:" + rest : kind == "domain" || kind == "full" ? d : kind == "regexp" ? "like:" + rest : "list:" + d); }
                foreach (string d in words(of(r, "domain_suffix"))) found.Add("domain:" + d.TrimStart('.')); foreach (string d in words(of(r, "domain_keyword"))) found.Add("word:" + d); foreach (string d in words(of(r, "domain_regex"))) found.Add("like:" + d);
                foreach (string d in words(of(r, "geosite")).Concat(words(of(r, "geoip"))).Concat(words(of(r, "rule_set"))).Concat(words(of(r, "ip")).Where(x => x.StartsWith("geoip:")))) found.Add("list:" + d);
            }
        } catch (ArgumentException) { } catch (InvalidOperationException) { }
        // what is at home is refused to Claude anyway
        return found.Where(f => !(f.StartsWith("list:") && f.Contains("private"))).Distinct().ToList();
    }
    public static bool Has(IEnumerable<string> all, string host) {
        return all.Any(f => { int i = f.IndexOf(':'); string what = f.Substring(i + 1); switch (f.Substring(0, i)) {
            case "full": return host == what.ToLowerInvariant(); case "domain": return host == what.ToLowerInvariant() || host.EndsWith("." + what.ToLowerInvariant()); case "word": return host.Contains(what.ToLowerInvariant());
            case "like": try { return Regex.IsMatch(host, what, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)); } catch (ArgumentException) { return false; } catch (RegexMatchTimeoutException) { return true; } default: return false; } });
    }
    static string file, stamp = "-"; static List<string> known = new List<string>(); static readonly object one = new object();
    /// Those of the program at this port now
    public static List<string> Now(int port, string home) {
        string behind = Vpn.Behind(port); lock (one) try {
            if (!stamp.StartsWith(behind + "|")) { string at = Vpn.Home(port, home); file = at == null ? null : Path.Combine(at, @"binConfigs\config.json"); stamp = behind + "|"; known = new List<string>(); }
            var f = file == null ? null : new FileInfo(file); if (f == null || !f.Exists || f.Length > 8 << 20) return known; string now = behind + "|" + f.LastWriteTimeUtc.Ticks; if (now != stamp) { using (var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) known = Read(r.ReadToEnd()); stamp = now; }
        } catch (IOException) { } catch (UnauthorizedAccessException) { } return known;
    }
}

/// Whether the time zone of this PC is one of a country
static class Zone {
    /// Null: Windows cannot say
    public static bool? Fits(string country, int offset) {
        if (country == null || country.Length != 2 || country == "XX" || country == "T1") return null; try { int bad = 0; IntPtr all = ucal_openTimeZoneIDEnumeration(0, country, IntPtr.Zero, ref bad); if (bad > 0 || all == IntPtr.Zero) return null; int n; try { n = uenum_count(all, ref bad); } finally { uenum_close(all); } if (bad > 0 || n == 0) return null;
            int ms = offset * 60000; bad = 0; all = ucal_openTimeZoneIDEnumeration(0, country, ref ms, ref bad); if (bad > 0 || all == IntPtr.Zero) return null; try { return uenum_count(all, ref bad) > 0; } finally { uenum_close(all); }
        } catch (DllNotFoundException) { return null; } catch (EntryPointNotFoundException) { return null; }
    }
    public static string Name(string country) { try { return string.IsNullOrEmpty(country) ? "" : new System.Globalization.RegionInfo(country).EnglishName; } catch (ArgumentException) { return country; } }
    [DllImport("icu.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr ucal_openTimeZoneIDEnumeration(int kind, string region, IntPtr any, ref int bad);
    [DllImport("icu.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr ucal_openTimeZoneIDEnumeration(int kind, string region, ref int offset, ref int bad);
    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl)] static extern int uenum_count(IntPtr all, ref int bad);
    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl)] static extern void uenum_close(IntPtr all);
}
