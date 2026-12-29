// Links to websites open in your own browser, as those of the ordinary Claude app do. A program behind the wall cannot start it, so the helper that runs as you (Hand.cs)
// is asked for it. Three things need more than that:
// - a server that runs behind the wall, such as that of a project, or one that waits for a sign-in to come back: your browser reaches it over the same port out here (Lent)
// - the link by which your browser hands a sign-in back to Claude has to lead to the Claude in here (Scheme)
// - Claude's own pages must not see your real address: they only open in your browser while it goes through your VPN as well (Road). If not, they open in one behind the wall
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

/// Where a link leads
static class Where {
    /// One of Anthropic's own pages
    public static bool Theirs(string link) { return Is(link, @"(^|\.)(claude\.ai|claude\.com|anthropic\.com)$"); }
    /// One that may hand a sign-in back to the Claude app
    public static bool Returns(string link) { return Is(link, @"^(www\.)?claude\.(ai|com)$") && Ports(link).Count == 0; }
    static bool Is(string link, string host) { Uri u; return Uri.TryCreate(link, UriKind.Absolute, out u) && Regex.IsMatch(u.Host.TrimEnd('.'), host, RegexOptions.IgnoreCase); }
    /// The ports of this PC that it leads to: by itself, or later, as a sign-in that comes back to the program that asked for it
    public static List<int> Ports(string link) {
        var all = new List<int>(); Uri u; if (!Uri.TryCreate(link, UriKind.Absolute, out u)) return all; if (Is(link, @"^(localhost|.+\.localhost|127\.0\.0\.1|\[?::1\]?)$")) all.Add(u.Port);
        string rest = u.Query + u.Fragment; for (int i = 0; i < 3; i++) { foreach (Match m in Regex.Matches(rest, @"(https?)://(?:localhost|127\.0\.0\.1|\[::1\])(?::(\d{1,5}))?(?![\w.:-])", RegexOptions.IgnoreCase)) all.Add(m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : m.Groups[1].Value.Length == 5 ? 443 : 80); rest = Uri.UnescapeDataString(rest); }
        return all.Where(p => p > 0 && p < 65536).Distinct().Take(4).ToList();
    }
}

/// Servers behind the wall that your browser may reach. Only from out here to in there, and only at ports that a link led to. Nothing in there gets a way out by it
class Lent {
    sealed class One { public List<TcpListener> At = new List<TcpListener>(); public long Since; public bool Met; }
    readonly int network; readonly Dictionary<int, One> all = new Dictionary<int, One>(); static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    public Lent(int network) { this.network = network; } public int Count { get { lock (all) return all.Count; } }
    static HashSet<int> Taken() { return new HashSet<int>(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port)); }
    /// Whether your browser gets there now. No: another program out here has that port, and one in there as well
    public bool Open(int port) {
        lock (all) {
            if (all.ContainsKey(port)) return true; if (Taken().Contains(port)) return !Network.Inside(network, () => Taken()).Contains(port); var o = new One { Since = clock.ElapsedMilliseconds };
            foreach (var a in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback }) try { var l = new TcpListener(a, port) { ExclusiveAddressUse = true }; l.Start(50); o.At.Add(l); } catch (SocketException) { }
            if (o.At.Count == 0) return false; all[port] = o; foreach (var l in o.At) { var at = l; new Thread(() => Keep(at, port), 256 * 1024) { IsBackground = true }.Start(); } return true;
        }
    }
    void Keep(TcpListener l, int port) { for (;;) { Socket c; try { c = l.AcceptSocket(); } catch (SocketException) { return; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; } new Thread(() => Join(c, port), 256 * 1024) { IsBackground = true }.Start(); } }
    void Join(Socket c, int port) {
        Socket s = null; try { using (c) { s = Network.Inside(network, () => To(port)); if (s == null) return; c.NoDelay = s.NoDelay = true; var back = new Thread(() => Passage.Pour(s, c, -1), 256 * 1024) { IsBackground = true }; back.Start(); Passage.Pour(c, s, -1); back.Join(); } }
        catch (SocketException) { } catch (ObjectDisposedException) { } catch (System.ComponentModel.Win32Exception) { } finally { if (s != null) s.Close(); }
    }
    static Socket To(int port) { foreach (var a in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback }) { var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp); try { s.Connect(a, port); return s; } catch (SocketException) { s.Close(); } } return null; }
    /// The port is free again for your own programs soon after the server in there has ended, or if none came within a minute
    public void Tidy() {
        lock (all) { if (all.Count == 0) return; var there = Network.Inside(network, () => Taken()); long now = clock.ElapsedMilliseconds; foreach (var p in all.ToList()) { if (there.Contains(p.Key)) { p.Value.Since = now; p.Value.Met = true; } else if (now - p.Value.Since > (p.Value.Met ? 8000 : 60000)) { Shut(p.Value); all.Remove(p.Key); } } }
    }
    static void Shut(One o) { foreach (var l in o.At) l.Stop(); }
    public void Close() { lock (all) { foreach (var o in all.Values) Shut(o); all.Clear(); } }
}

