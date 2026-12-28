// Your keys and logins that are files: Claude gets a copy of them in its own folder, where ssh, Git and others look for them. Your own ones stay
// as they are: Windows' ssh refuses a key that any other account may read. When you close them to Claude, the copies are deleted.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

static class Copies {
    static readonly string[] Files = { ".git-credentials", ".npmrc", ".netrc", "_netrc", ".pypirc", @".aws\credentials", @".aws\config", @".kube\config", @".docker\config.json", @"AppData\Roaming\GitHub CLI\hosts.yml", @"AppData\Roaming\GitHub CLI\config.yml" };
    /// What is there now, below your folder
    public static List<string> In(string home) {
        var all = Files.Where(f => File.Exists(Path.Combine(home, f))).ToList(); string ssh = Path.Combine(home, ".ssh"); if (Directory.Exists(ssh)) all.AddRange(Directory.GetFiles(ssh).Where(f => new FileInfo(f).Length < 1 << 20).Select(f => @".ssh\" + Path.GetFileName(f))); return all;
    }
    /// `claude`: its rights, `there`: its folder, `copied`: what was copied before, as lines "file|what was in it". Returns the same for now.
    /// It writes with the rights of Claude's account, not with those of Windows: a link planted in that folder leads nowhere special
    public static List<string> Copy(SafeHandle claude, string home, string there, bool open, IEnumerable<string> copied) {
        var was = copied.Select(c => c.Split('|')).Where(c => c.Length == 2).GroupBy(c => c[0]).ToDictionary(g => g.Key, g => g.Last()[1]); var now = new List<string>(); var all = open ? In(home) : new List<string>(); bool settings = all.Contains(Ssh); if (!settings) all.Add(Ssh);
        foreach (string f in all) {
            byte[] b; try { b = f == Ssh && !settings ? new byte[0] : File.ReadAllBytes(Path.Combine(home, f)); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } b = Mine(f, b, home, there); string mark = Mark(b), before; now.Add(f + "|" + mark); if (was.TryGetValue(f, out before) && before == mark) continue;
            As(claude, () => { string to = Path.Combine(there, f); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllBytes(to, b); });
        }
        foreach (string f in was.Keys.Where(k => !all.Contains(k))) As(claude, () => File.Delete(Path.Combine(there, f))); return now;
    }
    const string Ssh = @".ssh\config";
    /// The settings of ssh may name keys by their place in your folder: in the copy they are in Claude's. And ssh gets the way through the VPN, unless you gave it one of your own.
    /// A way by a port of this PC, as one sets it for a VPN app, leads nowhere behind the wall, so that is left out. It is the same for npm
    public static byte[] Mine(string file, byte[] b, string home, string there) {
        if (file == ".npmrc") return Encoding.UTF8.GetBytes(Regex.Replace(Encoding.UTF8.GetString(b), @"(?im)^\s*(?:https?-)?proxy\s*=[^\n]*(?:127\.0\.0\.1|localhost)[^\n]*\n?", ""));
        if (file != Ssh) return b; string s = Encoding.UTF8.GetString(b).TrimStart('\uFEFF'); s = Regex.Replace(s, @"(?im)^\s*ProxyCommand\s[^\n]*(?:127\.0\.0\.1|localhost)[^\n]*\n?", "");
        foreach (Func<string, string> way in new Func<string, string>[] { x => x, x => x.Replace('\\', '/'), x => "/" + char.ToLowerInvariant(x[0]) + x.Substring(2).Replace('\\', '/') }) s = Regex.Replace(s, Regex.Escape(way(home + @"\.ssh")), way(there + @"\.ssh").Replace("$", "$$"), RegexOptions.IgnoreCase);
        return Encoding.UTF8.GetBytes((s.Trim() == "" ? "" : s.TrimEnd() + "\n\n") + "# from Claude Guard: through your VPN\nHost *\n  ProxyCommand \"" + Program.Exe.Replace('\\', '/') + "\" --connect %h %p\n");
    }
    static string Mark(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b), 0, 16).Replace("-", ""); }
    static void As(SafeHandle who, Action f) { using (WindowsIdentity.Impersonate(who.DangerousGetHandle())) try { f(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}

/// Your sign-ins to Git and GitHub that Windows keeps for you: Claude's account gets a copy of them, and of no other password. Closed to Claude, the copies are deleted
static class Logins {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Cred { public int flags, kind; public string target, comment; public long written; public int size; public IntPtr blob; public int persist, attributes; public IntPtr more; public string alias, user; }
    /// Whether one of these names is of Git (Git Credential Manager) or of GitHub's own program
    public static bool Known(string target) { return Regex.IsMatch(target ?? "", "^(git|gh):[^\\s]", RegexOptions.IgnoreCase); }
    /// `you` and `claude`: their rights. `copied`: what was copied before, "name|what was in it". Returns the same for now
    public static List<string> Copy(SafeHandle you, SafeHandle claude, bool open, IEnumerable<string> copied) {
        var was = copied.Select(c => new { At = c.LastIndexOf('|'), All = c }).Where(c => c.At > 0).GroupBy(c => c.All.Substring(0, c.At)).ToDictionary(g => g.Key, g => g.Last().All.Substring(g.Last().At + 1)); var now = new List<string>(); var all = new Dictionary<string, Cred>(); var blobs = new List<IntPtr>();
        try {
            if (open) using (WindowsIdentity.Impersonate(you.DangerousGetHandle())) { int n; IntPtr p; if (CredEnumerate(null, 0, out n, out p)) try {
                for (int i = 0; i < n; i++) { var c = (Cred)Marshal.PtrToStructure(Marshal.ReadIntPtr(p, i * IntPtr.Size), typeof(Cred)); if (c.kind != 1 || !Known(c.target) || c.size > 2560) continue; var b = new byte[c.size]; if (c.size > 0) Marshal.Copy(c.blob, b, 0, c.size); IntPtr own = Marshal.AllocHGlobal(c.size + 1); Marshal.Copy(b, 0, own, c.size); blobs.Add(own); c.blob = own; c.attributes = 0; c.more = IntPtr.Zero; c.flags = 0; c.persist = 2; all[c.target] = c; string mark; using (var h = SHA256.Create()) mark = BitConverter.ToString(h.ComputeHash(b.Concat(Encoding.UTF8.GetBytes(c.user ?? "")).ToArray()), 0, 16).Replace("-", ""); now.Add(c.target + "|" + mark); }
            } finally { CredFree(p); } }
            using (WindowsIdentity.Impersonate(claude.DangerousGetHandle())) {
                foreach (string line in now) { string name = line.Substring(0, line.LastIndexOf('|')), before; if (was.TryGetValue(name, out before) && line.EndsWith("|" + before)) continue; var c = all[name]; CredWrite(ref c, 0); }
                foreach (string name in was.Keys.Where(k => !all.ContainsKey(k))) CredDelete(name, 1, 0); }
        } finally { foreach (IntPtr b in blobs) Marshal.FreeHGlobal(b); } return now;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredEnumerate(string filter, int flags, out int n, out IntPtr all);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWrite(ref Cred c, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredDelete(string target, int kind, int flags);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr p);
}
