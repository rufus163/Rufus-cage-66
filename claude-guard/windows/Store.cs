// Where the things are that take space: the Claude app, Claude Code, and the folder of the account that Claude runs in, with all its data. On Windows' own drive they are
// where Windows puts such things. If you choose another drive they are in one folder there, and only what Windows itself needs stays: this small program, its settings, and
// the account's part of the registry. Moving is done by the service while Claude is closed: first everything is copied, then the new place counts, then the old one goes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

static class Store {
    /// No space in the name, as some programs cannot take one in the path of their home. And what is in it
    const string Name = "ClaudeGuard", House = "Account"; static readonly string[] Programs_ = { "Claude", "Claude Code" };
    /// For some programs their home is not what a variable says but what Windows says, and that stays on its drive. Their folders there are links to the other drive. (Windows' ssh, Java, .NET, pip, uv, Edge)
    static readonly string[] Joined = { ".ssh", ".m2", ".gradle", ".nuget", @"AppData\Local\NuGet", @"AppData\Local\pip", @"AppData\Local\uv", @"AppData\Roaming\uv", @"AppData\Local\Microsoft\Edge" };
    /// What Windows keeps in the account's folder for itself, and what it makes there for everybody
    static readonly string[] Windows_ = { "Microsoft", "Packages", "ConnectedDevicesPlatform", "Publishers", "Comms", "VirtualStore", "PeerDistRepub", "PlaceholderTileLogoFolder", "D3DSCache" }, Usual = { "3D Objects", "Contacts", "Desktop", "Documents", "Downloads", "Favorites", "Links", "Music", "OneDrive", "Pictures", "Saved Games", "Searches", "Videos" };
    static readonly string[] Caches = { "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache" };

    /// The folder on the other drive. Null: all is on Windows' own drive
    public static string Place { get { return Kept.Text("place"); } }
    public static string Programs { get { return Place ?? Program.Folder; } }
    public static string Own { get { return Path.GetPathRoot(Environment.SystemDirectory).Substring(0, 2); } }
    public static string Drive { get { return Place == null ? Own : Place.Substring(0, 2); } }