/// Whether your own browser goes out through your VPN. Found out as you, as Windows keeps the way for browsers with your settings
static class Road {
    public static bool Good(int port, Func<string, bool> yours) { return Look(port, yours) == true; }
    /// `port`: of your VPN app. `yours`: whether an address is one of your VPN's that you confirmed. Null: nobody answered, so it is not known
    public static bool? Look(int port, Func<string, bool> yours) {
        Uri by; try { by = Net.WindowsProxy("claude.ai"); } catch (Exception) { return null; } if (by != null && by.IsLoopback && by.Port == port) return true;
        // another way: big websites say which address they see, and never one of Claude's. Without a proxy, IPv6 could go another way than IPv4
        var sites = Gate.Big.Concat(by == null ? new[] { "api6.ipify.org" } : new string[0]); var got = sites.Select(s => Net.Within(9, () => { var a = s == "api6.ipify.org" ? Net.SeenBy(s, "/", null) : Net.SeenBy(s, by); return a == null ? null : a.Address; })).ToArray(); Task.WaitAll(got);
        return Judge(got.Take(Gate.Big.Length).Select(x => x.Result), got.Skip(Gate.Big.Length).Select(x => x.Result), yours);
    }
    /// Two of the big ones have to have answered, and every address that was seen has to be your VPN's. No answer over IPv6 is fine: then there is none
    public static bool? Judge(IEnumerable<string> big, IEnumerable<string> six, Func<string, bool> yours) { var a = big.Where(x => x != null).ToList(); if (!a.Concat(six.Where(x => x != null)).All(yours)) return false; return a.Count >= 2 ? true : (bool?)null; }
}

/// `claude://`, the kind of link by which a browser hands a sign-in back. While Claude is open in here, it leads in here
static class Scheme {
    const string Command = @"\shell\open\command"; static string Line { get { return "\"" + Program.Exe + "\" \"%1\""; } }
    public static void On(string sid) {
        using (var h = Registry.Users.OpenSubKey(sid + "_Classes")) if (h == null) return; string at = sid + @"_Classes\claude", had;
        using (var k = Registry.Users.OpenSubKey(at)) using (var c = Registry.Users.OpenSubKey(at + Command)) had = k == null ? "none" : c == null ? "bare" : "was " + c.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames); if (had == "was " + Line) return; Kept.Text("scheme", sid + "\n" + had);
        using (var k = Registry.Users.CreateSubKey(at)) { if (k.GetValue("") == null) k.SetValue("", "URL:Claude"); if (k.GetValue("URL Protocol") == null) k.SetValue("URL Protocol", ""); using (var c = Registry.Users.CreateSubKey(at + Command)) c.SetValue("", Line); }
    }
    /// As it was before. If you are not signed in to this PC right now, it waits for the next time
    public static void Off() {
        string was = Kept.Text("scheme"); if (was == null) return; string sid = was.Split('\n')[0], had = was.Substring(sid.Length + 1), at = sid + @"_Classes\claude"; using (var h = Registry.Users.OpenSubKey(sid + "_Classes")) if (h == null) return;
        // another program wrote its own there meanwhile: that stays
        string now; using (var c = Registry.Users.OpenSubKey(at + Command)) now = c == null ? null : c.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        if (now == Line) { if (had == "none") Registry.Users.DeleteSubKeyTree(at, false); else if (had == "bare") Registry.Users.DeleteSubKeyTree(at + @"\shell", false); else using (var c = Registry.Users.CreateSubKey(at + Command)) c.SetValue("", had.Substring(4)); } Kept.Text("scheme", null);
    }
    /// As you: whether Windows would really give such a link to Claude Guard, and not to another Claude on this PC
    public static bool Ours() {
        // which entry Windows takes: this one is called "claude" as the link is, one from the Store or one that you chose is not. The program in it is read directly, as Windows does not tell it for such an entry
        var s = new StringBuilder(2000); int n = s.Capacity; if (AssocQueryString(0x1000, 20, "claude", null, s, ref n) != 0 || !s.ToString().Equals("claude", StringComparison.OrdinalIgnoreCase)) return false;
        using (var c = Registry.ClassesRoot.OpenSubKey("claude" + Command)) return c != null && Line.Equals(c.GetValue("") as string, StringComparison.OrdinalIgnoreCase);
    }
    public static bool Fine(string link) { return link != null && link.Length < 8000 && Regex.IsMatch(link, @"^claude:[!#-;=?-\[\]_a-z~]+$", RegexOptions.IgnoreCase); }
    /// As you: such a link was followed. Claude gets it and comes to the front. False: Claude is not open in here
    public static bool Back(string link) { if (!Fine(link) || Hand.Word(Talk.Say(new Dictionary<string, string> { { "do", "back" }, { "what", link } }), "go") != "yes") return false; Hand.Show(); return true; }
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(int how, int what, string of, string more, StringBuilder s, ref int n);
}
