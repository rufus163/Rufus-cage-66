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
        var was = copied.Select(c => c.Split('|')).Where(c => c.Length == 2).GroupBy(c => c[0]).ToDictionary(g => g.Key, g => g.Last()[1]); var now = new List<string>(); var all = open ? In(home) : new List<string>();
        foreach (string f in all) {
            byte[] b; try { b = File.ReadAllBytes(Path.Combine(home, f)); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } b = Mine(f, b, home, there); string mark = Mark(b), before; now.Add(f + "|" + mark); if (was.TryGetValue(f, out before) && before == mark) continue;
            As(claude, () => { string to = Path.Combine(there, f); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.WriteAllBytes(to, b); });
        }
        foreach (string f in was.Keys.Where(k => !all.Contains(k))) As(claude, () => File.Delete(Path.Combine(there, f))); return now;
    }
    /// The settings of ssh may name keys by their place in your folder: in the copy they are in Claude's
    public static byte[] Mine(string file, byte[] b, string home, string there) {
        if (file != @".ssh\config") return b; string s = Encoding.UTF8.GetString(b);
        foreach (Func<string, string> way in new Func<string, string>[] { x => x, x => x.Replace('\\', '/'), x => "/" + char.ToLowerInvariant(x[0]) + x.Substring(2).Replace('\\', '/') }) s = Regex.Replace(s, Regex.Escape(way(home + @"\.ssh")), way(there + @"\.ssh").Replace("$", "$$"), RegexOptions.IgnoreCase);
        return Encoding.UTF8.GetBytes(s);
    }
    static string Mark(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b), 0, 16).Replace("-", ""); }
    static void As(SafeHandle who, Action f) { using (WindowsIdentity.Impersonate(who.DangerousGetHandle())) try { f(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
