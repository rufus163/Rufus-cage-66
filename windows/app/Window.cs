// Claude Cage.exe and Claude Cage Native.exe: the window onto the cage, plus menus for the claudecage command. Compiled on your
// PC during setup, the second one with NATIVE (see Alone.cs). Nothing in the cage can be used before the lock on its internet is open.
//
// The page shown here comes from inside the cage, so it is not trusted. It can only talk to the cage: every other address leads
// to a proxy that does not exist, WebRTC is off, and Windows' clipboard is handed over only when you press Ctrl-V. Files go in
// or out only through a Windows dialog, or when you drop them here, so the page never picks one by itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Path = System.IO.Path;
using Row = System.Collections.Generic.Dictionary<string, object>;

#if NATIVE
[assembly: AssemblyTitle("Claude Cage Native")]
#else
[assembly: AssemblyTitle("Claude Cage")]
#endif
[assembly: AssemblyProduct("Claude Cage")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

static class Program {
#if NATIVE
    public const bool Native = true;
#else
    public const bool Native = false;
#endif
    public const string Name = Native ? "Claude Cage Native" : "Claude Cage", Other = Native ? "Claude Cage" : "Claude Cage Native";
    public static readonly string Dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    public static readonly int Show = RegisterWindowMessage("ClaudeCage-show"), Taken = RegisterWindowMessage("ClaudeCage-taken");      // to the windows of all profiles, and of both apps
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
    public static void Tell(int message, string profile) { PostMessage((IntPtr)0xffff, message, (IntPtr)Id(profile), (IntPtr)(Native ? 1 : 0)); }

    /// %LOCALAPPDATA%\ClaudeCage\window.log: what went wrong in the window, never what is in it.
    public static void Log(string s) { try { string f = Path.Combine(Dir, "..", "window.log"); if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f); File.AppendAllText(f, DateTime.Now + " " + Name + ": " + s + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    [STAThread]
    static void Main(string[] a) {
        bool start = a.Length > 0 && a[0] == "--start", files = a.Length > 0 && a[0] == "--files"; if (start || files) a = a.Skip(1).ToArray();
        string profile = a.Length > 0 && Regex.IsMatch(a[0], "^[a-z0-9-]{1,40}$") ? a[0] : "default";
        if (start) { Command.Run(profile, null, "start").Wait(); return; }       // when you sign in: no window, just the cage
        if (files) { Command.Run(profile, null, "files").Wait(); return; }       // from the taskbar's menu, see Jump
        bool first; using (new Mutex(true, "Local\\ClaudeCage-window-" + (Native ? "native-" : "") + profile, out first)) {
            if (!first) { AllowSetForegroundWindow(-1); Tell(Show, profile); return; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Log(e.Exception.ToString()); };
            Look.Load(); Cage w = Native ? new Alone(profile) : new Cage(profile); app.SessionEnding += (s, e) => w.Leaving = true; app.MainWindow = w; w.Show(); app.Run();
        }
    }
    public static int Id(string profile) { int h = 17; foreach (char c in profile) h = h * 31 + c & 0xffffff; return h; }
}

/// What comes out of the cage can be anything, so nothing here relies on its shape.
static class J {
    public static Row Read(string line) { if (!line.StartsWith("{")) return null; try { return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 1 << 26 }.DeserializeObject(line) as Row; } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; } }
    public static object Get(Row d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
    public static string Text(Row d, string k) { return Get(d, k) as string ?? ""; }
    public static object[] List(Row d, string k) { return Get(d, k) as object[] ?? new object[0]; }
    public static bool True(Row d, string k) { return Get(d, k) is bool && (bool)Get(d, k); }
    public static long Number(Row d, string k) { object v = Get(d, k); return v is int ? (int)v : v is long ? (long)v : -1; }
    public static string Write(string k, object v) { return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Row { { k, v } }); }
}

/// The claudecage command, without a window of its own.
static class Command {
    public static readonly string Exe = Path.Combine(Program.Dir, "goldcage.exe"), Typed = Path.Combine(Program.Dir, "claudecage.exe");
    public static string Quote(string a) { return a != "" && a.IndexOfAny(" \t\"".ToCharArray()) < 0 ? a : "\"" + Regex.Replace(Regex.Replace(a, @"(\\*)" + "\"", "$1$1\\\""), @"(\\+)$", "$1$1") + "\""; }
    public static ProcessStartInfo Info(string profile, IEnumerable<string> args) {
        return new ProcessStartInfo(Exe, "-p " + profile + " " + string.Join(" ", args.Select(Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
    }
    public static async Task<KeyValuePair<int, string>> Run(string profile, Action<string> line, params string[] args) {
        var p = new Process { EnableRaisingEvents = true, StartInfo = Info(profile, args) }; var all = new StringBuilder(); var ended = new TaskCompletionSource<bool>(); var ui = SynchronizationContext.Current;
        DataReceivedEventHandler got = (s, e) => {
            if (e.Data == null) return;
            string t = Regex.Replace(e.Data, "\x1b\\[[0-9;?]*[A-Za-z]", ""); lock (all) all.AppendLine(t);
            if (line != null && ui != null) ui.Post(x => line(t), null);
        };
        p.OutputDataReceived += got; p.ErrorDataReceived += got; p.Exited += (s, e) => ended.TrySetResult(true);
        try { p.Start(); } catch (System.ComponentModel.Win32Exception e) { return new KeyValuePair<int, string>(127, Exe + ": " + e.Message); }
        p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
        await ended.Task.ConfigureAwait(false); await Task.Run(() => p.WaitForExit()).ConfigureAwait(false);      // the second waits for the last lines
        using (p) lock (all) return new KeyValuePair<int, string>(p.ExitCode, all.ToString().Trim());
    }
    /// In a terminal of its own.
    public static void Terminal(string profile, params string[] args) { Process.Start(new ProcessStartInfo(File.Exists(Typed) ? Typed : Exe, "-p " + profile + " " + string.Join(" ", args.Select(Quote))) { UseShellExecute = true }); }
}

/// A command that keeps running and talks in lines; started again when it stops by itself.
class Talk {
    readonly string profile; readonly string[] args; readonly Dispatcher ui = Dispatcher.CurrentDispatcher; Process task; bool off = true; int again; readonly object one = new object();
    public Action<Row> Heard; public Action Began;      // a line of JSON, or { line: ... }
    public Talk(string p, params string[] a) { profile = p; args = a; }
    public void Start() {
        off = false; if (task != null) return;
        var p = new Process { StartInfo = Command.Info(profile, args) }; p.StartInfo.RedirectStandardError = false; p.StartInfo.StandardErrorEncoding = null; try { p.Start(); } catch (System.ComponentModel.Win32Exception) { return; }
        task = p; var since = Stopwatch.StartNew(); if (Began != null) Began();
        new Thread(() => {
            string l; try { while ((l = p.StandardOutput.ReadLine()) != null) { if (l == "") continue; var d = J.Read(l) ?? new Row { { "line", l } }; ui.BeginInvoke((Action)(() => { if (task == p && Heard != null) Heard(d); })); } } catch (IOException) { } catch (ObjectDisposedException) { }
            p.WaitForExit(); ui.BeginInvoke((Action)(async () => {
                if (task != p) return; task = null; if (off) return;
                again = since.ElapsedMilliseconds > 30000 ? 1 : Math.Min(again * 2 + 1, 15); await Task.Delay(again * 1000); if (!off) Start();
            }));
        }) { IsBackground = true }.Start();
    }
    public void Stop() {
        off = true; var p = task; task = null; if (p == null) return;
        Task.Run(() => { try { lock (one) p.StandardInput.BaseStream.Close(); if (!p.WaitForExit(2000)) p.Kill(); } catch (IOException) { } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } });
    }
    /// It goes on without us, until the cage ends or another one takes over.
    public void Leave() {
        off = true; var p = task; task = null; if (p == null) return; var b = Encoding.UTF8.GetBytes("stay\n");
        try { lock (one) { p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Close(); } } catch (IOException) { } catch (InvalidOperationException) { }
    }
    public void Say(string line) {
        var p = task; if (p == null) return; var b = Encoding.UTF8.GetBytes(line + "\n");
        Task.Run(() => { try { lock (one) { p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); } } catch (IOException) { } catch (InvalidOperationException) { } });
    }
    public void Tell(string what, object value) { Say(J.Write(what, value)); }
}

class Cage : Window {
    protected readonly string profile, folder; protected readonly Grid stage = new Grid(); protected readonly Home home = new Home();
    protected readonly Menu menu = new Menu { IsMainMenu = false, VerticalAlignment = VerticalAlignment.Center }; readonly Button state; readonly Grid bar = new Grid { Height = 40 };
    protected Dictionary<string, string> info = new Dictionary<string, string>(); protected Talk gate, bridge, sync, files;       // what the gateway says; what the cage says; the layer for folders you connected; the one for all your files
    protected WebView2 web; protected bool live, busy, checking, unlocked, shown, wanted, aside, offline, resting, declined; public bool Leaving;      // aside: the other app shows this cage now
    protected string front = ""; protected Row last = new Row(); protected int modal; string asked; int misses, tries; bool looking, full; WindowState before;
    readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }, network = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }, tend = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

    public Cage(string name) {
        profile = name; folder = Path.Combine(Program.Dir, "..", "profiles", profile);
        Title = Heading; Width = Math.Min(1440, SystemParameters.WorkArea.Width); Height = Math.Min(900, SystemParameters.WorkArea.Height); MinWidth = 720; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true; FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13; Look.Paint(this, BackgroundProperty, "Back"); Look.Paint(this, ForegroundProperty, "Text");
        Icon = Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location).Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        gate = new Talk(profile, "gate", "follow") { Heard = d => Locked(J.Text(d, "line")) }; bridge = new Talk(profile, "bridge", Program.Native ? "app" : "desktop") { Heard = Hear }; sync = new Talk(profile, "sync", "serve");
        files = new Talk(profile, "pc", "serve") { Heard = Filed, Began = () => { direct = false; Placed(null); } };
        Menus(); state = Look.Press(null, Shield, "Flat"); state.HorizontalAlignment = HorizontalAlignment.Right; state.Margin = new Thickness(0, 4, 6, 4); bar.Children.Add(menu); bar.Children.Add(state); State();
        home.Tiles = Tiles; home.Act = Act; stage.Children.Add(home); var all = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); all.Children.Add(bar); all.Children.Add(Body()); Content = all;
        watch.Tick += (s, e) => { if (WindowState != WindowState.Minimized) Watching(); }; network.Tick += (s, e) => { network.Stop(); LookNow(); }; tend.Tick += (s, e) => Folders();
        // Another Wi-Fi, a cable, a VPN going on or off, the PC waking up: have the gateway look at once instead of within half a minute
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (s, e) => Dispatcher.BeginInvoke((Action)(() => { network.Stop(); network.Start(); }));
        SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke((Action)(() => { network.Stop(); network.Start(); })); };
        renew.Tick += (s, e) => { renew.Stop(); string n = renew.Tag as string; if (n != null && Showing(n)) Keeper(n).Say("log\t" + Word(n)); };
        PreviewKeyDown += Hold; PreviewKeyUp += Hold; Deactivated += (s, e) => held.Clear(); PreviewKeyDown += Keys; ContentRendered += (s, e) => { try { Jump(); } catch (Exception) { } }; Loaded += (s, e) => Start();       // the taskbar's menu is only a convenience
    }
    protected virtual string Heading { get { return profile == "default" ? "Claude Cage" : "Claude Cage: " + profile; } }
    protected virtual UIElement Body() { return stage; }
    protected virtual string[][] Tiles { get { return new[] { new[] { "desktop", "Open Desktop", "desktop" }, new[] { "claude", "Claude", "sparkle" }, new[] { "code", "Claude Code", "terminal" }, new[] { "browser", "Chrome", "globe" }, new[] { "files", "Shared Folder", "folder" } }; } }
    protected string Shared { get { string f; return info.TryGetValue("folder", out f) ? f.TrimEnd('\\') : null; } }
    protected string Info(string k) { string v; return info.TryGetValue(k, out v) ? v : ""; }
    protected void Alert(string title, string text = null) { modal++; try { Look.Ask(this, title, text); } finally { modal--; } }
    protected bool Sure(string title, string text, string yes) { modal++; try { return Look.Ask(this, title, text, yes, "Cancel") == 0; } finally { modal--; } }

    // ---------- where the window was ----------
    [StructLayout(LayoutKind.Sequential)] struct Placement { public int Size, Flags, Show, MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr w, ref Placement p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr w, ref Placement p);
    string Remembered { get { return Path.Combine(folder, Program.Native ? "place-native" : "place"); } }
    IntPtr Handle { get { return new WindowInteropHelper(this).Handle; } }
    protected override void OnSourceInitialized(EventArgs e) {
        base.OnSourceInitialized(e); Look.Title(this); HwndSource.FromHwnd(Handle).AddHook(Message);
        try { var n = File.ReadAllText(Remembered).Split(' ').Select(int.Parse).ToArray(); var p = new Placement { Size = 44, Show = n[0] == 3 ? 3 : 1, Left = n[1], Top = n[2], Right = n[3], Bottom = n[4] }; if (p.Right - p.Left > 200) SetWindowPlacement(Handle, ref p); } catch (Exception) { }      // the first time, or not readable: the middle of the screen will do
    }
    void Remember() {
        if (full) Full(); var p = new Placement { Size = 44 }; if (!GetWindowPlacement(Handle, ref p)) return;
        try { File.WriteAllText(Remembered, string.Join(" ", new[] { p.Show == 3 || (p.Flags & 2) != 0 ? 3 : 1, p.Left, p.Top, p.Right, p.Bottom })); } catch (IOException) { }
    }
    IntPtr Message(IntPtr w, int m, IntPtr a, IntPtr b, ref bool handled) {
        if (a == (IntPtr)Program.Id(profile)) { bool native = b != IntPtr.Zero; if (m == Program.Show && native == Program.Native) Front(); if (m == Program.Taken && native != Program.Native) Elsewhere(); } return IntPtr.Zero;
    }
    protected virtual void Front() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); if (!busy && !checking && !unlocked) Start(); else if (unlocked && web == null && !aside) Open(); }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { base.OnClosing(e); if (e.Cancel) return; Remember(); Quiet(); Task.Delay(150).ContinueWith(t => Dispatcher.BeginInvoke((Action)Application.Current.Shutdown)); }
    protected void Quiet() { tend.Stop(); Unload(); gate.Stop(); bridge.Stop(); sync.Stop(); files.Leave(); }                         // no viewer, no video to encode; programs keep running

    // ---------- opening, watching ----------
    protected virtual void Reveal(bool on) {      // the cage itself, or the page with the shield
        on = on && unlocked && live; shown = on; home.Visibility = on ? Visibility.Hidden : Visibility.Visible; if (web == null) return;
        web.Visibility = on ? Visibility.Visible : Visibility.Hidden; if (on) { var w = web; Dispatcher.BeginInvoke(DispatcherPriority.Input, (Action)(() => { if (w == web && shown) w.Focus(); })); Settle(w); }
    }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint which);
    /// Microsoft's control tells the page its size when that changes, and a page that was ready later than the window around it never
    /// hears of it: 0 by 0, so it takes keys but shows nothing. A change by one pixel and back puts it right.
    void Fit() {
        if (!shown || web == null || !web.IsVisible || web.Handle == IntPtr.Zero) return; Box place, page; IntPtr inner = GetWindow(web.Handle, 5);
        if (inner == IntPtr.Zero || !GetClientRect(web.Handle, out place) || !GetClientRect(inner, out page) || Math.Abs(place.Right - page.Right) < 2 && Math.Abs(place.Bottom - page.Bottom) < 2) return;
        foreach (int gap in new[] { 1, 0 }) { web.Margin = new Thickness(0, 0, 0, gap); web.UpdateLayout(); }
    }
    async void Settle(WebView2 w) { foreach (int ms in new[] { 0, 50, 100, 200, 400, 800, 1600 }) { await Task.Delay(ms); if (w != web || !shown) return; Fit(); } }
    void Tell(string title, string text) { Program.Log(title + ": " + text); Reveal(false); home.Say(title, text.Length > 1500 ? text.Substring(text.Length - 1500) : text, "Try Again", "start"); }
    void State() { state.Content = Look.Stack(true, 7, Look.Shield(unlocked ? "ok" : "lock", unlocked ? "Green" : "Orange", 18), Look.Text(unlocked ? "Protected" : "Locked", 12.5, "Dim")); state.ToolTip = unlocked ? "Every check passed. Click for details." : "Claude is offline."; System.Windows.Automation.AutomationProperties.SetName(state, unlocked ? "Protected" : "Locked"); }
    protected async Task<bool> ReadInfo() {
        var r = await Command.Run(profile, null, "app-info"); if (r.Key != 0) { Tell("Something is not right", r.Value); return false; }
        info = r.Value.Split('\n').Select(l => l.Trim().Split(new[] { '=' }, 2)).Where(x => x.Length == 2).GroupBy(x => x[0]).ToDictionary(x => x.Key, x => x.First()[1]); return true;
    }
    string Page { get { return "http://127.0.0.1:" + Port + "/"; } }
    int Port { get { int n; return int.TryParse(Info("port"), out n) ? n : 0; } }
    protected async void Start() {
        if (busy) return; busy = true; Reveal(false); home.Working("Starting\u2026"); bool go = false;
        try {
            if (!await ReadInfo()) return; go = await Answering(); if (go) return;
            var r = await Command.Run(profile, s => { if (busy && s.Trim() != "" && s.Length < 90) home.Working(s.Trim()); }, "start", "--locked");
            if (r.Key != 0) Tell("It did not start", r.Value); else go = await ReadInfo();                 // the port may have changed
        } finally { busy = false; if (go) Check(false); }
    }
    /// A plain socket, so no proxy setting or cache can get in the way.
    async Task<bool> Answering() {
        int port = Port;
        return await Task.Run(() => {
            try {
                using (var c = new TcpClient()) {
                    c.SendTimeout = c.ReceiveTimeout = 2000; c.Connect(IPAddress.Loopback, port); var s = c.GetStream();
                    var q = Encoding.ASCII.GetBytes("GET / HTTP/1.0\r\nHost: 127.0.0.1\r\n\r\n"); s.Write(q, 0, q.Length);
                    var b = new byte[12]; int n = 0, got; while (n < 12 && (got = s.Read(b, n, 12 - n)) > 0) n += got;
                    return Regex.IsMatch(Encoding.ASCII.GetString(b, 0, n), @"^HTTP/1\.. (200|401)");
                }
            } catch (SocketException) { return false; } catch (IOException) { return false; } catch (ArgumentException) { return false; }
        });
    }
    async void Watching() {      // every few seconds while the window can be seen
        Fit(); if (busy || looking) return; looking = true; var now = web;
        try {
            bool up = await Answering(); if (now != web || busy) return;
            if (up) { bool back = misses > 1; misses = 0; if (back) Start(); return; }      // it started again, and so it is locked again
            misses++; if (misses == 2) { unlocked = false; State(); Reveal(false); Shut(); home.Working("Waiting for the cage to come back\u2026"); } if (misses == 10) home.Say("The cage is not running", null, "Start", "start");
        } finally { looking = false; }
    }

    // ---------- the lock ----------
    protected async void Check(bool again) {
        if (checking || busy) return; checking = true; if (!unlocked || again) { Reveal(false); home.Checking(); } Row end = null; if (web == null && !aside && Port > 0) Open();
        var r = await Command.Run(profile, l => { var d = J.Read(l); if (d == null) return; if (d.ContainsKey("gate")) end = d; else if (d.ContainsKey("note")) { home.Checking(); home.Note(J.Text(d, "note")); } else home.Add(d); }, "gate", "--lines");
        checking = false; string g = J.Text(end, "gate"); bool was = unlocked; unlocked = r.Key == 0 && g == "open"; asked = !unlocked && J.Text(end, "net") != "" ? J.Text(end, "net") : null; State();
        if (unlocked) { last = end; offline = resting = false; home.Open(end); gate.Start(); Take(); if (web == null || asleep != null && asleep != Page) Open(); else if (asleep != null) Go(asleep); Opened(); Reveal(wanted); return; }
        Reveal(false); if (was) Shut();
        if (g == "ask") home.Ask(end); else if (end != null) { home.Locked(end); offline = J.Text(end, "why") == "offline"; if (offline) Again(); } else Tell("The check could not run", r.Value);
    }
    async void Again() { await Task.Delay(6000); if (offline && !unlocked && !checking && IsVisible) { offline = false; Check(false); } }      // your VPN did not answer: look now and then whether it is back, as long as the window is there
    void Locked(string line) {      // from the gateway, whenever something changes: open|ADDRESS|NETWORK|   closed WHY|ADDRESS|NETWORK|TEXT
        if (checking || busy) return; bool now = line.StartsWith("open|"); if (now == unlocked || !now && !line.StartsWith("closed")) return;
        if (aside) { unlocked = now; State(); return; }      // the other app sees to it
        if (now) { if (resting) { resting = false; unlocked = true; State(); Opened(); home.Open(last); Reveal(wanted); } else Check(false); return; }      // else it was opened in a terminal
        unlocked = false; State(); Reveal(false); Shut();
        if (line.StartsWith("closed offline")) { resting = true; home.Paused("Your VPN does not answer. Nothing leaves until it is back, and then this goes on by itself."); }
        else { home.Working("Your VPN changed"); Check(false); }      // to another place, or it is off: everything is checked again
    }
    // Both apps show the same cage, each in its own way, so one at a time. The one opened last has it.
    protected void Take() { aside = false; bridge.Start(); Program.Tell(Program.Taken, profile); }
    void Elsewhere() {
        if (aside || info.Count == 0) return; aside = true; wanted = offline = resting = direct = false; Unload(); bridge.Stop(); files.Leave(); if (!Program.Native) sync.Stop(); Reveal(false);
        home.Say("Open in " + Program.Other, "Only one of the two apps can show the cage at a time.", "Show It Here", "here");
    }
    async void LookNow() { if (aside) return; if (unlocked || resting) await Command.Run(profile, null, "gate", "now"); else if (IsVisible && !checking && !busy && offline) { offline = false; Check(false); } }
    protected virtual void Opened() { KeepFiles(); Folders(); tend.Start(); }
    protected virtual void Shut() { }
    protected static bool Running(string app) { var all = Process.GetProcessesByName(app); foreach (var p in all) p.Dispose(); return all.Length > 0; }
    void Folders() { if (busy || Running(Program.Other) || Info("sync") == "" || Info("sync") == "0") sync.Stop(); else sync.Start(); }      // folders connected in Claude Cage Native are kept up to date while only this app is open, too

    protected virtual async void Act(string what) {
        if (what == "start") Start();
        else if (what == "here") { if (unlocked) { Take(); home.Open(last); Open(); } else Check(true); }
        else if (what == "check") { resting = false; Check(true); }
        else if (what == "yes" || what == "no") { if (asked == null) return; await Command.Run(profile, null, "vpn", what, asked); Check(true); }
        else if (what == "code") Terminal(null);
        else if (what == "files") Files();
        else { if (what != "desktop") Launch(what); wanted = true; if (live) Reveal(true); else { if (unlocked) home.Working("Opening\u2026"); if (web == null) Open(); } }
    }
    protected async void Launch(string what) { for (int i = 0; i < 25 && AllFiles && !direct; i++) await Task.Delay(100); bridge.Tell("open", new[] { what }); }      // your files first, so that a program finds what it had open last time
    protected virtual void Hear(Row d) {      // from inside the cage
        if (d.ContainsKey("windows")) { front = ""; foreach (Row w in J.List(d, "windows").OfType<Row>()) if (J.True(w, "front")) front = J.Text(w, "app").ToLowerInvariant(); TerminalInFront(); }
        if (d.ContainsKey("pasted")) Script("window.cagePress?.(65507, 118)");
    }
    protected async void Script(string s) { try { if (live && web != null) await web.CoreWebView2.ExecuteScriptAsync(s); } catch (InvalidOperationException) { } catch (COMException) { } }
    void TerminalInFront() { Script("window.cageTerminal = " + (front.Contains("terminal") ? "true" : "false")); }

    // ---------- your files: Claude works in the real ones, through ../app/Direct.cs ----------
    protected const string Mine = "My PC";      // as Direct.cs calls it
    protected bool direct;                       // they are in the cage now
    protected readonly Dictionary<string, Row> projects = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase); protected readonly Dictionary<string, object[]> changes = new Dictionary<string, object[]>(StringComparer.OrdinalIgnoreCase);
    protected FolderPage page; Window papers, tip; readonly Dictionary<long, Action<string>> asking = new Dictionary<long, Action<string>>(); long asks; Action<string, string> placing; int heldAt = -100000; protected readonly DispatcherTimer renew = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
    protected bool AllFiles { get { return Info("files") == "on"; } }
    protected void KeepFiles() { if (AllFiles) files.Start(); else { files.Stop(); direct = false; } }
    protected Talk Keeper(string n) { return n == Mine ? files : sync; }
    protected static string Word(string s) { return s.Replace("%", "%25").Replace("\t", "%09").Replace("\n", "%0A").Replace("\r", "%0D"); }
    protected Row Project(string n) { Row p; projects.TryGetValue(n, out p); if (n != Mine) return p ?? new Row(); p = new Row(p ?? new Row()); p["project"] = Mine; p["direct"] = true; if (!direct) p["trouble"] = "away"; return p; }
    protected object[] Changes(string n) { object[] c; changes.TryGetValue(n, out c); return c; }
    protected virtual void Filed(Row d) {
        if (d.ContainsKey("files")) { object[] was = projects.ContainsKey(Mine) ? J.List(projects[Mine], "held") : null, now = J.List(d, "held"); projects[Mine] = d; Shown(Mine); if (was != null && now.Length > was.Length) KeptBack(now.Last() as Row, now.Length - was.Length - 1); }
        else if (d.ContainsKey("log")) { changes[Mine] = J.List(d, "changes"); Shown(Mine); }
        else if (d.ContainsKey("change")) Changed(Mine);
        else if (d.ContainsKey("mounted")) { direct = true; Shown(Mine); }
        else if (d.ContainsKey("where")) Placed(d);
        else if (d.ContainsKey("placed")) { var a = placing; placing = null; string at = J.Get(d, "placed") as string; if (at == null) Alert("Claude cannot work in that folder", J.Text(d, "why") + "."); if (a != null) a(at, null); }
        else if (d.ContainsKey("saved")) {
            string p = J.Text(d, "saved"); Action show = () => Alone.Explorer(new[] { p }, true); if (shown && IsActive) Tip("\u201c" + Path.GetFileName(p) + "\u201d is in your Downloads folder", "Show in Explorer", show); else Notice("Saved to your Downloads", Path.GetFileName(p), show);
        } else if (d.ContainsKey("blocked")) {      // Windows' controlled folder access. Said once, not at every start
            string told = Path.Combine(folder, "blocked-told"); if (File.Exists(told)) return; try { File.WriteAllText(told, ""); } catch (IOException) { } modal++;
            try { if (Look.Ask(this, "Windows keeps Claude from changing your files", "\u201cControlled folder access\u201d is on, which lets only programs it knows change files. To allow this one: Windows Security > Virus & threat protection > Ransomware protection > Allow an app, and choose\n" + Command.Exe + "\n\nReading works, and so does everything else.", "Open Windows Security", "Not Now") == 0) Process.Start("windowsdefender:"); } catch (System.ComponentModel.Win32Exception) { } finally { modal--; }
        } else if (d.ContainsKey("error")) Alert("That did not work", J.Text(d, "error"));
    }
    /// The page about them, in a window of its own. Claude Cage Native has it at the side.
    protected virtual void ShowMine(bool kept) {
        if (papers == null) {
            var w = new Window { Title = Mine, Owner = this, Icon = Icon, Width = 860, Height = 660, MinWidth = 640, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, UseLayoutRounding = true, FontFamily = FontFamily, FontSize = 13 }; Look.Paint(w, ForegroundProperty, "Text");
            page = new FolderPage { Act = (what, x) => Folder(Mine, what, x) }; w.Content = page; w.SourceInitialized += (s, e) => Look.Title(w); w.Closed += (s, e) => { papers = null; page = null; }; papers = w; w.Show();
        } else papers.Activate();
        Shown(Mine); files.Say("log\t" + Mine); if (kept) page.Kept();
    }
    protected virtual bool Showing(string n) { return papers != null && n == Mine; }
    protected void Shown(string n) { if (Showing(n)) page.Show(Project(n), Changes(n)); }      // what it says about N is new
    protected void Changed(string n) { if (!Showing(n)) return; renew.Tag = n; renew.Stop(); renew.Start(); }
    protected virtual void Notice(string title, string text, Action then) { }      // while you look at something else. Claude Cage Native has notifications
    void KeptBack(Row h, int more) {      // once in a while at most: a search looks into many files
        if (h == null || Environment.TickCount - heldAt < 60000 && heldAt != -100000) return; heldAt = Environment.TickCount; bool its = J.True(h, "claude"); string f = "\u201c" + J.Text(h, "file").Split('/').Last() + "\u201d" + (more > 0 ? " and " + more + " more" : ""), s = its ? "Claude\u2019s " + f + " waits for your OK" : f + (more > 0 ? " were" : " was") + " kept from Claude"; Action decide = () => ShowMine(true);
        if (IsActive) Tip(s, "Decide\u2026", decide); else Notice(s, its ? "Your PC or your editor could run what is in it without asking." : "It may hold passwords or keys. Click to decide.", () => { Front(); decide(); });
    }
    /// A line at the bottom, for a moment. A window of its own, as nothing else can be in front of the page from the cage.
    protected async void Tip(string s, string press, Action then) {
        if (tip != null) tip.Close(); var t = Look.Text(s); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 420; t.VerticalAlignment = VerticalAlignment.Center;
        var w = new Window { Title = s, Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, UseLayoutRounding = true, FontFamily = FontFamily, FontSize = 13 }; Look.Paint(w, ForegroundProperty, "Text");
        var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 7, 9, 7), Child = Look.Stack(true, 14, t, Look.Press(press, () => { w.Close(); Activate(); then(); }, "Small")) }; Look.Paint(box, Border.BackgroundProperty, "Card"); Look.Paint(box, Border.BorderBrushProperty, "Line"); w.Content = box;
        w.Loaded += (o, e) => { var all = (FrameworkElement)Content; var from = PresentationSource.FromVisual(this); if (from == null) return; var at = from.CompositionTarget.TransformFromDevice.Transform(all.PointToScreen(new Point(all.ActualWidth / 2, all.ActualHeight))); w.Left = at.X - w.ActualWidth / 2; w.Top = at.Y - w.ActualHeight - 20; };
        EventHandler moved = (o, e) => w.Close(); LocationChanged += moved; StateChanged += moved; w.Closed += (o, e) => { LocationChanged -= moved; StateChanged -= moved; if (tip == w) tip = null; }; tip = w; w.Show(); await Task.Delay(6000); if (tip == w) w.Close();
    }
    /// Where Claude has each of these; null for what it does not get to see from where it is.
    protected Task<string[]> Where(IList<string> paths) {
        var all = new TaskCompletionSource<string[]>(); var at = new string[paths.Count]; int left = paths.Count; if (!direct || left == 0) { all.SetResult(at); return all.Task; }
        for (int i = 0; i < paths.Count; i++) { int k = i; long n = ++asks; asking[n] = p => { at[k] = p; if (--left == 0) all.TrySetResult(at); }; files.Say("where\t" + n + "\t" + Word(paths[i])); }
        Task.Delay(20000).ContinueWith(t => all.TrySetResult(at)); return all.Task;
    }
    void Placed(Row d) { foreach (long n in d == null ? asking.Keys.ToArray() : new[] { J.Number(d, "where") }) { Action<string> then; if (!asking.TryGetValue(n, out then)) continue; asking.Remove(n); then(J.Get(d, "path") as string); } }
    /// A folder you chose, and then where the cage has it. One that is somewhere else on this PC is asked about.
    protected async void Give(string chosen, Action<string> then) {
        if (!direct) { Connect(chosen, then); return; } string at = (await Where(new[] { chosen }))[0]; if (at != null) { then(at); return; } string path = Disk.Real(chosen) ?? chosen;
        if (!Sure("Let Claude work in \u201c" + (Path.GetFileName(path.TrimEnd('\\')) == "" ? path : Path.GetFileName(path.TrimEnd('\\'))) + "\u201d?", path + "\n\nThis folder is not among the files Claude sees now. It then works in it like in the others: in the real files, without passwords and keys, and what it changes can be undone for 30 days. You can take it away again under My PC.", "Let Claude")) { then(null); return; }
        placing = (p, why) => then(p); files.Say("place\t" + Word(path));
    }
    protected virtual void Connect(string chosen, Action<string> then) { Alert("Your files are not there yet", "Try again in a moment. If this stays, Show Log says why."); then(null); }
    protected virtual void AddFolder() {
        string f = Pick(direct ? "Choose the folder to open in Claude Code" : "Choose the folder Claude should work in"); if (f != null) Give(f, at => { if (at != null) Terminal(at); });
    }
    protected string Pick(string title) { modal++; try { return FolderDialog.Show(this, title, null); } finally { modal--; } }
    protected void Folder(string n, string what, string x) {      // a button on the page about folder N
        if (!projects.ContainsKey(n)) return; bool mine = n == Mine; Action<string, string> say = (c, y) => Keeper(n).Say(c + "\t" + Word(n) + (y == null ? "" : "\t" + Word(y))); string file = x == null ? "" : x.Split('/').Last();
        if (what == "explorer") Alone.Explorer(new[] { J.Text(projects[n], "path") }, false);
        else if (what == "code") { if (unlocked) Terminal(mine ? "/home/me" : "/workspace/Projects/" + n); else Shield(); }
        else if (what == "place") { string f = Pick("Choose a folder Claude should work in as well"); if (f != null) Give(f, at => { if (at != null && !at.StartsWith("/workspace/")) page.Others(); }); }
        else if (what == "unplace") { if (Sure("Take \u201c" + x + "\u201d away from Claude?", "The folder and what is in it stay exactly as they are.", "Take Away")) files.Say("unplace\t" + Word(x)); }
        else if (what == "delete-yes") say("delete", "yes"); else if (what == "delete-no") say("delete", "no"); else if (what == "copy-again") say(what, null);
        else if (what == "remove") { if (Sure("Disconnect \u201c" + n + "\u201d?", "Your folder stays exactly as it is. Claude\u2019s copy is set aside in the shared folder, under Disconnected Projects.", "Disconnect")) say(what, null); }
        else if (what == "share") { if (Sure("Give Claude \u201c" + file + "\u201d?", "It was kept back because it may hold passwords or keys. Whatever is in it can end up in a conversation, and so leave your PC.", "Share")) say(what, x); }
        else if (what == "apply") { if (Sure("Use Claude\u2019s version of \u201c" + file + "\u201d?", "Your PC or your editor may run what is in this file without asking. Look at it first if you are not sure. Your version is kept for undo.", "Use It")) say(what, x); }
        else if (what == "undo-since") { if (Sure("Undo all of that?", "Every file goes back to how it was then" + (mine ? "" : ", in Claude\u2019s copy too") + ". What is there now is kept, so this can be undone as well.", "Undo")) say(what, x); }
        else say(what, x);
    }
    protected async void ToggleFiles() {
        bool on = AllFiles; if (!Sure(on ? "Take your files out of Claude\u2019s reach?" : "Let Claude work in all your files?", on ? "Claude then only sees the shared folder, and copies of folders you connect." : "Claude reads and changes your files where they are. It does not get to see what Windows and your apps keep about you, or files with passwords and keys. What it changes or deletes can be undone for 30 days.", on ? "Take Out" : "Let Claude")) return;
        if (on) { files.Stop(); direct = false; } await Command.Run(profile, null, "pc", on ? "off" : "on"); if (!await ReadInfo()) return; if (unlocked && !aside) KeepFiles(); Switched();
    }
    protected virtual void Switched() { if (!AllFiles) { projects.Remove(Mine); if (papers != null) papers.Close(); } }
    string AskFile { get { return Path.Combine(folder, "ask-where"); } }
    protected bool AskWhere { get { return File.Exists(AskFile); } }
    protected void ToggleAsk() { try { if (AskWhere) File.Delete(AskFile); else File.WriteAllText(AskFile, ""); } catch (IOException) { } }

    // ---------- the page ----------
    protected async void Open() {
        if (aside) Take(); Unload(); declined = false; tries = 0; string ours = Page, why = null; bool missing = false; WebView2 mine = null;
        try {
            var options = new CoreWebView2EnvironmentOptions("--proxy-server=http://127.0.0.1:9 --proxy-bypass-list=<-loopback>;127.0.0.1:" + Port + " --force-webrtc-ip-handling-policy=disable_non_proxied_udp --disable-background-networking --disable-component-update --disable-domain-reliability --no-pings --autoplay-policy=no-user-gesture-required");
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetFullPath(folder), (Program.Native ? "webview-native-" : "webview-") + Port), options);
            var control = environment.CreateCoreWebView2ControllerOptions(); control.IsInPrivateModeEnabled = true; if (web != null) return;
            var w = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(31, 34, 38), Visibility = Visibility.Hidden }; web = mine = w; stage.Children.Insert(0, w);
            await w.EnsureCoreWebView2Async(environment, control); if (w != web) return; var c = w.CoreWebView2; var set = c.Settings;
            set.AreBrowserAcceleratorKeysEnabled = set.AreDefaultContextMenusEnabled = set.AreDevToolsEnabled = set.AreHostObjectsAllowed = set.IsBuiltInErrorPageEnabled = set.IsGeneralAutofillEnabled = false;
            set.IsPasswordAutosaveEnabled = set.IsPinchZoomEnabled = set.IsReputationCheckingRequired = set.IsStatusBarEnabled = set.IsSwipeNavigationEnabled = set.IsZoomControlEnabled = false;
            c.BasicAuthenticationRequested += (s, e) => { if (e.Uri.StartsWith(ours) && ++tries <= 5) { e.Response.UserName = "desktop"; e.Response.Password = Info("password"); } else e.Cancel = true; };
            c.NavigationStarting += (s, e) => { if (!e.Uri.StartsWith(ours) && e.Uri != "about:blank") e.Cancel = true; };
            c.FrameNavigationStarting += (s, e) => { if (!e.Uri.StartsWith(ours) && !e.Uri.StartsWith("blob:" + ours) && e.Uri != "about:blank") e.Cancel = true; };
            c.NewWindowRequested += (s, e) => e.Handled = true; c.DownloadStarting += (s, e) => Save(e);
            c.PermissionRequested += (s, e) => Microphone(e, ours);
            c.WebMessageReceived += (s, e) => { if (e.Source.StartsWith(ours)) Said(e); };
            c.ProcessFailed += (s, e) => { if (w == web && e.ProcessFailedKind != CoreWebView2ProcessFailedKind.UtilityProcessExited && e.ProcessFailedKind != CoreWebView2ProcessFailedKind.GpuProcessExited) Dispatcher.BeginInvoke((Action)Open); };
            c.NavigationCompleted += (s, e) => {
                if (w != web) return;
                if (!e.IsSuccess) {      // it first comes back asking for the password, and goes on with it; or the page started over
                    if (e.WebErrorStatus == CoreWebView2WebErrorStatus.ValidAuthenticationCredentialsRequired && tries > 0 && tries <= 5 || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                    Tell("The window could not open", "The cage does not answer (" + e.WebErrorStatus + ")."); return;
                }
                live = true; misses = 0; TerminalInFront(); Reveal(wanted); Listen(); watch.Start();
            };
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("page.js"))) await c.AddScriptToExecuteOnDocumentCreatedAsync(r.ReadToEnd().Replace("SCALE", Info("scale") == "1" ? "1" : "2").Replace("WAYLAND", Info("wayland") == "false" ? "false" : "true").Replace("ALONE", Program.Native ? "true" : "false"));
            if (unlocked) Go(ours); else asleep = ours;
        } catch (WebView2RuntimeNotFoundException) { missing = true; } catch (Exception e) { if (mine != web) return; why = e.Message; Program.Log(e.ToString()); }      // or it was closed meanwhile
        if ((missing || why != null) && !unlocked) { Unload(); return; }      // said when it is needed
        if (missing) { modal++; if (Look.Ask(this, "Microsoft\u2019s WebView2 Runtime is missing", "The window needs it, and this PC does not have it.", "Get It from Microsoft", "Cancel") == 0) Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703"); modal--; } else if (why != null) Tell("The window could not open", why);
    }
    string asleep;      // where the page will be, while nothing has passed yet: the control is there, so that it opens at once
    void Go(string to) { asleep = null; var w = web; w.CoreWebView2.Navigate(to); Task.Delay(30000).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() => { if (w == web && !live && unlocked) Tell("The window could not open", "The cage does not answer."); }))); }
    protected void Unload() { watch.Stop(); live = false; asleep = null; misses = 0; if (web != null) { var w = web; web = null; stage.Children.Remove(w); w.Dispose(); } }

    /// From the page. A copy made in the cage, "!fullscreen", or "!drop" and "!upload" with files you chose. Only while you are looking at it.
    void Said(CoreWebView2WebMessageReceivedEventArgs e) {
        string s; try { s = e.TryGetWebMessageAsString(); } catch (ArgumentException) { return; } if (s == null || !IsActive || !shown) return;
        if (s == "!fullscreen") { Dispatcher.BeginInvoke((Action)Full); return; }
        if (s == "!drop" || s == "!upload") { var files = e.AdditionalObjects.OfType<CoreWebView2File>().Select(f => f.Path).Where(p => !string.IsNullOrEmpty(p)).ToList(); Dispatcher.BeginInvoke((Action)(() => SendFiles(files, s == "!drop"))); return; }
        int colon = s.IndexOf(':'), n; if (colon < 1 || !int.TryParse(s.Substring(0, colon), out n) || n > s.Length - colon - 1) return;
        var d = new System.Windows.Forms.DataObject(); string text = n < 0 ? null : s.Substring(colon + 1, n), png = s.Substring(colon + 1 + Math.Max(n, 0));
        if (!string.IsNullOrEmpty(text)) d.SetText(Regex.Replace(text, "\r?\n", "\r\n"), System.Windows.Forms.TextDataFormat.UnicodeText);
        try {
            if (png != "") { var m = new MemoryStream(Convert.FromBase64String(png)); d.SetData("PNG", false, m); d.SetImage(new System.Drawing.Bitmap(new MemoryStream(m.ToArray()))); }
            if (d.GetFormats().Length > 0) System.Windows.Forms.Clipboard.SetDataObject(d, true, 5, 60);
        } catch (FormatException) { } catch (ArgumentException) { } catch (ExternalException) { }       // not a picture, or another program holds the clipboard
    }
    /// Files copied in Explorer or dropped here. Those Claude can see anyway are used where they are; of others a copy goes into the shared folder, and is pasted from there.
    protected virtual async void SendFiles(List<string> files, bool paste) {
        var at = await Where(files); var there = at.Where(x => x != null).ToList(); var plain = files.Where((f, i) => at[i] == null && File.Exists(f)).ToList();
        if (plain.Count + there.Count == 0) { if (files.Count > 0) Alert("Folders cannot be pasted", direct || Program.Native ? "To let Claude work in a folder, use " + (Program.Native ? "File" : "Desktop") + " > Open Folder." : "Put the folder into the shared folder instead."); return; }
        if (plain.Count > 0) {
            var r = await Command.Run(profile, null, new[] { "sync", "put" }.Concat(paste || direct ? new string[0] : new[] { "--desktop" }).Concat(plain).ToArray());
            var put = r.Value.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("/workspace/")).ToArray(); if (put.Length < plain.Count) Alert("Not everything could be copied into the cage", string.Join("\n", r.Value.Split('\n').Where(l => !l.StartsWith("/workspace/")))); there.AddRange(put);
        }
        if (there.Count > 0 && (paste || direct)) bridge.Tell("paste", there.ToArray());
    }
    /// "Download Files" in the panel at the side.
    void Save(CoreWebView2DownloadStartingEventArgs e) {
        e.Handled = true; var hold = e.GetDeferral(); string name = Path.GetFileName(e.ResultFilePath);
        Dispatcher.BeginInvoke((Action)(() => {
            using (hold) {
                var d = new SaveFileDialog { FileName = name, InitialDirectory = Known.Downloads, Title = "Save this file from the cage", Filter = "All files|*.*", OverwritePrompt = true }; modal++; bool ok; try { ok = shown && d.ShowDialog(this) == true; } finally { modal--; }
                if (!ok || Rules.Leaks(Path.GetFileName(d.FileName))) { e.Cancel = true; return; } string to = d.FileName; e.ResultFilePath = to;
                e.DownloadOperation.StateChanged += (s, x) => { if (e.DownloadOperation.State == CoreWebView2DownloadState.Completed) using (var dir = Disk.Root(Path.GetDirectoryName(to))) if (dir != null) Disk.Foreign(dir, Path.GetFileName(to)); };       // Windows asks before it runs a program from the cage
            }
        }));
    }

    // ---------- microphone ----------
    static bool Muted() { return new[] { "", @"\NonPackaged" }.Any(x => { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone" + x)) return k != null && k.GetValue("Value") as string == "Deny"; }); }
    bool Allowed() {      // Windows' own switch comes first, and only its settings can change it
        if (!Muted()) return true; declined = true; modal++;
        try { if (Look.Ask(this, "Windows is keeping the microphone from this app", "Turn on \u201cLet desktop apps access your microphone\u201d, then choose Microphone in the menu again.", "Open Windows Settings", "Cancel") == 0) Process.Start("ms-settings:privacy-microphone"); } finally { modal--; } return false;
    }
    void Microphone(CoreWebView2PermissionRequestedEventArgs e, string ours) {
        e.Handled = true; if (e.PermissionKind != CoreWebView2PermissionKind.Microphone || !e.Uri.StartsWith(ours) || declined) { e.State = CoreWebView2PermissionState.Deny; return; }
        var hold = e.GetDeferral(); Dispatcher.BeginInvoke((Action)(() => {
            bool ok = Allowed(), before_ = Info("microphone") == "true";
            if (ok && !before_) { modal++; ok = Look.Ask(this, "Let the cage use your microphone?", "You pressed the microphone button, or a program in the cage wants to listen. The Microphone menu turns it off again.", "Allow", "Don\u2019t Allow") == 0; modal--; declined = !ok; }      // not again until the window is reopened
            e.State = ok ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny; hold.Complete(); hold.Dispose(); if (ok && !before_) SetMicrophone(true);
        }));
    }
    async void SetMicrophone(bool on) { await Command.Run(profile, null, "config", "MICROPHONE", on ? "true" : "false"); if (!await ReadInfo() || !live) return; if (!on) Open(); else if (Program.Native) Listen(); }      // reloading stops what is listening now
    async void Listen() { if (!Program.Native || Info("microphone") != "true") return; await Task.Delay(2000); Script("window.cageMicrophone?.(true)"); }

    // ---------- menus ----------
    protected MenuItem Heads(string name) { var m = new MenuItem { Header = name }; menu.Items.Add(m); return m; }
    /// `when`: which of them can be used now. Empty: always. "up": once it runs. "open": once it is unlocked. "files": and your files are in there.
    protected MenuItem Add(MenuItem m, string t, Action act, string when = "", string key = null, Func<bool> on = null) {
        var i = new MenuItem { Header = t, InputGestureText = key ?? "" }; i.Click += (s, e) => act(); m.Items.Add(i);
        m.SubmenuOpened += (s, e) => { i.IsEnabled = when == "" || info.Count > 0 && !busy && (when == "up" || unlocked) && (when != "files" || AllFiles); if (on != null) i.IsChecked = on(); }; return i;
    }
    protected static void Gap(MenuItem m) { m.Items.Add(new Separator()); }
    protected virtual void Menus() {
        var d = Heads("Desktop"); Add(d, "Claude Code in Terminal", () => Terminal(null), "open"); Add(d, "Open Folder in Claude Code\u2026", AddFolder, "files"); Gap(d);
        Add(d, "What Claude Changed on My PC\u2026", () => ShowMine(false), "files"); Add(d, "Claude Works in All My Files", ToggleFiles, "up", null, () => AllFiles); Add(d, "Show Shared Folder in Explorer", Files, "up"); Gap(d);
        Add(d, "Safety Page", Shield, "up"); Add(d, "Check Again", () => Check(true), "up"); Add(d, "Microphone", ToggleMicrophone, "up", null, () => Info("microphone") == "true"); Add(d, "Native Windows Commands", Native, "up", null, () => Info("native") == "on"); Add(d, "Use My Graphics Card", Card, "up", null, () => Info("gpu") == "on"); Gap(d);
        Add(d, "Update Claude and Chrome", () => Output("Updating Claude and Chrome", "update"), "open"); Add(d, "Restart Desktop", () => Change("Restarting\u2026", "restart"), "up"); Add(d, "Stop Desktop", () => Change("Stopping\u2026", "stop"), "up"); Add(d, "Show Log", () => Output("Log", "logs"), "up"); Gap(d);
        Add(d, "Start When I Sign In", ToggleLogin, "up", null, () => Info("login") == "on"); Gap(d); Add(d, "Close Window (Desktop Keeps Running)", Close); Add(d, "Stop Desktop and Quit", () => Change("Stopping\u2026", "stop", true), "up");
        var v = Heads("View"); Add(v, "Full Screen", Full, "", "F11"); Add(v, "Reload Window", Open, "open"); Help();
    }
    protected void Help() { var h = Heads("Help"); Add(h, "Install Update\u2026", Update); Add(h, "About " + Program.Name, () => Alert(Program.Name + " " + Assembly.GetExecutingAssembly().GetName().Version.ToString(2), "Claude in a sealed desktop. A personal version of GoldCage by jidouqie, free for noncommercial use.")); }
    protected virtual void Shield() { wanted = false; Reveal(false); if (unlocked && !aside && !home.Ready) home.Open(last); }
    protected async void Files() { var r = await Command.Run(profile, null, "files"); if (r.Key != 0) Alert("That did not work", r.Value); }
    protected void Terminal(string at) { try { if (at == null) Command.Terminal(profile, "claude"); else Command.Terminal(profile, "-d", at, "claude"); } catch (System.ComponentModel.Win32Exception e) { Alert("The terminal could not be opened", e.Message); } }
    protected void ToggleMicrophone() { if (Info("microphone") == "true") SetMicrophone(false); else { declined = false; if (Allowed()) SetMicrophone(true); } }
    protected async void ToggleLogin() { await Command.Run(profile, null, "login", Info("login") == "on" ? "off" : "on"); await ReadInfo(); }
    protected async void Change(string text, string what, bool quit = false) {
        if (busy) return; busy = true; unlocked = resting = offline = direct = false; State(); Unload(); gate.Stop(); bridge.Stop(); files.Leave(); Reveal(false); Shut(); home.Working(text);
        var r = await Command.Run(profile, null, "stop"); busy = false; if (quit) { Leaving = true; Close(); } else if (r.Key != 0) Tell("That did not work", r.Value); else if (what == "stop") home.Say("Stopped", "Your files and logins are kept.", "Start", "start"); else Start();
    }
    const string NATIVE = "For work that needs Windows itself, such as .NET or .exe files. They run in a sandbox.\n\nThey can use:  the files in your shared folder, and the internet through your proxy only.\n\n"
        + "They can see:  the Windows version, its programs, processor and time zone, and two numbers that stay the same until Windows is installed anew: the drive's volume number and your account's (SID).\n\n"
        + "They cannot:  read your other files, serial numbers, network addresses, saved passwords or clipboard, or control programs.\n\nClaude Cage first tries to break out of that sandbox, and leaves this off if anything gets through. Windows asks for your permission once, and the desktop restarts.";
    protected void Native() { if (Info("native") == "on") Output("Native Windows Commands", "native", "off"); else if (Sure("Let Claude run commands on Windows itself?", NATIVE, "Turn On")) Output("Native Windows Commands", "-y", "native", "on"); }
    const string CARD = "Your NVIDIA card then encodes the picture and draws 3D pages. That is smoother, above all at 4K, and leaves the processor to Claude.\n\nPrograms in the cage:  can read the card\u2019s ID number, which never changes, so it can tell that it is this PC.\n\nWebsites, Claude\u2019s too:  can see its model.\n\n"
        + "One more way in:  programs can reach Windows\u2019 graphics driver, and a fault in there could be a way out of the cage.\n\nThe cage restarts, and what is open in it closes. If the card does not work in there, this turns itself off again.";
    protected void Card() { if (Info("gpu") == "on") Output("Graphics Card", "gpu", "off"); else if (Sure("Let the cage use your graphics card?", CARD, "Turn On")) Output("Graphics Card", "-y", "gpu", "on"); }
    protected async void Output(string title, params string[] what) {
        var t = new TextBox { IsReadOnly = true, BorderThickness = new Thickness(0), Padding = new Thickness(12), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5 }; Look.Paint(t, BackgroundProperty, "Page"); Look.Paint(t, ForegroundProperty, "Text");
        var w = new Window { Title = title, Owner = this, Icon = Icon, Width = 860, Height = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Content = t }; w.SourceInitialized += (s, e) => Look.Title(w); w.Show(); Action<string> line = s => { t.AppendText(s + "\r\n"); t.ScrollToEnd(); };
        var r = await Command.Run(profile, line, what); line(""); line(r.Key == 0 ? "Done." : "Something needs attention; see above."); if (!busy) await ReadInfo();
    }
    /// A newer Claude Cage, from the ZIP file. Its installer runs on the PC itself, so where the file came from matters.
    void Update() {
        var o = new OpenFileDialog { Title = "Choose the ZIP file of the newer version", Filter = "ZIP files|*.zip", InitialDirectory = Known.Downloads }; modal++; bool ok = o.ShowDialog(this) == true; modal--; if (!ok) return;
        string dir = Path.Combine(Path.GetTempPath(), "claude-cage-" + Guid.NewGuid().ToString("N").Substring(0, 8)), root = null; try { ZipFile.ExtractToDirectory(o.FileName, dir); root = Directory.GetFiles(dir, "install.cmd", SearchOption.AllDirectories).Select(Path.GetDirectoryName).FirstOrDefault(d => File.Exists(Path.Combine(d, @"app\Goldcage.cs")) && Directory.Exists(Path.Combine(d, @"..\macos"))); } catch (Exception e) { Alert("The ZIP file could not be opened", e.Message); return; }
        if (root == null) { Alert("That is not a Claude Cage ZIP file"); return; }
        bool inside = Shared != null && (Path.GetFullPath(o.FileName) + "\\").StartsWith(Shared + "\\", StringComparison.OrdinalIgnoreCase) || Known.FromCage(o.FileName);
        if (inside ? Look.Ask(this, "Install this version?", "This file came out of the cage, so any program in there could have changed it, and its installer runs on your PC with full access. Install it only if you downloaded it yourself, just now, from someone you trust.", "Cancel", "Install Anyway") != 1
            : !Sure("Install this version?", "Keep your VPN connected. This app closes, and a black window shows the progress. Your files and logins stay.", "Install")) return;
        Environment.SetEnvironmentVariable("CLAUDECAGE_REOPEN", Program.Native ? "native" : "desktop");      // see CloseWindows in Goldcage.cs
        Process.Start(new ProcessStartInfo(Path.Combine(root, "install.cmd")) { UseShellExecute = true, WorkingDirectory = root }); Leaving = true; Close();
    }
    /// "Show Shared Folder" when you right-click the icon in the taskbar.
    static void Jump() {
        var j = new System.Windows.Shell.JumpList();
        foreach (string d in Directory.GetDirectories(Path.Combine(Program.Dir, "..", "profiles"))) {
            string n = Path.GetFileName(d); j.JumpItems.Add(new System.Windows.Shell.JumpTask { Title = "Show Shared Folder" + (n == "default" ? "" : " (" + n + ")"), ApplicationPath = Assembly.GetExecutingAssembly().Location, Arguments = "--files " + n, IconResourcePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") });
        }
        System.Windows.Shell.JumpList.SetJumpList(Application.Current, j); j.Apply();
    }
    protected virtual void Bars(bool on) { bar.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
    protected void Full() {
        full = !full; Bars(!full);
        if (full) { before = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized; }
        else { WindowState = WindowState.Normal; WindowStyle = WindowStyle.SingleBorderWindow; ResizeMode = ResizeMode.CanResize; WindowState = before; Look.Title(this); }
    }
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    // What is held down with a key. While the page has the keyboard WPF does not know, as that is another process. What Windows says is
    // how it is by now, and a quick finger is up again before word of the key gets here: so what came just before it counts as well.
    readonly Dictionary<ModifierKeys, long> held = new Dictionary<ModifierKeys, long>();
    static ModifierKeys Which(KeyEventArgs e) {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        return k == Key.LeftCtrl || k == Key.RightCtrl ? ModifierKeys.Control : k == Key.LeftShift || k == Key.RightShift ? ModifierKeys.Shift : k == Key.LeftAlt || k == Key.RightAlt ? ModifierKeys.Alt : ModifierKeys.None;
    }
    void Hold(object s, KeyEventArgs e) { var m = Which(e); if (m != ModifierKeys.None) { if (e.RoutedEvent == PreviewKeyDownEvent) held[m] = Environment.TickCount; else held.Remove(m); } }
    protected ModifierKeys Held { get {
        if (GetAsyncKeyState(0xA5) < 0) return ModifierKeys.None;      // AltGr types letters
        var m = Keyboard.Modifiers | (GetAsyncKeyState(0x11) < 0 ? ModifierKeys.Control : 0) | (GetAsyncKeyState(0x10) < 0 ? ModifierKeys.Shift : 0) | (GetAsyncKeyState(0x12) < 0 ? ModifierKeys.Alt : 0);
        foreach (var x in held) if (Math.Abs(Environment.TickCount - x.Value) < 700) m |= x.Key;
        return m & ~ModifierKeys.Windows;
    } }
    protected bool InPage(KeyEventArgs e) { return shown && web != null && (e.Source == web || e.OriginalSource == web || web.IsKeyboardFocusWithin); }
    protected virtual void Keys(object s, KeyEventArgs e) {      // everything else, Ctrl-W and Ctrl-T included, goes to the cage
        if (e.Key == Key.F11) { e.Handled = true; if (!e.IsRepeat) Full(); return; }
        if (e.Key != Key.V || Held != ModifierKeys.Control || !InPage(e)) return;
        try { if (!Clipboard.ContainsFileDropList()) return; e.Handled = true; if (e.IsRepeat) return; var files = Clipboard.GetFileDropList().Cast<string>().ToList(); Dispatcher.BeginInvoke((Action)(() => SendFiles(files, true))); } catch (ExternalException) { }       // another program holds the clipboard
    }
}

/// Windows' own places.
static class Known {
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, int flags, IntPtr token, out IntPtr path);
    public static string Downloads { get { IntPtr p; string s = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0 ? Marshal.PtrToStringUni(p) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); Marshal.FreeCoTaskMem(p); return s; } }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr like);
    /// Whether this is a file that was saved from the cage, see Disk.Foreign.
    public static bool FromCage(string file) {
        using (var h = CreateFile(file + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero)) { if (h.IsInvalid) return false; using (var r = new StreamReader(new FileStream(h, FileAccess.Read))) return r.ReadToEnd().Contains("claude-cage"); }
    }
}
