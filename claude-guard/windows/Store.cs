// Where the things are that take space: the Claude app, Claude Code, and the folder of the account that Claude runs in, with all its data. On Windows' own drive they are
// where Windows puts such things. If you choose another drive they are in one folder there, and only what Windows itself needs stays: this small program, its settings, and
// the account's part of the registry. Moving is done by the service while Claude is closed: first everything is copied, then the new place counts, then the old one goes.
// A move that did not come to its end is undone, and begins anew if it is still wanted.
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
    /// For some programs their home is not what a variable says but what Windows says, and that stays on its drive. Their folders there are links to the other drive. (Windows' ssh, Java, .NET, pip, uv, GnuPG, Edge)
    static readonly string[] Joined = { ".ssh", ".m2", ".gradle", ".nuget", @"AppData\Local\NuGet", @"AppData\Local\pip", @"AppData\Roaming\pip", @"AppData\Roaming\gnupg", @"AppData\Local\uv", @"AppData\Roaming\uv", @"AppData\Local\Microsoft\Edge", @"AppData\Local\Microsoft\dotnet", @"AppData\Roaming\Microsoft\UserSecrets" };
    /// The same for other browsers, if one was used behind the wall
    static readonly string[] Browsers = { @"AppData\Local\Google\Chrome", @"AppData\Local\BraveSoftware\Brave-Browser", @"AppData\Local\Mozilla", @"AppData\Roaming\Mozilla" };
    /// What Windows keeps in the account's folder for itself, and what it makes there for everybody
    static readonly string[] Windows_ = { "Microsoft", "Packages", "ConnectedDevicesPlatform", "Publishers", "Comms", "VirtualStore", "PeerDistRepub", "PlaceholderTileLogoFolder", "D3DSCache" }, Usual = { "3D Objects", "Contacts", "Desktop", "Documents", "Downloads", "Favorites", "Links", "Music", "OneDrive", "Pictures", "Saved Games", "Searches", "Videos" };
    /// What is in the account's folder on Windows' drive when Claude comes back to it waits in here meanwhile
    const string Aside = "Before Claude came back";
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
    public static string Wrong(string drive) {
        if (!Regex.IsMatch(drive ?? "", "^[A-Za-z]:$")) return "it is not a drive"; try { var d = new DriveInfo(drive); if (d.DriveType != DriveType.Fixed) return "it can be unplugged"; if (!d.IsReady) return "it is locked or not ready"; if (d.DriveFormat != "NTFS" && d.DriveFormat != "ReFS") return "it has no permissions for each folder (" + d.DriveFormat + ")"; return Same(drive, Drive) || d.AvailableFreeSpace >= Room ? null : "it has less than " + Size(Room) + " free"; } catch (IOException e) { return e.Message; } catch (UnauthorizedAccessException e) { return e.Message; }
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
        foreach (string j in Joined.Concat(Browsers.Where(b => Directory.Exists(Path.Combine(home, b))))) {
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
        foreach (string was in Kept.List("homes").Concat(new[] { windows }).Where(h => !Same(h, home)).Distinct(StringComparer.OrdinalIgnoreCase)) foreach (string k in v.Keys.ToList()) v[k] = Followed(v[k], was, home, Same(was, windows));
    }
    public static string Followed(string s, string was, string now, bool windows) { return Regex.Replace(s, Regex.Escape(was) + @"(?=[\\;""]|$)" + (windows ? Stays(@"\\") : ""), now.Replace("$", "$$"), RegexOptions.IgnoreCase); }
    /// Not a path into what Windows keeps in the folder that it made, as that is not moved. `sep`: how the parts of a path are divided there
    static string Stays(string sep) { string end = @"(?![\w.-])", all = "(?:Local|LocalLow|Roaming)" + sep; return "(?!" + sep + "AppData" + sep + all + "(?:Microsoft(?!" + sep + "(?:" + string.Join("|", Joined.Where(j => j.Contains(@"\Microsoft\")).Select(j => Path.GetFileName(j.Replace('\\', '/')))) + ")" + end + ")|" + string.Join("|", Windows_.Skip(1)) + ")" + end + ")"; }
    static bool Link(string p) { return (File.GetAttributes(@"\\?\" + p) & FileAttributes.ReparsePoint) != 0; }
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
    /// The order matters, as the PC can lose its power at any moment. `moving` is noted before anything is made at the new place. That counts only when all of it is there, has been
    /// compared, and has reached the disk: then `place` is changed, and what is at the old place is deleted. Until then nothing there is touched
    public static string Move(Action<string> phase, Action<string> say) {
        string to = Kept.Text("move"), old = Place; if (to == null) return null; if (Same(to, Drive)) { Kept.Text("move", null); return null; } bool own = Same(to, Own); var clock = Stopwatch.StartNew();
        try {
            Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeCreateSymbolicLinkPrivilege"); if (Gone != null) throw new IOException("drive " + Gone + " is not there now");
            // what is still there from an earlier move would mix with what comes now, and takes space
            bool clean = Undo(); Note(); string left = null; foreach (string p in Kept.List("old").Where(p => Same(p.Substring(0, 2), to)).ToList()) if (Ours(p) ? Remove(p) : Away(p)) Kept.List("old", Kept.List("old").Where(q => q != p)); else left = p;
            string no = Wrong(to); if (no != null) throw new IOException(no); if (!clean) throw new IOException("something of an earlier move is still in use"); if (left != null) throw new IOException(left + " from before is still in use");
            string windows = Windows, root = own ? null : Unused(to), from = old == null ? windows : Path.Combine(old, House), there = own ? windows : Path.Combine(root, House); bool data = from != null && Directory.Exists(from); if (data && there == null) throw new IOException("the folder that Windows made for Claude's account is not there");
            var not = data ? Without(from, own || old == null) : None; Func<string, bool> kept = j => j.Contains(@"\Microsoft\"); var steps = Programs_.Select(p => new[] { Path.Combine(old ?? Program.Folder, p), Path.Combine(root ?? Program.Folder, p) }).Concat(data && (own || old == null) ? Joined.Where(kept).Select(j => new[] { Path.Combine(from, j), Path.Combine(there, j) }) : new string[0][]).Where(s => Directory.Exists(s[0])).ToList();
            long need = steps.Sum(s => Bytes(s[0], None)) + (data ? Bytes(from, not) : 0); if (Free(to) < need + (1L << 30)) throw new IOException("it needs " + Size(need + (2L << 30) - 1) + ", and " + Size(Free(to)) + " are free");
            if (windows != null && old != null) Unjoin(windows); if (own) SetAside(windows); Kept.Text("moving", own ? Own : root); Kept.Flush();
            phase("Moving Claude to drive " + to + ", this once"); if (!own) Make(root, null); if (data && !own) Settle(there, Account.Sid(Wall.Name)); foreach (var s in steps) { Copy(s[0], s[1], None); Compare(s[0], s[1], None); }
            if (data) {
                phase("Moving Claude's data to drive " + to + ", this once"); Copy(from, there, not); phase("Checking what was moved"); Compare(from, there, not); if (own) Merge(from, windows, say);
                int links = Links(from, there, not, from, there, say); string aside = own ? Path.Combine(windows, Aside) : null; if (aside != null && Directory.Exists(aside)) links += Links(aside, windows, None, windows, windows, say); if (links > 0) say(links + " links in there lead to the new place"); Paths(there, from, old == null, say); Directory.CreateDirectory(Path.Combine(there, @"AppData\Local\Temp"));
            }
            using (var h = Win.CreateFile(@"\\.\" + to, 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) if (h.IsInvalid || !FlushFileBuffers(h)) throw new IOException("Windows could not write it to the drive");
            if (from != null) Kept.List("homes", Kept.List("homes").Concat(new[] { from })); Kept.Text("from", old ?? Own); Kept.Flush();
            Kept.Text("place", root); Kept.Flush(); Kept.Text("move", null); Kept.Text("moving", null); say("moved to drive " + to + " in " + clock.ElapsedMilliseconds / 1000 + " s"); return null;      // from here on the new one counts
        } catch (Exception e) { say("moving: " + e); try { Kept.Text("move", null); if (!Undo()) say("not all of it could be put back yet"); } catch (Exception x) { say("putting it back: " + x.Message); } return e.Message; }
    }
    /// What a move that did not come to its end has made is deleted, and what had to make room for it is put back. False: something in there is in use, so it is tried again at the next check
    static bool Undo() {
        string half = Kept.Text("moving"), windows = Windows, aside = windows == null ? null : Path.Combine(windows, Aside);
        if (half != null) {
            // if it is what counts now, the move had come to its end, and only this note was left
            if (Same(half, Own) ? Place != null : !Same(half, Place)) { bool all = true; if (!Same(half, Own)) { if (!Remove(half)) Kept.List("old", Kept.List("old").Concat(new[] { half })); } else foreach (string p in Programs_.Select(p => Path.Combine(Program.Folder, p)).Concat(windows == null ? new string[0] : Strays(windows)).ToList()) all &= Away(p); if (!all) return false; }
            Kept.Text("moving", null); Kept.Flush();
        }
        if (aside == null || !Directory.Exists(aside)) return true; if (Place == null) return Away(aside);
        foreach (string p in Left(aside).ToList()) { string at = windows + p.Substring(aside.Length); Directory.CreateDirectory(Path.GetDirectoryName(at)); Shift(p, at); } return Away(aside);
    }
    /// Whether the folder on Windows' drive is not as it was yet, after moving back there did not work. Claude must not be used then: what is written there now would be lost in putting it back
    public static bool Halfway { get { string w = Windows, a = w == null ? null : Path.Combine(w, Aside); return Place != null && (Same(Kept.Text("moving"), Own) || a != null && Directory.Exists(a) && Left(a).Any()); } }
    /// A scan for viruses or a backup can hold a file for a moment
    static void Shift(string p, string at) { for (int i = 0; ; i++) try { Directory.Move(p, at); return; } catch (IOException) { if (i == 5) throw; System.Threading.Thread.Sleep(700); } }
    /// The folder that Windows made for the account, if there is one
    static string Windows { get { var sid = Account.Sid(Wall.Name); string p = sid == null ? null : Account.Home(sid); return p != null && Directory.Exists(p) ? p : null; } }
    static IEnumerable<string> Strays(string windows) { return Left(windows).Where(p => !p.EndsWith(@"\AppData\Local\Temp", StringComparison.OrdinalIgnoreCase)); }
    /// Some programs ask Windows for the account's folder, and could have written there while Claude was on another drive
    static void SetAside(string windows) {
        foreach (string p in Programs_.Select(p => Path.Combine(Program.Folder, p))) if (!Away(p)) throw new IOException(p + " from before is still in use");
        if (windows == null) return; string aside = Path.Combine(windows, Aside); foreach (string p in Strays(windows).ToList()) { string at = aside + p.Substring(windows.Length); Directory.CreateDirectory(Path.GetDirectoryName(at)); Shift(p, at); }
    }
    /// Of what was set aside, what is newer stays newer. And what programs have written below the folders that Windows keeps for itself comes along, which can fail without harm
    static void Merge(string from, string windows, Action<string> say) {
        string aside = Path.Combine(windows, Aside); if (Directory.Exists(aside)) Copy(aside, windows, None, true);
        foreach (string d in new[] { "Local", "LocalLow", "Roaming" }.SelectMany(a => Windows_.Select(w => @"AppData\" + a + "\\" + w)).Where(d => Directory.Exists(Path.Combine(from, d)))) try { Copy(Path.Combine(from, d), Path.Combine(windows, d), new HashSet<string>(Joined.Select(j => Path.Combine(from, j)), StringComparer.OrdinalIgnoreCase), true); } catch (IOException e) { say(d + ": " + e.Message); }
    }
    static bool Ours(string p) { return Regex.IsMatch(p, @"^[A-Za-z]:\\" + Name + @"\d*$"); }
    /// A name for the folder that is not taken: what is in one that is there already is not ours
    static string Unused(string drive) { for (int i = 1; ; i++) { string p = drive + "\\" + Name + (i == 1 ? "" : "" + i); if (!File.Exists(p) && (!Directory.Exists(p) || !Link(p) && !Directory.EnumerateFileSystemEntries(p).Any())) return p; } }
    /// `newer`: a file that is there already stays, unless this one is newer
    static void Copy(string from, string to, HashSet<string> not, bool newer = false) {
        // Windows' own program for it: with long paths, also what only its owner may read, and each file keeps its owner. Links it leaves to us (see Links). It ends when the service ends.
        // What it answers is below 8 if all went well
        if (!Directory.Exists(from)) return; Func<IEnumerable<string>, string, string> list = (all, what) => { string s = string.Join(" ", all.Select(n => "\"" + n + "\"")); return s == "" ? "" : what + s; }; string said; using (var job = Win.Job()) said = Ways.Run(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), "\"" + from + "\" \"" + to + "\" /e /b /xj " + (newer ? "/xo" : "/is") + " /copy:DATO /dcopy:DAT /mt:16 /r:2 /w:1 /np /nfl /ndl /njh /njs" + list(not.Where(Directory.Exists), " /xd ") + list(not.Where(File.Exists), " /xf "), 7200, job);
        var m = Regex.Match(said, @"^code (\d+)"); int code; said = Regex.Replace(said, @"\s+", " "); if (!m.Success || !int.TryParse(m.Groups[1].Value, out code) || code >= 8) { var why = Regex.Match(said, @"ERROR \d+ \(0x[0-9A-Fa-f]+\) (.+?)(?= Waiting \d+ seconds| \d{4}/\d\d/\d\d |$)"); string s = why.Success ? why.Groups[1].Value : said; throw new IOException("not everything could be copied. " + s.Substring(0, Math.Min(300, s.Length))); }
    }
    static readonly HashSet<string> None = new HashSet<string>();
    /// What is not taken along, each with its whole path: the account's part of the registry, what Windows keeps there for itself, and what the app makes anew
    static HashSet<string> Without(string from, bool windows) {
        var no = new List<string> { @"AppData\Local\Temp", Aside }; if (windows) foreach (string a in new[] { "Local", "LocalLow", "Roaming" }) no.AddRange(Windows_.Select(w => @"AppData\" + a + "\\" + w));
        string app = @"AppData\Roaming\Claude"; var bases = new List<string> { app }; string parts = Path.Combine(from, app, "Partitions"); if (Directory.Exists(parts)) bases.AddRange(Directory.GetDirectories(parts).Select(p => app + @"\Partitions\" + Path.GetFileName(p))); foreach (string b in bases) no.AddRange(Caches.Select(c => b + "\\" + c));
        return new HashSet<string>(no.Select(n => Path.Combine(from, n)).Where(Directory.Exists).Concat(Directory.GetFiles(from).Where(f => Registry_(Path.GetFileName(f)))), StringComparer.OrdinalIgnoreCase);
    }
    static bool Registry_(string name) { return Regex.IsMatch(name, @"^ntuser\.(dat|ini|pol)", RegexOptions.IgnoreCase); }
    /// Goes through a folder, past what is left out, and not into links. `f`: the path below that folder, its size (-1: a folder, -2: a link), and how it is marked
    static void Walk(string root, string below, HashSet<string> not, Action<string, long, FileAttributes> f) {
        foreach (var x in new DirectoryInfo(@"\\?\" + Path.Combine(root, below)).EnumerateFileSystemInfos()) {
            string p = Path.Combine(below, x.Name); if (not.Contains(Path.Combine(root, p))) continue; bool dir = (x.Attributes & FileAttributes.Directory) != 0;
            if ((x.Attributes & FileAttributes.ReparsePoint) != 0 && Reparse.Leads(Path.Combine(root, p))) f(p, -2, x.Attributes); else if (dir) { f(p, -1, x.Attributes); Walk(root, p, not, f); } else f(p, ((FileInfo)x).Length, x.Attributes);
        }
    }
    static long Bytes(string root, HashSet<string> not) { long n = 0; if (Directory.Exists(root)) Walk(root, "", not, (p, size, a) => { if (size > 0) n += size + 4096; }); return n; }
    /// Throws if a file is missing at the new place, or has another size
    static void Compare(string from, string to, HashSet<string> not) { string first = null; Walk(from, "", not, (p, size, a) => { if (size < 0 || first != null) return; var n = new FileInfo(@"\\?\" + Path.Combine(to, p)); if (!n.Exists || n.Length != size) first = p; }); if (first != null) throw new IOException("after copying, " + first + " is not the same as before"); }
    /// Links in there are made again: one that leads to something in the folder that moves leads to the new place. Windows' own ones, which stand for older names of folders, are there already
    static int Links(string root, string there, HashSet<string> not, string was, string now, Action<string> say) {
        int n = 0; Walk(root, "", not, (p, size, a) => {
            if (size != -2 || (a & FileAttributes.System) != 0) return; string to = Path.Combine(there, p); if (Directory.Exists(@"\\?\" + to) || File.Exists(@"\\?\" + to)) return;
            try { Reparse.Again(Path.Combine(root, p), to, (a & FileAttributes.Directory) != 0, t => Inside(t, was) ? now + t.Substring(was.Length) : t); n++; } catch (Exception e) { say("a link could not be made again: " + e.Message); }
        }); return n;
    }
    static bool Inside(string p, string dir) { return p.StartsWith(dir, StringComparison.OrdinalIgnoreCase) && (p.Length == dir.Length || p[dir.Length] == '\\'); }
    /// The lists of the app and of Claude Code in which paths stand: plugins, projects, scheduled tasks, sessions. And Claude Code names the folders with its chats after the path of the project
    static void Paths(string home, string was, bool windows, Action<string> say) {
        string app = Path.Combine(home, @"AppData\Roaming\Claude"); var files = new List<string>(); foreach (string d in new[] { home, Path.Combine(home, ".claude"), Path.Combine(home, @".claude\plugins"), app }.Where(Directory.Exists)) files.AddRange(Directory.GetFiles(d, "*.json"));
        foreach (string d in new[] { "claude-code-sessions", "local-agent-mode-sessions", "Claude Extensions Settings" }.Select(d => Path.Combine(app, d)).Where(Directory.Exists)) Walk(d, "", None, (p, size, a) => { if (size >= 0 && p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) files.Add(@"\\?\" + Path.Combine(d, p)); });
        foreach (string f in files) try { if (new FileInfo(f).Length > 64 << 20) continue; string s = File.ReadAllText(f), t = Elsewhere(s, was, home, windows); if (t == s) continue; var time = File.GetLastWriteTimeUtc(f); File.WriteAllText(f, t, new UTF8Encoding(false)); File.SetLastWriteTimeUtc(f, time); } catch (IOException e) { say("a list with paths: " + e.Message); } catch (UnauthorizedAccessException e) { say("a list with paths: " + e.Message); }
        string projects = Path.Combine(home, @".claude\projects"), old = Slug(was), now = Slug(home); if (Directory.Exists(projects)) foreach (string d in Directory.GetDirectories(projects)) { string n = Path.GetFileName(d), to = Path.Combine(projects, now + n.Substring(Math.Min(old.Length, n.Length))); if ((Same(n, old) || n.StartsWith(old + "-", StringComparison.OrdinalIgnoreCase)) && !Directory.Exists(to)) try { Directory.Move(d, to); } catch (IOException e) { say("the chats of a project: " + e.Message); } }
    }
    public static string Slug(string path) { return Regex.Replace(path, "[^A-Za-z0-9]", "-"); }
    public static string Elsewhere(string s, string was, string now, bool windows) { foreach (Func<string, string> way in new Func<string, string>[] { x => x.Replace(@"\", @"\\"), x => x.Replace('\\', '/') }) s = Regex.Replace(s, Regex.Escape(way(was)) + @"(?![\w.-])" + (windows ? Stays(Regex.Escape(way(@"\"))) : ""), way(now).Replace("$", "$$"), RegexOptions.IgnoreCase); return s; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool FlushFileBuffers(Microsoft.Win32.SafeHandles.SafeFileHandle h);

    // ---------- the old place, and removing ----------
    /// What was moved is deleted where it was. What does not go now goes the next time
    public static void Clear(Action<string> say) {
        if (!Undo()) say("something of a move that did not come to its end is still there"); Note();
        // never what counts now, whatever the list says
        var noted = Kept.List("old"); var all = noted.Where(p => Place == null ? Ours(p) : !Same(p, Place)).ToList(); if (all.Count < noted.Count) Kept.List("old", all); if (all.Count == 0) return; var left = all.Where(p => Ours(p) ? !Remove(p) : !Away(p)).ToList(); Kept.List("old", left); say("cleared at the old place: " + (all.Count - left.Count) + " of " + all.Count);
    }
    /// After a move that came to its end: what there is at the old place is noted
    static void Note() {
        string from = Kept.Text("from"); if (from == null) return; var old = new List<string>(); if (!Same(from, Place ?? Own)) { if (!Same(from, Own)) old.Add(from); else { old.AddRange(Programs_.Select(p => Path.Combine(Program.Folder, p))); string windows = Windows; if (windows != null) old.AddRange(Left(windows)); } }
        Kept.List("old", Kept.List("old").Concat(old)); Kept.Text("from", null);
    }
    /// What there is of Claude in the folder that Windows made for its account. What Windows keeps there for itself stays
    /// too, and so do links that are Windows' own or ours. Any other link is meant itself: what it leads to is never touched
    static IEnumerable<string> Left(string windows) {
        Func<string, bool> stays = p => Same(Path.GetFileName(p), "desktop.ini") || Link(p) && ((File.GetAttributes(@"\\?\" + p) & FileAttributes.System) != 0 || Joined.Concat(Browsers).Any(j => Same(Path.Combine(windows, j), p)));
        foreach (string p in Directory.GetFileSystemEntries(windows)) { string n = Path.GetFileName(p); if (Registry_(n) || Same(n, Aside) || Same(n, "AppData") || stays(p)) continue; if (Link(p) || !Directory.Exists(p) || !Usual.Contains(n, StringComparer.OrdinalIgnoreCase)) yield return p; else foreach (string q in Directory.GetFileSystemEntries(p)) if (!stays(q)) yield return q; }
        foreach (string a in new[] { "Local", "LocalLow", "Roaming" }.Select(a => Path.Combine(windows, "AppData", a)).Where(Directory.Exists)) foreach (string p in Directory.GetFileSystemEntries(a)) if (!stays(p) && !Windows_.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)) yield return p;
        foreach (string j in Joined.Where(j => j.Contains(@"\Microsoft\")).Select(j => Path.Combine(windows, j))) if (Directory.Exists(j) && !Link(j)) yield return j;
    }
    /// The links to the other drive. Windows would not remove the account's folder with them in it
    public static void Unjoin(string windows) { foreach (string at in Joined.Concat(Browsers).Select(j => Path.Combine(windows, j))) if (Directory.Exists(at) && Link(at)) Directory.Delete(at); }
    /// The folders that it is or was in on other drives, for the removal
    public static List<string> All() { return new[] { Place, Kept.Text("moving"), Kept.Text("from") }.Concat(Kept.List("old")).Where(p => p != null && Ours(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
    /// Takes one of these folders away. What somebody else has put into it stays. False: something of ours is still there
    public static bool Remove(string root) {
        try { if (!new DriveInfo(root.Substring(0, 2)).IsReady) return false; } catch (IOException) { return false; } if (!Directory.Exists(root)) return Forget(root); if (Link(root)) return false; bool all = true; foreach (string p in Programs_.Concat(new[] { House })) all &= Away(Path.Combine(root, p)); try { if (all && !Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); } catch (IOException) { } catch (UnauthorizedAccessException) { } return all && Forget(root);
    }
    /// It is not known as the place of the account's folder any more
    static bool Forget(string root) { if ((Kept.Text("housed") ?? "").StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) Kept.Text("housed", null); return true; }
    /// Windows' command line does it: also with long paths, files that may only be read, and links, of which only the link goes
    static bool Away(string path) { string p = @"\\?\" + path; Func<bool> there = () => Directory.Exists(p) || File.Exists(p); for (int i = 0; i < 4 && there(); i++) { if (i > 0) System.Threading.Thread.Sleep(700); Shell(Directory.Exists(p) ? "rd /s /q \"!A!\"" : "del /f /q /a \"!A!\"", p, ""); } return !there(); }
    /// The names are in variables: nothing in them can be taken for a command
    static void Shell(string line, string a, string b) { var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /v:on /c " + line) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }; i.EnvironmentVariables["A"] = a; i.EnvironmentVariables["B"] = b; using (var p = Process.Start(i)) p.WaitForExit(1800000); }
}
