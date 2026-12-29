// The passage: the one way out of the empty network. It listens in there and hands connections on to your VPN app's port on this PC.
// It only does so while `open` says that your VPN is on with an address you confirmed, and closes everything the moment it does not.
// A connection that was just begun is held back until websites were asked once more (`sure`): it chose its way before that and keeps it, so
// nothing that a program sends, and nothing that is sent to it, ever passes over a way that nobody has looked at.
// It takes requests for websites and nothing else: not for this PC, your router or other devices at home, which a VPN app might reach
// directly, and not in the other languages that such a port may understand.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Passage : IDisposable {
    readonly TcpListener door; readonly Func<int> to; readonly Func<string> open, sure; readonly Func<string, string> allowed; readonly HashSet<Socket> live = new HashSet<Socket>(); volatile bool over;
    public readonly int Port; public long Refused, Passed;
    /// When somebody last asked for a new connection
    public long Asked { get { return Interlocked.Read(ref asked); } } long asked = long.MinValue / 2; static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); public long Quiet { get { return clock.ElapsedMilliseconds - Asked; } }
    /// `to`: your VPN app's port. `open`: null, or why nothing may pass. `sure`: the same, found out only now. `allowed`: null, or why not to this website
    public Passage(int network, int port, Func<int> to, Func<string> open, Func<string> sure, Func<string, string> allowed) {
        this.to = to; this.open = open; this.sure = sure; this.allowed = allowed; door = Network.Inside(network, () => { var l = new TcpListener(IPAddress.Loopback, port); l.Start(200); return l; }); Port = ((IPEndPoint)door.LocalEndpoint).Port; new Thread(Keep) { IsBackground = true }.Start();
    }
    void Keep() { while (!over) { Socket c; try { c = door.AcceptSocket(); } catch (SocketException) { if (over) return; Thread.Sleep(50); continue; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; } new Thread(() => One(c), 256 * 1024) { IsBackground = true }.Start(); } }
    /// Ends every connection at once
    public void Cut() { Socket[] all; lock (live) all = live.ToArray(); foreach (var s in all) try { s.Close(0); } catch (SocketException) { } }
    public void Dispose() { over = true; door.Stop(); Cut(); }
    void Hold(Socket s, bool on) { lock (live) { if (on) live.Add(s); else live.Remove(s); } }

    void One(Socket c) {
        using (c) using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) try {
            Hold(c, true); Hold(s, true); c.NoDelay = s.NoDelay = true; c.ReceiveTimeout = 60000; byte[] rest; string head = Head(c, out rest); if (head == null) return;
            Interlocked.Exchange(ref asked, clock.ElapsedMilliseconds); string host; int port; string first, no = Read(head, out host, out port, out first) ?? open() ?? allowed(host); if (no != null) { Interlocked.Increment(ref Refused); Answer(c, no); return; }
            int by = to(); try { s.Connect(IPAddress.Loopback, by); } catch (SocketException) { Answer(c, "your VPN app does not answer"); return; }
            bool tunnel = first.StartsWith("CONNECT "); var asks = Encoding.GetEncoding(28591).GetBytes(first + (tunnel ? Kept(head, false) : Kept(head, true)) + "\r\n");
            // a tunnel: your VPN app chooses its way when it is asked for one, and what is in it follows only after that. Anything else goes out with the question itself
            if (tunnel) s.Send(asks); else if (Shut(c, by)) return; else s.Send(asks);
            if (tunnel && !s.Poll(60000000, SelectMode.SelectRead) || tunnel && Shut(c, by)) return; c.ReceiveTimeout = 0; Interlocked.Increment(ref Passed);
            // the answer to such a question is held back too: a website could tell a program in it which address it saw
            var back = new Thread(() => { try { if (tunnel || Ready(s) && !Shut(c, by)) Pour(s, c, -1); else c.Close(); } catch (Exception e) { Wrong(e); } }, 256 * 1024) { IsBackground = true }; back.Start();
            // a request that is not a tunnel is one request: what comes after it could be for somewhere else
            if (tunnel) { if (rest.Length > 0) s.Send(rest); Pour(c, s, -1); } else { long left = Length(head); int now = (int)Math.Min(left, rest.Length); if (now > 0) s.Send(rest, now, SocketFlags.None); Pour(c, s, left - now); }
            back.Join();
        } catch (SocketException) { } catch (ObjectDisposedException) { } catch (Exception e) { Wrong(e); } finally { Hold(c, false); Hold(s, false); }
    }
    /// Whether this connection must not go on. Tells the program why
    bool Shut(Socket c, int by) { string no = sure() ?? (to() == by ? null : "your VPN app has another port now"); if (no == null) return false; Interlocked.Increment(ref Refused); Answer(c, no); return true; }
    static bool Ready(Socket s) { try { return s.Poll(-1, SelectMode.SelectRead); } catch (SocketException) { return false; } catch (ObjectDisposedException) { return false; } }
    /// Something that was not thought of: that connection ends, and the others go on
    public volatile Action<Exception> Wrong = e => { };
    static void Answer(Socket c, string why) { string text = "Claude Guard: " + why + "\n"; try { c.Send(Encoding.UTF8.GetBytes("HTTP/1.1 503 Not Let Through\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " + Encoding.UTF8.GetByteCount(text) + "\r\nConnection: close\r\n\r\n" + text)); c.Shutdown(SocketShutdown.Send); } catch (SocketException) { } catch (ObjectDisposedException) { } }
    static string Head(Socket c, out byte[] rest) {
        var all = new MemoryStream(); var b = new byte[8192]; rest = new byte[0];
        for (;;) {
            int n = c.Receive(b); if (n <= 0) return null; if (all.Length == 0 && (b[0] < 'A' || b[0] > 'Z')) return null;       // another language, such as SOCKS
            all.Write(b, 0, n); var got = all.ToArray(); for (int i = Math.Max(0, got.Length - n - 3); i + 3 < got.Length; i++) if (got[i] == 13 && got[i + 1] == 10 && got[i + 2] == 13 && got[i + 3] == 10) { rest = got.Skip(i + 4).ToArray(); return Encoding.GetEncoding(28591).GetString(got, 0, i + 2); }
            if (got.Length > 65536) return null;
        }
    }
    /// What is asked for. Returns null, or what is wrong with it
    public static string Read(string head, out string host, out int port, out string first) {
        host = null; port = 0; first = null; string line = head.Split('\r')[0]; var m = Regex.Match(line, @"^CONNECT (\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9._-]+):(\d{1,5}) HTTP/1\.[01]$");
        if (m.Success) { host = m.Groups[1].Value; port = int.Parse(m.Groups[2].Value); first = line + "\r\n"; }
        else {
            m = Regex.Match(line, @"^([A-Z]{3,10}) http://(\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9._-]+)(?::(\d{1,5}))?(/\S*)? HTTP/1\.[01]$"); if (!m.Success) return "this is not a request for a website"; if (Regex.IsMatch(head, @"(?im)^transfer-encoding:")) return "this kind of request is only possible with https";
            host = m.Groups[2].Value; port = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 80; first = line + "\r\n";
        }
        host = host.Trim('[', ']').TrimEnd('.').ToLowerInvariant(); return port < 1 || port > 65535 ? "no such port" : null;
    }
    static string Kept(string head, bool one) { string s = head.Substring(head.IndexOf("\r\n") + 2); return one ? Regex.Replace(s, @"(?im)^(proxy-connection|connection|keep-alive|upgrade):[^\n]*\n", "") + "Connection: close\r\n" : s; }
    static long Length(string head) { var m = Regex.Match(head, @"(?im)^content-length:\s*(\d{1,15})\s*$"); return m.Success ? long.Parse(m.Groups[1].Value) : 0; }
    internal static void Pour(Socket a, Socket b, long most) {
        var room = new byte[65536]; int n; try { while (most != 0 && (n = a.Receive(room, 0, most < 0 ? room.Length : (int)Math.Min(most, room.Length), SocketFlags.None)) > 0) { for (int at = 0; at < n; ) at += b.Send(room, at, n - at, SocketFlags.None); if (most > 0) most -= n; } if (most != 0) b.Shutdown(SocketShutdown.Send); } catch (SocketException) { try { b.Close(); a.Close(); } catch (SocketException) { } } catch (ObjectDisposedException) { }
    }
}

