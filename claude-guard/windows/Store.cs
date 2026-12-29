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
    public static string Wrong(string drive) {
        if (!Regex.IsMatch(drive ?? "", "^[A-Za-z]:$")) return "it is not a drive"; try { var d = new DriveInfo(drive); if (d.DriveType != DriveType.Fixed) return "it can be unplugged"; if (!d.IsReady) return "it is locked or not ready"; if (d.DriveFormat != "NTFS" && d.DriveFormat != "ReFS") return "it has no permissions for each folder (" + d.DriveFormat + ")"; return Same(drive, Drive) || d.AvailableFreeSpace >= Room ? null : "it has less than " + Size(Room) + " free"; } catch (IOException e) { return e.Message; } catch (UnauthorizedAccessException e) { return e.Message; }
    }
    public static long Free(string drive) { try { return new DriveInfo(drive).AvailableFreeSpace; } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } }
    public static string Size(long n) { return n >= 1L << 40 ? (n / (double)(1L << 40)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " TB" : (n >> 30) + " GB"; }
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    /// It is moved at the next check. Throws if that drive cannot be used
    public static void Want(string drive) { drive = (drive ?? "").ToUpperInvariant().TrimEnd('\\'); string no = Same(drive, Own) ? null : Wrong(drive); if (no != null) throw new InvalidOperationException("Drive " + drive + " cannot be used: " + no + "."); Kept.Text("drive", drive); Kept.Text("move", drive == Drive ? null : drive); }
    /// The drive that it is on and that is not there now, or null
    public static string Gone { get { if (Place == null) return null; try { if (new DriveInfo(Drive).IsReady) return null; } catch (IOException) { } catch (UnauthorizedAccessException) { } return Drive; } }

    // ---------- the folder of Claude's account ----------
    /// Where Claude's account has its files. `windows`: the folder that Windows made for it
    public static string Home(SecurityIdentifier sid, string windows) {
        if (Place == null) return windows; string home = Path.Combine(Place, House); if (!Directory.Exists(Place)) Make(Place, null); Settle(home, sid);
        foreach (string j in Joined) {
            string at = Path.Combine(windows, j), to = Path.Combine(home, j); Directory.CreateDirectory(to); if (Directory.Exists(at)) { if (Link(at) || Directory.EnumerateFileSystemEntries(at).Any()) continue; Directory.Delete(at); }
            Directory.CreateDirectory(Path.GetDirectoryName(at)); Shell("mklink /j \"!A!\" \"!B!\"", at, to);
        } return home;
    }
    /// The variables by which nearly every program finds the folder of its account
    public static void Tell(IDictionary<string, string> v, string home) {
        v["USERPROFILE"] = home; v["HOMEDRIVE"] = home.Substring(0, 2); v["HOMEPATH"] = home.Substring(2); v["APPDATA"] = home + @"\AppData\Roaming"; v["LOCALAPPDATA"] = home + @"\AppData\Local"; v["TEMP"] = v["TMP"] = home + @"\AppData\Local\Temp";
    }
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
    /// Null: it is where it should be. Otherwise why not, and it stays where it was. While Claude is closed, and the wall down
    public static string Move(Action<string> phase, Action<string> say) {
        string to = Kept.Text("move"), old = Place, root = null; if (to == null) return null; var clock = Stopwatch.StartNew(); Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege");
        try {
            if (!Same(to, Drive)) {
                if (Gone != null) throw new IOException("drive " + Gone + " is not there now"); if (!Same(to, Own)) { string no = Wrong(to); if (no != null) throw new IOException(no); root = Kept.Text("moving"); if (root == null || !Same(root.Substring(0, 2), to)) { root = Unused(to); Kept.Text("moving", root); } }
                phase("Moving Claude to drive " + to + ", this once"); var sid = Account.Sid(Wall.Name); string windows = Account.Home(sid); if (windows != null) Unjoin(windows); if (root != null) Make(root, null);
                foreach (string p in Programs_) Copy(Path.Combine(old ?? Program.Folder, p), Path.Combine(root ?? Program.Folder, p), "/xf old-*.exe new.exe new.msix");
                string from = old == null ? windows : Path.Combine(old, House), there = root == null ? windows : Path.Combine(root, House); if (sid != null && from != null && there != null && Directory.Exists(from)) {
                    if (root != null) Settle(there, sid); phase("Moving Claude's data to drive " + to + ", this once"); Copy(from, there, Without(from, old == null)); if (old == null) foreach (string j in Joined.Where(j => j.Contains(@"\Microsoft\"))) Copy(Path.Combine(from, j), Path.Combine(there, j), "/xd " + string.Join(" ", Caches.Select(c => "\"" + c + "\""))); Paths(there, from);
                }
                Kept.Text("from", old ?? Own); Kept.Text("place", root); say("moved to drive " + to + " in " + clock.ElapsedMilliseconds / 1000 + " s");      // from here on the new one counts
            }
            Kept.Text("move", null); Kept.Text("moving", null); return null;
        } catch (Exception e) { say("moving: " + e); Kept.Text("move", null); Kept.Text("moving", null); if (root != null) Remove(root); return e.Message; }
    }
    /// A name for the folder that is not taken: what is in one that is there already is not ours
    static string Unused(string drive) { for (int i = 1; ; i++) { string p = drive + "\\" + Name + (i == 1 ? "" : "" + i); if (!File.Exists(p) && (!Directory.Exists(p) || !Link(p) && !Directory.EnumerateFileSystemEntries(p).Any())) return p; } }
    static void Copy(string from, string to, string more) {
        // Windows' own program for it: with long paths, without what links lead to, and each file keeps its owner. What it answers is below 8 if all went well
        if (!Directory.Exists(from)) return; string said = Ways.Run(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), "\"" + from + "\" \"" + to + "\" /e /xj /copy:DATO /dcopy:DAT /mt:16 /r:2 /w:1 /np /nfl /ndl /njh /njs " + more, 7200); var m = Regex.Match(said, @"^code (\d+)"); int code;
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out code) || code >= 8) throw new IOException("not everything could be copied. " + Regex.Replace(said, @"\s+", " ").Substring(0, Math.Min(300, Regex.Replace(said, @"\s+", " ").Length)));
    }
    /// What is not taken along: what Windows keeps there for itself, and what the app makes anew
    static string Without(string from, bool windows) {
        var no = new List<string> { @"AppData\Local\Temp" }; if (windows) foreach (string a in new[] { "Local", "LocalLow", "Roaming" }) no.AddRange(Windows_.Select(w => @"AppData\" + a + "\\" + w));
        string app = @"AppData\Roaming\Claude"; var bases = new List<string> { app }; string parts = Path.Combine(from, app, "Partitions"); if (Directory.Exists(parts)) bases.AddRange(Directory.GetDirectories(parts).Select(p => app + @"\Partitions\" + Path.GetFileName(p))); foreach (string b in bases) no.AddRange(Caches.Select(c => b + "\\" + c));
        return "/xf ntuser* UsrClass* desktop.ini lockfile /xd " + string.Join(" ", no.Select(n => Path.Combine(from, n)).Where(Directory.Exists).Select(n => "\"" + n + "\""));
    }
    /// The lists of the app and of Claude Code in which paths stand, such as that of a plugin
    static void Paths(string home, string was) {
        foreach (string d in new[] { "", ".claude", @".claude\plugins", @"AppData\Roaming\Claude" }.Select(d => Path.Combine(home, d)).Where(Directory.Exists)) foreach (string f in Directory.GetFiles(d, "*.json")) { if (new FileInfo(f).Length > 64 << 20) continue; string s = File.ReadAllText(f), t = Elsewhere(s, was, home); if (t != s) File.WriteAllText(f, t, new UTF8Encoding(false)); }
    }
    public static string Elsewhere(string s, string was, string now) { foreach (Func<string, string> way in new Func<string, string>[] { x => x.Replace(@"\", @"\\"), x => x.Replace('\\', '/') }) s = Regex.Replace(s, Regex.Escape(way(was)) + @"(?![\w.-])", way(now).Replace("$", "$$"), RegexOptions.IgnoreCase); return s; }

    // ---------- the old place, and removing ----------
    /// What was moved is deleted where it was. What does not go now goes the next time
    public static void Clear(Action<string> say) {
        string from = Kept.Text("from"); if (from != null) {
            var old = new List<string>(); if (!Same(from, Place ?? Own)) { if (!Same(from, Own)) old.Add(from); else { old.AddRange(Programs_.Select(p => Path.Combine(Program.Folder, p))); string windows = Account.Home(Account.Sid(Wall.Name)); if (windows != null && Directory.Exists(windows)) old.AddRange(Left(windows)); } }
            Kept.List("old", Kept.List("old").Concat(old)); Kept.Text("from", null);
        }
        var all = Kept.List("old"); if (all.Count == 0) return; var left = all.Where(p => Regex.IsMatch(p, @"^[A-Za-z]:\\" + Name + @"\d*$") ? !Remove(p) : !Away(p)).ToList(); Kept.List("old", left); say("cleared at the old place: " + (all.Count - left.Count) + " of " + all.Count);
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
    public static List<string> All() { return new[] { Place, Kept.Text("moving"), Kept.Text("from") }.Concat(Kept.List("old")).Where(p => p != null && Regex.IsMatch(p, @"^[A-Za-z]:\\" + Name + @"\d*$")).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
    /// Takes one of these folders away. What somebody else has put into it stays. False: something of ours is still there
    public static bool Remove(string root) {
        if (!Directory.Exists(root)) return true; if (Link(root)) return false; bool all = true; foreach (string p in Programs_.Concat(new[] { House })) all &= Away(Path.Combine(root, p)); try { if (all && !Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); } catch (IOException) { } catch (UnauthorizedAccessException) { } return all;
    }
    /// Windows' command line does it: also with long paths, files that may only be read, and links, of which only the link goes
    static bool Away(string p) { for (int i = 0; i < 4 && (Directory.Exists(p) || File.Exists(p)); i++) { if (i > 0) System.Threading.Thread.Sleep(700); Shell(Directory.Exists(p) ? "rd /s /q \"!A!\"" : "del /f /q /a \"!A!\"", @"\\?\" + p, ""); } return !Directory.Exists(p) && !File.Exists(p); }
    /// The names are in variables: nothing in them can be taken for a command
    static void Shell(string line, string a, string b) { var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /v:on /c " + line) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }; i.EnvironmentVariables["A"] = a; i.EnvironmentVariables["B"] = b; using (var p = Process.Start(i)) p.WaitForExit(1800000); }
}
