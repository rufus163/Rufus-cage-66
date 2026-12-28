# When a dialog is really there for a person: a visible window that answers. Asked of Windows itself, because the way of screen readers can wait a long time by itself. Used by hands.ps1 and drive.ps1
Add-Type -TypeDefinition @"
using System; using System.Diagnostics; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class Dlg {
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, IntPtr b, int how, int ms, out IntPtr n); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id); [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr w, int id); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int how);
    public static int Process;
    static IntPtr Find(string[] names) { IntPtr found = IntPtr.Zero; EnumWindows((w, x) => { var s = new StringBuilder(99); GetClassName(w, s, 99); if (s.ToString() != "#32770" || !IsWindowVisible(w) || GetWindow(w, 4) == IntPtr.Zero) return true; int id; GetWindowThreadProcessId(w, out id); string name; try { using (var p = System.Diagnostics.Process.GetProcessById(id)) name = p.ProcessName; } catch (Exception) { return true; } if (Array.IndexOf(names, name) < 0) return true; Process = id; found = w; return false; }, IntPtr.Zero); return found; }
    /// Milliseconds since the epoch: visible, and answering from then on for half a second. Zeros: it did not come
    public static long[] Wait(string[] names, int most) {
        var t = Stopwatch.StartNew(); long seen = 0, good = 0; while (t.ElapsedMilliseconds < most) { IntPtr w = Find(names), n; long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); if (w == IntPtr.Zero) { if (seen != 0) { seen = good = 0; } Thread.Sleep(20); continue; } if (seen == 0) seen = now;
            if (SendMessageTimeout(w, 0, IntPtr.Zero, IntPtr.Zero, 2, 100, out n) == IntPtr.Zero) good = 0; else if (good == 0) good = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); else if (now - good > 500) return new[] { seen, good }; Thread.Sleep(20); } return new[] { seen, good };
    }
}
"@
function Now { [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() }
