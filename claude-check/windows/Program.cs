// Claude Check for Windows: what an ordinary app like Claude can find out on this PC without asking.
//   "Claude Check.exe"                    the window
//   ... --text [--full]                   the report, in a terminal; with --full nothing is left out
//   ... --test                            judges made-up PCs
//   ... --demo [--page=NAME] [--dark]     the window with a made-up PC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyTitle("Claude Check"), AssemblyProduct("Claude Check"), AssemblyVersion("1.0.0.0"), AssemblyFileVersion("1.0.0.0"), AssemblyCopyright("Not made by Anthropic. The idea is that of Loupe by Mysk.")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

static class Gather {
    /// Everything at once. What the PC itself says comes early, the answers from outside at the end
    public static Facts All(Action<Facts> early) {
        ThreadPool.SetMinThreads(48, 48); var f = new Facts(); var parts = new List<KeyValuePair<Group, Task<bool>>>();
        Func<Group, Task<bool>, Task<bool>> part = (g, t) => { parts.Add(new KeyValuePair<Group, Task<bool>>(g, t)); return t; }; Func<Group, Action, Task<bool>> now = (g, a) => part(g, Task.Run(() => Quiet(g, a)));
        var net = now(Group.Address, () => Cards(f)); var claude = now(Group.Claude, () => { f.Claude = ClaudeHere.Look(); }); now(Group.Claude, () => { f.Roots = Net.ExtraRoots(); }); now(Group.Network, () => Pc.Networks(f)); now(Group.Network, () => Around(f));
        now(Group.Person, () => Pc.Person(f)); now(Group.Place, () => Pc.Place(f)); now(Group.Files, () => Pc.Private(f)); now(Group.Doing, () => Pc.Doing(f)); now(Group.Pc, () => Pc.Machine(f));
        part(Group.Asks, claude.ContinueWith(t => Quiet(Group.Asks, () => Pc.Asks(f, f.Claude == null ? null : f.Claude.Folder)))); var local = parts.Select(p => (Task)p.Value).ToArray();
        var outside = net.ContinueWith(t => { claude.Wait(20000); return Outside(f); }).Unwrap();
        // the window gets the early facts only when nothing writes to them any more
        if (Task.WaitAll(local, 15000) && early != null) { f.Missed = Missed(parts); early(Copy(f)); }
        // no part may hold up the rest for ever. Whatever is not in by then is named as missing, or it would look as if it were safe
        bool said = Pc.Try(() => outside.Wait(45000)); Task.WaitAll(local, 5000); f.Missed = Missed(parts); if (!said && !f.Missed.Contains(Group.Address)) f.Missed.Add(Group.Address); f = Copy(f); if (said) outside.Result(f); f.Done = true; return f;
    }
    static List<Group> Missed(List<KeyValuePair<Group, Task<bool>>> parts) { return parts.Where(p => p.Value.Status != TaskStatus.RanToCompletion || !p.Value.Result).Select(p => p.Key).Distinct().ToList(); }
    static Facts Copy(Facts f) { return (Facts)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f, null); }
    /// Whether it worked. With --full it also says what went wrong, and what took long
    static bool Quiet(Group g, Action a) {
        var t = System.Diagnostics.Stopwatch.StartNew(); bool well = false, tell = Program.Option("--full") != null;
        try { a(); well = true; } catch (Exception e) { if (tell) Console.Error.WriteLine("(" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n')[0].Trim() + ")"); }
        if (tell && t.ElapsedMilliseconds > 3000) Console.Error.WriteLine("[slow] " + g.Title + ", " + t.ElapsedMilliseconds + " ms"); return well;
    }

    static void Cards(Facts f) {
        f.Cards = Net.Cards(); int way = Net.Way("1.1.1.1"); f.Way = f.Cards.FirstOrDefault(c => c.Index == way);
        f.Own = f.Cards.Where(c => c.Own && c.Gateways.Count > 0).OrderBy(c => c == f.Way ? 0 : 1).ThenByDescending(c => c.Wifi).FirstOrDefault();
        const string inet = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings"; f.ProxyScript = Pc.Words(inet, "AutoConfigURL"); if (f.ProxyScript == "") f.ProxyScript = null; var p = Pc.Try(() => Net.WindowsProxy("claude.ai")); f.Proxy = p == null ? null : p.Scheme.StartsWith("socks") ? "socks " + p.Authority : p.Authority;
        f.AsksAllCards = !Equals(Pc.Value(@"HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "DisableSmartNameResolution"), 1);
    }
    /// What is around this PC, and which VPN apps are on it
    static void Around(Facts f) {
        f.NetworkName = Pc.Try(Net.NetworkName); f.VpnApps = System.Diagnostics.Process.GetProcesses().Select(p => p.ProcessName).Where(n => Regex.IsMatch(n, @"^(clash|mihomo|verge-mihomo|sing-box|xray|v2ray|v2rayN|nekoray|nekobox|hiddify|shadowsocks|trojan|openvpn|wireguard|tailscaled?|nordvpn|expressvpn|protonvpn|mullvad|surfshark|windscribe|cloudflare warp|warp-svc|outline|flclash|karing|quickq|letsvpn)", RegexOptions.IgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
        f.Hosts = (Pc.Read(Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts")) ?? "").Split('\n').Select(l => l.Split('#')[0].Trim()).Where(l => Regex.IsMatch(l, @"\s(\S+\.)?(claude\.ai|claude\.com|anthropic\.com)(\s|$)", RegexOptions.IgnoreCase)).ToList(); f.Neighbours = Pc.Try(() => Net.Neighbours());
    }
    /// Asks others what they see. Gives back what to write into the facts
    static Task<Action<Facts>> Outside(Facts f) {
        return Task.Run<Action<Facts>>(() => {
            var windows = Pc.Try(() => Net.WindowsProxy("claude.ai")); string set = f.Claude == null ? null : f.Claude.Proxy; var code = Net.ProxyFrom(set); const string trace = "/cdn-cgi/trace"; bool codeToo = f.Claude != null && f.Claude.Code && !Equals(windows, code);
            Func<Uri, Task<Seen>[]> claude = by => new[] { "claude.ai", "claude.com", "api.anthropic.com" }.Select(s => Net.Within(14, () => Net.SeenBy(s, trace, by))).ToArray();
            var app = claude(windows); var cli = codeToo ? claude(code).Skip(2).ToArray() : new Task<Seen>[0]; var others = new[] { Net.Within(14, () => Net.SeenBy("checkip.amazonaws.com", "/", windows)), Net.Within(14, () => Net.SeenBy("myip.ipip.net", "/", windows)) };
            var six = Net.Within(9, () => Answers.Field("ip", Net.Fetch("2606:4700:4700::1111", "one.one.one.one", trace, null))); var calls = new[] { Net.Within(7, () => Net.CallAddress("stun.cloudflare.com", 3478)), Net.Within(7, () => Net.CallAddress("stun.l.google.com", 19302)), Net.Within(7, () => Net.CallAddress("stun.miwifi.com", 3478)) };
            var names = Net.Within(7, () => System.Net.Dns.GetHostAddresses("whoami.akamai.net").Select(a => a.ToString()).FirstOrDefault()); var opener = Net.Within(14, () => { string by = Net.Opener("claude.ai", windows); return string.IsNullOrEmpty(by) ? Net.Opener("api.anthropic.com", windows) : by; });
            var own = f.Own; var around = own == null ? Task.FromResult<List<string>>(null) : Net.Within(22, () => Net.Around(own)); var router = own == null ? Task.FromResult<string>(null) : Net.Within(12, () => Net.RouterSays(own)); var hardware = own == null ? Task.FromResult<string>(null) : Net.Within(5, () => Net.RouterHardware(own));
            Func<Task<Seen>[], List<Seen>> got = all => all.Select(t => t.Result).Where(s => s != null).ToList(); var a1 = got(app); var a2 = codeToo ? got(cli) : new List<Seen>(); var a3 = got(others); var a4 = calls.Select(t => t.Result).Where(x => x != null).Distinct().ToList(); string a5 = six.Result, a6 = names.Result, a7 = opener.Result, a8 = router.Result, a9 = hardware.Result; var a10 = around.Result ?? new List<string>();
            return o => { o.ClaudeSees = a1; o.CodeSees = a2; o.CodeProxy = codeToo ? set ?? "" : null; o.OthersSee = a3; o.Calls = a4; o.Six = a5; o.NameServer = Answers.KindOf(a6) == Kind.Own ? a6 : null; o.Opener = a7; o.RouterSays = a8; o.RouterHardware = a9; o.Around = a10; };
        });
    }
}

static class Program {
    /// "x" of --name=x, and "" of --name
    public static string Option(string name) { return Environment.GetCommandLineArgs().Skip(1).Where(a => a == name || a.StartsWith(name + "=", StringComparison.Ordinal)).Select(a => a.Length > name.Length ? a.Substring(name.Length + 1) : "").FirstOrDefault(); }
    public static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

    [STAThread] static int Main() {
        bool test = Option("--test") != null, text = Option("--text") != null; if (!test && !text) return Window();
        if (Path.DirectorySeparatorChar == '\\') Terminal(); if (test) return Tests.Run() ? 0 : 1;
        Console.Out.WriteLine(Report.Text(Judge.All(Option("--demo") != null ? Tests.Demo() : Gather.All(null)), Option("--full") != null)); Console.Out.Flush(); return 0;
    }
    /// A program with a window has no terminal of its own, so it borrows that of whoever started it
    [MethodImpl(MethodImplOptions.NoInlining)] static void Terminal() {
        if (GetStdHandle(-11) == IntPtr.Zero || GetFileType(GetStdHandle(-11)) == 0) AttachConsole(-1); Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int Window() {
        bool first; using (var one = new Mutex(true, "ClaudeCheck.Window", out first)) {
            if (!first && Option("--demo") == null) { var other = System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName).FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero); if (other != null) { ShowWindow(other.MainWindowHandle, 9); SetForegroundWindow(other.MainWindowHandle); return 0; } }
            var app = new System.Windows.Application(); app.DispatcherUnhandledException += (s, e) => { System.Windows.MessageBox.Show("Something went wrong: " + e.Exception.Message, "Claude Check"); e.Handled = true; }; Look.Load(); return app.Run(new MainWindow());
        }
    }
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int id);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern int GetFileType(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
}
