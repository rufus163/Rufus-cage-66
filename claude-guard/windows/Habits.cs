// What you set in your own Claude, before Claude Guard: your CLAUDE.md, skills, commands, agents, plugins, settings, MCP servers and the extensions of the app. Claude in here gets a copy,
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
            byte[] b; try { b = Mine(f.Key, File.ReadAllBytes(f.Value), home, there); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } string mark = Mark(f.Key, b), before; was.TryGetValue(f.Key, out before); string to = At(there, f.Key); bool done = false;
            As(claude, () => { byte[] has = File.Exists(to) ? File.ReadAllBytes(to) : null; string is_ = has == null ? null : Mark(f.Key, has); if (is_ != null && is_ != before && Mark(has) != before && is_ != mark || is_ == null && before == mark) return; if (is_ != mark) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllBytes(to, b); } done = true; }); if (done) now.Add(f.Key + "|" + mark); else if (before != null) now.Add(f.Key + "|" + before);
        }
        foreach (var f in was.Where(k => k.Key != Code && !all.ContainsKey(k.Key))) As(claude, () => { string to = At(there, f.Key); if (File.Exists(to) && (Mark(f.Key, File.ReadAllBytes(to)) == f.Value || Mark(File.ReadAllBytes(to)) == f.Value)) File.Delete(to); });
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
    // ---------- extensions of the Claude app ----------
    const string Folder = "Claude Extensions", Settings = "Claude Extensions Settings", List = "extensions-installations.json";
    /// Each is taken over once: its folder, its settings, and its line in the app's list. What the app has encrypted for you in the settings, such as a key, stays out: it asks for that again.
    /// Not while the app is open, as it keeps the list in its memory. `given`: those that were taken over before. Returns the same for now
    public static List<string> Extensions(SafeHandle claude, string home, string there, IEnumerable<string> given) {
        var done = new List<string>(given); string from = Apps.Select(a => Path.GetDirectoryName(At(home, a))).Where(d => File.Exists(Path.Combine(d, List)) && Directory.Exists(Path.Combine(d, Folder))).OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d, List))).FirstOrDefault(), to = Path.GetDirectoryName(At(there, App)); if (from == null) return done;
        var j = new JavaScriptSerializer { MaxJsonLength = 64 << 20, RecursionLimit = 200 }; Dictionary<string, object> yours; try { yours = Listed(j, File.ReadAllText(Path.Combine(from, List))); } catch (IOException) { return done; } catch (UnauthorizedAccessException) { return done; } if (yours == null) return done;
        foreach (var x in yours) {
            if (done.Contains(x.Key, StringComparer.OrdinalIgnoreCase) || !Regex.IsMatch(x.Key, @"^[A-Za-z0-9@_. -]+$") || x.Key.Trim('.', ' ') == "") continue; string d = Path.Combine(from, Folder, x.Key), place = Path.Combine(to, Folder, x.Key), half = Path.Combine(to, Folder, ".new"); if (!Directory.Exists(d)) continue;
            bool had = false, good = false; try {
                var files = new List<string>(); long size = 0; All(d, "", files, ref size, 0); if (files.Count > 60000 || size > 2L << 30) continue; string set = null, s = Path.Combine(from, Settings, x.Key + ".json"); if (File.Exists(s)) set = Open(File.ReadAllText(s));
                As(claude, () => { had = Directory.Exists(place); if (had) return; if (Directory.Exists(half)) Directory.Delete(half, true); Directory.CreateDirectory(half); }); if (had) { done.Add(x.Key); continue; }
                int n = 0; foreach (string f in files) using (var r = new FileStream(Path.Combine(d, f), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) As(claude, () => { string at = Path.Combine(half, f); Directory.CreateDirectory(Path.GetDirectoryName(at)); using (var w = File.Create(at)) r.CopyTo(w); n++; }); if (n < files.Count) continue;
                As(claude, () => {
                    string all = Path.Combine(to, List); var b = File.Exists(all) ? j.DeserializeObject(File.ReadAllText(all)) as Dictionary<string, object> : null; if (b == null) b = new Dictionary<string, object>(); object o; var e = b.TryGetValue("extensions", out o) ? o as Dictionary<string, object> : null; if (e == null) b["extensions"] = e = new Dictionary<string, object>();
                    Directory.Move(half, place); if (set != null) { Directory.CreateDirectory(Path.Combine(to, Settings)); File.WriteAllText(Path.Combine(to, Settings, x.Key + ".json"), set, new UTF8Encoding(false)); } e[x.Key] = x.Value; File.WriteAllText(all, j.Serialize(b), new UTF8Encoding(false)); good = true;
                }); if (good) done.Add(x.Key);
            } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (InvalidOperationException) { }
        } return done;
    }
    static Dictionary<string, object> Listed(JavaScriptSerializer j, string s) { try { object x; var a = j.DeserializeObject(s) as Dictionary<string, object>; return a != null && a.TryGetValue("extensions", out x) ? x as Dictionary<string, object> : null; } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; } }
    static void All(string root, string below, List<string> files, ref long size, int depth) { if (depth > 40) return; var d = new DirectoryInfo(Path.Combine(root, below)); if ((d.Attributes & FileAttributes.ReparsePoint) != 0) return; foreach (var f in d.GetFiles()) if ((f.Attributes & FileAttributes.ReparsePoint) == 0) { files.Add(Path.Combine(below, f.Name)); size += f.Length; } foreach (var s in d.GetDirectories()) All(root, Path.Combine(below, s.Name), files, ref size, depth + 1); }
    /// Settings of an extension without what only your own Windows account can read
    static string Open(string s) { var j = new JavaScriptSerializer { MaxJsonLength = 64 << 20 }; return j.Serialize(Open(j.DeserializeObject(s))); }
    static object Open(object o) {
        Func<object, bool> shut = v => v is string && ((string)v).StartsWith("__encrypted__:") || v is object[] && ((object[])v).Any(y => y is string && ((string)y).StartsWith("__encrypted__:")); var d = o as Dictionary<string, object>; if (d == null) return o;
        return d.Where(v => !shut(v.Value)).ToDictionary(v => v.Key, v => Open(v.Value));
    }
    // ---------- the way through the VPN, for the MCP servers of the app ----------
    /// The Claude app starts its MCP servers with a few variables only. Those that say how to get online from behind the wall, and which time zone to show, are not among them. But each server
    /// can have some of its own in the app's settings, so they are written there, in the copy that Claude has. What stands there already stays
    static readonly Regex Given = new Regex(@"^(?:(?:HTTPS?|ALL)_PROXY|NO_PROXY|NODE_USE_ENV_PROXY|NODE_OPTIONS|PYTHONPATH|TZ|BASH_ENV|CLAUDE_GUARD_\w+|GIT_CONFIG_\w+)$");
    public static void Ways(SafeHandle claude, string there, IDictionary<string, string> all) {
        string f = At(there, App); As(claude, () => { if (!File.Exists(f)) return; string s = File.ReadAllText(f), to = Ways(s, all); if (to != null && to != s) File.WriteAllText(f, to, new UTF8Encoding(false)); });
    }
    /// The same settings with these variables for each server, or without those that came from here. Null: nothing to do
    public static string Ways(string s, IDictionary<string, string> all) {
        try {
            var j = new JavaScriptSerializer { MaxJsonLength = 64 << 20, RecursionLimit = 200 }; object x; var a = j.DeserializeObject(s) as Dictionary<string, object>; var servers = a != null && a.TryGetValue("mcpServers", out x) ? x as Dictionary<string, object> : null; if (servers == null) return null; bool any = false;
            foreach (var one in servers.Values.OfType<Dictionary<string, object>>().Where(o => o.ContainsKey("command"))) {
                var env = one.TryGetValue("env", out x) ? x as Dictionary<string, object> : new Dictionary<string, object>(); if (env == null) continue; string was = j.Serialize(env); env = env.Where(v => !Ours(v.Key, v.Value as string)).ToDictionary(v => v.Key, v => v.Value);
                if (all != null) foreach (var v in all.Where(v => Given.IsMatch(v.Key) && !env.Keys.Contains(v.Key, StringComparer.OrdinalIgnoreCase)).OrderBy(v => v.Key, StringComparer.Ordinal)) env[v.Key] = v.Value; if (j.Serialize(env) == was && !(env.Count == 0 && one.ContainsKey("env"))) continue; any = true; if (env.Count > 0) one["env"] = env; else one.Remove("env");
            } return any ? Lines(j.Serialize(a)) : null;
        } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; }
    }
    static bool Ours(string k, string v) { return v != null && (Regex.IsMatch(k, "^(HTTPS?|ALL)_PROXY$") && v == "http://127.0.0.1:" + Wall.Door || k == "NO_PROXY" && v == "localhost,127.0.0.1,::1" || k == "NODE_USE_ENV_PROXY" || k == "NODE_OPTIONS" && v.Contains("/localhost/localhost.js") || k == "PYTHONPATH" && v.EndsWith(@"\localhost") || k == "TZ" && v == Shown.Zone || k == "BASH_ENV" && v.EndsWith("/localhost/zone.sh") || k.StartsWith("CLAUDE_GUARD_") || k.StartsWith("GIT_CONFIG_")); }
    /// So that a person can read it: these settings can be opened from the app
    static string Lines(string s) {
        var o = new StringBuilder(); int deep = 0; bool quoted = false; for (int i = 0; i < s.Length; i++) { char c = s[i]; if (quoted) { o.Append(c); if (c == '\\') o.Append(s[++i]); else if (c == '"') quoted = false; continue; }
            if (c == '"') { quoted = true; o.Append(c); } else if ((c == '{' || c == '[') && i + 1 < s.Length && s[i + 1] == (char)(c + 2)) { o.Append(c).Append(s[++i]); } else if (c == '{' || c == '[') o.Append(c).Append('\n').Append(' ', 2 * ++deep); else if (c == '}' || c == ']') o.Append('\n').Append(' ', 2 * --deep).Append(c); else if (c == ',') o.Append(",\n").Append(' ', 2 * deep); else o.Append(c == ':' ? ": " : c.ToString()); }
        return o.ToString();
    }
    /// What the settings of the app say apart from these variables and from how they are written
    static string Mark(string file, byte[] b) {
        if (file == App) try { string s = Encoding.UTF8.GetString(b).TrimStart('\uFEFF'); var j = new JavaScriptSerializer { MaxJsonLength = 64 << 20, RecursionLimit = 200 }; b = Encoding.UTF8.GetBytes(j.Serialize(j.DeserializeObject(Ways(s, null) ?? s))); } catch (ArgumentException) { } catch (InvalidOperationException) { } return Mark(b);
    }
    static string Mark(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b), 0, 16).Replace("-", ""); }
    static void As(SafeHandle who, Action f) { using (who == null ? null : WindowsIdentity.Impersonate(who.DangerousGetHandle())) try { f(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
