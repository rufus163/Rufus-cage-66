// A small helper that runs with your own rights while Claude is open, for what Windows does not do between two accounts: it opens a folder in your Explorer, and a document or
// picture in your own program, when Claude asks for that, hands over files that you drag onto Claude's window, and shows a notification when Claude wants to tell you something. It has no way to the internet for Claude, and opens nothing that is or could contain a program.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

static class Hand {
    static string Pipe(int session) { return @"\\.\pipe\Claude Guard hand " + session; } static int Here { get { using (var p = Process.GetCurrentProcess()) return p.SessionId; } }
    // ---------- behind the wall ----------
    /// `what`: "open" with the path of a folder or file, or "folder" with the path of a folder, or of a file that is to be marked in its folder. Or "notice" and "country", which the service asks for: its session is not yours, so it names yours
    public static int Ask(string what, string about, int session = -1) {
        // only the right to write into it: the usual one for writing also asks to make such pipes, which Claude may not
        for (int i = 0; i < 20; i++) { using (var h = CreateFile(Pipe(session < 0 ? Here : session), 0x100082, 0, IntPtr.Zero, 3, 0, IntPtr.Zero)) if (!h.IsInvalid) { var b = Encoding.UTF8.GetBytes(what + "\t" + about.Trim().Trim('"') + "\n"); int n; return WriteFile(h, b, b.Length, out n, IntPtr.Zero) ? 0 : 1; } Thread.Sleep(100); } return 2;
    }
    // ---------- out here, as you ----------
    /// `sid`: Claude's account, which may write into the pipe and nothing else
    public static int Run(string sid) {
        new Thread(() => { for (;;) try { Listen(sid); } catch (Exception e) { Console.WriteLine(e.Message); Thread.Sleep(1000); } }) { IsBackground = true }.Start();
        new Thread(Notes) { IsBackground = true }.Start(); Application.EnableVisualStyles(); using (var c = new Catcher()) using (var t = new Teller()) { teller = t; Application.Run(new ApplicationContext()); } return 0;
    }
    static void Listen(string sid) {
        IntPtr sd; int size; var sa = new Attributes(); Check(ConvertStringSecurityDescriptorToSecurityDescriptor("D:P(A;;0x12019b;;;" + sid + ")(A;;GA;;;OW)(A;;GA;;;SY)S:(ML;;NW;;;LW)", 1, out sd, out size)); sa.length = Marshal.SizeOf(typeof(Attributes)); sa.sd = sd;
        try { using (var p = CreateNamedPipe(Pipe(Here), 0x00000001, 0x8, 4, 4096, 4096, 0, ref sa)) {      // only towards here, and not from other PCs
            Check(!p.IsInvalid); if (!ConnectNamedPipe(p, IntPtr.Zero) && Marshal.GetLastWin32Error() != 535) return; var all = new MemoryStream(); var b = new byte[4096]; int n; while (all.Length < 70000 && ReadFile(p, b, b.Length, out n, IntPtr.Zero) && n > 0) all.Write(b, 0, n);
            var q = Encoding.UTF8.GetString(all.ToArray()).TrimEnd('\n').Split('\t'); if (q[0] == "notice" || q[0] == "country") { var t = teller; if (t != null) t.Tell(q[0] == "country"); } if (q.Length == 2 && q[0] == "open" && Harmless(q[1], File.Exists, Final)) { Note("a file is opened"); Process.Start(new ProcessStartInfo(q[1]) { UseShellExecute = true, Verb = "open" }); } else if (q.Length == 2 && (q[0] == "folder" || q[0] == "open")) { string line = Explorer(q[1], Directory.Exists, File.Exists, Final); Note(line == null ? "a folder that is not opened" : "a folder is opened"); if (line != null) Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), line) { UseShellExecute = false }).Dispose(); }
        } } finally { LocalFree(sd); }
    }
    /// What Explorer is told, or null: only folders on this PC's own drives. A folder that leads to a network would be reached past the VPN. A file is never opened, only marked
    public static string Explorer(string path, Func<string, bool> folder, Func<string, bool> file, Func<string, string> final) {
        if (path == null || path.Length > 1000 || !Regex.IsMatch(path, @"^[A-Za-z]:\\[^""<>|*?/:\x00-\x1f]*$")) return null; bool f = folder(path); if (!f && !file(path)) return null; string at = final(path); if (at == null || !Regex.IsMatch(at, @"^(\\\\\?\\)?[A-Za-z]:\\")) return null;
        return f ? (path.EndsWith("\\") ? path.Length == 3 ? path : "\"" + path.TrimEnd('\\') + "\"" : "\"" + path + "\"") : "/select,\"" + path + "\"";
    }
    /// Kinds of files that open in your own program, as they are only looked at or listened to. No web pages, no scripts, nothing with macros: those stay behind the wall
    public static readonly string[] Kinds = ".png .jpg .jpeg .gif .webp .bmp .tif .tiff .heic .txt .md .log .csv .tsv .json .pdf .docx .xlsx .pptx .odt .ods .odp .mp3 .wav .m4a .ogg .flac .mp4 .mov .webm .mkv .zip".Split(' ');
    /// Also what a link or another name leads to in the end has to be of such a kind, and on a drive of this PC
    public static bool Harmless(string path, Func<string, bool> file, Func<string, string> final) { return Explorer(path, x => false, file, final) != null && new[] { path, final(path) }.All(p => Kinds.Contains(Path.GetExtension(p.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase)); }
    static string Final(string path) { using (var h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { if (h.IsInvalid) return null; var s = new StringBuilder(2000); return GetFinalPathNameByHandle(h, s, 2000, 0) > 0 ? s.ToString() : null; } }
    /// A line for what the service writes down, without names of files
    static void Note(string what) { notes.Add(what); } static readonly System.Collections.Concurrent.BlockingCollection<string> notes = new System.Collections.Concurrent.BlockingCollection<string>();
    static void Notes() { foreach (string n in notes.GetConsumingEnumerable()) for (int i = 0; i < 5 && Talk.Say(new Dictionary<string, string> { { "do", "note" }, { "what", n } }, 1000) == null; i++) Thread.Sleep(500); }
    static void Check(bool good) { if (!good) throw new System.ComponentModel.Win32Exception(); }

    /// Whether a program is one of those behind the wall. Only the service knows. Null: it did not say
    static bool? Ours(int id) { string said = Talk.Say(new Dictionary<string, string> { { "do", "inside" }, { "what", "" + id } }, 1000); if (said == null) { Note("no answer: " + Talk.Why); return null; } return said.Contains("yes"); }

    static volatile Teller teller;
    /// Shows a notification for Claude (see Bell.cs). A click on it brings Claude to the front. With "Do not disturb" Windows only keeps it in its list, so it stays until you are back in Claude
    sealed class Teller : Control {
        readonly NotifyIcon icon = new NotifyIcon { Text = "Claude Guard" }; readonly System.Windows.Forms.Timer back = new System.Windows.Forms.Timer { Interval = 2000 }; long last = -60000; bool guard; static long Now { get { return Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency; } }
        public Teller() { CreateHandle(); try { icon.Icon = Icon.ExtractAssociatedIcon(Program.Exe); } catch (Exception) { icon.Icon = SystemIcons.Information; } icon.BalloonTipClicked += (s, e) => Clicked(); icon.MouseClick += (s, e) => Clicked(); back.Tick += (s, e) => { int id; GetWindowThreadProcessId(GetForegroundWindow(), out id); if (App(id) && Ours(id) == true) Gone(); }; }
        void Clicked() { Gone(); if (guard) Process.Start(new ProcessStartInfo(Program.Exe) { UseShellExecute = false }).Dispose(); else Front(); }
        void Gone() { icon.Visible = false; back.Stop(); }
        /// `country`: only a reminder, and a click on it opens Claude Guard
        public void Tell(bool country) { BeginInvoke(new Action(() => { if (!country && Now - last < 3000) return; last = Now; guard = country; icon.Visible = true; if (!country) back.Start(); icon.ShowBalloonTip(10000, country ? "Claude Guard" : "Claude", country ? "Your VPN is now in another country. Claude goes on, as you confirmed this address." : "Claude is done, or has a question for you.", ToolTipIcon.None); Note(country ? "a reminder" : "a notification"); })); }
        protected override void Dispose(bool on) { icon.Dispose(); back.Dispose(); base.Dispose(on); }
        /// Claude's window, or null while it has none
        static IntPtr Window() {
            IntPtr found = IntPtr.Zero; var known = new Dictionary<int, bool>(); EnumWindows((w, x) => { if (!IsWindowVisible(w) || GetWindow(w, 4) != IntPtr.Zero) return true; var s = new StringBuilder(200); if (GetWindowText(w, s, 200) == 0) return true; int id; GetWindowThreadProcessId(w, out id); bool is_; if (!known.TryGetValue(id, out is_)) known[id] = is_ = App(id) && Ours(id) == true; if (is_) found = w; return !is_; }, IntPtr.Zero); return found;
        }
        static bool App(int id) { try { using (var p = Process.GetProcessById(id)) return p.ProcessName.Equals("claude", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; } }
        /// Without a window it is only next to the clock: started once more, the app shows its window by itself
        static void Front() { IntPtr w = Window(); if (w == IntPtr.Zero) { Talk.Say(new Dictionary<string, string> { { "do", "start" } }); for (int i = 0; i < 30 && (w = Window()) == IntPtr.Zero; i++) Thread.Sleep(200); } if (w == IntPtr.Zero) return; if (IsIconic(w)) ShowWindow(w, 9); SetForegroundWindow(w); }
    }

    /// Files that you drag onto a window of Claude's: Windows does not hand them to a program of another account, but it does let you paste them. So a pane that cannot be seen
    /// lies over that window while you drag something over it, takes what you drop, and pastes it there
    sealed class Catcher : IDisposable {
        readonly Hook hook; readonly IntPtr h; readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 40 }; readonly Pane pane = new Pane(); readonly Dictionary<int, KeyValuePair<long, bool>> known = new Dictionary<int, KeyValuePair<long, bool>>(); long since, up; IntPtr over; int source;
        // Windows says when a program takes the mouse for itself, which dragging begins with. Only from then on is anything looked at, until the button is let go
        public Catcher() { hook = (a, b, c, d, e, f, g) => { if (!Down || clock.Enabled && up == 0) return; since = up = 0; GetWindowThreadProcessId(c, out source); clock.Start(); }; h = SetWinEventHook(8, 8, IntPtr.Zero, hook, 0, 0, 2); clock.Tick += (s, e) => Look(); IntPtr made = pane.Handle; }
        static bool Down { get { return (GetAsyncKeyState(1) & 0x8000) != 0 || (GetAsyncKeyState(2) & 0x8000) != 0; } }
        static long Now { get { return Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency; } }
        void Look() {
            if (!Down) { if (up == 0) up = Now; if (Now - up > 600) { Away(); clock.Stop(); seen = false; } return; } up = 0; if (since == 0) since = Now;
            IntPtr image = FindWindow("SysDragImage", null); if (image == IntPtr.Zero || !IsWindowVisible(image)) { if (over == IntPtr.Zero && Now - since > 60000) clock.Stop(); return; } // what comes from Claude's own windows is left alone. The picture itself does not tell: once it is over a window of Claude's, it is drawn by Claude
            if (source == 0) GetWindowThreadProcessId(image, out source); if (Inside(source)) return; See("something is dragged");
            Spot m; GetCursorPos(out m); if (over != IntPtr.Zero) { Box r; if (IsWindow(over) && GetWindowRect(over, out r) && m.x >= r.left && m.x < r.right && m.y >= r.top && m.y < r.bottom) return; Away(); }
            IntPtr w = GetAncestor(WindowFromPoint(m), 2); int id; if (w == IntPtr.Zero || w == pane.Handle) return; GetWindowThreadProcessId(w, out id); bool is_ = Inside(id); if (w != last) { last = w; var kind = new StringBuilder(100); GetClassName(w, kind, 100); Note("over " + kind + (is_ ? ", Claude's" : ", not Claude's")); } if (!is_) return; over = w; Box at; GetWindowRect(w, out at); pane.Over = w; SetWindowPos(pane.Handle, (IntPtr)(-1), at.left, at.top, at.right - at.left, at.bottom - at.top, 0x50);
        }
        void Away() { over = IntPtr.Zero; ShowWindow(pane.Handle, 0); }
        bool Inside(int id) { KeyValuePair<long, bool> k; if (known.TryGetValue(id, out k) && Now - k.Key < 5000) return k.Value; bool? is_ = Ours(id); if (is_ != null) known[id] = new KeyValuePair<long, bool>(Now, is_ == true); return is_ == true; }
        IntPtr last; bool seen; void See(string what) { if (!seen) Note(what); seen = true; }
        public void Dispose() { UnhookWinEvent(h); clock.Dispose(); pane.Dispose(); }
    }
    sealed class Pane : Form {
        public IntPtr Over; public Pane() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AllowDrop = true; BackColor = Color.White; Opacity = 0.01; Text = "Claude Guard"; }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000080; return c; } } protected override bool ShowWithoutActivation { get { return true; } }
        static bool Takes(IDataObject d) { return d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(DataFormats.UnicodeText); }
        protected override void OnDragEnter(DragEventArgs e) { e.Effect = Takes(e.Data) ? (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : e.AllowedEffect & DragDropEffects.Link : DragDropEffects.None; }
        protected override void OnDragOver(DragEventArgs e) { OnDragEnter(e); }
        protected override void OnDragDrop(DragEventArgs e) { var d = new DataObject(); var files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files != null) d.SetData(DataFormats.FileDrop, true, files); else { var s = e.Data.GetData(DataFormats.UnicodeText) as string; if (s == null) return; d.SetText(s); } IntPtr to = Over; Note(files != null ? "files were dropped" : "text was dropped"); ShowWindow(Handle, 0); BeginInvoke(new Action(() => Paste(to, d))); }
        /// What you had copied before is there again afterwards
        static void Paste(IntPtr to, DataObject d) {
            DataObject before = new DataObject(); bool any = false; try { var c = Clipboard.GetDataObject(); if (c != null) foreach (string f in new[] { DataFormats.FileDrop, DataFormats.UnicodeText, DataFormats.Html, DataFormats.Rtf, DataFormats.Bitmap }) if (c.GetDataPresent(f)) { object o = c.GetData(f); if (o != null) { before.SetData(f, o); any = true; } } } catch (ExternalException) { }
            try { Clipboard.SetDataObject(d, true, 10, 50); } catch (ExternalException) { Note("the clipboard is busy"); return; } int mine = GetClipboardSequenceNumber();
            // a program may only bring another one's window to the front if the last key was its own: this one means nothing
            keybd_event(0xFC, 0, 0, IntPtr.Zero); keybd_event(0xFC, 0, 2, IntPtr.Zero); SetForegroundWindow(to); for (int i = 0; i < 40 && GetForegroundWindow() != to; i++) Wait(25); if (GetForegroundWindow() == to) { Wait(60); keybd_event(0x11, 0, 0, IntPtr.Zero); keybd_event(0x56, 0, 0, IntPtr.Zero); keybd_event(0x56, 0, 2, IntPtr.Zero); keybd_event(0x11, 0, 2, IntPtr.Zero); Wait(1500); } else Note("Claude's window did not come to the front");
            if (any && GetClipboardSequenceNumber() == mine) try { Clipboard.SetDataObject(before, true, 10, 50); } catch (ExternalException) { }
        }
        static void Wait(int ms) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); } }
    }

    delegate bool Each(IntPtr w, IntPtr x); [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int how); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    delegate void Hook(IntPtr hook, int what, IntPtr w, int a, int b, int thread, int time);
    [StructLayout(LayoutKind.Sequential)] struct Spot { public int x, y; } [StructLayout(LayoutKind.Sequential)] struct Box { public int left, top, right, bottom; } [StructLayout(LayoutKind.Sequential)] struct Attributes { public int length; public IntPtr sd; public int inherit; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(int first, int last, IntPtr dll, Hook f, int process, int thread, int how); [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w); [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id); [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot p); [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Spot p); [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w, int which); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Box r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, int how); [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int how, IntPtr x); [DllImport("user32.dll")] static extern int GetClipboardSequenceNumber();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, int access, int share, IntPtr sa, int how, int flags, IntPtr t); [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, byte[] b, int size, out int n, IntPtr o); [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, byte[] b, int size, out int n, IntPtr o);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateNamedPipe(string name, int open, int mode, int most, int o, int i, int wait, ref Attributes sa); [DllImport("kernel32.dll", SetLastError = true)] static extern bool ConnectNamedPipe(SafeFileHandle p, IntPtr o); [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder s, int n, int how);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string s, int version, out IntPtr sd, out int size); [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
