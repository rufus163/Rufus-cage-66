# When a dialog is really there for a person: a visible window that answers. Asked of Windows itself, because the way of screen readers can wait a long time by itself. Used by hands.ps1 and drive.ps1
Add-Type -TypeDefinition @"
using System; using System.Diagnostics; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class Dlg {
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, IntPtr b, int how, int ms, out IntPtr n); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id); [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr w, int id); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int how);
    public static int Process; public static bool Any; [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);
    /// For a program that waits for its own dialog: measures it from a thread of its own, and then presses Cancel
    public static Thread Later(string[] names, int most, Action<long[]> said) { Any = true; var t = new Thread(() => { said(Wait(names, most)); IntPtr w = Find(names); if (w != IntPtr.Zero) PostMessage(w, 0x111, (IntPtr)2, IntPtr.Zero); }) { IsBackground = true }; t.Start(); return t; }
    public static long[] Got; public static Thread Later(string name, int most) { return Later(new[] { name }, most, g => Got = g); }
    static IntPtr Find(string[] names) { IntPtr found = IntPtr.Zero; EnumWindows((w, x) => { var s = new StringBuilder(99); GetClassName(w, s, 99); if (s.ToString() != "#32770" || !IsWindowVisible(w) || !Any && GetWindow(w, 4) == IntPtr.Zero) return true; int id; GetWindowThreadProcessId(w, out id); string name; try { using (var p = System.Diagnostics.Process.GetProcessById(id)) name = p.ProcessName; } catch (Exception) { return true; } if (Array.IndexOf(names, name) < 0) return true; Process = id; found = w; return false; }, IntPtr.Zero); return found; }
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr w, out int color, out byte seen, out int how); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Each f, IntPtr x);
    /// Watches for messages of a program from now on: how long one could be seen, and what kind it was
    public static volatile bool Stop; public static string Seen = "";
    public static void Spy(string name) { Stop = false; Seen = ""; new Thread(() => { long shown = 0, hidden = 0, last = Stopwatch.GetTimestamp(); string kinds = ""; while (!Stop) { Thread.Sleep(10); long now = Stopwatch.GetTimestamp(); EnumWindows((w, x) => { var s = new StringBuilder(99); GetClassName(w, s, 99); if (s.ToString() != "#32770" || !IsWindowVisible(w)) return true; int id; GetWindowThreadProcessId(w, out id); try { using (var p = System.Diagnostics.Process.GetProcessById(id)) if (p.ProcessName != name) return true; } catch (Exception) { return true; }
            int c, how; byte a = 255; bool clear = GetLayeredWindowAttributes(w, out c, out a, out how) && (how & 2) != 0 && a == 0; if (clear) hidden += now - last; else shown += now - last; string k = GetWindow(w, 4) == IntPtr.Zero ? "of its own:" : "belongs to a window:"; EnumChildWindows(w, (y, z) => { var t = new StringBuilder(99); GetClassName(y, t, 99); if (k.Length < 200 && k.IndexOf(t.ToString()) < 0) k += " " + t; return true; }, IntPtr.Zero); if (kinds.IndexOf(k) < 0) kinds += k + "; "; return true; }, IntPtr.Zero); last = now; Seen = "visible for " + shown * 1000 / Stopwatch.Frequency + " ms, kept from view for " + hidden * 1000 / Stopwatch.Frequency + " ms, " + kinds; } }) { IsBackground = true }.Start(); }
    /// Milliseconds since the epoch: visible, and answering from then on for half a second. Zeros: it did not come
    public static long[] Wait(string[] names, int most) {
        var t = Stopwatch.StartNew(); long seen = 0, good = 0; while (t.ElapsedMilliseconds < most) { IntPtr w = Find(names), n; long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); if (w == IntPtr.Zero) { if (seen != 0) { seen = good = 0; } Thread.Sleep(20); continue; } if (seen == 0) seen = now;
            if (SendMessageTimeout(w, 0, IntPtr.Zero, IntPtr.Zero, 2, 100, out n) == IntPtr.Zero) good = 0; else if (good == 0) good = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); else if (now - good > 500) return new[] { seen, good }; Thread.Sleep(20); } return new[] { seen, good };
    }
}
"@
function Now { [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() }
