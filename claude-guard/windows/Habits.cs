// What you set in your own Claude, before Claude Guard: your CLAUDE.md, skills, commands, agents, plugins, settings and MCP servers. Claude in here gets a copy,
// before it opens. What was changed in here since stays as it is, and your own files are never touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

static class Habits {
    static readonly string[] Files = { @".claude\CLAUDE.md", @".claude\settings.json", @".claude\keybindings.json" }, Folders = { @".claude\skills", @".claude\agents", @".claude\commands", @".claude\output-styles", @".claude\rules", @".claude\plugins" };
    /// The Claude app keeps its list of MCP servers here. From the Store or as Anthropic's package it is a place of its own
    const string App = @"AppData\Roaming\Claude\claude_desktop_config.json", Code = ".claude.json"; static readonly string[] Apps = { App, @"AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude_desktop_config.json" };
    /// What there is, each with the place it goes to
    public static Dictionary<string, string> In(string home) {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (string f in Files) if (File.Exists(At(home, f))) all[f] = At(home, f);
        foreach (string f in Folders) try { Below(home, f, all, 0); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        string app = Apps.Select(a => At(home, a)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(); if (app != null) all[App] = app; return all;
    }
    static void Below(string home, string folder, Dictionary<string, string> all, int depth) {
        var d = new DirectoryInfo(At(home, folder)); if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0 || depth > 12 || d.Name == ".git" || d.Name == "node_modules") return;
        foreach (var f in d.GetFiles()) if (f.Length < 4 << 20 && all.Count < 5000) all[folder + "\\" + f.Name] = f.FullName; foreach (var s in d.GetDirectories()) Below(home, folder + "\\" + s.Name, all, depth + 1);
    }
    static string At(string folder, string file) { return Path.Combine(folder, Path.DirectorySeparatorChar == '\\' ? file : file.Replace('\\', '/')); }
    /// `claude`: its rights, or null for those of this program. `copied`: what was copied before, as lines "file|what was in it". Returns the same for now
    public static List<string> Copy(SafeHandle claude, string home, string there, bool open, IEnumerable<string> copied) {
        var was = copied.Select(c => c.Split('|')).Where(c => c.Length == 2).GroupBy(c => c[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last()[1], StringComparer.OrdinalIgnoreCase); var now = new List<string>(); var all = open ? In(home) : new Dictionary<string, string>();
        foreach (var f in all) {
            byte[] b; try { b = Mine(f.Key, File.ReadAllBytes(f.Value), home, there); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } string mark = Mark(b), before; was.TryGetValue(f.Key, out before); string to = At(there, f.Key); bool done = false;
            As(claude, () => { string is_ = File.Exists(to) ? Mark(File.ReadAllBytes(to)) : null; if (is_ != null && is_ != before && is_ != mark || is_ == null && before == mark) return; if (is_ != mark) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllBytes(to, b); } done = true; }); if (done) now.Add(f.Key + "|" + mark); else if (before != null) now.Add(f.Key + "|" + before);
        }
        foreach (var f in was.Where(k => k.Key != Code && !all.ContainsKey(k.Key))) As(claude, () => { string to = At(there, f.Key); if (File.Exists(to) && Mark(File.ReadAllBytes(to)) == f.Value) File.Delete(to); });
        // the MCP servers that Claude Code keeps among other things, so only they are added, and each of them once
        string given; was.TryGetValue(Code, out given); var names = new HashSet<string>((given ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString)); if (open) try { string more = null, from = At(home, Code), to = At(there, Code); if (File.Exists(from)) { string yours = File.ReadAllText(from); As(claude, () => { more = Servers(yours, File.Exists(to) ? File.ReadAllText(to) : null, names); if (more != null) File.WriteAllText(to, more, new UTF8Encoding(false)); }); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        if (names.Count > 0) now.Add(Code + "|" + string.Join("/", names.Select(Uri.EscapeDataString))); return now;
    }
    /// The servers of the first that the second does not have. Null: nothing to add. `names`: those that were added once
    public static string Servers(string yours, string claudes, HashSet<string> names) {
        try {
            var j = new JavaScriptSerializer { MaxJsonLength = 64 << 20, RecursionLimit = 200 }; var a = j.DeserializeObject(yours) as Dictionary<string, object>; var b = string.IsNullOrWhiteSpace(claudes) ? new Dictionary<string, object>() : j.DeserializeObject(claudes) as Dictionary<string, object>; if (a == null || b == null) return null;
            object x; var from = a.TryGetValue("mcpServers", out x) ? x as Dictionary<string, object> : null; var to = b.TryGetValue("mcpServers", out x) ? x as Dictionary<string, object> : null; if (from == null) return null; if (to == null) b["mcpServers"] = to = new Dictionary<string, object>(); bool any = false;
            foreach (var s in from) if (!names.Contains(s.Key)) { names.Add(s.Key); if (!to.ContainsKey(s.Key)) { to[s.Key] = s.Value; any = true; } } return any ? j.Serialize(b) : null;
        } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; }
    }
    /// Without a way by a port of this PC and without a time zone: Claude Guard sets these. Plugins stand with their place, which is another one in here
    public static byte[] Mine(string file, byte[] b, string home, string there) {
        if (!file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return b; string s = Encoding.UTF8.GetString(b);
        if (file == @".claude\settings.json" || file == App) { string t = Regex.Replace(s, @"""(?:HTTPS?_PROXY|ALL_PROXY|NO_PROXY|TZ)""\s*:\s*""[^""]*""\s*(,?)", m => m.Groups[1].Value == "" ? "\u0001" : "", RegexOptions.IgnoreCase); if (t != s) s = Regex.Replace(t, @",?\s*\u0001", ""); }
        if (file.StartsWith(@".claude\plugins\")) foreach (Func<string, string> way in new Func<string, string>[] { x => x.Replace(@"\", @"\\"), x => x.Replace('\\', '/') }) s = Regex.Replace(s, Regex.Escape(way(home + @"\.claude\plugins")), way(there + @"\.claude\plugins").Replace("$", "$$"), RegexOptions.IgnoreCase);
        return Encoding.UTF8.GetBytes(s);
    }
    static string Mark(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b), 0, 16).Replace("-", ""); }
    static void As(SafeHandle who, Action f) { using (who == null ? null : WindowsIdentity.Impersonate(who.DangerousGetHandle())) try { f(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
