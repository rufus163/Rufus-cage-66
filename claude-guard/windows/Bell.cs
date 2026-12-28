// What the Claude app wants of Windows, and does not get in an account of its own. It writes down that it was refused, and the helper that runs as you (Hand.cs) does it instead:
// - Notifications. Windows shows one only for a program that it trusts like your own, and Claude behind the wall has less trust. The app decides as always when it wants to tell you
//   something, and then writes into its own log that Windows does not do it. What it was about is not in there. Opening Windows' own way would also open its location service and
//   others to Claude, so it stays closed.
// - Showing a file in its folder. Windows shows folders only in the Explorer of whoever is signed in. The engine of the app writes down which file it was.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

sealed class Bell {
    public const string Line = "Native notifications are not supported on this platform", Shows = "ShowItemInFolderOnWorkerThread(): Can't open full_path = \"";
    readonly string home; readonly Dictionary<string, long> read = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    /// `home`: the folder of Claude's account. What is in its logs already is old
    public Bell(string home) { this.home = home; foreach (string f in Logs()) read[f] = new FileInfo(f).Length; }
    /// Where the engine of the app writes what goes wrong in it
    public static string Engine(string home) { return Path.Combine(home, "AppData", "Local", "Temp", "claude-app.log"); }
    IEnumerable<string> Logs() {
        if (File.Exists(Engine(home))) yield return Engine(home);
        foreach (string a in new[] { "Local", "Roaming" }) { string d = Path.Combine(home, "AppData", a); if (Directory.Exists(d)) foreach (string c in Directory.GetDirectories(d, "Claude*")) { string f = Path.Combine(c, "logs", "main.log"); if (File.Exists(f)) yield return f; } }
    }
    /// How often the app wanted to tell you something since the last look, and which files it wanted to show in their folder
    public int Look(out List<string> files) {
        int n = 0; files = new List<string>(); foreach (string f in Logs().ToList()) using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            long at; read.TryGetValue(f, out at); if (s.Length < at) at = 0; if (s.Length == at) continue; if (s.Length - at > 4 << 20) at = s.Length - (4 << 20);      // it begins a new one when it is full
            var b = new byte[s.Length - at]; s.Position = at; int got = 0, k; while (got < b.Length && (k = s.Read(b, got, b.Length - got)) > 0) got += k; int end = Array.LastIndexOf(b, (byte)10, Math.Max(0, got - 1), got) + 1; read[f] = at + end;
            string text = Encoding.UTF8.GetString(b, 0, end); if (f == Engine(home)) { foreach (Match m in Regex.Matches(text, Regex.Escape(Shows) + "([^\"\r\n]+)\"")) if (!files.Contains(m.Groups[1].Value)) files.Add(m.Groups[1].Value); } else for (int i = 0; (i = text.IndexOf(Line, i, StringComparison.Ordinal)) >= 0; i += Line.Length) n++;
        } return n;
    }
}
