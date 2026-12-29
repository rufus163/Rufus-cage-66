// Links to websites. Windows opens them only for whoever is signed in to the PC, not for another account, whatever is set there. Claude
// then says that a link could not be opened, with the link in the message. This little program runs behind the same wall as Claude, has no more rights
// than Claude, gets that message before it is seen, has the link opened in your browser (see Browse.cs), and closes the message.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

static class Links {
    /// A browser that is there for every account of this PC. Edge first: Claude Guard sets it up for in there (see Wall.Settings)
    public static string Browser() { return new[] { "msedge.exe", "chrome.exe", "brave.exe", "firefox.exe" }.Select(b => Pc.Words(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + b, "")).Where(b => b != null).Select(b => b.Trim('"')).FirstOrDefault(File.Exists); }
    /// Until no Claude is left. Windows tells when a message is about to be shown, so it is dealt with before you see it. Every now and then a look by itself, for one that was missed
    public static int Run() {
        try { GC.KeepAlive(AutomationElement.RootElement.Current.Name); } catch (Exception) { }      // the first time takes a while
        var seen = new HashSet<IntPtr>(); long looked = 0; int without = 0;
        using (var clock = new System.Windows.Forms.Timer { Interval = 300 }) {
            // once Windows was seen to tell in time, the looks by itself may be seldom
            Hook f = (h, what, w, a, b, thread, time) => { try { if (seen.Add(w) && One(w) && what == 0x10) clock.Interval = 2000; } catch (Exception e) { Console.WriteLine("a message: " + e.Message); } }; SetWinEventHook(0x10, 0x10, IntPtr.Zero, f, 0, 0, 2);
            clock.Tick += (s, e) => {
                if (Stopwatch.GetTimestamp() - looked > 15 * Stopwatch.Frequency) { looked = Stopwatch.GetTimestamp(); without = Ours().Count == 0 ? without + 1 : 0; if (without >= 4) { System.Windows.Forms.Application.ExitThread(); return; } }
                var all = new List<IntPtr>(); for (IntPtr w = IntPtr.Zero; all.Count < 500 && (w = FindWindowEx(IntPtr.Zero, w, "#32770", null)) != IntPtr.Zero; ) if (IsWindowVisible(w)) all.Add(w); seen.IntersectWith(all); foreach (IntPtr w in all) f(IntPtr.Zero, 0, w, 0, 0, 0, 0);
            }; clock.Start(); System.Windows.Forms.Application.Run(); GC.KeepAlive(f);
        } return 0;
    }
    static HashSet<int> Ours() { var all = new HashSet<int>(); foreach (var p in Process.GetProcessesByName("claude")) using (p) all.Add(p.Id); return all; }
    /// A message that says that a link could not be opened belongs to no other window. Claude's own questions do, and so do its dialogs for files: those are not touched, as reading them would hold them up
    static bool One(IntPtr w) {
        if (GetWindow(w, 4) != IntPtr.Zero || FindWindowEx(w, IntPtr.Zero, "DUIViewWndClassName", null) != IntPtr.Zero) return false; int id; GetWindowThreadProcessId(w, out id); if (!Ours().Contains(id)) return false;
        int style = GetWindowLong(w, -20); SetWindowLong(w, -20, style | 0x80000); SetLayeredWindowAttributes(w, 0, 0, 2); string link = null; try {
            for (int i = 0; i < 6 && link == null; i++) { Thread.Sleep(50); link = LinkIn.One(AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(e => e.Current.Name)); }
            if (link != null && Open(link)) { PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); Console.WriteLine("a link opened"); } else link = null;
        } finally { if (link == null) { SetLayeredWindowAttributes(w, 0, 255, 2); SetWindowLong(w, -20, style); } } return link != null;
    }
    /// In your own browser (see Browse.cs), or, without the helper that can start it, in one behind the same wall. Programs in the terminal ask for this too, as they are told that Claude Guard is the browser (see Wall.Settings)
    public static bool Open(string link) { if (Hand.Ask("link", link) == 0) return true; string browser = Browser(); if (browser == null) return false; Process.Start(new ProcessStartInfo(browser, Words(browser, link)) { UseShellExecute = false }).Dispose(); return true; }
    /// What a browser behind the wall is started with
    public static string Words(string browser, string link) { return (Path.GetFileName(browser).ToLowerInvariant() == "firefox.exe" ? "" : "--no-first-run " + Wall.Flags + " ") + "\"" + link + "\""; }
    /// For ssh, which knows nothing of the way through the VPN: what it says goes to that server over the passage, and the answers come back (see Copies.Ssh)
    public static int Through(string host, string port) {
        try { using (var c = new System.Net.Sockets.TcpClient("127.0.0.1", Wall.Door)) {
            var net = c.GetStream(); c.NoDelay = true; var ask = Encoding.ASCII.GetBytes("CONNECT " + (host.Contains(":") ? "[" + host + "]" : host) + ":" + port + " HTTP/1.1\r\nHost: " + host + ":" + port + "\r\n\r\n"); net.Write(ask, 0, ask.Length);
            var head = new StringBuilder(); while (!head.ToString().EndsWith("\r\n\r\n")) { int b = net.ReadByte(); if (b < 0 || head.Length > 9000) break; head.Append((char)b); }
            if (!Regex.IsMatch(head.ToString(), @"^HTTP/1\.\d 200")) { using (var e = Console.OpenStandardError()) { var why = Encoding.UTF8.GetBytes("Claude Guard: no way to " + host + " through your VPN (" + head.ToString().Split('\r')[0] + ")\n"); e.Write(why, 0, why.Length); } return 1; }
            IntPtr i = GetStdHandle(-10), o = GetStdHandle(-11); new Thread(() => { var up = new byte[65536]; try { for (int n; (n = Pipe(i, up, up.Length, false)) > 0; ) net.Write(up, 0, n); c.Client.Shutdown(System.Net.Sockets.SocketShutdown.Send); } catch (Exception) { } }) { IsBackground = true }.Start();
            var down = new byte[65536]; for (int n; (n = net.Read(down, 0, down.Length)) > 0; ) for (int at = 0, m; at < n; at += m) { var rest = new byte[n - at]; Array.Copy(down, at, rest, 0, rest.Length); if ((m = Pipe(o, rest, rest.Length, true)) <= 0) return 0; }
        } return 0; } catch (IOException) { return 1; } catch (System.Net.Sockets.SocketException) { return 1; }
    }
    /// Reads or writes once. Windows' own ssh gives pipes that only work this way (overlapped), Git's ssh gives ordinary ones, for which it is right too. 0: the other end is gone
    static int Pipe(IntPtr h, byte[] room, int size, bool write) {
        using (var done = new ManualResetEvent(false)) { var pin = GCHandle.Alloc(room, GCHandleType.Pinned); IntPtr how = Marshal.AllocHGlobal(32); try {
            for (int k = 0; k < 32; k += 8) Marshal.WriteInt64(how, k, 0); Marshal.WriteIntPtr(how, 24, done.SafeWaitHandle.DangerousGetHandle()); int n;
            if (!(write ? WriteFile(h, pin.AddrOfPinnedObject(), size, IntPtr.Zero, how) : ReadFile(h, pin.AddrOfPinnedObject(), size, IntPtr.Zero, how)) && Marshal.GetLastWin32Error() != 997) return 0; return GetOverlappedResult(h, how, out n, true) ? n : 0;
        } finally { Marshal.FreeHGlobal(how); pin.Free(); } }
    }
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(IntPtr h, IntPtr room, int size, IntPtr n, IntPtr how);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(IntPtr h, IntPtr room, int size, IntPtr n, IntPtr how);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(IntPtr h, IntPtr how, out int n, bool wait);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr above, IntPtr after, string kind, string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);
    delegate void Hook(IntPtr hook, int what, IntPtr w, int a, int b, int thread, int time); [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(int first, int last, IntPtr dll, Hook f, int process, int thread, int how);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int how); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int which); [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr w, int which, int to); [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr w, int color, byte seen, int how);
}

static class LinkIn {
    /// The one link that a message is about, or null: a line of its own, and nothing but a link to a website
    public static string One(IEnumerable<string> lines) {
        var all = lines.Where(l => l != null).SelectMany(l => l.Split('\r', '\n')).Select(l => l.Trim()).Where(l => Regex.IsMatch(l, @"^https?://[^\s""<>]+$", RegexOptions.IgnoreCase)).Distinct().ToList(); Uri u;
        return all.Count == 1 && Uri.TryCreate(all[0], UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") && u.Host != "" ? u.AbsoluteUri : null;
    }
}
