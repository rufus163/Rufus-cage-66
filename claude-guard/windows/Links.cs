// Links to websites. Windows opens them only for whoever is signed in to the PC, not for another account, whatever is set there. Claude
// then says that a link could not be opened, with the link in the message. This little program runs behind the same wall as Claude, has no more rights
// than Claude, sees that message, opens the link in a browser in there, and closes the message.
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
    /// Until no Claude is left
    public static int Run() {
        // only windows of the kind that messages are, which Windows finds by itself: that costs next to nothing. Whose they are is only asked for new ones
        var seen = new HashSet<IntPtr>(); var other = new HashSet<IntPtr>(); int round = 0; for (int without = 0; without < 4; Thread.Sleep(300)) {
            if (round++ % 50 == 0) without = Ours().Count == 0 ? without + 1 : 0; var all = new List<IntPtr>(); for (IntPtr w = IntPtr.Zero; all.Count < 500 && (w = FindWindowEx(IntPtr.Zero, w, "#32770", null)) != IntPtr.Zero; ) all.Add(w);
            other.IntersectWith(all); var now = all.Where(w => !other.Contains(w) && IsWindowVisible(w)).ToList(); if (now.Any(w => !seen.Contains(w))) { var ids = Ours(); foreach (IntPtr w in now.Where(w => { int id; GetWindowThreadProcessId(w, out id); return !ids.Contains(id); })) other.Add(w); now.RemoveAll(other.Contains); }
            seen.IntersectWith(now); foreach (IntPtr w in now) if (seen.Add(w)) try { One(w); } catch (Exception e) { Console.WriteLine("a message: " + e.Message); }
        }
        return 0;
    }
    static HashSet<int> Ours() { var all = new HashSet<int>(); foreach (var p in Process.GetProcessesByName("claude")) using (p) all.Add(p.Id); return all; }
    static void One(IntPtr w) {
        string link = null; for (int i = 0; i < 10 && link == null; i++) { Thread.Sleep(100); link = LinkIn.One(AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(e => e.Current.Name)); }
        if (link == null || !Open(link)) return; PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); Console.WriteLine("a link opened");
    }
    /// In a browser behind the same wall. Programs in the terminal ask for this too, as they are told that Claude Guard is the browser (see Wall.Settings)
    public static bool Open(string link) {
        string browser = Browser(); if (browser == null) return false;
        Process.Start(new ProcessStartInfo(browser, (Path.GetFileName(browser).ToLowerInvariant() == "firefox.exe" ? "" : "--no-first-run " + Wall.Flags + " ") + "\"" + link + "\"") { UseShellExecute = false }).Dispose(); return true;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr above, IntPtr after, string kind, string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);
}

static class LinkIn {
    /// The one link that a message is about, or null: a line of its own, and nothing but a link to a website
    public static string One(IEnumerable<string> lines) {
        var all = lines.Where(l => l != null).SelectMany(l => l.Split('\r', '\n')).Select(l => l.Trim()).Where(l => Regex.IsMatch(l, @"^https?://[^\s""<>]+$", RegexOptions.IgnoreCase)).Distinct().ToList(); Uri u;
        return all.Count == 1 && Uri.TryCreate(all[0], UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") && u.Host != "" ? u.AbsoluteUri : null;
    }
}