    // ---------- which drives ----------
    /// The Claude app and its next version while that is unpacked, two copies of Claude Code, and room for data
    const long Room = 5L << 30;
    /// The drives of this PC besides Windows' own, built in or always plugged in
    public static List<string> Others() { return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name.Substring(0, 2)).Where(d => !Same(d, Own)).ToList(); }
    /// Null, or why it cannot be on a drive
    public static string Wrong(string drive, bool room = true) {
        if (!Regex.IsMatch(drive ?? "", "^[A-Za-z]:$")) return "it is not a drive"; try { var d = new DriveInfo(drive); if (d.DriveType != DriveType.Fixed) return "it can be unplugged"; if (!d.IsReady) return "it is locked or not ready"; if (d.DriveFormat != "NTFS" && d.DriveFormat != "ReFS") return "it has no permissions for each folder (" + d.DriveFormat + ")"; return !room || Same(drive, Drive) || d.AvailableFreeSpace >= Room ? null : "it has less than " + Size(Room) + " free"; } catch (IOException e) { return e.Message; } catch (UnauthorizedAccessException e) { return e.Message; }
    }
    public static long Free(string drive) { try { return new DriveInfo(drive).AvailableFreeSpace; } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } }
    public static string Size(long n) { return n >= 1L << 40 ? (n / (double)(1L << 40)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " TB" : (n >> 30) + " GB"; }
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    /// It is moved at the next check. Throws if that drive cannot be used
    public static void Want(string drive) { drive = (drive ?? "").ToUpperInvariant().TrimEnd('\\'); string no = Same(drive, Drive) ? null : Wrong(drive); if (no != null) throw new InvalidOperationException("Drive " + drive + " cannot be used: " + no + "."); Kept.Text("drive", drive); Kept.Text("move", Same(drive, Drive) ? null : drive); }
    /// The drive that it is on, if it is not there now: it can be unplugged or locked, and then another one can have got its letter. Null: all is well
    public static string Gone { get { if (Place == null) return null; string home = Path.Combine(Place, House); try { if (new DriveInfo(Drive).IsReady && Directory.Exists(Place) && (Directory.Exists(home) || !(Kept.Text("housed") ?? "").StartsWith(home + "|", StringComparison.OrdinalIgnoreCase))) return null; } catch (IOException) { } catch (UnauthorizedAccessException) { } return Drive; } }

    // ---------- the folder of Claude's account ----------
    /// Where Claude's account has its files. `windows`: the folder that Windows made for it
    public static string Home(SecurityIdentifier sid, string windows) {
        if (Place == null) return windows; string home = Path.Combine(Place, House); Settle(home, sid);      // the folder itself is only made when things are moved there, never in passing
        foreach (string j in Joined) {
            string at = Path.Combine(windows, j), to = Path.Combine(home, j); Directory.CreateDirectory(to); if (Directory.Exists(at)) { if (Link(at) || Directory.EnumerateFileSystemEntries(at).Any()) continue; Directory.Delete(at); }
            Directory.CreateDirectory(Path.GetDirectoryName(at)); Shell("mklink /j \"!A!\" \"!B!\"", at, to);
        } return home;
    }
    /// The variables by which nearly every program finds the folder of its account
    public static void Tell(IDictionary<string, string> v, string home) {
        v["USERPROFILE"] = home; v["HOMEDRIVE"] = home.Substring(0, 2); v["HOMEPATH"] = home.Substring(2); v["APPDATA"] = home + @"\AppData\Roaming"; v["LOCALAPPDATA"] = home + @"\AppData\Local"; v["TEMP"] = v["TMP"] = home + @"\AppData\Local\Temp";
    }
    /// Variables of the account that still lead to where its files were, such as a program that Claude has put into its PATH. What Windows itself keeps there stays
    public static void Follow(IDictionary<string, string> v, string home, string windows) {
        foreach (string was in Kept.List("homes").Concat(new[] { windows }).Where(h => !Same(h, home)).Distinct(StringComparer.OrdinalIgnoreCase)) foreach (string k in v.Keys.ToList()) v[k] = Followed(v[k], was, home);
    }
    public static string Followed(string s, string was, string now) { return Regex.Replace(s, Regex.Escape(was) + @"(?=[\\;""]|$)(?!\\AppData\\Local\\Microsoft\\WindowsApps)", now.Replace("$", "$$"), RegexOptions.IgnoreCase); }
    static bool Link(string p) { return (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0; }
    static void Settle(string home, SecurityIdentifier sid) {
        string mark = home + "|" + sid.Value; if (Directory.Exists(home) && Kept.Text("housed") == mark) return;
        Make(home, sid); Win.Mark(home, false, Wall.Trust); foreach (string d in new[] { @"AppData\Local\Temp", @"AppData\LocalLow", @"AppData\Roaming" }) Directory.CreateDirectory(Path.Combine(home, d)); Wall.Gently(home); Kept.Text("housed", mark);
    }
    /// A folder that only Windows and administrators can change. Others can use the programs in it, or only Claude's account has the use of it
    static void Make(string dir, SecurityIdentifier claude) {
        var s = new DirectorySecurity(); s.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)" + (claude == null ? "(A;OICI;0x1200a9;;;BU)" : "(A;OICI;FA;;;" + claude.Value + ")"));
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir, s); else if (Link(dir)) throw new IOException(dir + " leads somewhere else."); else Directory.SetAccessControl(dir, s);
    }

    // ---------- moving ----------
    public static bool Moves { get { return Kept.Text("move") != null; } }
    /// Null: it is where it should be. Otherwise why not, and it stays where it was. While Claude is closed, and the wall down.
    /// The order matters, as the PC can lose its power at any moment: what is at the new place is noted before it is made. It counts only when all of it is there, has been compared, and
    /// has reached the disk. Only then is what is at the old place noted for deletion
    public static string Move(Action<string> phase, Action<string> say) {
        string to = Kept.Text("move"), old = Place, root = null, windows = null; if (to == null) return null; if (Same(to, Drive)) { Kept.Text("move", null); return null; } bool own = Same(to, Own), begun = false; var clock = Stopwatch.StartNew();
        try {
            Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeCreateSymbolicLinkPrivilege"); if (Gone != null) throw new IOException("drive " + Gone + " is not there now");
            // a move that was cut off goes on where it was, and one to yet another drive is cleared away
            root = own ? null : Kept.Text("moving"); if (Kept.Text("moving") != null && (root == null || !Same(root.Substring(0, 2), to))) { Drop(Kept.Text("moving")); Kept.Text("moving", null); root = null; }
            string no = Wrong(to, root == null); if (no != null) throw new IOException(no); var sid = Account.Sid(Wall.Name); windows = Account.Home(sid); if (windows != null && !Directory.Exists(windows)) windows = null;
            // what is still to be deleted at that place would mix with what comes now
            foreach (string p in Kept.List("old").Where(p => Same(p.Substring(0, 2), to) && !Same(p, root)).ToList()) { if (Ours(p) ? !Remove(p) : !Away(p)) throw new IOException(p + " from before is still in use"); Kept.List("old", Kept.List("old").Where(q => q != p)); }
            if (windows != null) Unjoin(windows); if (own) { if (Kept.Text("had") == null) Kept.Text("had", "-\n" + string.Join("\n", Present(windows))); } else { if (root == null) root = Unused(to); Kept.Text("moving", root); } Kept.Flush(); begun = true;
            string from = old == null ? windows : Path.Combine(old, House), there = own ? windows : Path.Combine(root, House); bool data = from != null && there != null && Directory.Exists(from); var not = data ? Without(from, old == null) : new List<string>();
            var steps = Programs_.Select(p => new[] { Path.Combine(old ?? Program.Folder, p), Path.Combine(root ?? Program.Folder, p) }).Where(s => Directory.Exists(s[0])).ToList(); var more = !data || old != null ? new List<string[]>() : Joined.Where(j => j.Contains(@"\Microsoft\")).Select(j => new[] { Path.Combine(from, j), Path.Combine(there, j) }).Where(s => Directory.Exists(s[0])).ToList();
            // is there room for it? What is there already from a move that was cut off counts as well
            long need = steps.Concat(more).Sum(s => Bytes(s[0], none) - Bytes(s[1], none)) + (data ? Bytes(from, not) - (own ? 0 : Bytes(there, none)) : 0); if (Free(to) < need + (1L << 30)) throw new IOException("it needs " + Size(need + (2L << 30) - 1) + ", and " + Size(Free(to)) + " are free");
            phase("Moving Claude to drive " + to + ", this once"); if (!own) Make(root, null); foreach (var s in steps) Copy(s[0], s[1], none);
            if (data) { if (!own) Settle(there, sid); phase("Moving Claude's data to drive " + to + ", this once"); Copy(from, there, not); foreach (var s in more) Copy(s[0], s[1], none); int links = Links(from, there, not, from, there, say); if (links > 0) say(links + " links in there lead to the new place"); Paths(there, from, say); }
            phase("Checking what was moved"); foreach (var s in steps.Concat(more)) Compare(s[0], s[1], none); if (data) Compare(from, there, not);
            using (var h = Win.CreateFile(@"\\.\" + to, 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) if (h.IsInvalid || !FlushFileBuffers(h)) throw new IOException("Windows could not write it to the drive");
            if (from != null) Kept.List("homes", Kept.List("homes").Concat(new[] { from })); Kept.List("old", Kept.List("old").Where(p => own ? !Same(p.Substring(0, 2), Own) : !Same(p, root))); Kept.Text("from", old ?? Own); Kept.Flush();
            Kept.Text("place", root); Kept.Text("move", null); Kept.Text("moving", null); Kept.Text("had", null); Kept.Flush(); say("moved to drive " + to + " in " + clock.ElapsedMilliseconds / 1000 + " s"); return null;      // from here on the new one counts
        } catch (Exception e) {
            // back to how it was: what was made at the new place is noted for deletion, and nothing else that is there
            say("moving: " + e); try { if (root != null) Drop(root); else if (own && begun) { var had = Kept.List("had"); foreach (string p in Present(windows).Except(had, StringComparer.OrdinalIgnoreCase)) Drop(p); } Kept.Text("had", null); Kept.Text("move", null); Kept.Text("moving", null); Kept.Flush(); } catch (Exception x) { say("putting it back: " + x.Message); } return e.Message;
        }
    }
    static void Drop(string p) { Kept.List("old", Kept.List("old").Concat(new[] { p })); }
    static bool Ours(string p) { return Regex.IsMatch(p, @"^[A-Za-z]:\\" + Name + @"\d*$"); }
    /// What there is of it where Windows puts such things
    static IEnumerable<string> Present(string windows) { return Programs_.Select(p => Path.Combine(Program.Folder, p)).Where(Directory.Exists).Concat(windows == null || !Directory.Exists(windows) ? new string[0] : Left(windows)); }
    /// A name for the folder that is not taken: what is in one that is there already is not ours
    static string Unused(string drive) { for (int i = 1; ; i++) { string p = drive + "\\" + Name + (i == 1 ? "" : "" + i); if (!File.Exists(p) && (!Directory.Exists(p) || !Link(p) && !Directory.EnumerateFileSystemEntries(p).Any())) return p; } }
    static void Copy(string from, string to, ICollection<string> not) {
        // Windows' own program for it: with long paths, also what only its owner may read, and each file keeps its owner. Links it leaves to us (see Links). What it answers is below 8 if all went well
        if (!Directory.Exists(from)) return; string said = Ways.Run(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), "\"" + from + "\" \"" + to + "\" /e /b /xj /is /copy:DATO /dcopy:DAT /mt:16 /r:2 /w:1 /np /nfl /ndl /njh /njs /xf " + string.Join(" ", Never) + (not.Count == 0 ? "" : " /xd " + string.Join(" ", not.Select(n => "\"" + n + "\""))), 7200); var m = Regex.Match(said, @"^code (\d+)"); int code;
        said = Regex.Replace(said, @"\s+", " "); if (!m.Success || !int.TryParse(m.Groups[1].Value, out code) || code >= 8) throw new IOException("not everything could be copied. " + said.Substring(0, Math.Min(300, said.Length)));
    }
    /// Files that are not taken along: Windows' own, and what is only there for a moment
    static readonly string[] Never = { "ntuser*", "UsrClass*", "desktop.ini", "lockfile", "old-*.exe", "new.exe", "new.msix" }; static readonly string[] none = { };
    static bool Skip(string name) { return Regex.IsMatch(name, @"^(ntuser.*|UsrClass.*|desktop\.ini|lockfile|old-.*\.exe|new\.exe|new\.msix)$", RegexOptions.IgnoreCase); }
    /// Folders that are not taken along: what Windows keeps there for itself, and what the app makes anew
    static List<string> Without(string from, bool windows) {
        var no = new List<string> { @"AppData\Local\Temp" }; if (windows) foreach (string a in new[] { "Local", "LocalLow", "Roaming" }) no.AddRange(Windows_.Select(w => @"AppData\" + a + "\\" + w));
        string app = @"AppData\Roaming\Claude"; var bases = new List<string> { app }; string parts = Path.Combine(from, app, "Partitions"); if (Directory.Exists(parts)) bases.AddRange(Directory.GetDirectories(parts).Select(p => app + @"\Partitions\" + Path.GetFileName(p))); foreach (string b in bases) no.AddRange(Caches.Select(c => b + "\\" + c));
        return no.Select(n => Path.Combine(from, n)).Where(Directory.Exists).ToList();
    }
    /// Goes through a folder, past what is left out, and not into links. `f`: the path below that folder, its size (-1: a folder, -2: a link), and how it is marked
    static void Walk(string root, string below, ICollection<string> not, Action<string, long, FileAttributes> f) {
        foreach (var x in new DirectoryInfo(@"\\?\" + Path.Combine(root, below)).EnumerateFileSystemInfos()) {
            string p = Path.Combine(below, x.Name); if (not.Contains(Path.Combine(root, p), StringComparer.OrdinalIgnoreCase)) continue; bool dir = (x.Attributes & FileAttributes.Directory) != 0;
            if ((x.Attributes & FileAttributes.ReparsePoint) != 0 && Reparse.Leads(Path.Combine(root, p))) f(p, -2, x.Attributes); else if (dir) { f(p, -1, x.Attributes); Walk(root, p, not, f); } else if (!Skip(x.Name)) f(p, ((FileInfo)x).Length, x.Attributes);
        }
    }
    static long Bytes(string root, ICollection<string> not) { long n = 0; if (Directory.Exists(root)) Walk(root, "", not, (p, size, a) => { if (size > 0) n += size + 4096; }); return n; }
    /// Throws if a file is missing at the new place, or has another size. Lists in which paths were changed are the exception
    static void Compare(string from, string to, ICollection<string> not) {
        int files = 0; string first = null; Walk(from, "", not, (p, size, a) => { if (size < 0) return; files++; var n = new FileInfo(@"\\?\" + Path.Combine(to, p)); if (first == null && (!n.Exists || n.Length != size && !p.EndsWith(".json", StringComparison.OrdinalIgnoreCase))) first = p; }); if (first != null) throw new IOException("after copying, " + first + " is not the same as before");
    }
    /// Links in there are made again: one that leads to something in the folder that moves leads to the new place. Windows' own ones, which stand for older names of folders, are there already
    static int Links(string root, string there, ICollection<string> not, string was, string now, Action<string> say) {
        int n = 0; var mine = new HashSet<string>(Joined, StringComparer.OrdinalIgnoreCase); Walk(root, "", not, (p, size, a) => {
            if (size != -2 || (a & FileAttributes.System) != 0 || mine.Contains(p)) return; string to = Path.Combine(there, p); if (Directory.Exists(@"\\?\" + to) || File.Exists(@"\\?\" + to)) return;
            try { Reparse.Again(Path.Combine(root, p), to, (a & FileAttributes.Directory) != 0, t => Inside(t, was) ? now + t.Substring(was.Length) : t); n++; } catch (Exception e) { say("a link could not be made again: " + e.Message); }
        }); return n;
    }
    static bool Inside(string p, string dir) { return p.StartsWith(dir, StringComparison.OrdinalIgnoreCase) && (p.Length == dir.Length || p[dir.Length] == '\\'); }
    /// The lists of the app and of Claude Code in which paths stand: plugins, projects, scheduled tasks, sessions. And Claude Code names the folders with its chats after the path of the project
    static void Paths(string home, string was, Action<string> say) {
        string app = Path.Combine(home, @"AppData\Roaming\Claude"); var files = new List<string>(); foreach (string d in new[] { home, Path.Combine(home, ".claude"), Path.Combine(home, @".claude\plugins"), app }.Where(Directory.Exists)) files.AddRange(Directory.GetFiles(d, "*.json"));
        foreach (string d in new[] { "claude-code-sessions", "local-agent-mode-sessions", "Claude Extensions Settings" }.Select(d => Path.Combine(app, d)).Where(Directory.Exists)) Walk(d, "", none, (p, size, a) => { if (size >= 0 && p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) files.Add(@"\\?\" + Path.Combine(d, p)); });
        foreach (string f in files) try { if (new FileInfo(f).Length > 64 << 20) continue; string s = File.ReadAllText(f), t = Elsewhere(s, was, home); if (t == s) continue; var time = File.GetLastWriteTimeUtc(f); File.WriteAllText(f, t, new UTF8Encoding(false)); File.SetLastWriteTimeUtc(f, time); } catch (IOException e) { say("a list with paths: " + e.Message); } catch (UnauthorizedAccessException e) { say("a list with paths: " + e.Message); }
        string projects = Path.Combine(home, @".claude\projects"), old = Slug(was), now = Slug(home); if (Directory.Exists(projects)) foreach (string d in Directory.GetDirectories(projects)) { string n = Path.GetFileName(d), to = Path.Combine(projects, now + n.Substring(Math.Min(old.Length, n.Length))); if ((Same(n, old) || n.StartsWith(old + "-", StringComparison.OrdinalIgnoreCase)) && !Directory.Exists(to)) try { Directory.Move(d, to); } catch (IOException e) { say("the chats of a project: " + e.Message); } }
    }
    public static string Slug(string path) { return Regex.Replace(path, "[^A-Za-z0-9]", "-"); }
    public static string Elsewhere(string s, string was, string now) { foreach (Func<string, string> way in new Func<string, string>[] { x => x.Replace(@"\", @"\\"), x => x.Replace('\\', '/') }) s = Regex.Replace(s, Regex.Escape(way(was)) + @"(?![\w.-])", way(now).Replace("$", "$$"), RegexOptions.IgnoreCase); return s; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool FlushFileBuffers(Microsoft.Win32.SafeHandles.SafeFileHandle h);

    // ---------- the old place, and removing ----------
    /// What was moved is deleted where it was. What does not go now goes the next time
    public static void Clear(Action<string> say) {
        string from = Kept.Text("from"); if (from != null) {
            var old = new List<string>(); if (!Same(from, Place ?? Own)) { if (!Same(from, Own)) old.Add(from); else { old.AddRange(Programs_.Select(p => Path.Combine(Program.Folder, p))); string windows = Account.Home(Account.Sid(Wall.Name)); if (windows != null && Directory.Exists(windows)) old.AddRange(Left(windows)); } }
            Kept.List("old", Kept.List("old").Concat(old)); Kept.Text("from", null);
        }
        // never what counts now, whatever the list says
        var noted = Kept.List("old"); var all = noted.Where(p => Place == null ? Ours(p) : !Same(p, Place)).ToList(); if (all.Count < noted.Count) Kept.List("old", all); if (all.Count == 0) return; var left = all.Where(p => Ours(p) ? !Remove(p) : !Away(p)).ToList(); Kept.List("old", left); say("cleared at the old place: " + (all.Count - left.Count) + " of " + all.Count);
    }
    /// What there is of Claude in the folder that Windows made for its account. What Windows keeps there for itself stays
    static IEnumerable<string> Left(string windows) {
        foreach (string p in Directory.GetFileSystemEntries(windows)) { string n = Path.GetFileName(p); if (Link(p) || n.StartsWith("ntuser", StringComparison.OrdinalIgnoreCase) || Same(n, "AppData") || Same(n, "desktop.ini")) continue; if (!Usual.Contains(n, StringComparer.OrdinalIgnoreCase)) yield return p; else foreach (string q in Directory.GetFileSystemEntries(p)) if (!Link(q) && !Same(Path.GetFileName(q), "desktop.ini")) yield return q; }
        foreach (string a in new[] { "Local", "LocalLow", "Roaming" }.Select(a => Path.Combine(windows, "AppData", a)).Where(Directory.Exists)) foreach (string p in Directory.GetDirectories(a)) if (!Link(p) && !Windows_.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)) yield return p;
        foreach (string j in Joined.Where(j => j.Contains(@"\Microsoft\")).Select(j => Path.Combine(windows, j))) if (Directory.Exists(j) && !Link(j)) yield return j;
    }
    /// The links to the other drive. Windows would not remove the account's folder with them in it
    public static void Unjoin(string windows) { foreach (string at in Joined.Select(j => Path.Combine(windows, j))) if (Directory.Exists(at) && Link(at)) Directory.Delete(at); }
    /// The folders that it is or was in on other drives, for the removal
    public static List<string> All() { return new[] { Place, Kept.Text("moving"), Kept.Text("from") }.Concat(Kept.List("old")).Where(p => p != null && Ours(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
    /// Takes one of these folders away. What somebody else has put into it stays. False: something of ours is still there
    public static bool Remove(string root) {
        try { if (!new DriveInfo(root.Substring(0, 2)).IsReady) return false; } catch (IOException) { return false; } if (!Directory.Exists(root)) return true; if (Link(root)) return false; bool all = true; foreach (string p in Programs_.Concat(new[] { House })) all &= Away(Path.Combine(root, p)); try { if (all && !Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); } catch (IOException) { } catch (UnauthorizedAccessException) { } return all;
    }
    /// Windows' command line does it: also with long paths, files that may only be read, and links, of which only the link goes
    static bool Away(string p) { for (int i = 0; i < 4 && (Directory.Exists(p) || File.Exists(p)); i++) { if (i > 0) System.Threading.Thread.Sleep(700); Shell(Directory.Exists(p) ? "rd /s /q \"!A!\"" : "del /f /q /a \"!A!\"", @"\\?\" + p, ""); } return !Directory.Exists(p) && !File.Exists(p); }
    /// The names are in variables: nothing in them can be taken for a command
    static void Shell(string line, string a, string b) { var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /v:on /c " + line) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }; i.EnvironmentVariables["A"] = a; i.EnvironmentVariables["B"] = b; using (var p = Process.Start(i)) p.WaitForExit(1800000); }
}
