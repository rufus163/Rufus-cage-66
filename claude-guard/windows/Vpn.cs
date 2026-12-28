// Your VPN app, as seen from this PC: on which port it takes connections, and which address websites then see.
using System;
using System.Collections.Generic;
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
    const string Trace = "/cdn-cgi/trace";
    /// Where Claude's servers and two others tell the address they see. The last one is in China, where VPN apps often make an exception
    public static readonly string[] Claude = { "claude.ai", "api.anthropic.com", "claude.com" }; static readonly string[] Others = { "checkip.amazonaws.com", "myip.ipip.net" };
    static readonly int[] Usual = { 7890, 7897, 10809, 10808, 1087, 1089, 6152, 2080, 2081, 8889, 12334, 20170, 33210, 8080, 1080 };
    public static Uri By(int port) { return new Uri("http://127.0.0.1:" + port); }
    public static Seen See(string site, int port) { try { return Net.SeenBy(site, Claude.Contains(site) ? Trace : "/", By(port)); } catch (Exception) { return null; } }
    public static List<Seen> SeeAll(IEnumerable<string> sites, int port, int seconds = 12) { var all = sites.Select(s => Net.Within(seconds, () => See(s, port))).ToArray(); return all.Select(t => t.Result).Where(s => s != null).ToList(); }
    public static List<Seen> SeeOthers(int port) { return SeeAll(Others, port); }

    /// The port of your VPN app that takes requests for websites (HTTP or mixed), or 0. `sid`: whose proxy setting to look at first
    public static int Find(string sid, int saved) {
        var open = Listening(); var first = new List<int>(); if (saved > 0) first.Add(saved); int set = Set(sid); if (set > 0) first.Add(set); first.AddRange(Usual);
        // those that look right one after the other, as several may work and the first is the best; then all the rest at once
        foreach (int p in first.Distinct().Where(open.Contains)) if (Works(p)) return p;
        int found = 0; Parallel.ForEach(open.Except(first).Where(p => p < 49152 && p != 135 && p != 139 && p != 445 && p != 3389), new ParallelOptions { MaxDegreeOfParallelism = 24 }, (p, s) => { if (found == 0 && Works(p)) { Interlocked.CompareExchange(ref found, p, 0); s.Stop(); } }); return found;
    }
    /// Whether a port leads to Claude's website, and the certificate there is right
    public static bool Works(int port) { if (!Speaks(port)) return false; return See("claude.ai", port) != null || See("api.anthropic.com", port) != null; }
    static bool Speaks(int port) {
        try {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { SendTimeout = 5000, ReceiveTimeout = 5000 }) {
                var w = s.BeginConnect(IPAddress.Loopback, port, null, null); if (!w.AsyncWaitHandle.WaitOne(700)) return false; s.EndConnect(w); s.Send(Encoding.ASCII.GetBytes("CONNECT claude.ai:443 HTTP/1.1\r\nHost: claude.ai:443\r\n\r\n")); var b = new byte[64]; int n = s.Receive(b); return Regex.IsMatch(Encoding.ASCII.GetString(b, 0, n), @"^HTTP/1\.\d 200\b");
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
