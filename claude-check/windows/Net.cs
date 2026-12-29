// Asks this PC, its router and a few servers about its addresses, the ways any program can.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

static class Net {
    /// Runs something that may take for ever, and goes on without it when time is up
    public static async Task<T> Within<T>(int seconds, Func<T> work) {
        var t = Task.Run(() => { try { return work(); } catch (Exception) { return default(T); } });
        return await Task.WhenAny(t, Task.Delay(seconds * 1000)) == t ? t.Result : default(T);
    }

    // ---------- network cards ----------
    static readonly Regex tunnels = new Regex(@"wintun|wireguard|tap-windows|tap0901|tap adapter|\btun\b|\bvpn\b|openvpn|nordlynx|tailscale|zerotier|meta tunnel|sing-?box|sing-tun|clash|mihomo|cloudflare warp|anyconnect|fortinet|globalprotect|wan miniport|xray|v2ray|hiddify", RegexOptions.IgnoreCase);
    public static bool LooksLikeTunnel(string name, string about, int type) { return type == 23 || type == 131 || type == 53 || tunnels.IsMatch(name + " " + about); }
    public static List<Card> Cards() {
        var all = new List<Card>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var p = n.GetIPProperties(); var c = new Card { Name = n.Name, About = n.Description, Id = n.Id, Suffix = p.DnsSuffix };
            try { c.Index = p.GetIPv4Properties().Index; } catch (NetworkInformationException) { } try { c.Index6 = p.GetIPv6Properties().Index; } catch (NetworkInformationException) { }
            c.Mac = string.Join(":", n.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("x2")));
            foreach (var u in p.UnicastAddresses) c.Addresses.Add(new Address { Text = u.Address.ToString(), Temporary = u.SuffixOrigin == SuffixOrigin.Random && u.Address.AddressFamily == AddressFamily.InterNetworkV6 });
            c.Gateways = p.GatewayAddresses.Select(g => g.Address.ToString()).Where(g => g != "0.0.0.0" && g != "::").ToList(); c.Dns = p.DnsAddresses.Select(d => d.ToString()).Where(d => !d.StartsWith("fec0:")).ToList();
            c.Wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; c.Six = n.Supports(NetworkInterfaceComponent.IPv6);
            // a real card has a plug or an antenna. One that Hyper-V puts in front of the real card counts as well: it has the router
            bool real = false; var row = new byte[1352]; BitConverter.GetBytes(c.Index != 0 ? c.Index : c.Index6).CopyTo(row, 8); if (GetIfEntry2(row) == 0) real = (row[1152] & 1) != 0 && (row[1152] & 4) != 0;
            c.Tunnel = !real && LooksLikeTunnel(n.Name, n.Description, (int)n.NetworkInterfaceType);
            c.Own = !c.Tunnel && (real || c.Gateways.Count > 0); all.Add(c);
        }
        return all;
    }
    /// The card that Windows sends ordinary traffic to this address through
    public static int Way(string address) {
        var a = IPAddress.Parse(address); var s = new byte[28]; bool six = a.AddressFamily == AddressFamily.InterNetworkV6; s[0] = (byte)(six ? 23 : 2); a.GetAddressBytes().CopyTo(s, six ? 8 : 4);
        int index; return GetBestInterfaceEx(s, out index) == 0 ? index : 0;
    }
    public static string RouterHardware(Card card) {
        foreach (string g in card.Gateways.Where(x => !Answers.IsSix(x))) {
            var mac = new byte[6]; int n = 6; if (SendARP(BitConverter.ToInt32(IPAddress.Parse(g).GetAddressBytes(), 0), 0, mac, ref n) == 0 && n == 6 && mac.Any(b => b != 0)) return string.Join(":", mac.Select(b => b.ToString("x2")));
        }
        return null;
    }

    static dynamic Manager() { return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"))); }      // Windows' own list of networks
    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)] interface IConnection { [return: MarshalAs(UnmanagedType.IDispatch)] object GetNetwork(); bool Internet { get; } bool Connected { get; } int GetConnectivity(); Guid GetConnectionId(); Guid GetAdapterId(); int GetDomainType(); }
    /// The network this PC is in now, but not one that a VPN made. For Wi-Fi, Windows names it after the Wi-Fi
    public static string NetworkName() {
        var own = new HashSet<Guid>(Cards().Where(c => c.Own && c.Gateways.Count > 0).Select(c => new Guid(c.Id))); foreach (dynamic c in Manager().GetNetworkConnections()) if (own.Contains(((IConnection)c).GetAdapterId())) return (string)c.GetNetwork().GetName(); return null;
    }
    public static List<string> AllNetworks() { var all = new List<string>(); foreach (dynamic n in Manager().GetNetworks(3)) all.Add((string)n.GetName()); return all; }
    /// How many devices nearby this PC has met lately
    public static int Neighbours() {
        int size = 0; GetIpNetTable(null, ref size, false); if (size == 0) return 0; var b = new byte[size + 4096]; size = b.Length; if (GetIpNetTable(b, ref size, false) != 0) return 0; var seen = new HashSet<string>();
        for (int i = 0, n = BitConverter.ToInt32(b, 0); i < n; i++) { int at = 4 + i * 24, kind = BitConverter.ToInt32(b, at + 20); if (BitConverter.ToInt32(b, at + 4) == 6 && (kind == 3 || kind == 4) && (b[at + 8] & 1) == 0 && b.Skip(at + 8).Take(6).Any(x => x != 0)) seen.Add(BitConverter.ToString(b, at + 8, 6)); } return seen.Count;
    }

    // ---------- the address others see ----------
    /// Ties a connection to one card. Any program may do this, and many VPN apps let it through
    static void Tie(Socket s, Card card) {
        if (card == null) return; bool six = s.AddressFamily == AddressFamily.InterNetworkV6;
        if (six) s.SetSocketOption(SocketOptionLevel.IPv6, (SocketOptionName)31, card.Index6); else s.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31, IPAddress.HostToNetworkOrder(card.Index));
        var from = card.Addresses.FirstOrDefault(a => Answers.IsSix(a.Text) == six && (six ? Answers.IsOwn(a.Text) : Answers.KindOf(a.Text) != Kind.Near)); if (from != null) s.Bind(new IPEndPoint(IPAddress.Parse(from.Text), 0));
    }
    static Socket Open(string address, int port, Card card, int wait) {
        var to = IPAddress.Parse(address); var s = new Socket(to.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { SendTimeout = wait, ReceiveTimeout = wait };
        try { Tie(s, card); var w = s.BeginConnect(to, port, null, null); if (!w.AsyncWaitHandle.WaitOne(wait)) throw new TimeoutException(); s.EndConnect(w); return s; } catch { s.Dispose(); throw; }
    }
    static string Get(Socket s, string name, string path, Action<X509Chain> look) {
        using (var tls = new SslStream(new NetworkStream(s, false), false, (o, c, chain, errors) => { if (look != null) look(chain); return look != null || errors == SslPolicyErrors.None; })) {
            tls.AuthenticateAsClient(name, null, System.Security.Authentication.SslProtocols.Tls12, false);
            tls.Write(Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: " + name + "\r\nUser-Agent: curl/8\r\nAccept: */*\r\nConnection: close\r\n\r\n"));
            var got = new MemoryStream(); var part = new byte[8192]; int n; try { while (got.Length < 262144 && (n = tls.Read(part, 0, part.Length)) > 0) got.Write(part, 0, n); } catch (IOException) { }
            return Answers.Body(Encoding.UTF8.GetString(got.ToArray()));
        }
    }
    /// One web page from one address, over one card or the way Windows chooses
    public static string Fetch(string address, string name, string path, Card card) { using (var s = Open(address, 443, card, 6000)) return Get(s, name, path, null); }
    /// One web page, through a proxy ("http://127.0.0.1:7890", "socks5://...") or, without one, from whichever address Windows puts first.
    /// `go`: asked once the way through the proxy stands and before anything is said to the website. If it says no, nothing is
    public static string Page(string name, string path, Uri proxy, Action<X509Chain> look = null, Func<bool> go = null) {
        if (proxy == null) {
            foreach (var a in Dns.GetHostAddresses(name).Take(4)) { Socket s; try { s = Open(a.ToString(), 443, null, 4000); } catch (Exception) { continue; } using (s) return Get(s, name, path, look); }
            return null;
        }
        var at = Dns.GetHostAddresses(proxy.Host).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).First();
        using (var s = Open(at.ToString(), proxy.Port, null, 6000)) {
            var b = new byte[4096]; var who = Uri.UnescapeDataString(proxy.UserInfo);
            if (proxy.Scheme.StartsWith("socks")) {
                if (who != "") return null; s.Send(new byte[] { 5, 1, 0 }); if (s.Receive(b, 2, SocketFlags.None) != 2 || b[1] != 0) return null;
                s.Send(new byte[] { 5, 1, 0, 3, (byte)name.Length }.Concat(Encoding.ASCII.GetBytes(name)).Concat(new byte[] { 443 >> 8, 443 & 255 }).ToArray());
                for (int have = 0, need = 5; have < need; ) { int n = s.Receive(b, have, need - have, SocketFlags.None); if (n <= 0) return null; have += n; if (have == 5) { if (b[1] != 0) return null; need = b[3] == 1 ? 10 : b[3] == 4 ? 22 : 7 + b[4]; } }
            } else {
                s.Send(Encoding.ASCII.GetBytes("CONNECT " + name + ":443 HTTP/1.1\r\nHost: " + name + ":443\r\n" + (who == "" ? "" : "Proxy-Authorization: Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(who)) + "\r\n") + "\r\n"));
                string said = ""; while (!said.EndsWith("\r\n\r\n")) { if (said.Length > 4000 || s.Receive(b, 1, SocketFlags.None) != 1) return null; said += (char)b[0]; } if (!Regex.IsMatch(said, @"^HTTP/1\.\d 200\b")) return null;
            }
            if (go != null && !go()) return null; return Get(s, name, path, look);
        }
    }
    /// The proxy that Windows has set for this site, as the Claude app uses it
    public static Uri WindowsProxy(string site) {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")) {
            string set = k == null || !Equals(k.GetValue("ProxyEnable"), 1) ? null : k.GetValue("ProxyServer") as string; Uri u;
            var socks = Regex.Match(set ?? "", @"(?:^|;)socks=(?:\w+://)?([^;]+)"); if (socks.Success && !Regex.IsMatch(set, "(^|;)https=") && Uri.TryCreate("socks5://" + socks.Groups[1].Value, UriKind.Absolute, out u)) return u;
        }
        var to = new Uri("https://" + site); var by = WebRequest.GetSystemWebProxy(); var p = by.GetProxy(to); return p == null || by.IsBypassed(to) || p.Host == to.Host ? null : p;
    }
    public static Uri ProxyFrom(string text) { Uri u; if (string.IsNullOrWhiteSpace(text)) return null; if (!text.Contains("://")) text = "http://" + text.Trim(); return Uri.TryCreate(text.Trim(), UriKind.Absolute, out u) && u.Port > 0 ? u : null; }
    static Seen Read(string site, string text) {
        string ip = Answers.Field("ip", text) ?? Answers.FirstAddress(text); return ip == null ? null : new Seen { Site = site, Address = ip, Country = Answers.Field("loc", text) ?? "" };
    }
    /// Where a website tells which address it sees. Those of Cloudflare's kind, as Claude's, all have the same page for it
    static string Tells(string site) { return site == "ipinfo.io" ? "/ip" : site == "api.bilibili.com" ? "/x/web-interface/zone" : site == "checkip.amazonaws.com" || site == "api.ipify.org" || site == "myip.ipip.net" ? "/" : "/cdn-cgi/trace"; }
    public static Seen SeenBy(string site, Uri proxy, Func<bool> go = null) { return Read(site, Page(site, Tells(site), proxy, null, go)); }
    /// How a website sees this PC
    public static Seen SeenBy(string site, string path, Uri proxy) { return Read(site, Page(site, path, proxy)); }
    /// The addresses this PC has when a connection goes around the VPN. Names are looked up over that card as well, as a VPN may answer with made-up ones
    public static List<string> Around(Card card) {
        Func<string, string, string> named = (name, path) => { foreach (string a in LookUp(name, card).Take(2)) { string t = null; try { t = Fetch(a, name, path, card); } catch (Exception) { } if (t != null) return t; } return null; };
        var four = new[] { Within(8, () => Fetch("1.1.1.1", "one.one.one.one", "/cdn-cgi/trace", card)), Within(14, () => named("checkip.amazonaws.com", "/")), Within(14, () => named("myip.ipip.net", "/")) };
        var six = card.Addresses.Any(a => Answers.IsSix(a.Text) && Answers.IsOwn(a.Text)) ? Within(8, () => Fetch("2606:4700:4700::1111", "one.one.one.one", "/cdn-cgi/trace", card)) : Task.FromResult<string>(null);
        var first = four.Select(t => Read("", t.Result)).FirstOrDefault(s => s != null);      // in this order: the later ones are only waited for if need be
        return new[] { first == null ? null : first.Address, Answers.Field("ip", six.Result) }.Where(x => x != null).Distinct().ToList();
    }
    static byte[] Ask(string address, int port, byte[] question, Card card, int seconds, int times = 2) {
        var to = IPAddress.Parse(address);
        using (var s = new Socket(to.AddressFamily, SocketType.Dgram, ProtocolType.Udp)) {
            Tie(s, card); s.Connect(to, port); s.ReceiveTimeout = seconds * 1000 / times; var b = new byte[4096];
            for (int i = 0; i < times; i++) { s.Send(question); try { int n = s.Receive(b); return b.Take(n).ToArray(); } catch (SocketException) { } }
            return null;
        }
    }
    /// Asks the name servers of one card, over that card
    public static List<string> LookUp(string name, Card card, bool ownOnly = false) {
        ushort id = (ushort)new Random(Environment.TickCount ^ name.GetHashCode()).Next(1, 65535);
        foreach (string server in card.Dns.Concat(ownOnly ? new string[0] : new[] { "223.5.5.5", "1.1.1.1" }).Distinct().Take(4)) {
            List<string> found = null; try { found = Answers.NamedAddresses(Ask(server, 53, Answers.AskName(name, false, id), card, 2), id); } catch (SocketException) { }
            if (found != null && found.Count > 0) return found;
        }
        return new List<string>();
    }
    /// What video calls, and websites with calls, use to learn an address
    public static string CallAddress(string host, int port) {
        var ask = new byte[20]; new Random(Environment.TickCount ^ host.GetHashCode()).NextBytes(ask); new byte[] { 0, 1, 0, 0, 0x21, 0x12, 0xa4, 0x42 }.CopyTo(ask, 0);
        var to = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); return to == null ? null : Answers.Mapped(Ask(to.ToString(), port, ask, null, 4));
    }
    /// Many routers tell any device at home the address they have on the internet: NAT-PMP, and UPnP
    public static string RouterSays(Card card) {
        string router = card.Gateways.FirstOrDefault(g => !Answers.IsSix(g)); if (router == null) return null;
        var pmp = Within(2, () => { var b = Ask(router, 5351, new byte[2], card, 2); return b != null && b.Length >= 12 && b[1] == 128 && b[2] == 0 && b[3] == 0 ? new IPAddress(b.Skip(8).Take(4).ToArray()).ToString() : null; });
        var upnp = Within(6, () => Upnp(router, card)); string a = pmp.Result; return a != null && a != "0.0.0.0" ? a : upnp.Result;
    }
    static string Upnp(string router, Card card) {
        string where = null;
        foreach (string kind in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "upnp:rootdevice" }) {
            var b = Ask(router, 1900, Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: " + router + ":1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: " + kind + "\r\n\r\n"), card, 2);
            var m = Regex.Match(b == null ? "" : Encoding.ASCII.GetString(b), @"(?im)^location:\s*(http://\S+)"); if (m.Success) { where = m.Groups[1].Value; break; }
        }
        Uri at; if (where == null || !Uri.TryCreate(where, UriKind.Absolute, out at) || at.Host != router) return null;      // only the router itself is asked
        string about = Plain(at, null, null, card); if (about == null) return null;
        foreach (Match s in Regex.Matches(about, @"(?s)<service>.*?</service>")) {
            var kind = Regex.Match(s.Value, @"<serviceType>\s*(urn:schemas-upnp-org:service:WAN(?:IP|PPP)Connection:\d)\s*<"); var control = Regex.Match(s.Value, @"<controlURL>\s*([^<\s]+)\s*<"); Uri to;
            if (!kind.Success || !control.Success || !Uri.TryCreate(at, control.Groups[1].Value, out to) || to.Host != router) continue;
            string said = Plain(to, kind.Groups[1].Value + "#GetExternalIPAddress", "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:GetExternalIPAddress xmlns:u=\"" + kind.Groups[1].Value + "\"/></s:Body></s:Envelope>", card);
            var ip = Regex.Match(said ?? "", @"<NewExternalIPAddress>\s*([\d.]+)\s*<"); if (ip.Success && Answers.Bytes(ip.Groups[1].Value) != null && ip.Groups[1].Value != "0.0.0.0") return ip.Groups[1].Value;
        }
        return null;
    }
    static string Plain(Uri at, string action, string body, Card card) {
        using (var s = Open(at.Host, at.Port, card, 2500)) {
            s.Send(Encoding.UTF8.GetBytes((body == null ? "GET " : "POST ") + at.PathAndQuery + " HTTP/1.1\r\nHost: " + at.Authority + "\r\nConnection: close\r\n" + (body == null ? "\r\n" : "Content-Type: text/xml; charset=\"utf-8\"\r\nSOAPAction: \"" + action + "\"\r\nContent-Length: " + body.Length + "\r\n\r\n" + body)));
            var got = new MemoryStream(); var part = new byte[8192]; int n; try { while (got.Length < 262144 && (n = s.Receive(part)) > 0) got.Write(part, 0, n); } catch (SocketException) { }
            return Answers.Body(Encoding.UTF8.GetString(got.ToArray()));
        }
    }
    /// Who vouches for the connection to Claude's servers, if that is nobody Windows knows by itself
    public static string Opener(string site, Uri proxy) {
        string by = null;
        Page(site, "/cdn-cgi/trace", proxy, chain => {
            if (chain.ChainElements.Count == 0) return; var top = chain.ChainElements[chain.ChainElements.Count - 1].Certificate;
            by = Known().Contains(top.Thumbprint) ? "" : Called(top);
        });
        return by;
    }
    /// Fingerprints of the certificates that come from Microsoft: its own list of trusted ones, which every Windows keeps, those already taken from it, and those built into Windows. A name would not do, as anybody can use it
    static HashSet<string> Known() {
        var all = new HashSet<string>(Answers.Fingerprints(Pc.Value(@"HKLM\SOFTWARE\Microsoft\SystemCertificates\AuthRoot\AutoUpdate", "EncodedCtl") as byte[]), StringComparer.OrdinalIgnoreCase); all.UnionWith(BuiltIn);
        foreach (var where in new[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser }) Pc.Try(() => { var s = new X509Store(StoreName.AuthRoot, where); s.Open(OpenFlags.ReadOnly); try { foreach (var c in s.Certificates) all.Add(c.Thumbprint); } finally { s.Close(); } return 0; });
        return all;
    }
    static readonly string[] BuiltIn = {
        "CDD4EEAE6000AC7F40C3802C171E30148030C072", "3B1EFD3A66EA28B16697394703A72CA340A05BD5", "8F43288AD272F3103B6FB1428485EA3014C0BCFE", "A43489159A520F0D93D032CCAF37E7FE20A8B419",
        "0119E81BE9A14CD8E22F40AC118C687ECBA3F4D8", "06F1AA330B927B753A40E68CDF22E34BCBEF3352", "31F9FC8BA3805986B721EA7295C65B3A44534274", "92B46C76E13054E104F230517E6E504D43AB10B5", "BE36A4562FB2EE05DBB3D32323ADF445084ED656", "18F7C1FCC3090203FD5BAA2F861A754976C8DD25" };
    /// Certificates that somebody added to those Windows trusts. Their maker could open encrypted connections
    public static List<string> ExtraRoots() {
        var all = new List<string>(); var known = Known();
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser }) {
            var added = new List<string>(); foreach (string folder in new[] { @"SOFTWARE\Microsoft\SystemCertificates\ROOT\Certificates", @"SOFTWARE\Policies\Microsoft\SystemCertificates\Root\Certificates", @"SOFTWARE\Microsoft\EnterpriseCertificates\Root\Certificates" }) using (var k = hive.OpenSubKey(folder)) if (k != null) added.AddRange(k.GetSubKeyNames().Where(n => !known.Contains(n)));
            if (added.Count == 0) continue; var s = new X509Store(StoreName.Root, hive == Registry.LocalMachine ? StoreLocation.LocalMachine : StoreLocation.CurrentUser); s.Open(OpenFlags.ReadOnly);
            try { foreach (var c in s.Certificates) if (c.NotAfter > DateTime.Now && added.Contains(c.Thumbprint, StringComparer.OrdinalIgnoreCase)) all.Add(Called(c)); } finally { s.Close(); }
        }
        return all.Distinct().ToList();
    }
    static string Called(X509Certificate2 c) { return new[] { c.GetNameInfo(X509NameType.SimpleName, false), c.Subject, c.Thumbprint }.First(n => !string.IsNullOrWhiteSpace(n)); }

    // ---------- who is connected to what ----------
    public static List<Link> Links(HashSet<int> programs) {
        var all = new List<Link>();
        foreach (int family in new[] { 2, 23 }) {
            int size = 0; GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 5, 0); if (size == 0) continue; size += 4096; IntPtr at = Marshal.AllocHGlobal(size);
            try {
                if (GetExtendedTcpTable(at, ref size, false, family, 5, 0) != 0) continue; int row = family == 2 ? 24 : 56, n = Marshal.ReadInt32(at);
                for (int i = 0; i < n; i++) {
                    var b = new byte[row]; Marshal.Copy(at + 4 + i * row, b, 0, row); int pid = BitConverter.ToInt32(b, family == 2 ? 20 : 52), state = BitConverter.ToInt32(b, family == 2 ? 0 : 48); if (state != 5 || !programs.Contains(pid)) continue;
                    all.Add(family == 2 ? new Link { From = new IPAddress(b.Skip(4).Take(4).ToArray()).ToString(), To = new IPAddress(b.Skip(12).Take(4).ToArray()).ToString(), ToPort = b[16] << 8 | b[17] }
                                        : new Link { From = new IPAddress(b.Take(16).ToArray()).ToString(), To = new IPAddress(b.Skip(24).Take(16).ToArray()).ToString(), ToPort = b[44] << 8 | b[45] });
                }
            } finally { Marshal.FreeHGlobal(at); }
        }
        return all;
    }
    /// The names Windows has looked up lately for all programs. Any program can read them
    public static List<string> LookedUp() {
        var all = new List<string>(); IntPtr p; if (!DnsGetCacheDataTable(out p)) return all;
        while (p != IntPtr.Zero && all.Count < 5000) { string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, IntPtr.Size)); if (!string.IsNullOrEmpty(name)) all.Add(name.TrimEnd('.').ToLowerInvariant()); p = Marshal.ReadIntPtr(p); }
        var self = new[] { "checkip.amazonaws.com", "myip.ipip.net", "whoami.akamai.net", "stun.cloudflare.com", "stun.l.google.com", "stun.miwifi.com" };      // these it looked up itself
        return all.Where(n => n.Contains(".") && !self.Contains(n) && !n.EndsWith(".arpa") && !n.EndsWith(".local")).Distinct().OrderBy(n => n).ToList();
    }

    [DllImport("iphlpapi.dll")] static extern int GetIfEntry2([In, Out] byte[] row);
    [DllImport("iphlpapi.dll")] static extern int GetBestInterfaceEx(byte[] address, out int index);
    [DllImport("iphlpapi.dll")] static extern int SendARP(int to, int from, byte[] mac, ref int size);
    [DllImport("iphlpapi.dll")] static extern int GetIpNetTable(byte[] table, ref int size, bool order);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int kind, int zero);
    [DllImport("dnsapi.dll")] static extern bool DnsGetCacheDataTable(out IntPtr first);
}
