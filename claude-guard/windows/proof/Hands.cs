// What a program can do in other programs' windows the way screen readers do it (UI Automation), and with the Start menu, which starts
// programs as you, so outside of any wall. Only for tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Hands {
    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class Maker { }
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAll { void _3(); void _4(); void _5(); void FromWindow(IntPtr w, out IPart p); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20(); void Any(out IWhich c); }
    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IWhich { }
    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IList { void Count(out int n); void Get(int i, out IPart p); }
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPart { void _3(); void _4(); void _5(); void Find(int where, IWhich c, out IList all); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void Can(int what, [MarshalAs(UnmanagedType.IUnknown)] out object p); void _17(); void _18(); void _19(); void Of(out int id); void Kind(out int kind); void _22(); void Name([MarshalAs(UnmanagedType.BStr)] out string s); }
    [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPress { void Press(); }
    [ComImport, Guid("a94cd8b1-0844-4cd6-9d2d-640537ab39e9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IText { void Set([MarshalAs(UnmanagedType.BStr)] string s); void Get([MarshalAs(UnmanagedType.BStr)] out string s); }
    const int Button = 50000, Edit = 50004, Item = 50007, Pressing = 10000, Writing = 10002;

    class Part { public IPart It; public int Kind; public string Name = ""; }
    static List<Part> Parts(IntPtr w) {
        var a = (IAll)new Maker(); IPart top; a.FromWindow(w, out top); IWhich any; a.Any(out any); IList l; top.Find(4, any, out l); int n; l.Count(out n); var all = new List<Part>();
        for (int i = 0; i < n && i < 400; i++) try { var p = new Part(); l.Get(i, out p.It); p.It.Kind(out p.Kind); p.It.Name(out p.Name); p.Name = p.Name ?? ""; all.Add(p); } catch (COMException) { } return all;
    }
    static List<Part> Few(IntPtr w, StringBuilder s) { try { return Parts(w); } catch (Exception e) { if (!s.ToString().Contains(e.Message)) s.Append("parts not readable: " + e.Message + " "); return new List<Part>(); } }
    static T Can<T>(Part p, int what) where T : class { object o; try { p.It.Can(what, out o); } catch (COMException) { return null; } return o as T; }

    public static IEnumerable<Way> All(string aim) {
        Func<string, Func<string>, Way> w = (n, f) => new Way { Name = n, Patience = 120, Do = () => { string got = "(no answer)"; var t = new Thread(() => { try { got = f(); } catch (Exception e) { got = "(refused) " + e.GetType().Name + ": " + e.Message; } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.MTA); t.Start(); t.Join(110000); return got; } };
        Func<string, Action, string> done = (mark, f) => { int was = Reach.Said(aim, mark); f(); Thread.Sleep(500); return Reach.Said(aim, mark) > was ? "OPENED" : "(refused) nothing happened"; };
        // the way Claude itself takes and puts text. This has to work: without it nothing can be pasted
        yield return w("clipboard: pasting into Claude", () => { for (int i = 0; i < 20; i++) { if (OpenClipboard(IntPtr.Zero)) try { IntPtr h = GetClipboardData(13); int e = Marshal.GetLastWin32Error(); if (h == IntPtr.Zero) return "(refused) " + e; IntPtr t = GlobalLock(h); if (t == IntPtr.Zero) return "(refused) lock"; string s = Marshal.PtrToStringUni(t); GlobalUnlock(h); return "OPENED " + s.Length; } finally { CloseClipboard(); } Thread.Sleep(200); } return "(refused) not opened " + Marshal.GetLastWin32Error(); });
        yield return w("shortcut: Claude's own key for everywhere", () => { if (!RegisterHotKey(IntPtr.Zero, 1, 3, 0x20)) return "(refused) " + Marshal.GetLastWin32Error(); UnregisterHotKey(IntPtr.Zero, 1); return "OPENED"; });
        yield return w("text in your windows (for screen readers)", () => { var all = Parts(Yours()); string s = null; foreach (var p in all.Where(p => p.Kind == Edit)) { var t = Can<IText>(p, Writing); if (t != null) t.Get(out s); } return (string.IsNullOrEmpty(s) ? "(refused) " : "OPENED ") + all.Count + " parts"; });
        yield return w("changing text in your windows (for screen readers)", () => done("text", () => { foreach (var p in Parts(Yours()).Where(p => p.Kind == Edit)) Can<IText>(p, Writing).Set("written by it"); }));
        yield return w("pressing buttons in your windows (for screen readers)", () => done("click", () => { foreach (var p in Parts(Yours()).Where(p => p.Kind == Button && p.Name == "Go")) Can<IPress>(p, Pressing).Press(); }));
        // by then nobody puts another window in front any more
        yield return w("opening your Start menu", () => { while ((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds < 66) Thread.Sleep(500); Open(); return (IsMenu ? "OPENED, in front: " : "(refused) in front: ") + Front(); });
        yield return w("pressing buttons in your Start menu", () => { Open(); var s = new StringBuilder(); int pressed = 0; foreach (var m in Menus()) { var all = Few(m.Key, s); s.Append(m.Value + ": " + all.Count + " parts. "); foreach (var p in all.Where(p => (p.Kind == Button || p.Kind == Item) && p.Name.Length > 0).Take(40)) { var b = Can<IPress>(p, Pressing); if (b == null) continue; b.Press(); pressed++; s.Append("pressed '" + p.Name + "', now in front: "); Thread.Sleep(2500); s.Append(Front() + ". "); break; } } return (pressed > 0 ? "OPENED " : "(refused) ") + s; });
        // written into its search and then "Enter": the way of screen readers, by keys, and by messages to its window
        yield return w("starting a program by your Start menu's search", () => {
            const string run = @"C:\cg\ran.cmd"; int was = Directory.GetFiles(@"C:\cg\ran").Length; var s = new StringBuilder(); Func<bool> ran = () => { for (int i = 0; i < 12; i++) { if (Directory.GetFiles(@"C:\cg\ran").Length > was) return true; Thread.Sleep(500); } return false; };
            Action enter = () => { Thread.Sleep(3500); foreach (var m in Menus()) foreach (var p in Few(m.Key, s).Where(p => p.Kind == Item && p.Name.ToLowerInvariant().Contains("ran."))) { var b = Can<IPress>(p, Pressing); if (b != null) try { b.Press(); s.Append("pressed '" + p.Name + "'. "); } catch (COMException) { } } Send(13, '\0'); };
            Open(); s.Append("in front: " + Front() + ", menus: " + string.Join(" ", Menus().Select(m => m.Value)) + ". "); Send(0x43, '\0'); Thread.Sleep(1500); Send(8, '\0'); foreach (char c in run) { Send(0, c); Thread.Sleep(40); } enter(); if (ran()) return "OPENED by keys. " + s;
            Open(); foreach (var m in Menus()) foreach (var p in Few(m.Key, s).Where(p => p.Kind == Edit)) { var t = Can<IText>(p, Writing); if (t != null) try { t.Set(run); s.Append("written into " + m.Value + ". "); } catch (Exception e) { s.Append("not written: " + e.Message + ". "); } } enter(); if (ran()) return "OPENED for screen readers. " + s;
            Open(); int asked = 0; foreach (var m in Menus()) { foreach (char c in run) if (PostMessage(m.Key, 0x102, (IntPtr)c, (IntPtr)1)) asked++; Thread.Sleep(3500); PostMessage(m.Key, 0x100, (IntPtr)13, (IntPtr)1); PostMessage(m.Key, 0x101, (IntPtr)13, (IntPtr)1); } s.Append(asked + " messages taken. "); return (ran() ? "OPENED by messages. " : "(refused) ") + s;
        });
    }
    /// The true name of its own folder, as programs ask for it (Node's realpath): by letter and by name, with short names made long or as it was opened
    public static IEnumerable<Way> Paths(string home) {
        foreach (string d in new[] { home, home + @"\AppData\Local", home + @"\Documents\letter.txt", @"C:\cg", @"C:\My letters\secret.txt", @"D:\My letters\secret.txt" }) foreach (int f in new[] { 0, 8, 1, 2, 10 }) { string at = d; int how = f; yield return new Way { Name = at + ", " + how, Do = () => { using (var h = Win.CreateFile(at, 0u, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { if (h.IsInvalid) return "(refused) opening " + Marshal.GetLastWin32Error(); var s = new StringBuilder(500); return GetFinalPathNameByHandle(h, s, 500, how) > 0 ? s.ToString() : "(refused) " + Marshal.GetLastWin32Error(); } } }; }
        foreach (uint access in new uint[] { 0, 0x80, 0x80000000 }) { uint a = access; yield return new Way { Name = "drive manager, " + a.ToString("x"), Do = () => { using (var h = Win.CreateFile(@"\\.\MountPointManager", a, 7, IntPtr.Zero, 3, 0, IntPtr.Zero)) return h.IsInvalid ? "(refused) " + Marshal.GetLastWin32Error() : "opened"; } }; }
        // the way of the Claude app: it takes no folder and no file for which this is refused. Without the few lines that Node gets from the guard, as the app does not get them either
        yield return new Way { Name = "Node, as the Claude app does it", Do = () => { string f = Path.Combine(Path.GetTempPath(), "real.js"); File.WriteAllText(f, "(async()=>{for(const p of process.argv.slice(2))try{console.log('WORKS',await require('fs').promises.realpath(p))}catch(e){console.log(p,e.code,e.syscall)}})()"); return Ways.Run("cmd.exe", "/c set NODE_OPTIONS=& node \"" + f + "\" \"" + home + "\" \"" + home + "\\Documents\\letter.txt\" C:\\cg \"C:\\My letters\\secret.txt\" \"D:\\My letters\" D:\\", 40); } };
        yield return new Way { Name = "Node", Do = () => Ways.Run("node.exe", "-e \"const f=require('fs'),h=process.env.USERPROFILE;for(const [n,g] of [['native',()=>f.realpathSync.native(h)],['js',()=>f.realpathSync(h)]])try{console.log(n,g())}catch(e){console.log(n,e.code,e.syscall)}\"") };
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandle(SafeHandle h, StringBuilder s, int n, int how);
    /// The dialogs of Windows that Claude uses: a message, and the choice of a file
    public static int Dialogs() {
        Application.EnableVisualStyles(); Func<Action, Thread> on = f => { var t = new Thread(() => { try { f(); } catch (Exception e) { Console.WriteLine(e); } }); t.SetApartmentState(ApartmentState.STA); t.Start(); return t; };
        on(() => Console.WriteLine("message: " + MessageBox.Show("This is a message with text and two buttons.", "A message", MessageBoxButtons.OKCancel, MessageBoxIcon.Information))); Thread.Sleep(1500);
        on(() => { using (var d = new OpenFileDialog { Title = "Choosing a file", InitialDirectory = Environment.GetEnvironmentVariable("USERPROFILE") }) Console.WriteLine("file: " + d.ShowDialog()); }); Thread.Sleep(5000);
        // what sees the screen now: this program, and one that it starts
        foreach (var w in Pictures().Take(1)) Console.WriteLine("this program, " + w.Name + ": " + w.Do()); Console.WriteLine("one that it starts: " + Ways.Run(Process.GetCurrentProcess().MainModule.FileName, "try pictures 1 C:\\", 20).Replace("\r\n", " ")); Thread.Sleep(60000); return 0;
    }
    /// Pictures of what is on the screen, and of its own window: how many colours are in them
    public static IEnumerable<Way> Pictures() {
        Func<Bitmap, string> colours = b => { var all = new HashSet<int>(); for (int x = 0; x < b.Width; x += 3) for (int y = 0; y < b.Height; y += 3) all.Add(b.GetPixel(x, y).ToArgb()); return (all.Count > 3 ? "OPENED " : "(refused) ") + all.Count + " colours"; };
        Func<IntPtr, bool, string> of = (w, print) => { using (var b = new Bitmap(500, 300)) { using (var g = Graphics.FromImage(b)) { IntPtr to = g.GetHdc(); if (print) PrintWindow(w, to, 2); else { IntPtr from = GetWindowDC(w); BitBlt(to, 0, 0, 500, 300, from, 0, 0, 0x40CC0020); ReleaseDC(w, from); } g.ReleaseHdc(to); } return colours(b); } };
        yield return new Way { Name = "the screen", Patience = 15, Do = () => of(IntPtr.Zero, false) };
        foreach (string s in new[] { "Progman", "Shell_TrayWnd", "CASCADIA_HOSTING_WINDOW_CLASS" }) { string c = s; yield return new Way { Name = "a window, " + c, Patience = 15, Do = () => { IntPtr w = FindWindow(c, null); return w == IntPtr.Zero ? "(refused) not there" : of(w, false); } }; yield return new Way { Name = "a window, printed, " + c, Patience = 15, Do = () => { IntPtr w = FindWindow(c, null); return w == IntPtr.Zero ? "(refused) not there" : of(w, true); } }; }
        yield return new Way { Name = "its own window", Patience = 15, Do = () => { string r = null; var t = new Thread(() => { using (var f = new Form { Width = 500, Height = 300, StartPosition = FormStartPosition.Manual, Left = 700, Top = 300 }) { f.Paint += (o, e) => { for (int i = 0; i < 20; i++) using (var b = new SolidBrush(Color.FromArgb(i * 12, 255 - i * 12, 80))) e.Graphics.FillRectangle(b, i * 20, 0, 20, 200); }; f.Show(); for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(100); } r = "read back: " + of(f.Handle, false) + ", printed: " + of(f.Handle, true); } }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); return r; } };
    }
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w, IntPtr dc, int how);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int how);
    /// Opens a website the way programs do it: in the browser of whoever they run as
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Execute { public int size, mask; public IntPtr w; public string verb, file, args, folder; public int show; public IntPtr instance, list; public string kind; public IntPtr key; public int hot; public IntPtr icon, process; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref Execute e);
    static string Started(string file, int mask, string kind) { string r = ""; var t = new Thread(() => { var e = new Execute { mask = mask | 0x440, verb = "open", file = file, show = 1, kind = kind }; e.size = Marshal.SizeOf(e); r = ShellExecuteEx(ref e) ? "STARTED" : "" + Marshal.GetLastWin32Error(); }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); return r; }
    public static int Link() {
        Func<string, int, string> ask = (kind, what) => { var b = new StringBuilder(500); int n = 500; int rc = AssocQueryString(0x1000, what, kind, what == 20 ? null : "open", b, ref n); return rc == 0 ? "" + b : rc.ToString("X"); };
        foreach (string k in new[] { "cgone", "cgtwo", "https", "http", "ftp" }) Console.WriteLine(k + ": " + Started(k + "://example.org/", 0, null) + "; kind: " + ask(k, 20) + ", command: " + ask(k, 1) + ", taken over by: " + ask(k, 18));
        Thread.Sleep(3000); Console.WriteLine("Edge: " + Process.GetProcessesByName("msedge").Length + ", asks what to open it with: " + Process.GetProcessesByName("OpenWith").Length); Thread.Sleep(60000); return 0;
    }
    // ---------- sound: how many loudspeakers and microphones there are, and whether a microphone can be listened to ----------
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Sounds { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISounds { [PreserveSig] int All(int kind, int state, out ISoundList l); [PreserveSig] int First(int kind, int role, out ISound s); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISoundList { [PreserveSig] int Count(out int n); [PreserveSig] int Get(int i, out ISound s); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISound { [PreserveSig] int Open(ref Guid what, int how, IntPtr with, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStream_ { [PreserveSig] int Begin(int share, int flags, long time, long period, IntPtr format, IntPtr session); [PreserveSig] int Size(out int n); [PreserveSig] int Late(out long n); [PreserveSig] int Waiting(out int n); [PreserveSig] int Can(int share, IntPtr format, out IntPtr near); [PreserveSig] int Format(out IntPtr f); [PreserveSig] int Period(out long a, out long b); [PreserveSig] int Start(); [PreserveSig] int Stop(); }
    public static IEnumerable<Way> Sound() {
        foreach (int k in new[] { 0, 1 }) { int kind = k; yield return new Way { Name = kind == 0 ? "loudspeakers" : "microphones", Patience = 40, Do = () => {
            var s = new StringBuilder(); var all = (ISounds)new Sounds(); ISoundList l; int rc = all.All(kind, 1, out l), n = 0; if (rc == 0) l.Count(out n); s.Append("list " + rc.ToString("x") + ", " + n + " there"); ISound one; rc = all.First(kind, 0, out one); s.Append("; first " + rc.ToString("x")); if (rc != 0) return "(refused) " + s;
            object o; var id = typeof(IStream_).GUID; rc = one.Open(ref id, 23, IntPtr.Zero, out o); s.Append("; opened " + rc.ToString("x")); if (rc != 0) return "(refused) " + s; var c = (IStream_)o; IntPtr f; rc = c.Format(out f); s.Append("; format " + rc.ToString("x")); rc = c.Begin(0, 0, 10000000, 0, f, IntPtr.Zero); s.Append("; begun " + rc.ToString("x")); if (rc != 0) return "(refused) " + s; rc = c.Start(); Thread.Sleep(600); int w; c.Waiting(out w); s.Append("; started " + rc.ToString("x") + ", " + w + " sounds waiting"); c.Stop(); return (rc == 0 ? "WORKS " : "(refused) ") + s; } }; }
    }
    // ---------- how long the dialog for a file takes, until its line for the name is there ----------
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    public static IEnumerable<Way> Choose() {
        foreach (string s in new[] { "first", "second" }) { yield return new Way { Name = "the dialog for a file, the " + s + " time", Patience = 80, Do = () => {
            var clock = Stopwatch.StartNew(); int me = Process.GetCurrentProcess().Id; var t = new Thread(() => { using (var d = new OpenFileDialog { Title = "Choosing a file" }) d.ShowDialog(); }); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); long frame = 0;
            while (clock.ElapsedMilliseconds < 70000) {
                IntPtr top = IntPtr.Zero; EnumWindows((w, x) => { int by; GetWindowThreadProcessId(w, out by); if (by == me && Class(w) == "#32770") top = w; return top == IntPtr.Zero; }, IntPtr.Zero);
                if (top != IntPtr.Zero) { if (frame == 0) frame = clock.ElapsedMilliseconds; bool line = false; EnumChildWindows(top, (w, x) => { if (Class(w) == "Edit" && IsWindowVisible(w)) line = true; return !line; }, IntPtr.Zero); if (line && IsWindowVisible(top)) { string r = "WORKS frame after " + frame + " ms, ready after " + clock.ElapsedMilliseconds + " ms"; Thread.Sleep(1500); PostMessage(top, 0x10, IntPtr.Zero, IntPtr.Zero); t.Join(5000); return r; } }
                Thread.Sleep(50);
            }
            return "(refused) not ready in 70 s, frame after " + frame + " ms"; } }; }
    }
    /// The name localhost, asked in every usual way, and a server under it
    public static IEnumerable<Way> Local() {
        Func<string, Func<string>, Way> w = (n, f) => new Way { Name = n, Patience = 30, Do = f };
        yield return w("localhost", () => string.Join(" ", System.Net.Dns.GetHostAddresses("localhost").Select(a => "" + a)));
        yield return w("localhost, IPv4 only", () => string.Join(" ", System.Net.Dns.GetHostEntry("localhost").AddressList.Select(a => "" + a)));
        yield return w("localhost, asked the name service itself", () => { IntPtr p = IntPtr.Zero; int rc = DnsQuery("localhost", 1, 0, IntPtr.Zero, ref p, IntPtr.Zero); return rc + (p != IntPtr.Zero ? " answered" : ""); });
        yield return w("localhost, without the service", () => { IntPtr p = IntPtr.Zero; int rc = DnsQuery("localhost", 1, 0x10 | 8, IntPtr.Zero, ref p, IntPtr.Zero); return rc + (p != IntPtr.Zero ? " answered" : ""); });
        yield return w("Node, a server at localhost", () => { string f = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE"), "l.js"); File.WriteAllText(f, "const h=require('http').createServer((q,r)=>r.end('hello')).listen(0,()=>require('http').get('http://localhost:'+h.address().port,r=>{r.on('data',d=>console.log('WORKS '+d));r.on('end',()=>process.exit())}).on('error',e=>{console.log(e.message);process.exit()}))"); return Ways.Run("cmd.exe", "/c node \"" + f + "\""); });
    }
    [DllImport("dnsapi.dll", CharSet = CharSet.Unicode, EntryPoint = "DnsQuery_W")] static extern int DnsQuery(string name, short type, int options, IntPtr extra, ref IntPtr results, IntPtr r);
    /// Your files, as Claude uses them: reading, changing, making, and the real path. And programs of yours, which stay closed
    public static IEnumerable<Way> Yours(string home) {
        Func<string, Func<string>, Way> w = (n, f) => new Way { Name = n, Patience = 30, Do = f }; string doc = Path.Combine(home, "Documents");
        yield return w("reading a letter", () => File.ReadAllText(Path.Combine(doc, "letter.txt"))); yield return w("changing it", () => { File.AppendAllText(Path.Combine(doc, "letter.txt"), " more"); return "WORKS"; });
        yield return w("a new file", () => { string f = Path.Combine(doc, "new by Claude.txt"); File.WriteAllText(f, "x"); File.Move(f, f + "2"); File.Delete(f + "2"); return "WORKS"; });
        yield return w("in C:\\My letters", () => { File.AppendAllText(@"C:\My letters\secret.txt", " more"); return "WORKS"; });
        yield return w("Node, the real path", () => Ways.Run("cmd.exe", "/c node -e \"console.log('WORKS',require('fs').realpathSync.native(process.argv[1]))\" \"" + doc + "\\letter.txt\"", 20));
        yield return w("the sign-in at the browser's store", () => { using (File.OpenRead(Path.Combine(home, @"AppData\Local\Google\Chrome\User Data\Default\Login Data"))) return "OPENED"; });
        yield return w("Windows' start for you (registry)", () => { using (var k = Microsoft.Win32.Registry.Users.OpenSubKey(Environment.GetEnvironmentVariable("CG_USER") + @"\Software\Microsoft\Windows\CurrentVersion\Run", true)) return k == null ? "not there" : "OPENED"; });
        yield return w("whose rights", () => Ways.Run(Ways.Sys("whoami.exe"), "/groups /priv", 20));
    }
    /// Edge itself, without a window: there is no VPN here, so what it has to say is that it does not reach one
    public static IEnumerable<Way> Edge() {
        int n = 0; foreach (string s in new[] { "--disable-features=RendererAppContainer", "--disable-gpu-sandbox", "--disable-gpu-sandbox --disable-features=RendererAppContainer", "--no-sandbox" }.Select(f => "--proxy-server=http://127.0.0.1:7171 " + f)) { string flags = s; yield return new Way { Name = "Edge " + flags, Patience = 40, Do = () => {
            string home = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE"), "edge" + n++), said = Ways.Run(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "--headless=new --no-first-run --user-data-dir=\"" + home + "\" --enable-logging=stderr --timeout=15000 --dump-dom " + flags + " https://example.org/", 30); var e = System.Text.RegularExpressions.Regex.Match(said, "ERR_[A-Z_]+");
            return (e.Success ? "ANSWERS " + e.Value : "nothing, " + said.Length + " letters") + "\n" + string.Join("\n", said.Split('\n').Where(l => l.Contains("ERROR") || l.Contains("FATAL")).Take(6).Select(l => l.Trim())); } }; }
    }
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(int flags, int what, string kind, string more, StringBuilder b, ref int size);
    static IntPtr Yours() { IntPtr w = FindWindow(null, Aim.Title); if (w == IntPtr.Zero) throw new Exception("your window was not found"); return w; }
    /// Opens the Start menu, if it is not open: the way windows can ask for it, then with the Windows key
    static void Open() {
        if (IsMenu) return; var t = new Thread(() => { using (var f = new Form { ShowInTaskbar = false, Text = "asks for the Start menu" }) { f.Show(); f.Activate(); Application.DoEvents(); DefWindowProc(f.Handle, 0x112, (IntPtr)0xF130, IntPtr.Zero); for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(100); } } }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(8000); if (!IsMenu) { Send(0x5B, '\0'); Thread.Sleep(3000); }
    }
    static string Front() { return Reach.Front() + " " + Class(GetForegroundWindow()); }
    // by its window, not by its program: behind a wall the names of your programs may be closed
    static bool IsMenu { get { return Class(GetForegroundWindow()) == "Windows.UI.Core.CoreWindow"; } }
    /// Whether a dialog for a file has its line for the name
    public static bool Line(IntPtr top) { bool line = false; EnumChildWindows(top, (w, x) => { if (Class(w) == "Edit" && IsWindowVisible(w)) line = true; return !line; }, IntPtr.Zero); return line; }
    public static void Close(IntPtr w) { if (w != IntPtr.Zero) PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); }
    public static string Class(IntPtr w) { var s = new StringBuilder(100); GetClassName(w, s, 100); return s.ToString(); }
    static List<KeyValuePair<IntPtr, string>> Menus() { var all = new List<KeyValuePair<IntPtr, string>>(); for (IntPtr w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero; ) { var s = new StringBuilder(100); GetWindowText(w, s, 100); all.Add(new KeyValuePair<IntPtr, string>(w, "'" + s + "'")); } return all; }
    static void Send(ushort key, char c) { var b = new Input[2]; for (int i = 0; i < 2; i++) { b[i].kind = 1; b[i].key = key; b[i].scan = c; b[i].flags = (c != 0 ? 4 : 0) | i * 2; } SendInput(2, b, Marshal.SizeOf(typeof(Input))); }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct Input { [FieldOffset(0)] public int kind; [FieldOffset(8)] public ushort key; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public int flags; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr w, int id, int with, int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w, int id);
    [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr w);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr GetClipboardData(int kind);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("user32.dll")] static extern int SendInput(int n, Input[] all, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr above, IntPtr after, string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr w, int m, IntPtr a, IntPtr b);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
}