/// Which websites may be asked for
static class Places {
    /// An address that is not on the internet: this PC, your home, or made up
    public static bool Near(IPAddress a) {
        var b = a.GetAddressBytes(); if (a.IsIPv4MappedToIPv6) return Near(a.MapToIPv4());
        if (b.Length == 4) return b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224 || b[0] == 100 && (b[1] & 0xC0) == 64 || b[0] == 169 && b[1] == 254 || b[0] == 172 && (b[1] & 0xF0) == 16 || b[0] == 192 && b[1] == 168 || b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2) || b[0] == 198 && (b[1] & 0xFE) == 18 || b[0] == 198 && b[1] == 51 && b[2] == 100 || b[0] == 203 && b[1] == 0 && b[2] == 113;
        if ((b[0] & 0xE0) != 0x20) return true; if (b[0] == 0x20 && b[1] == 0x02) return Near(new IPAddress(b.Skip(2).Take(4).ToArray()));
        return b[0] == 0x20 && b[1] == 0x01 && (b[2] == 0x0D && b[3] == 0xB8 || b[2] == 0 && b[3] == 0);
    }
    static readonly Regex home = new Regex(@"(^|\.)(local|localhost|localdomain|lan|home|internal|intranet|corp|private|router|arpa|test|invalid|example|onion)$|(^|\.)(fritz\.box|routerlogin\.(net|com)|tplink(wifi|login|modem|repeater|ap)\.(net|cn|com)|tplogin\.cn|miwifi\.com|tendawifi\.com|asusrouter\.com|router\.asus\.com|linksyssmartwifi\.com|dlinkrouter\.local|mydlink\.com|speedport\.ip|easy\.box|livebox\.home|bbox\.lan|melogin\.cn|falogin\.cn|zte\.home|huaweimobilewifi\.com|hiwifi\.com|phicomm\.me|p\.to|nip\.io|sslip\.io|xip\.io|localtest\.me|lvh\.me|vcap\.me|traefik\.me)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// Null, or why not. `homes`: the first halves of your own IPv6 addresses, which your devices at home share
    public static string Refuse(string host, IEnumerable<byte[]> homes) {
        IPAddress a; if (IPAddress.TryParse(host, out a) && (host.Contains(":") || Regex.IsMatch(host, @"^\d+\.\d+\.\d+\.\d+$"))) return Refuse(a, homes);
        if (!Regex.IsMatch(host, @"\.([a-z]{2,}|xn--[a-z0-9-]+)$", RegexOptions.IgnoreCase)) return "this is not a website"; return home.IsMatch(host) ? "this is not a website, but something at your home or on this PC" : null;
    }
    public static string Refuse(IPAddress a, IEnumerable<byte[]> homes) { var b = a.GetAddressBytes(); return Near(a) || b.Length == 16 && homes.Any(h => h.SequenceEqual(b.Take(8))) ? "this is not a website, but something at your home or on this PC" : null; }
}
