// Writes down every window that opens on the screen, with the words in it: popups.exe FOLDER, until FOLDER\stop is there. One line each in FOLDER\log.txt:
// time, account, program, its command line, size, title, words. And a picture of each window of ClaudeGuard, as a person sees it. Part of popups.ps1
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Management; using System.Runtime.InteropServices; using System.Security.Principal; using System.Text; using System.Threading;
static class Popups {
    delegate bool Each(IntPtr w, IntPtr x); [StructLayout(LayoutKind.Sequential)] struct Box { public int l, t, r, b; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Box b);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, int how);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, StringBuilder b, int how, int ms, out IntPtr n);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p, int access, out IntPtr t);
    static string Words(IntPtr w) { var s = new StringBuilder(2000); IntPtr n; return SendMessageTimeout(w, 0xD, (IntPtr)s.Capacity, s, 2, 300, out n) == IntPtr.Zero ? "?" : s.ToString(); }
    static string Owner(int id) { IntPtr p = OpenProcess(0x1000, false, id), t; if (p == IntPtr.Zero) return "?"; try { if (!OpenProcessToken(p, 8, out t)) return "?"; try { using (var who = new WindowsIdentity(t)) return who.Name.Split('\\').Last(); } finally { CloseHandle(t); } } catch (Exception) { return "?"; } finally { CloseHandle(p); } }
    static string Line(int id) { try { using (var q = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId=" + id)) foreach (ManagementObject o in q.Get()) return "" + o["CommandLine"]; } catch (Exception) { } return "?"; }
    static string One(string s) { return string.Join(" ", (s ?? "").Split(new[] { '\r', '\n', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries)); }
    static int Main(string[] a) {
        SetProcessDPIAware(); try { Process.EnterDebugMode(); } catch (Exception) { } string stop = Path.Combine(a[0], "stop"), log = Path.Combine(a[0], "log.txt"); var seen = new HashSet<string>(); int pictures = 0;
        // what is there already does not count
        EnumWindows((w, x) => { if (IsWindowVisible(w)) { int id; GetWindowThreadProcessId(w, out id); seen.Add(w + " " + id); } return true; }, IntPtr.Zero); File.WriteAllText(Path.Combine(a[0], "ready"), "");
        while (!File.Exists(stop)) {
            var fresh = new List<KeyValuePair<IntPtr, int>>(); EnumWindows((w, x) => { Box b; int id; if (IsWindowVisible(w) && GetWindowRect(w, out b) && b.r - b.l > 1 && b.b - b.t > 1) { GetWindowThreadProcessId(w, out id); if (seen.Add(w + " " + id)) fresh.Add(new KeyValuePair<IntPtr, int>(w, id)); } return true; }, IntPtr.Zero);
            foreach (var f in fresh) {
                string when = DateTime.Now.ToString("HH:mm:ss.fff"), who = Owner(f.Value), name = "?", kind; try { using (var p = Process.GetProcessById(f.Value)) name = p.ProcessName; } catch (Exception) { }
                var c = new StringBuilder(200); GetClassName(f.Key, c, 200); kind = c.ToString(); string line = Line(f.Value); if (who == "ClaudeGuard" && name != "claude") { SetWindowPos(f.Key, (IntPtr)(-1), 0, 0, 0, 0, 0x13); Thread.Sleep(500); }
                var inside = new List<string>(); EnumChildWindows(f.Key, (w, x) => { string s = One(Words(w)); if (s != "") inside.Add(s); return true; }, IntPtr.Zero); Box b; GetWindowRect(f.Key, out b); string title = One(Words(f.Key));
                if (who == "ClaudeGuard" && name != "claude" && b.r > b.l && b.b > b.t && pictures < 8) try { using (var i = new Bitmap(b.r - b.l + 80, b.b - b.t + 80)) { using (var g = Graphics.FromImage(i)) g.CopyFromScreen(b.l - 40, b.t - 40, 0, 0, i.Size); i.Save(Path.Combine(a[0], "popup-" + ++pictures + ".jpg"), ImageFormat.Jpeg); } } catch (Exception e) { inside.Add("no picture: " + e.Message); }
                File.AppendAllText(log, string.Join("\t", when, who, name, One(line), (b.r - b.l) + "x" + (b.b - b.t) + " " + kind, title, string.Join(" | ", inside)) + "\r\n");
            }
            Thread.Sleep(100);
        }
        return 0;
    }
}
