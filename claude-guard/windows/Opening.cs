// Your files, opened to Claude's account and to nobody else: one line in the permissions of each file and folder says what Claude may do
// there. Windows can do that by itself, but needs many minutes for a whole user folder. This needs seconds, as it sets many files at once
// and works out each kind of permissions only one time. Taken back the same way, everything is as it was.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

static class Opening {
    /// Reading; and changing, making and deleting too; and everything there is
    public const int Read = 0x1200A9, Use = 0x1301BF, All = 0x1F01FF;

    /// Allows this to Claude's account in a folder (or for one file) and everything below, or refuses all of it there. 0: no longer. `done`: how many, and how many could not be changed
    /// `giver`: who gives it. What is closed to them in there stays closed: this has the rights of Windows itself, and whoever asks has not
    public static void Allow(string root, SecurityIdentifier sid, int access, Action<int, int> done = null, Func<bool> stop = null, SecurityIdentifier giver = null) { Tree(root, sid, false, access, done, stop, access == 0 ? null : giver); }
    public static void Refuse(string root, SecurityIdentifier sid, bool on, Action<int, int> done = null, Func<bool> stop = null) { Tree(root, sid, true, on ? All : 0, done, stop, null); }
    static void Tree(string root, SecurityIdentifier sid, bool refuse, int access, Action<int, int> done, Func<bool> stop, SecurityIdentifier giver) {
        root = root.TrimEnd('\\'); int attributes = GetFileAttributes(Long(root)); if (attributes == -1 || (attributes & 0x400) != 0) return; bool isFolder = (attributes & 0x10) != 0;
        var known = new ConcurrentDictionary<string, byte[]>(); int left = 1, all = 1, failed = One(root, isFolder, sid, refuse, access, true, known, null) == false ? 1 : 0; if (isFolder) using (var todo = new BlockingCollection<string>(new ConcurrentStack<string>())) {
            todo.Add(root); var hands = Enumerable.Range(0, Math.Min(16, Math.Max(2, Environment.ProcessorCount))).Select(i => new Thread(() => {
                foreach (string folder in todo.GetConsumingEnumerable()) {
                    try { if (stop == null || !stop()) foreach (var f in In(folder)) {
                        // a link leads to somewhere else: what is there has its own permissions
                        if ((f.attributes & 0x400) != 0 && (f.r0 & 0x20000000) != 0) continue; string p = folder + "\\" + f.name; bool below = (f.attributes & 0x10) != 0;
                        bool? well = One(p, below, sid, refuse, access, false, known, giver); if (well == null) continue; if (well == false) Interlocked.Increment(ref failed); int n = Interlocked.Increment(ref all); if (n % 1000 == 0 && done != null) done(n, failed); if (below) { Interlocked.Increment(ref left); todo.Add(p); }
                    } } catch (Exception) { Interlocked.Increment(ref failed); }
                    if (Interlocked.Decrement(ref left) == 0) todo.CompleteAdding();
                }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }).ToList(); hands.ForEach(t => t.Start()); hands.ForEach(t => t.Join());
        } if (done != null) done(all, failed);
    }
    /// Null: it stays closed, and so does what is in it
    static bool? One(string path, bool folder, SecurityIdentifier sid, bool refuse, int access, bool first, ConcurrentDictionary<string, byte[]> known, SecurityIdentifier giver) {
        using (var h = Win.CreateFile(Long(path), 0x60000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) {
            if (h.IsInvalid) return Marshal.GetLastWin32Error() == 2; var was = Win.Security(h); if (was == null) return false; string key = (folder ? "d" : "f") + Convert.ToBase64String(was); byte[] now;
            if (first || !known.TryGetValue(key, out now)) { now = !first && giver != null && !Theirs(was, giver) ? Closed : Made(was, folder, sid, refuse, access, first) ?? new byte[0]; if (!first) known[key] = now; } if (now == Closed) return null; return now.Length == 0 || Win.Security(h, now);
        }
    }
    static readonly byte[] Closed = new byte[1];
    /// Whether something in a folder that `giver` gives is theirs to use as well. What has the permissions of the folder above is; what has some of its own has to say so
    public static bool Theirs(byte[] was, SecurityIdentifier giver) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return true; Func<CommonAce, bool> about = a => a.SecurityIdentifier == giver || a.SecurityIdentifier.Value == "S-1-1-0" || a.SecurityIdentifier.Value == "S-1-5-11" || a.SecurityIdentifier.Value == "S-1-5-32-545" || a.SecurityIdentifier.Value == "S-1-5-4"; var lines = acl.OfType<CommonAce>().Where(about).ToList();
        return !lines.Any(a => a.AceQualifier == AceQualifier.AccessDenied) && ((sd.ControlFlags & ControlFlags.DiscretionaryAclProtected) == 0 || lines.Any(a => a.AceQualifier == AceQualifier.AccessAllowed && (a.AccessMask & Mine) == Mine));
    }
    /// Reading and changing, which you need to have in a folder yourself to give it to Claude
    public const int Mine = 0x1201BF;
    /// The same permissions with this one line for `sid`, and no other of its kind. `first`: it begins here, and comes from the folder above otherwise. Null: it is so already
    public static byte[] Made(byte[] was, bool folder, SecurityIdentifier sid, bool refuse, int access, bool first) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return null; var before = new byte[acl.BinaryLength]; acl.GetBinaryForm(before, 0); var kind = refuse ? AceQualifier.AccessDenied : AceQualifier.AccessAllowed;
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid && a.AceQualifier == kind) acl.RemoveAce(i); }
        // one that does not take over from the folder above has it as its own
        bool own = first || (sd.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0; if (access != 0) {
            int from = 0; while (from < acl.Count && (acl[from].AceFlags & AceFlags.Inherited) == 0) from++;
            acl.InsertAce(refuse ? own ? 0 : from : own ? from : acl.Count, new CommonAce((folder ? AceFlags.ContainerInherit | AceFlags.ObjectInherit : AceFlags.None) | (own ? AceFlags.None : AceFlags.Inherited), kind, access, sid, false, null)); }
        return Win.Changed(sd, before);
    }
    /// What the line for `sid` that begins here says; 0: there is none
    public static int Has(string path, SecurityIdentifier sid, bool refuse) {
        using (var h = Win.CreateFile(Long(path), 0x20000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { var was = h.IsInvalid ? null : Win.Security(h); var acl = was == null ? null : new RawSecurityDescriptor(was, 0).DiscretionaryAcl; return acl == null ? 0 : acl.OfType<CommonAce>().Where(a => a.SecurityIdentifier == sid && a.AceQualifier == (refuse ? AceQualifier.AccessDenied : AceQualifier.AccessAllowed)).Select(a => a.AccessMask).FirstOrDefault(); }
    }
    // ---------- folders on your drives whose permissions name you alone ----------
    static readonly string[] Common = { "S-1-1-0", "S-1-5-11", "S-1-5-32-545" };
    /// What these accounts may do there, by the lines that allow it. -1: a line refuses one of them something
    /// What these permissions allow to Claude's account, by its own name or as anybody. Everything, if there are none
    public static int Can(byte[] permissions, SecurityIdentifier claude) { var acl = new RawSecurityDescriptor(permissions, 0).DiscretionaryAcl; return acl == null ? All : May(acl, new HashSet<string>(Common) { claude.Value }); }
    static int May(RawAcl acl, HashSet<string> who) {
        int all = 0; foreach (var a in acl.OfType<CommonAce>()) { if ((a.AceFlags & AceFlags.InheritOnly) != 0 || !who.Contains(a.SecurityIdentifier.Value)) continue; if (a.AceQualifier == AceQualifier.AccessDenied) return -1; int m = a.AccessMask; if (a.AceQualifier != AceQualifier.AccessAllowed) continue;
            if ((m & 0x10000000) != 0) m |= All; if ((m & int.MinValue) != 0) m |= 0x120089; if ((m & 0x40000000) != 0) m |= 0x120116; if ((m & 0x20000000) != 0) m |= 0x1200A0; all |= m & All; } return all;
    }
    /// Claude's programs may pass through no folder that is closed to them (see Less in Win.cs). So the folders above one that was given
    /// let them pass: nothing more, not even to see what else is in them. That is what Windows lets every ordinary program do anywhere.
    /// Returns the folders that got that line
    public const int Through = 0x1000A0;
    public static List<string> Above(string folder, SecurityIdentifier sid) {
        var got = new List<string>(); string at; try { at = Path.GetDirectoryName(Path.GetFullPath(folder).TrimEnd('\\')); } catch (Exception) { return got; }
        for (; at != null; at = Path.GetDirectoryName(at)) using (var h = Win.CreateFile(Long(at), 0x60000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) {
            var was = h.IsInvalid ? null : Win.Security(h); var acl = was == null ? null : new RawSecurityDescriptor(was, 0).DiscretionaryAcl; if (acl == null) continue;
            int its = May(acl, new HashSet<string>(Common) { sid.Value }); if (its == -1 || (its & 0x20) != 0) continue;           // refused on purpose, or it can pass already
            var b = Win.Allow(was, sid, Through); if (b != null && Win.Security(h, b)) got.Add(at);
        }
        return got;
    }
    /// And taken back, if the line is still the one from above
    public static void NoPass(string at, SecurityIdentifier sid) { if (Has(at, sid, false) != Through) return; using (var h = Win.CreateFile(Long(at), 0x60000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { var was = h.IsInvalid ? null : Win.Security(h); var b = was == null ? null : Win.Allow(was, sid, 0); if (b != null) Win.Security(h, b); } }
    /// Whether `you` can read and change there, as somebody who sits at this PC, and Claude's account cannot
    public static bool Lonely(byte[] permissions, SecurityIdentifier you, SecurityIdentifier claude) {
        var acl = new RawSecurityDescriptor(permissions, 0).DiscretionaryAcl; if (acl == null) return false; int yours = May(acl, new HashSet<string>(Common) { you.Value, "S-1-5-4" }), its = May(acl, new HashSet<string>(Common) { claude.Value });
        return yours != -1 && its != -1 && (yours & Mine) == Mine && (its & Mine) != Mine;
    }
    /// Such folders in the first levels of a drive, each without what is below it. `skip`: folders that are left alone, with all that is in them
    public static List<string> Lonely(string drive, SecurityIdentifier you, SecurityIdentifier claude, Func<string, bool> skip, int deep = 3, int seconds = 6) {
        var found = new List<string>(); var clock = System.Diagnostics.Stopwatch.StartNew(); var level = new List<string> { drive.TrimEnd('\\') };
        for (int d = 1; d <= deep && level.Count > 0; d++) { var next = new List<string>(); foreach (string folder in level) { if (clock.ElapsedMilliseconds > seconds * 1000) return found;
                foreach (var f in In(folder)) { if ((f.attributes & 0x10) == 0 || (f.attributes & 0x400) != 0 || (f.attributes & 6) == 6) continue; string p = folder + "\\" + f.name; if (skip(p)) continue;
                    using (var h = Win.CreateFile(Long(p), 0x20000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { var was = h.IsInvalid ? null : Win.Security(h); if (was == null) continue; if (Lonely(was, you, claude)) found.Add(p); else next.Add(p); } } }
            level = next; }
        return found;
    }

    /// Paths may be longer than old Windows programs can
    static string Long(string p) { return p.StartsWith(@"\\") ? p : @"\\?\" + p; }
    static readonly IntPtr None = (IntPtr)(-1);
    /// What is in a folder, as fast as Windows can say it. Nothing if it cannot be opened
    static IEnumerable<Entry> In(string folder) { Entry f; IntPtr h = FindFirstFileEx(Long(folder + "\\*"), 1, out f, 0, IntPtr.Zero, 2); if (h == None) yield break; try { do if (f.name != "." && f.name != "..") yield return f; while (FindNextFile(h, out f)); } finally { FindClose(h); } }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)] struct Entry { public int attributes; public long made, used, written; public int high, low, r0, r1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string old; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileEx(string what, int level, out Entry f, int how, IntPtr r, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFile(IntPtr h, out Entry f);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetFileAttributes(string path);
}

/// Which of your files are opened, how far, and which stay closed
class Yours {
    readonly SecurityIdentifier sid; readonly string home; public Action<string> Say = s => { }; public Action<int> Far = n => { }; public Func<bool> Stop = () => false; int before;
    /// One that was not finished, because Windows was turned off, say: it is done again from its beginning. `Begin`: told which one is being done, and null once it is done
    public string Unfinished; public Action<string> Begin = p => { };
    public Yours(SecurityIdentifier sid, string home) { this.sid = sid; this.home = home.TrimEnd('\\'); }
    static readonly SecurityIdentifier Maker = new SecurityIdentifier("S-1-3-0");
    /// Listing your folder, and making new things in it
    const int Look = 0x1200AF;

    /// What Claude may do with one thing that is directly in your user folder. Programs start from some of these places by themselves: something
    /// planted there would run without the wall, so Claude can only read them. Windows' `ssh` refuses your keys if anybody else may read them, so that
    /// folder is left alone, and Claude gets a copy (see Copies.cs)
    public static int Rights(string name, bool folder, bool keys) {
        if (Same(name, ".ssh") || name.StartsWith("ntuser", StringComparison.OrdinalIgnoreCase)) return 0; if (!keys && Secret.Any(s => Same(s, name))) return 0;
        return name.StartsWith(".") || name.StartsWith("_") || Same(name, "AppData") || Same(name, "scoop") ? Opening.Read : Opening.Use;
    }
    /// Keys, logins and history: what the switch closes, below your user folder
    public static readonly string[] Secret = (".aws|.azure|.gnupg|.kube|.docker|.git-credentials|.netrc|_netrc|.npmrc|.pypirc|.pgpass|.password-store|.bash_history|.python_history|.node_repl_history|.lesshst|.config\\gh|.config\\gcloud|.cargo\\credentials.toml|" +
        @"AppData\Roaming\GitHub CLI|AppData\Roaming\gcloud|AppData\Roaming\gnupg|AppData\Roaming\Microsoft\Windows\PowerShell\PSReadLine|AppData\Local\Microsoft\Windows\History|AppData\Local\Microsoft\Windows\WebCache|AppData\Local\Microsoft\Windows\INetCookies|" +
        @"AppData\Local\Google\Chrome|AppData\Local\Google\Chrome Beta|AppData\Local\Microsoft\Edge|AppData\Local\BraveSoftware|AppData\Local\Vivaldi|AppData\Local\Chromium|AppData\Local\Thorium|AppData\Local\Mozilla|AppData\Roaming\Mozilla|AppData\Roaming\Opera Software|AppData\Local\360Chrome|AppData\Local\360ChromeX|AppData\Roaming\360se6|AppData\Local\Tencent\QQBrowser|AppData\Local\SogouExplorer|AppData\Roaming\KeePass|AppData\Local\1Password|AppData\Local\Bitwarden|AppData\Roaming\Bitwarden|AppData\Roaming\Thunderbird|AppData\Local\Thunderbird").Split('|');
    /// Closed whatever you choose: passwords that Windows keeps, encrypted for you alone. Claude could do nothing with them, and nobody should have them to try
    static readonly string[] Never = @"AppData\Roaming\Microsoft\Credentials|AppData\Roaming\Microsoft\Protect|AppData\Roaming\Microsoft\Crypto|AppData\Roaming\Microsoft\Vault|AppData\Local\Microsoft\Credentials|AppData\Local\Microsoft\Vault".Split('|');
    /// Folders in which programs look when they start, although they are among your documents
    static readonly string[] Starts = { @"Documents\WindowsPowerShell", @"Documents\PowerShell", @"OneDrive\Documents\WindowsPowerShell", @"OneDrive\Documents\PowerShell" };
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static bool There(string p) { return Directory.Exists(p) || File.Exists(p); }
    void Count(int n, int failed) { Far(before + n); }
    void Tree(string p, int access) { Begin(p); int last = 0; Opening.Allow(p, sid, access, (n, bad) => { last = n; Count(n, bad); if (bad > 0 && n % 1000 != 0) Say("not changed: " + bad + " of " + n); }, Stop); before += last; if (!Stop()) Begin(null); }
    void Shut(string p, bool on) { Begin(p); int last = 0; Opening.Refuse(p, sid, on, (n, bad) => { last = n; Count(n, bad); if (bad > 0 && n % 1000 != 0) Say("not closed: " + bad + " of " + n); }, Stop); before += last; if (!Stop()) Begin(null); }
    bool Again(string p) { return Unfinished != null && Same(Unfinished, p); }

    /// Opens what is not open yet, and closes what is to be closed. Quick when there is nothing to do. `keys`: whether keys, logins and history are open; `closed`: what stays closed in any case;
    /// `was`: what is closed now. Returns what is closed after it
    public List<string> Open(bool keys, IEnumerable<string> closed, IEnumerable<string> was) {
        before = 0; Folder(true); if (Directory.Exists(home)) foreach (string p in Directory.GetFileSystemEntries(home)) {
            string name = Path.GetFileName(p); FileAttributes a; try { a = File.GetAttributes(p); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } if ((a & FileAttributes.ReparsePoint) != 0 && !name.StartsWith("OneDrive")) continue;
            int want = Rights(name, (a & FileAttributes.Directory) != 0, keys); if (!Stop() && (Again(p) || Opening.Has(p, sid, false) != want)) Tree(p, want);
        }
        var shut = closed.Concat(Never.Select(s => Path.Combine(home, s))).Concat(Starts.Select(s => "!" + Path.Combine(home, s))).ToList(); if (!keys) shut.AddRange(Secret.Where(s => s.Contains("\\")).Select(s => Path.Combine(home, s))); shut = shut.Where(s => There(s.TrimStart('!'))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string s in was.Where(w => !shut.Contains(w, StringComparer.OrdinalIgnoreCase) && !w.StartsWith("!"))) Shut(s, false);
        foreach (string s in shut) if (s.StartsWith("!")) { string p = s.Substring(1); if (!Stop() && (Again(p) || Opening.Has(p, sid, false) != Opening.Read)) Tree(p, Opening.Read); } else if (!Stop() && (Again(s) || Opening.Has(s, sid, true) != Opening.All)) Shut(s, true);
        return shut;
    }
    /// Everything as it was
    public void Close(IEnumerable<string> was) {
        before = 0; foreach (string s in was) { string p = s.TrimStart('!'); if (There(p)) Shut(p, false); } if (Directory.Exists(home)) foreach (string p in Directory.GetFileSystemEntries(home)) if (Opening.Has(p, sid, false) != 0) Tree(p, 0); Folder(false);
    }
    /// Your user folder itself: Claude may look into it and make something new there, and what it makes is its own to use. Nothing below takes that over by itself
    void Folder(bool on) {
        using (var h = Win.CreateFile(home, 0x60000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { var was = h.IsInvalid ? null : Win.Security(h); if (was == null) return; var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return; var old = new byte[acl.BinaryLength]; acl.GetBinaryForm(old, 0);
            for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && (a.SecurityIdentifier == sid || a.SecurityIdentifier == Maker && a.AccessMask == Opening.Use)) acl.RemoveAce(i); }
            if (on) { int from = 0; while (from < acl.Count && (acl[from].AceFlags & AceFlags.Inherited) == 0) from++; acl.InsertAce(from, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, Look, sid, false, null)); acl.InsertAce(from + 1, new CommonAce(AceFlags.ContainerInherit | AceFlags.ObjectInherit | AceFlags.InheritOnly, AceQualifier.AccessAllowed, Opening.Use, Maker, false, null)); }
            var b = Win.Changed(sd, old); if (b != null) Win.Security(h, b); }
    }
}
