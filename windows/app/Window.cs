// Claude Cage.exe: the window onto the desktop, plus menus for the goldcage command. Compiled on your PC during setup.
//
// The page shown here comes from inside the cage, so it is not trusted. It can only talk to the cage: every other
// address leads to a proxy that does not exist, WebRTC is off, and Windows' clipboard is handed over only when you press Ctrl-V.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Claude Cage")]
[assembly: AssemblyProduct("Claude Cage")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

static class Program {
    public static readonly string Dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    public static readonly int Show = RegisterWindowMessage("ClaudeCage-show");
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

    [STAThread]
    static void Main(string[] a) {
        bool start = a.Length > 0 && a[0] == "--start", files = a.Length > 0 && a[0] == "--files"; if (start || files) a = a.Skip(1).ToArray();
        string profile = a.Length > 0 && Regex.IsMatch(a[0], "^[a-z0-9-]{1,40}$") ? a[0] : "default";
        if (start) { Command.Run(profile, null, "start").Wait(); return; }       // when you sign in: no window, just the desktop
        if (files) { Command.Run(profile, null, "files").Wait(); return; }       // from the taskbar's menu, see Jump
        bool first; using (new Mutex(true, "Local\\ClaudeCage-window-" + profile, out first)) {
            if (!first) { AllowSetForegroundWindow(-1); PostMessage((IntPtr)0xffff, Show, (IntPtr)Id(profile), IntPtr.Zero); return; }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Cage(profile));
        }
    }
    public static int Id(string profile) { int h = 17; foreach (char c in profile) h = h * 31 + c & 0xffffff; return h; }
}

/// The goldcage command, without a window of its own.
static class Command {
    public static readonly string Exe = Path.Combine(Program.Dir, "goldcage.exe");
    public static async Task<KeyValuePair<int, string>> Run(string profile, Action<string> line, params string[] args) {
        var p = new Process { EnableRaisingEvents = true, StartInfo = new ProcessStartInfo(Exe, "-p " + profile + " " + string.Join(" ", args)) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 } };
        var all = new StringBuilder(); var ended = new TaskCompletionSource<bool>(); var ui = SynchronizationContext.Current;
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
}

