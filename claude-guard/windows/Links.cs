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
        var seen = new HashSet<IntPtr>(); for (int without = 0; without < 60; Thread.Sleep(250)) {
            var ids = new HashSet<int>(Process.GetProcessesByName("claude").Select(p => p.Id)); without = ids.Count == 0 ? without + 1 : 0; var now = new List<IntPtr>();
            EnumWindows((w, x) => { int id; GetWindowThreadProcessId(w, out id); var s = new StringBuilder(50); if (ids.Contains(id) && IsWindowVisible(w) && GetClassName(w, s, 50) > 0 && "" + s == "#32770") now.Add(w); return true; }, IntPtr.Zero);
            seen.IntersectWith(now); foreach (IntPtr w in now) if (seen.Add(w)) try { One(w); } catch (Exception e) { Console.WriteLine("a message: " + e.Message); }
        }
        return 0;
    }
    static void One(IntPtr w) {
        string link = null; for (int i = 0; i < 10 && link == null; i++) { Thread.Sleep(100); link = LinkIn.One(AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(e => e.Current.Name)); }
        if (link == null || !Open(link)) return; PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); Console.WriteLine("a link opened");
    }
    /// In a browser behind the same wall. Programs in the terminal ask for this too, as they are told that Claude Guard is the browser (see Wall.Settings)
    public static bool Open(string link) {
        string browser = Browser(); if (browser == null) return false;
        Process.Start(new ProcessStartInfo(browser, (Path.GetFileName(browser).ToLowerInvariant() == "firefox.exe" ? "" : "--no-first-run " + Wall.Flags + " ") + "\"" + link + "\"") { UseShellExecute = false }).Dispose(); return true;
    }
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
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