class Cage : Form {
    readonly string profile, folder;
    readonly MenuStrip menu = new MenuStrip { RenderMode = ToolStripRenderMode.System };
    readonly Panel cover = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(31, 34, 38) };
    readonly Label message = new Label { ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter };
    readonly ProgressBar spinner = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25 };
    readonly Button button = new Button { FlatStyle = FlatStyle.System, AutoSize = true };
    readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 3000 };
    Dictionary<string, string> info = new Dictionary<string, string>();
    WebView2 web; bool live, busy, looking; int misses, asked; Action pressed;
    FormWindowState before; ToolStripMenuItem login, native;

    public Cage(string name) {
        profile = name; folder = Path.Combine(Program.Dir, "..", "profiles", profile);
        Text = profile == "default" ? "Claude Cage" : "Claude Cage: " + profile; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi; Font = SystemFonts.MessageBoxFont; BackColor = cover.BackColor; KeyPreview = true;
        MinimumSize = new Size(640, 400); StartPosition = FormStartPosition.CenterScreen;
        cover.Controls.AddRange(new Control[] { message, spinner, button }); cover.Layout += (s, e) => Arrange(); Controls.Add(cover);
        Menus(); Controls.Add(menu); MainMenuStrip = menu;
        button.Click += (s, e) => { if (pressed != null) pressed(); };
        watch.Tick += (s, e) => { if (WindowState != FormWindowState.Minimized) Look(); };
        KeyDown += Key; Shown += (s, e) => BeginInvoke((Action)(() => { try { Jump(); } catch (Exception) { } }));       // only a convenience
    }
    int Px(int n) { return n * DeviceDpi / 96; }
    void Arrange() {
        int w = Math.Min(cover.Width - Px(40), Px(640)), h = TextRenderer.MeasureText(message.Text, message.Font, new Size(w, 0), TextFormatFlags.WordBreak).Height + Px(8);
        int y = Math.Max(Px(10), (cover.Height - h - Px(60)) / 2);
        spinner.SetBounds((cover.Width - Px(200)) / 2, y, Px(200), Px(6)); message.SetBounds((cover.Width - w) / 2, y + Px(20), w, h); button.Location = new Point((cover.Width - button.Width) / 2, y + h + Px(36));
    }

    // ---------- where the window was ----------
    string Remembered { get { return Path.Combine(folder, "window"); } }
    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        var room = Screen.PrimaryScreen.WorkingArea; Size = new Size(Math.Min(Px(1440), room.Width), Math.Min(Px(900), room.Height)); CenterToScreen();
        try {
            var n = File.ReadAllText(Remembered).Split(' ').Select(int.Parse).ToArray(); var r = new Rectangle(n[0], n[1], n[2], n[3]);
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(Rectangle.Inflate(r, -80, -80)))) Bounds = r;
            if (n[4] == 1) WindowState = FormWindowState.Maximized;
        } catch (Exception) { }                                // the first time, or not readable: the middle of the screen will do
        Start();
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (FullScreen) Full();
        var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        try { File.WriteAllText(Remembered, string.Join(" ", new[] { r.X, r.Y, r.Width, r.Height, WindowState == FormWindowState.Maximized ? 1 : 0 })); } catch (IOException) { }
        Drop(); base.OnFormClosing(e);                         // no viewer, no video to encode; apps keep running
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == Program.Show && m.WParam == (IntPtr)Program.Id(profile)) { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); if (!live && !busy) Start(); }
        base.WndProc(ref m);
    }

    // ---------- opening, watching ----------
    void Tell(string text, bool working, string title = null, Action press = null) {
        live = false; if (web != null) web.Visible = false;
        message.Text = text; spinner.Visible = working; button.Visible = title != null; button.Text = title ?? ""; pressed = press; cover.Visible = true; Arrange();
    }
    async Task<bool> ReadInfo() {
        var r = await Command.Run(profile, null, "app-info");
        if (r.Key != 0) { Tell(r.Value, false, "Try Again", Start); return false; }
        info = r.Value.Split('\n').Select(l => l.Trim().Split(new[] { '=' }, 2)).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1]);
        login.Checked = info["login"] == "on"; native.Checked = info["native"] == "on"; return true;
    }
    int Port { get { return int.Parse(info["port"]); } }
    async void Start() {
        if (busy) return;
        busy = true; Drop(); Tell("Starting...", true);
        try {
            if (!await ReadInfo()) return;
            if (!await Answering()) {
                var r = await Command.Run(profile, s => { if (busy && s.Trim() != "") { message.Text = s.Trim(); Arrange(); } }, "start");
                if (r.Key != 0) { Tell(r.Value.Length > 1500 ? r.Value.Substring(r.Value.Length - 1500) : r.Value, false, "Try Again", Start); return; }
                if (!await ReadInfo()) return;                 // the port may have changed
            }
            await Open();
        } catch (WebView2RuntimeNotFoundException) {
            Tell("The window needs Microsoft's WebView2 Runtime, which this PC does not have.", false, "Get It from Microsoft", () => Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703"));
        } catch (Exception e) { Tell("The window could not be opened.\n" + e.Message, false, "Try Again", Start); } finally { busy = false; }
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
            } catch (SocketException) { return false; } catch (IOException) { return false; }
        });
    }
    async Task Open() {
        string ours = "http://127.0.0.1:" + Port + "/";
        var options = new CoreWebView2EnvironmentOptions("--proxy-server=http://127.0.0.1:9 --proxy-bypass-list=<-loopback>;127.0.0.1:" + Port +
            " --force-webrtc-ip-handling-policy=disable_non_proxied_udp --disable-background-networking --disable-component-update --disable-domain-reliability --no-pings");
        var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetFullPath(folder), "webview-" + Port), options);
        var control = environment.CreateCoreWebView2ControllerOptions(); control.IsInPrivateModeEnabled = true;
        var w = new WebView2 { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = BackColor }; web = w; Controls.Add(w); w.BringToFront();
        await w.EnsureCoreWebView2Async(environment, control);
        var c = w.CoreWebView2; var set = c.Settings; asked = 0;
        set.AreBrowserAcceleratorKeysEnabled = set.AreDefaultContextMenusEnabled = set.AreDevToolsEnabled = set.AreHostObjectsAllowed = set.IsBuiltInErrorPageEnabled = set.IsGeneralAutofillEnabled = false;
        set.IsPasswordAutosaveEnabled = set.IsPinchZoomEnabled = set.IsReputationCheckingRequired = set.IsStatusBarEnabled = set.IsSwipeNavigationEnabled = set.IsZoomControlEnabled = false;
        c.BasicAuthenticationRequested += (s, e) => { if (e.Uri.StartsWith(ours) && ++asked <= 5) { e.Response.UserName = "desktop"; e.Response.Password = info["password"]; } else e.Cancel = true; };
        c.NavigationStarting += (s, e) => { if (!e.Uri.StartsWith(ours) && e.Uri != "about:blank") e.Cancel = true; };
        c.FrameNavigationStarting += (s, e) => { if (!e.Uri.StartsWith(ours) && !e.Uri.StartsWith("blob:" + ours) && e.Uri != "about:blank") e.Cancel = true; };
        c.NewWindowRequested += (s, e) => e.Handled = true;
        c.DownloadStarting += (s, e) => e.Cancel = true;
        c.PermissionRequested += (s, e) => { e.State = e.PermissionKind == CoreWebView2PermissionKind.Microphone && e.Uri.StartsWith(ours) && info["microphone"] == "true" ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny; e.Handled = true; };
        c.WebMessageReceived += (s, e) => { if (e.Source.StartsWith(ours)) Copied(e.TryGetWebMessageAsString()); };
        c.ProcessFailed += (s, e) => { if (w == web && e.ProcessFailedKind != CoreWebView2ProcessFailedKind.UtilityProcessExited && e.ProcessFailedKind != CoreWebView2ProcessFailedKind.GpuProcessExited) BeginInvoke((Action)Start); };
        c.NavigationCompleted += (s, e) => {
            if (w != web) return;
            if (!e.IsSuccess) { Tell("The desktop does not answer (" + e.WebErrorStatus + ").", false, "Try Again", Start); return; }
            live = true; misses = 0; cover.Visible = false; w.Visible = true; w.Focus(); watch.Start();
        };
        w.KeyDown += Key;
        using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("page.js"))) await c.AddScriptToExecuteOnDocumentCreatedAsync(r.ReadToEnd().Replace("SCALE", info["scale"]));
        c.Navigate(ours);
    }
    void Drop() { watch.Stop(); live = false; misses = 0; if (web != null) { var w = web; web = null; Controls.Remove(w); w.Dispose(); } }
    async void Look() {      // every few seconds while the window can be seen
        if (busy || looking) return;
        looking = true; var now = web;
        try {
            bool up = await Answering(); if (now != web || busy) return;
            if (up) { if (misses > 1) Start(); misses = 0; return; }
            misses++;
            if (misses == 2) Tell("Waiting for the desktop to come back...", true);
            if (misses == 10) { Drop(); Tell("The desktop is not running.", false, "Start", Start); }
        } finally { looking = false; }
    }
    /// Something was copied in the cage. Only accepted while you are looking at it.
    void Copied(string s) {
        int colon = s == null ? -1 : s.IndexOf(':'), n; if (ActiveForm != this || colon < 1 || !int.TryParse(s.Substring(0, colon), out n) || n > s.Length - colon - 1) return;
        var d = new DataObject(); string text = n < 0 ? null : s.Substring(colon + 1, n), png = s.Substring(colon + 1 + Math.Max(n, 0));
        if (!string.IsNullOrEmpty(text)) d.SetText(Regex.Replace(text, "\r?\n", "\r\n"), TextDataFormat.UnicodeText);
        try {
            if (png != "") { var m = new MemoryStream(Convert.FromBase64String(png)); d.SetData("PNG", false, m); d.SetImage(new Bitmap(new MemoryStream(m.ToArray()))); }
            if (d.GetFormats().Length > 0) Clipboard.SetDataObject(d, true, 5, 60);
        } catch (FormatException) { } catch (ArgumentException) { } catch (ExternalException) { }       // not a picture, or another program holds the clipboard
    }

    // ---------- menus ----------
    void Menus() {
        Action<ToolStripMenuItem, string, Action> add = (m, t, act) => { if (t == "-") m.DropDownItems.Add(new ToolStripSeparator()); else m.DropDownItems.Add(t, null, (s, e) => act()); };
        var d = new ToolStripMenuItem("Desktop"); var v = new ToolStripMenuItem("View"); menu.Items.Add(d); menu.Items.Add(v);
        add(d, "Claude Code in Terminal", () => Process.Start(new ProcessStartInfo(Command.Exe, "-p " + profile + " claude") { UseShellExecute = true }));
        add(d, "Show My Files in Explorer", () => Run("files")); add(d, "-", null);
        add(d, "Privacy Check", () => Show("Privacy Check", "check")); add(d, "Update Claude and Chrome", () => Show("Updating Claude and Chrome", "update")); add(d, "Show Log", () => Show("Log", "logs"));
        native = new ToolStripMenuItem("Native Windows Commands", null, (s, e) => Native()); d.DropDownItems.Add(native); add(d, "-", null);
        add(d, "Restart Desktop", () => Change("Restarting...", "restart")); add(d, "Stop Desktop", () => Change("Stopping...", "stop")); add(d, "-", null);
        login = new ToolStripMenuItem("Start When I Sign In", null, async (s, e) => { await Command.Run(profile, null, "login", login.Checked ? "off" : "on"); await ReadInfo(); }); d.DropDownItems.Add(login); add(d, "-", null);
        add(d, "Close Window (Desktop Keeps Running)", Close); add(d, "Stop Desktop and Quit", () => Change("Stopping...", "stop", true));
        add(v, "Full Screen", Full); ((ToolStripMenuItem)v.DropDownItems[0]).ShortcutKeyDisplayString = "F11"; add(v, "Reload Window", Start);
        var h = new ToolStripMenuItem("Help"); menu.Items.Add(h); add(h, "About Claude Cage", About);
        d.DropDownOpening += (s, e) => { foreach (ToolStripItem i in d.DropDownItems) i.Enabled = !busy && info.Count > 0 || i.Text.StartsWith("Close"); };
    }
    async void Run(params string[] args) { var r = await Command.Run(profile, null, args); if (r.Key != 0) MessageBox.Show(this, r.Value, Text); }
    async void Change(string text, string what, bool quit = false) {
        if (busy) return;
        busy = true; Drop(); Tell(text, true); var r = await Command.Run(profile, null, what); busy = false;
        if (quit) Close(); else if (r.Key != 0) Tell(r.Value, false, "Try Again", Start); else if (what == "stop") Tell("Stopped.", false, "Start", Start); else Start();
    }
    void About() {
        MessageBox.Show(this, "Claude Cage " + Assembly.GetExecutingAssembly().GetName().Version.ToString(2) + "\n\nClaude in a sealed desktop. A personal version of GoldCage by jidouqie, free for noncommercial use.", "About Claude Cage", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
    const string NATIVE = "For work that needs Windows itself, such as .NET or .exe files. They run in a sandbox.\n\n"
        + "They can use:  the files in your shared folder, and the internet through your proxy only.\n\n"
        + "They can see:  the Windows version, its programs, processor and time zone, servers running on this PC, and two numbers that stay the same until Windows is installed anew: the drive's volume number and your account's (SID).\n\n"
        + "They cannot:  read your other files, serial numbers, network addresses, saved passwords or clipboard, or control programs.\n\n"
        + "Claude Cage first tries to break out of that sandbox, and leaves this off if anything gets through. Windows asks for your permission once, and the desktop restarts.";
    void Native() {
        if (native.Checked) { Show("Native Windows Commands", "native", "off"); return; }
        if (MessageBox.Show(this, NATIVE, "Let Claude run commands on Windows itself?", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) Show("Native Windows Commands", "-y", "native", "on");
    }
    /// "Show My Files" when you right-click the icon in the taskbar.
    static void Jump() {
        var j = new System.Windows.Shell.JumpList();
        foreach (string d in Directory.GetDirectories(Path.Combine(Program.Dir, "..", "profiles"))) {
            string n = Path.GetFileName(d); j.JumpItems.Add(new System.Windows.Shell.JumpTask { Title = "Show My Files" + (n == "default" ? "" : " (" + n + ")"), ApplicationPath = Application.ExecutablePath, Arguments = "--files " + n, IconResourcePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") });
        }
        j.Apply();
    }
    async void Show(string title, params string[] what) {
        var f = new Form { Text = title, Icon = Icon, StartPosition = FormStartPosition.CenterParent, Size = new Size(Px(820), Px(560)), Font = Font };
        var t = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 10), BackColor = SystemColors.Window };
        f.Controls.Add(t); f.Show(this); Action<string> line = s => { if (!t.IsDisposed) t.AppendText(s + "\r\n"); };
        var r = await Command.Run(profile, line, what); line(""); line(r.Key == 0 ? "Done." : "Something needs attention; see above."); if (!busy) await ReadInfo();
    }
    bool FullScreen { get { return FormBorderStyle == FormBorderStyle.None; } }
    void Full() {
        if (FullScreen) { menu.Visible = true; FormBorderStyle = FormBorderStyle.Sizable; WindowState = before; }
        else { before = WindowState; menu.Visible = false; WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; }
    }
    void Key(object s, KeyEventArgs e) { if (e.KeyData == Keys.F11) { e.Handled = true; Full(); } }       // everything else, Ctrl-W and Ctrl-T included, goes to the cage
}
