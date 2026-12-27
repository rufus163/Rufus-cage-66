// Claude works in your real files, through this. Runs on Windows, never in the cage; ../../macos/app/files.c is its twin.
//
// The cage has a folder, /home/me. Whenever something in there looks, reads or writes, the cage's Linux asks the program that
// stands behind that folder (FUSE), over a pipe, and that program is this one. So there is no copy, the cage never holds your
// disk, and every single request can be answered with less than the truth or not at all:
//
//   never there    what Windows and your apps keep about you: AppData, NTUSER.DAT, contacts, favorites, settings in names that
//                  start with a dot, shortcuts, and folders that lead somewhere else
//   locked         passwords, keys, Outlook's mail, files with this PC's serial numbers in them: the name shows, what is inside
//                  does not, until you say so
//   blanked        the place a photo was taken; your account name in links; the size of your disk
//   Claude's own   what differs between Linux and Windows (node_modules, .venv, ...), and what your PC or your editor would run
//                  without asking: Claude has its own version of those, out of the way, and yours stays as it is
//
// Before a file of yours is changed or deleted, the version you had is kept, so everything can be undone. The cage can ask for
// anything at all, so no request is trusted: a path is put together here from names that were checked, and is never followed
// through a link (see Reach.cs).
//
//   on stdin, one line each, words separated by tabs: log | undo ID | undo-since ID | share FILE | unshare FILE | apply FILE |
//   where N PATH | place PATH | unplace NAME | stay. News as JSON on stdout. Ends with its stdin; after `stay` it goes on until
//   the cage stops or the next one comes.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

class Direct {
    const string Here = "/home/me", Me = "My PC";      // your home folder, as the cage calls it; the page in the app
    const int KeepDays = 30, Again = 600, SayMax = 1 << 20, LookMax = 32 << 20, PhotoMax = 128 << 20; const long KeepBytes = 20L << 30;      // Again: seconds in which changes to one file count as one
    const int FREE = 0, LOCKED = 1, WAITS = 2, OWN = 3;      // yours; the name only; yours to read, and Claude's own when it is changed; only Claude's own
    const int YOURS = 0, SIDE = 1;                           // your files, and Claude's own versions: STATE\side
    static readonly StringComparer Any = StringComparer.OrdinalIgnoreCase;

    readonly string home, state; readonly Dir homeDir, sideDir, keptDir; readonly uint me, mine; readonly byte[][] serials; readonly object one = new object(), voice = new object(); readonly TextWriter to; Process other;
    static long Now { get { return (DateTime.UtcNow.Ticks - 621355968000000000) / 10000; } }
    static bool Under(string rel, string top) { return rel.StartsWith(top, StringComparison.OrdinalIgnoreCase) && (rel.Length == top.Length || rel[top.Length] == '/'); }
    static string Last(string rel) { return rel.Substring(rel.LastIndexOf('/') + 1); }
    static string N(long n) { return n.ToString(CultureInfo.InvariantCulture); }
    void Say(string line) { lock (voice) try { to.Write(line + "\n"); to.Flush(); } catch (IOException) { } }      // the window may be gone, and this goes on
    int over; void Over() {      // once, whoever notices first. The folder goes away with the pipe
        if (Interlocked.Exchange(ref over, 1) != 0) Thread.Sleep(Timeout.Infinite); try { pipeOut.Close(); if (!other.WaitForExit(1500)) other.Kill(); } catch (Exception) { } Disk.End();
    }

    // ---------- where your files are ----------
    /// Something at the top of /home/me that is somewhere else on this PC: Documents in OneDrive, or a folder on another drive you chose.
    sealed class Place {
        public string Name, Path; public bool Added, Wide; Dir dir; long used;      // Wide: a whole drive or OneDrive, which has more than files of yours
        public Dir Root { get { lock (this) { used = Now; return dir ?? (dir = Disk.Root(Path)); } } }      // null: not there now
        public void Rest() { lock (this) if (dir != null && Now - used > 3000) { dir.Dispose(); dir = null; } }      // so that a stick can be taken out
    }
    volatile Dictionary<string, Place> places = new Dictionary<string, Place>(Any); volatile HashSet<string> elsewhere = new HashSet<string>(Any);      // names in your home folder that show under another one
    string[] PlaceFile { get { string f = Path.Combine(state, "places"); return File.Exists(f) ? File.ReadAllLines(f) : new string[0]; } }
    void FindPlaces(bool really) {
        var all = new Dictionary<string, Place>(Any); var hide = new HashSet<string>(Any);
        if (really) {
            foreach (var k in Usual()) { string real = Disk.Real(k.Value); if (real != null && !real.Equals(Path.Combine(home, k.Key), StringComparison.OrdinalIgnoreCase) && Path.GetPathRoot(real).Length < real.Length && !Refused(real)) all[k.Key] = new Place { Name = k.Key, Path = real }; }
            foreach (string d in Clouds()) { string n = Path.GetFileName(d), at = Path.GetDirectoryName(d); bool plain = !n.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase); if (at.Equals(home, StringComparison.OrdinalIgnoreCase)) { if (plain) continue; hide.Add(n); } string name = plain ? "OneDrive" : "OneDrive Work"; for (int i = 2; all.ContainsKey(name); i++) name = (plain ? "OneDrive " : "OneDrive Work ") + i; all[name] = new Place { Name = name, Path = d, Wide = true }; }      // "OneDrive - Your Company" says who you work for
        }
        foreach (string l in PlaceFile) { var w = l.Split('\t'); if (w.Length == 2 && !all.ContainsKey(Layer.Dec(w[0]))) all[Layer.Dec(w[0])] = New(Layer.Dec(w[0]), Layer.Dec(w[1])); }
        places = all; elsewhere = hide; verdicts.Clear();
    }
    static Place New(string name, string path) { return new Place { Name = name, Path = path, Added = true, Wide = Path.GetPathRoot(path).Length == path.Length }; }
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id, int flags, IntPtr token, out IntPtr path);
    static IEnumerable<KeyValuePair<string, string>> Usual() {
        foreach (string x in new[] { "Desktop B4BFCC3A-DB2C-424C-B029-7FE99A87C641", "Documents FDD39AD0-238F-46AF-ADB4-6C85480369C7", "Downloads 374DE290-123F-4565-9164-39C4925E467B", "Pictures 33E28130-4E1E-4676-835A-98395C3BC3BB", "Music 4BD8D571-6D19-48D3-BE97-422220080E43", "Videos 18989B1D-99B5-455B-841C-AB7C74E4DDFC" }) {
            IntPtr p; if (SHGetKnownFolderPath(new Guid(x.Split(' ')[1]), 0x4000, IntPtr.Zero, out p) != 0) continue; string s = System.Runtime.InteropServices.Marshal.PtrToStringUni(p); System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); if (!string.IsNullOrEmpty(s) && !s.StartsWith(@"\\")) yield return new KeyValuePair<string, string>(x.Split(' ')[0], s.TrimEnd('\\'));
        }
    }
    IEnumerable<string> Clouds() {
        return new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).Where(x => !string.IsNullOrEmpty(x) && x.Length > 3 && x[1] == ':').Select(x => x.TrimEnd('\\')).Concat(Directory.Exists(home) ? Directory.GetDirectories(home, "OneDrive - *") : new string[0]).Distinct(Any).Where(Directory.Exists).ToList();
    }
    static bool Within(string p, string folder) { return (p.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
    /// What no folder you add may be, or hold: Windows itself, programs, other people's files, and what is ours.
    bool Refused(string path) { string users = Path.GetDirectoryName(home), drive = Path.GetPathRoot(path); return path.StartsWith(@"\\") || Within(path, Path.Combine(home, "AppData")) || Within(path, state) || Within(state, path) || Within(home, path) || Within(path, users) && !Within(path, home) || Places.Apps.Any(x => Within(path, x) || Within(x, path)) || new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "$RECYCLE.BIN", "System Volume Information" }.Any(x => Within(path, drive + x)); }
    string AddPlace(string given, out string why) {
        why = null; string path = Disk.Real(given); if (path == null || !Directory.Exists(path)) { why = "There is no such folder"; return null; }
        if (path.StartsWith(@"\\")) { why = "It is on another computer. Copy it to this PC, or give Claude single files from it"; return null; }
        var have = places.Values.FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); if (have != null) return have.Name; if (Refused(path)) { why = "Windows, your programs, or other people’s files are in there. Choose a folder with files of yours"; return null; }
        string drive = Path.GetPathRoot(path), n = path.Length == drive.Length ? "Drive " + drive.Substring(0, 1) : Path.GetFileName(path); n = n.TrimStart('.', ' '); if (n == "" || !Rules.NameFits(n)) n = "Folder"; string name = n; Stat st;
        for (int i = 2; places.ContainsKey(name) || Disk.Look(homeDir, name, out st) != Err.ENOENT || Judge(name, true) != FREE; i++) name = n + " " + i;
        var all = new Dictionary<string, Place>(places, Any); all[name] = New(name, path); places = all; SavePlaces(); return name;
    }
    void SavePlaces() { File.WriteAllLines(Path.Combine(state, "places"), places.Values.Where(x => x.Added).Select(x => Layer.Enc(x.Name) + "\t" + Layer.Enc(x.Path))); verdicts.Clear(); }
    Dir RootOf(int side, string rel, out string sub) {
        sub = rel; if (side == SIDE) return sideDir; int i = rel.IndexOf('/'); Place p; if (rel == "" || !places.TryGetValue(i < 0 ? rel : rel.Substring(0, i), out p)) return homeDir;
        sub = i < 0 ? "" : rel.Substring(i + 1); return p.Root;
    }
    int LookAt(int side, string rel, out Stat st) { string sub; Dir r = RootOf(side, rel, out sub); st = new Stat(); return r == null ? Err.ENOENT : Disk.Look(r, sub, out st); }
    int LookAt(int side, string rel) { Stat st; return LookAt(side, rel, out st); }
    SafeFileHandle OpenAt(int side, string rel, int how, out int e) { string sub; Dir r = RootOf(side, rel, out sub); e = Err.ENOENT; return r == null ? null : Disk.File(r, sub, how, out e); }
    /// The folder it is in, opened, and its name there.
    Dir Above(int side, string rel, out string name, out int e) {
        string sub; Dir r = RootOf(side, rel, out sub); name = Last(sub); e = r == null ? Err.ENOENT : sub == "" ? Err.EBUSY : 0; if (e != 0) return null;
        int i = sub.LastIndexOf('/'); return Disk.Folder(r, i < 0 ? "" : sub.Substring(0, i), out e);
    }
    /// The folders above it, made where they are missing.
    int MakeAbove(int side, string rel) {
        string sub; Dir r = RootOf(side, rel, out sub); if (r == null) return Err.ENOENT; Stat st; int i = sub.LastIndexOf('/'); if (i < 0 || Disk.Look(r, sub.Substring(0, i), out st) == 0 && st.Dir) return 0;
        for (i = 0; (i = sub.IndexOf('/', i)) >= 0; i++) { string d = sub.Substring(0, i); if (Disk.Look(r, d, out st) == 0) { if (!st.Dir) return Err.ENOTDIR; continue; } int e, k = d.LastIndexOf('/'); using (var at = Disk.Folder(r, k < 0 ? "" : d.Substring(0, k), out e)) { if (at == null) return e; e = Disk.NewFolder(at, d.Substring(k + 1)); if (e != 0 && e != Err.EEXIST) return e; } }
        return 0;
    }
    int Ready(int side, string rel) { return side == YOURS ? 0 : MakeAbove(SIDE, rel); }

    // ---------- what may be seen ----------
    class Word { public string Why = ""; public ulong Left; public bool Claude; }
    readonly Dictionary<string, Word> held = new Dictionary<string, Word>(Any), shared = new Dictionary<string, Word>(Any), own = new Dictionary<string, Word>(Any);      // held back; you said yes; written by Claude itself
    bool news;                           // the page in the app is out of date
    string FileOf(Dictionary<string, Word> l) { return Path.Combine(state, l == held ? "held" : l == shared ? "shared" : "own"); }
    void Save(Dictionary<string, Word> l) {
        if (l == shared) verdicts.Clear(); string f = FileOf(l); try { File.WriteAllLines(f + ".new", l.Select(x => Layer.Enc(x.Key) + "\t" + x.Value.Left.ToString(CultureInfo.InvariantCulture) + "\t" + (x.Value.Claude ? "1" : "0") + "\t" + x.Value.Why)); if (File.Exists(f)) File.Replace(f + ".new", f, null); else File.Move(f + ".new", f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    void Load(Dictionary<string, Word> l) { string f = FileOf(l); if (File.Exists(f)) foreach (string line in File.ReadAllLines(f)) { var w = line.Split('\t'); ulong n; if (w.Length == 4 && w[0] != "" && ulong.TryParse(w[1], out n)) l[Layer.Dec(w[0])] = new Word { Left = n, Claude = w[2] == "1", Why = w[3] }; } }
    void Hold(string rel, string why, bool claude) {      // goes on the page, once
        lock (one) { Word w; if (held.TryGetValue(rel, out w) ? !claude || w.Claude : held.Count > 2000) return; held[rel] = new Word { Why = why ?? "", Claude = claude }; Save(held); news = true; }
    }
    bool SaidYes(string rel, bool itself) { lock (one) return shared.Count > 0 && (itself ? shared.ContainsKey(rel) : shared.Keys.Any(x => Under(rel, x))); }
    static ulong AsLeft(Stat s) { return s.Id * 1099511628211ul ^ (ulong)s.Written; }      // the same file, not changed since
    bool ByClaude(string rel, Stat s) { lock (one) { Word w; return own.TryGetValue(rel, out w) && w.Left == AsLeft(s); } }
    void MarkOwn(string rel, Stat s) { lock (one) { Word w; if (own.TryGetValue(rel, out w) && w.Left == AsLeft(s)) return; own[rel] = new Word { Left = AsLeft(s) }; Save(own); } }

    static HashSet<string> Set(string words) { return new HashSet<string>(words.Split('|'), Any); }
    static readonly HashSet<string> atHome = Set("AppData|Application Data|Local Settings|Cookies|NetHood|PrintHood|Recent|SendTo|Start Menu|Templates|My Documents|Contacts|Favorites|Searches|Links|Tracing|MicrosoftEdgeBackups|IntelGraphicsProfiles"),
        onDrive = Set("$RECYCLE.BIN|System Volume Information|Windows|Windows.old|Program Files|Program Files (x86)|ProgramData|Users|Recovery|PerfLogs|MSOCache|WindowsApps|XboxGames|hiberfil.sys|pagefile.sys|swapfile.sys|DumpStack.log.tmp|Personal Vault");
    class Verdict { public int Rule, UpTo; public string Why; }
    readonly ConcurrentDictionary<string, Verdict> verdicts = new ConcurrentDictionary<string, Verdict>(StringComparer.Ordinal);
    int Judge(string rel, bool dir) { return Judge(rel, dir ? "d" : "f").Rule; }
    /// What a path is, for a file or for a folder of that name. UpTo: how much of it that is about, when it is about a folder above.
    Verdict Judge(string given, string kind) {
        Verdict v; string key = kind + given; if (verdicts.TryGetValue(key, out v)) return v; if (verdicts.Count > 50000) verdicts.Clear();
        return verdicts[key] = Think(given, kind == "d");
    }
    Verdict Think(string given, bool dir) {
        string rel = Disk.Plain(given); bool git = false, hooks = false; Place place = null; var v = new Verdict { UpTo = given.Length }; if (rel == "") return v;
        for (int from = 0, depth = 0; ; depth++) {
            int end = rel.IndexOf('/', from); bool d = end >= 0 || dir; v.UpTo = end < 0 ? rel.Length : end; string n = rel.Substring(from, v.UpTo - from), so = rel.Substring(0, v.UpTo), why = null; int r = FREE;
            if (depth == 0 && places.TryGetValue(n, out place)) { }
            else if (depth == 0 && (n[0] == '.' || atHome.Contains(n) || elsewhere.Contains(n) || n.StartsWith("ntuser", StringComparison.OrdinalIgnoreCase)) || depth == 1 && place != null && place.Wide && (n[0] == '.' || onDrive.Contains(n))) r = OWN;
            else if (git) { if (!d && (hooks || n.Equals("config", StringComparison.OrdinalIgnoreCase) || n.Equals("config.worktree", StringComparison.OrdinalIgnoreCase))) { r = WAITS; why = "your PC could run what is in this by itself"; } }
            else switch (Rules.For(so, n, d, out why)) { case Rule.Litter: case Rule.Apart: case Rule.Stays: r = OWN; break; case Rule.Secret: r = LOCKED; break; case Rule.Runs: r = WAITS; break; default: if (Rules.Starts(so, d, out why)) r = WAITS; break; }
            if (n.Equals(".git", StringComparison.OrdinalIgnoreCase)) git = true; if (git && n.Equals("hooks", StringComparison.OrdinalIgnoreCase)) hooks = true;
            if ((r == LOCKED || r == WAITS) && SaidYes(given.Substring(0, v.UpTo), r == WAITS)) r = FREE;
            if (r != FREE || end < 0) { v.Rule = r; v.Why = r == FREE ? null : why; return v; } from = end + 1;
        }
    }

    class Spot { public int Side, Rule; public string Why; public Stat St; }
    /// 0, or why not. Something locked is found, so that its name shows.
    int Find(string rel, out Spot s) {
        s = new Spot(); if (rel == "") return Disk.Look(homeDir, "", out s.St); Verdict f = Judge(rel, "f"), d = Judge(rel, "d");
        if (f.Rule != FREE || d.Rule != FREE) {
            if (LookAt(SIDE, rel, out s.St) == 0 && (s.Rule = s.St.Dir ? d.Rule : f.Rule) != FREE) { s.Side = SIDE; return 0; }
            if (f.Rule != FREE && f.Rule == d.Rule && f.UpTo < rel.Length) {      // below a folder of that kind
                if (f.Rule == OWN) return Err.ENOENT; string top = rel.Substring(0, f.UpTo); if (LookAt(SIDE, top) == 0) return Err.ENOENT;
                int no = LookAt(YOURS, top); if (no != 0) return no; Hold(top, f.Why, false); return Err.EACCES;
            }
        }
        int e = LookAt(YOURS, rel, out s.St); if (e != 0) return e; if (s.St.Kind == 'o') return Err.ENOENT;
        var v = s.St.Dir ? d : f; s.Rule = v.Rule; s.Why = v.Why; s.Side = YOURS; if (s.Rule == OWN) return Err.ENOENT;
        if (s.Rule == LOCKED && !s.St.Dir && ByClaude(rel, s.St)) s.Rule = FREE; return 0;
    }
    int Refuse(string rel, Spot s) { if (s.Rule != LOCKED || s.Side == SIDE) return 0; Hold(rel, s.Why, false); return Err.EACCES; }
    int GoesTo(string rel, bool dir) {      // where something new belongs
        var v = Judge(rel, dir ? "d" : "f"); bool above = v.UpTo < rel.Length; if (v.Rule == FREE || v.Rule == LOCKED && !dir && !above) return YOURS;
        if (v.Rule != OWN) Hold(rel.Substring(0, v.UpTo), dir || above ? "Claude made this, and your PC could run what is in it by itself" : v.Why, true); return SIDE;
    }

    // ---------- what is in a file ----------
    class Patch { public long At; public byte[] New; }
    class Seen { public string Secret; public List<Patch> Patches; }
    readonly ConcurrentDictionary<string, Seen> seen = new ConcurrentDictionary<string, Seen>(StringComparer.Ordinal); readonly bool[] serialStart = new bool[256];
    static void Fix(Seen s, byte[] b, int at, long from, int n) { foreach (var p in s.Patches) { long a = Math.Max(p.At, from), e = Math.Min(p.At + p.New.Length, from + n); for (long k = a; k < e; k++) b[at + k - from] = p.New[k - p.At]; } }
    static Seen LookInto(string name, byte[] b, int n, byte[][] serials, bool[] starts) {
        var s = new Seen(); if (Photos.Named(name) || Photos.Looks(b, n)) {
            if (n != b.Length) Array.Resize(ref b, n); var was = (byte[])b.Clone(); if (!Photos.Clean(b)) return s; s.Patches = new List<Patch>();
            for (int i = 0; i < n; i++) if (b[i] != was[i]) { int k = i; while (k < n && (b[k] != was[k] || k + 1 < n && b[k + 1] != was[k + 1])) k++; var p = new byte[k - i]; Buffer.BlockCopy(b, i, p, 0, p.Length); s.Patches.Add(new Patch { At = i, New = p }); i = k; } return s;
        }
        for (int i = 0; i < n; i++) if (starts[b[i]]) foreach (var x in serials) {      // in capitals or not, and as Notepad's UTF-16, too
            if (Same(b, i, n, x, 1) || Same(b, i, n, x, 2)) { s.Secret = "This PC’s serial number is in it"; return s; } }
        if (Array.IndexOf(b, (byte)0, 0, Math.Min(n, 8192)) < 0) s.Secret = Rules.Secret(b, n, true); return s;      // text
    }
    static int Low(int c) { return c >= 'A' && c <= 'Z' ? c + 32 : c; }
    static bool Same(byte[] b, int i, int n, byte[] x, int step) { if (i + x.Length * step > n) return false; for (int k = 0; k < x.Length; k++) if (Low(b[i + k * step]) != x[k] || step == 2 && b[i + k * 2 + 1] != 0) return false; return true; }
    [ThreadStatic] static byte[] look;
    int See(SafeFileHandle h, string rel, Stat st, out Seen s) {      // remembered, until the file changes
        s = null; if (st.Size < 7 || st.Size > (Photos.Named(rel) ? PhotoMax : LookMax)) return 0; string key = st.Id + " " + st.Written + " " + st.Size + (rel.IndexOf('/') < 0 ? "" : " " + rel.Substring(0, rel.IndexOf('/'))); if (seen.TryGetValue(key, out s)) return 0;
        var b = st.Size > 1 << 20 ? new byte[st.Size] : look ?? (look = new byte[1 << 20]); int n = 0, got, e; while (n < st.Size) { if ((e = Disk.ReadAt(h, b, n, (int)Math.Min(st.Size - n, 1 << 20), n, out got)) != 0) return e; if (got == 0) break; n += got; }
        if (Photos.Named(rel) || Photos.Looks(b, n)) { var c = new byte[n]; Buffer.BlockCopy(b, 0, c, 0, n); b = c; } s = LookInto(rel, b, n, serials, serialStart); if (seen.Count > 60000) seen.Clear(); seen[key] = s; return 0;
    }

    // ---------- what was changed, and the versions kept for undo ----------
    class Entry { public long Id; public char What; public string Rel, From; }      // c changed, n new, d deleted, m moved
    readonly List<Entry> entries = new List<Entry>(); long lastId;
    class Touch { public long When; public ulong Left; public bool Fresh, Wait; }      // Fresh: made by Claude just now; Wait: not in the log yet; Left: how Claude left it, so that a change of yours in between shows
    readonly Dictionary<string, Touch> touches = new Dictionary<string, Touch>(Any);
    long NewId() { lock (one) return lastId = Math.Max(Now, lastId + 1); }
    void WriteDown(long id, char what, string rel, string from) {
        lock (one) { entries.Add(new Entry { Id = id, What = what, Rel = rel, From = from }); try { File.AppendAllText(Path.Combine(state, "log"), N(id) + "\t" + what + "\t" + Layer.Enc(rel) + "\t" + Layer.Enc(from ?? "") + "\n"); } catch (IOException) { } }
        Say("{\"project\":" + Layer.Json(Me) + ",\"change\":" + N(id) + "}");
    }
    static bool Quiet(string rel) { return rel.IndexOf(".git", StringComparison.OrdinalIgnoreCase) >= 0 && (Under(rel, ".git") || rel.IndexOf("/.git/", StringComparison.OrdinalIgnoreCase) >= 0); }      // Git keeps its own past
    void Mark(string rel, bool fresh, bool wait) { lock (one) { Touch t; if (!touches.TryGetValue(rel, out t)) touches[rel] = t = new Touch(); t.When = Now; t.Fresh = fresh; t.Wait = wait; } }
    void LeftAs(string rel, Stat st) { lock (one) { Touch t; if (touches.TryGetValue(rel, out t)) t.Left = AsLeft(st); } }
    void Unmark(string rel) { lock (one) { touches.Remove(rel); if (touches.Count > 0) foreach (string k in touches.Keys.Where(x => Under(x, rel)).ToList()) touches.Remove(k); } }
    /// Before a file of yours is changed, or goes. If this is not 0, it is not touched at all.
    int Keep(string rel, Dir dir, string name, bool gone) {
        if (Quiet(rel) && !gone) return 0; Stat st; int e = Disk.Look(dir, name, out st); if (e != 0) return e; bool fresh, again;
        lock (one) { Touch t; if (touches.TryGetValue(rel, out t) && t.Left != 0 && t.Left != AsLeft(st)) { Unmark(rel); t = null; } fresh = t != null && t.Fresh; again = t != null && Now - t.When < Again * 1000; if (t != null && !gone) t.When = Now; if (gone && (fresh || again)) Unmark(rel); }
        if (gone && fresh) return Disk.Remove(dir, name); if (!gone && (fresh || again)) return 0;
        long id = NewId(); string nm = N(id);
        if (gone) { if (Disk.Shift(dir, name, keptDir, nm, false) != 0) { if (st.File && (e = Disk.Twin(dir, name, keptDir, nm)) != 0) return e; if ((e = Disk.Remove(dir, name)) != 0) { Disk.Remove(keptDir, nm); return e; } } }      // from another drive it cannot simply be moved there
        else if (st.File && st.Size > 0 && (e = Disk.Twin(dir, name, keptDir, nm)) != 0) return e;
        if (!gone) Mark(rel, false, false); WriteDown(id, gone ? 'd' : 'c', rel, null); return 0;
    }
    void Made(string rel) { Mark(rel, true, !Quiet(rel)); }
    void Moved(string from, string to, bool dir) {
        bool fresh, wait; lock (one) {
            Touch t, o; touches.TryGetValue(from, out t); fresh = t != null && t.Fresh; wait = t != null && t.Wait; ulong left = t == null ? 0 : t.Left; bool over = touches.TryGetValue(to, out o) && !o.Fresh;
            if (dir) foreach (string k in touches.Keys.Where(x => Under(x, from)).ToList()) { var x = touches[k]; touches.Remove(k); touches[to + k.Substring(from.Length)] = x; }
            else { Unmark(from); if (fresh) Mark(to, !over, !over && wait && !Quiet(to)); if (touches.TryGetValue(to, out t)) t.Left = left; }
            foreach (var l in new[] { held, shared, own }) { var some = l.Keys.Where(x => Under(x, from)).ToList(); foreach (string k in some) { var x = l[k]; l.Remove(k); l[to + k.Substring(from.Length)] = x; } if (some.Count > 0) { Save(l); news = true; } }
        }
        if (!fresh && !(Quiet(from) && Quiet(to))) WriteDown(NewId(), 'm', to, from);
    }
    bool Undo(Entry x) {
        string name, nm = N(x.Id); int e; Stat now = new Stat(), old; Dir a = Above(YOURS, x.Rel, out name, out e); bool there = a != null && Disk.Look(a, name, out now) == 0, have = Disk.Look(keptDir, nm, out old) == 0;
        try {
            if (x.What == 'm') {      // back to its old name, where that is free
                if (!there || LookAt(YOURS, x.From) == 0 || MakeAbove(YOURS, x.From) != 0) return false; string was; using (var f = Above(YOURS, x.From, out was, out e)) if (f == null || Carry(a, name, f, was) != 0) return false; WriteDown(NewId(), 'm', x.From, x.Rel); return true;
            }
            if (x.What == 'd' && !have) return false;
            if (x.What == 'd' && old.Dir) { if (there || MakeAbove(YOURS, x.Rel) != 0) return false; if (a != null) a.Dispose(); a = Above(YOURS, x.Rel, out name, out e); return a != null && Disk.Shift(keptDir, nm, a, name, false) == 0; }
            if (there && now.Dir) return false; Unmark(x.Rel);
            if (x.What == 'n') return there && Keep(x.Rel, a, name, true) == 0;
            if (a == null) { if (MakeAbove(YOURS, x.Rel) != 0 || (a = Above(YOURS, x.Rel, out name, out e)) == null) return false; }
            string tmp = Rules.Tmp + nm; if (have) { if (Copy(keptDir, nm, a, tmp, old) != 0) return false; } else using (var z = Disk.File(a, tmp, Disk.NEW, out e)) if (z == null) return false;      // it was empty
            if (there && Keep(x.Rel, a, name, false) != 0) { Disk.Remove(a, tmp); return false; }
            bool ok = Disk.Shift(a, tmp, a, name, true) == 0; if (ok && !there) WriteDown(NewId(), 'n', x.Rel, null); if (!ok) Disk.Remove(a, tmp); return ok;
        } finally { if (a != null) a.Dispose(); }
    }
    static int Copy(Dir from, string name, Dir into, string to, Stat st) { if (st.Kind != 'l') return Disk.Twin(from, name, into, to); int e; string t = Disk.Target(from, name, out e); return t == null ? e : Disk.NewLink(into, to, t); }
    /// Moves one thing of yours, also to another drive.
    static int Carry(Dir a, string name, Dir b, string to) { int e = Disk.Shift(a, name, b, to, false); if (e != Err.EXDEV) return e; Stat st; e = Disk.Look(a, name, out st); if (e == 0 && st.Dir) e = Err.EXDEV; if (e == 0) e = Copy(a, name, b, to, st); return e != 0 ? e : Disk.Remove(a, name); }
    void ShowLog() {
        lock (one) Say("{\"log\":" + Layer.Json(Me) + ",\"changes\":[" + string.Join(",", Enumerable.Reverse(entries).Take(300).Select(x => "{\"id\":" + N(x.Id) + ",\"what\":\"" + (x.What == 'c' ? "changed" : x.What == 'n' ? "created" : x.What == 'd' ? "deleted" : "moved") + "\",\"file\":" + Layer.Json(x.Rel) + (x.From == null ? "" : ",\"from\":" + Layer.Json(x.From)) + ",\"undo\":true}")) + "]}");
    }
    void Show() {
        lock (one) { news = false; Say("{\"project\":" + Layer.Json(Me) + ",\"direct\":true,\"files\":0,\"path\":" + Layer.Json(home) + ",\"held\":[" + string.Join(",", held.Select(x => "{\"file\":" + Layer.Json(x.Key) + ",\"why\":" + Layer.Json(x.Value.Why) + ",\"claude\":" + (x.Value.Claude ? "true" : "false") + "}")) + "],\"shared\":[" + string.Join(",", shared.Keys.Select(Layer.Json)) + "],\"places\":[" + string.Join(",", places.Values.OrderBy(x => x.Name, Any).Select(x => "{\"name\":" + Layer.Json(x.Name) + ",\"path\":" + Layer.Json(x.Path) + ",\"added\":" + (x.Added ? "true" : "false") + "}")) + "]}"); }
    }
    static void RemoveAll(string p) { try { var a = File.GetAttributes(p); if ((a & FileAttributes.Directory) == 0 || (a & FileAttributes.ReparsePoint) != 0) { if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(p, FileAttributes.Normal); if ((a & FileAttributes.Directory) != 0) Directory.Delete(p, false); else File.Delete(p); return; } foreach (string x in Directory.GetFileSystemEntries(p)) RemoveAll(x); Directory.Delete(p, false); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    static long SizeOf(FileSystemInfo f) { if ((f.Attributes & FileAttributes.ReparsePoint) != 0) return 0; var d = f as DirectoryInfo; try { return d == null ? ((FileInfo)f).Length : d.GetFileSystemInfos().Sum(x => SizeOf(x)); } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } }
    void Tidy() {      // when starting: read the log, and let go of what is old. The last three days stay in any case
        string log = Path.Combine(state, "log"); long id, old = Now - KeepDays * 86400000L; if (File.Exists(log)) {
            var all = File.ReadAllLines(log); foreach (string l in all) { var w = l.Split('\t'); if (w.Length == 4 && long.TryParse(w[0], out id) && id >= old && w[1].Length == 1) { entries.Add(new Entry { Id = id, What = w[1][0], Rel = Layer.Dec(w[2]), From = w[3] == "" ? null : Layer.Dec(w[3]) }); lastId = Math.Max(lastId, id); } }
            if (all.Length > entries.Count + 1000) File.WriteAllLines(log, entries.Select(x => N(x.Id) + "\t" + x.What + "\t" + Layer.Enc(x.Rel) + "\t" + Layer.Enc(x.From ?? "")));
        }
        ThreadPool.QueueUserWorkItem(o => {
            var kept = new List<KeyValuePair<long, long>>(); foreach (var f in new DirectoryInfo(Path.Combine(state, "kept")).GetFileSystemInfos()) { if (!long.TryParse(f.Name, out id)) continue; if (id < old) RemoveAll(f.FullName); else kept.Add(new KeyValuePair<long, long>(id, SizeOf(f))); }
            long sum = kept.Sum(x => x.Value); foreach (var x in kept.OrderBy(k => k.Key).TakeWhile(k => k.Key < Now - 3 * 86400000L)) { if (sum <= KeepBytes) break; RemoveAll(Path.Combine(state, "kept", N(x.Key))); sum -= x.Value; }
        });
    }

    // ---------- names the cage's Linux has asked about ----------
    class Node { public Node Up; public string Name; public ulong Id, Refs; public bool Gone; public Dictionary<string, Node> Kids; }
    readonly Dictionary<ulong, Node> nodes = new Dictionary<ulong, Node>(); ulong nextNode = 2; readonly object tree = new object();
    Node Enter(Node up, string name) {      // one more reference to it
        Node n; if (up.Kids == null) up.Kids = new Dictionary<string, Node>(StringComparer.Ordinal); if (!up.Kids.TryGetValue(name, out n)) nodes[nextNode] = up.Kids[name] = n = new Node { Up = up, Name = name, Id = nextNode++ }; n.Refs++; return n;
    }
    static void TakeOut(Node n) { if (!n.Gone) n.Up.Kids.Remove(n.Name); }
    Dictionary<Node, int> below = new Dictionary<Node, int>();      // children that are gone but still known, by the folder they were in
    void Leave(Node n, ulong refs) {
        n.Refs = refs > n.Refs ? 0 : n.Refs - refs;
        while (n.Id != 1 && n.Refs == 0 && (n.Kids == null || n.Kids.Count == 0) && !below.ContainsKey(n)) { var up = n.Up; if (n.Gone) Fewer(up); else TakeOut(n); nodes.Remove(n.Id); n = up; }
    }
    void Fewer(Node up) { int k = below[up]; if (k == 1) below.Remove(up); else below[up] = k - 1; }
    void Gone(Node n) { if (n.Gone) return; TakeOut(n); n.Gone = true; int k; below.TryGetValue(n.Up, out k); below[n.Up] = k + 1; }
    int PathOf(ulong id, string name, out string path) {      // "" is the home folder. 0, or why not
        path = ""; if (name != null && (name == "" || name == "." || name == ".." || name.IndexOf('/') >= 0 || name.IndexOf('\0') >= 0)) return Err.EINVAL; if (name != null && name.Length > 255) return Err.ENAMETOOLONG;
        lock (tree) {
            Node n; if (!nodes.TryGetValue(id, out n)) return Err.ESTALE; if (n.Id == 1) { path = name ?? ""; return 0; } if (n.Up.Id == 1 && !n.Gone) { path = name == null ? n.Name : n.Name + "/" + name; return 0; }
            var all = new List<string>(); if (name != null) all.Add(name); int length = 0; for (; n.Id != 1; n = n.Up) { if (n.Gone) return Err.ENOENT; all.Add(n.Name); length += n.Name.Length + 1; if (length > 16000) return Err.ENAMETOOLONG; }
            all.Reverse(); path = string.Join("/", all); return 0;
        }
    }

    // ---------- open files and folders ----------
    class Open { public SafeFileHandle File; public int Uses = 1; public bool IsDir, Writes, Side; public volatile bool Kept, Wrote; public string Rel; public Seen Seen; public List<Item> Items; }      // Uses: requests busy with it, and one while it is open
    readonly Dictionary<ulong, Open> opens = new Dictionary<ulong, Open>(); ulong nextOpen = 1; readonly object hands = new object();
    ulong Give(Open o) { lock (hands) { opens[nextOpen] = o; return nextOpen++; } }
    Open Take(ulong h, bool dir) { lock (hands) { Open o; if (!opens.TryGetValue(h, out o) || o.IsDir != dir) return null; o.Uses++; return o; } }
    void LetGo(Open o) { lock (hands) if (--o.Uses > 0) return; if (o.File != null) CloseFile(o); }
    void Label(SafeFileHandle h, string rel) { if (Rules.Program(Last(rel)) || Under(rel, "Downloads") || Program(h)) Disk.Foreign(h); }
    static bool Program(SafeFileHandle h) { var b = new byte[2]; int got; return Disk.ReadAt(h, b, 0, 2, 0, out got) == 0 && got == 2 && b[0] == 'M' && b[1] == 'Z'; }
    void Arrived(string rel, Stat st) {      // something new in Downloads
        string n = Last(rel); if (st.Size == 0 || !rel.StartsWith("Downloads/", StringComparison.OrdinalIgnoreCase) || rel.LastIndexOf('/') != 9 || n[0] == '.' || new[] { ".crdownload", ".part", ".tmp" }.Any(e => n.EndsWith(e, StringComparison.OrdinalIgnoreCase)) || n.StartsWith("Unconfirmed ")) return;
        Say("{\"saved\":" + Layer.Json(OnPc(rel)) + "}");
    }
    string OnPc(string rel) { int i = rel.IndexOf('/'); Place p; return (places.TryGetValue(i < 0 ? rel : rel.Substring(0, i), out p) ? p.Path + (i < 0 ? "" : rel.Substring(i)) : home + "/" + rel).Replace('/', '\\'); }
    int Change(string rel, int side) { if (side == SIDE) return 0; string n; int e; using (var a = Above(YOURS, rel, out n, out e)) return a == null ? e : Keep(rel, a, n, false); }
    int CopyUp(string rel, Spot s) {      // your PC runs what is in this by itself: from here on Claude has its own version
        int e = MakeAbove(SIDE, rel); if (e != 0) return e; string n, m; using (var f = Above(YOURS, rel, out n, out e)) { if (f == null) return e; using (var t = Above(SIDE, rel, out m, out e)) { if (t == null) return e; if ((e = Disk.Twin(f, n, t, m)) != 0) return e; } } Hold(rel, s.Why, true); s.Side = SIDE; return 0;
    }
    int OpenFile(string rel, Spot s, uint flags, out Open o) {      // Linux's flags
        o = null; uint how = flags & 3; bool write = how != 0, cut = (flags & 0x200) != 0; if (!s.St.File) return s.St.Dir ? Err.EISDIR : Err.ELOOP; int e = Refuse(rel, s); if (e != 0) return e;
        if ((write || cut) && s.Rule == WAITS && s.Side == YOURS && (e = CopyUp(rel, s)) != 0) return e; if (cut && s.Side == YOURS && (e = Change(rel, YOURS)) != 0) return e;
        var h = OpenAt(s.Side, rel, write || cut ? Disk.TO_WRITE : Disk.TO_READ, out e); if (h == null) return e; o = new Open { File = h, Writes = write, Kept = cut, Wrote = cut, Side = s.Side == SIDE, Rel = rel };
        if ((e = Disk.Look(h, out s.St)) == 0 && cut) { e = Disk.Cut(h, 0); s.St.Size = 0; if (e == 0) Disk.Stamp(h, 0, DateTime.UtcNow.ToFileTimeUtc()); }
        if (e == 0 && how != 1 && !cut && s.Side == YOURS && !Quiet(rel)) { e = See(h, rel, s.St, out o.Seen); if (e == 0 && o.Seen != null && o.Seen.Secret != null && !SaidYes(rel, false) && !ByClaude(rel, s.St)) { Hold(rel, o.Seen.Secret, false); e = Err.EACCES; } }
        if (e != 0) { h.Dispose(); o = null; } return e;
    }
    void CloseFile(Open o) {
        Stat st; if (o.Wrote && !o.Side && Disk.Look(o.File, out st) == 0) {
            Label(o.File, o.Rel); Disk.Look(o.File, out st); Seen s = null; if (!Quiet(o.Rel)) See(o.File, o.Rel, st, out s);
            LeftAs(o.Rel, st); if (s != null && s.Secret != null || Judge(o.Rel, false) == LOCKED) MarkOwn(o.Rel, st); Arrived(o.Rel, st);      // Claude wrote it, so it may read it again
        }
        o.File.Dispose();
    }
    int ListInto(string rel, int side, List<Item> into) {      // names and what they are, as the cage may see them
        string sub; Dir r = RootOf(side, rel, out sub); int e; if (r == null) return Err.ENOENT; var all = new List<Item>(); using (var d = Disk.Folder(r, sub, out e)) { if (d == null) return e; if ((e = Disk.All(d, all)) != 0) return e; }
        HashSet<string> had = side == SIDE && into.Count > 0 ? new HashSet<string>(into.Select(x => x.Name), Any) : null; string top = rel == "" ? "" : rel + "/";
        foreach (var i in all) {
            if (i.St.Kind == 'o' || !Rules.NameFits(i.Name) || side == YOURS && rel == "" && places.ContainsKey(i.Name)) continue; int rule = Judge(top + i.Name, i.St.Dir); if (side == YOURS ? rule == OWN : rule == FREE) continue;
            if (had != null && had.Contains(i.Name)) { int k = into.FindIndex(x => x.Name.Equals(i.Name, StringComparison.OrdinalIgnoreCase)); into[k] = new Item { Name = into[k].Name, St = i.St }; continue; } into.Add(i);
        }
        return 0;
    }
    static int Patient(Func<int> f) { for (int i = 0; ; i++) { int e = f(); if (e != Err.EBUSY && e != Err.EACCES || i >= (e == Err.EBUSY ? 14 : 6)) return e; Thread.Sleep(i < 4 ? 5 : 40); } }      // a virus scanner, or the end of a program in the cage, may still have it open
    int RemoveDir(string rel, Spot s) {
        var left = new List<Item>(); int e = 0; Stat st; if (s.Side == YOURS) { if (LookAt(SIDE, rel, out st) == 0 && st.Dir) e = ListInto(rel, SIDE, left); if (e != 0 || left.Count > 0) return e != 0 ? e : Err.ENOTEMPTY; }
        string name; using (var a = Above(s.Side, rel, out name, out e)) {
            if (a == null) return e; bool fresh; lock (one) { Touch t; fresh = touches.TryGetValue(rel, out t) && t.Fresh; } if (s.Side == SIDE || fresh) e = Patient(() => Disk.Remove(a, name));
            if (s.Side == YOURS && (!fresh || e == Err.ENOTEMPTY)) {      // it is kept, with what Claude does not see and would miss, such as desktop.ini
                var all = new List<Item>(); using (var d = Disk.Folder(a, name, out e)) { if (d == null) return e; if ((e = Disk.All(d, all)) != 0) return e; } if (all.Any(i => Judge(rel + "/" + i.Name, i.St.Dir) != OWN)) return Err.ENOTEMPTY;
                long id = NewId(); e = Patient(() => Disk.Shift(a, name, keptDir, N(id), false)); if (e == 0) WriteDown(id, 'd', rel, null); else if (all.Count == 0) e = Disk.Remove(a, name);
            }
        }
        if (e != 0) return e; if (s.Side == YOURS) { int x; string n; using (var w = Above(SIDE, rel, out n, out x)) if (w != null) Disk.Remove(w, n); } Unmark(rel); return 0;
    }
    bool RunsBelow(string rel) { return new[] { "x", "settings", "hooks/x", "config", "x.dll" }.Any(n => Judge(rel + "/" + n, false) != FREE); }
    int Rename(string from, string to, uint flags) {
        Spot a, b; int e = Find(from, out a); if (e != 0 || (e = Refuse(from, a)) != 0) return e; bool dir = a.St.Dir; e = Find(to, out b); bool there = e == 0; if (!there && e != Err.ENOENT) return e; if ((flags & ~1u) != 0) return Err.EINVAL; if (there && (flags & 1) != 0) return Err.EEXIST; if (there && (e = Refuse(to, b)) != 0) return e;
        if (!Rules.NameFits(Last(to))) return Err.EINVAL; int side = there && b.Side == SIDE ? SIDE : GoesTo(to, dir); if (dir && (side != a.Side || side == YOURS && RunsBelow(to) && !RunsBelow(from))) return Err.EXDEV;      // then it is copied file by file, and each is looked at
        if ((e = Ready(side, to)) != 0) return e; bool same = there && a.Side == b.Side && a.St.Id == b.St.Id && a.St.Written == b.St.Written; string x, y;
        using (var f = Above(a.Side, from, out x, out e)) { if (f == null) return e; using (var t = Above(side, to, out y, out e)) {
            if (t == null) return e; if (there && b.St.Dir && !same) { if (!dir) return Err.EISDIR; if ((e = RemoveDir(to, b)) != 0) return e; } else if (there && dir && !same) return Err.ENOTDIR;
            if (there && !same && b.Side == YOURS && side == YOURS && !b.St.Dir && (e = Keep(to, t, y, false)) != 0) return e; if (a.Side == YOURS && side == SIDE && (e = Keep(from, f, x, false)) != 0) return e;
            if ((e = Patient(() => Disk.Shift(f, x, t, y, there))) != 0) return e;
            if (side == YOURS && !dir && a.St.File) { int no; if (!same) using (var h = Disk.File(t, y, Disk.TO_WRITE, out no)) if (h != null) Label(h, to); if (Judge(to, false) == LOCKED || ByClaude(from, a.St)) MarkOwn(to, a.St); }
        } }
        Stat st; if (dir && side == YOURS && LookAt(SIDE, from, out st) == 0 && Ready(SIDE, to) == 0) using (var f = Above(SIDE, from, out x, out e)) using (var t = Above(SIDE, to, out y, out e)) if (f != null && t != null) Disk.Shift(f, x, t, y, false);
        if (a.Side == YOURS && side == YOURS) Moved(from, to, dir); else if (side == YOURS) Made(to); if (side == YOURS && !dir) Arrived(to, a.St); return 0;
    }

    // ---------- links ----------
    string InCage(string pc) {      // C:\Users\you\Documents\x as the cage calls it. Null: it cannot be seen from there
        var p = places.Values.Where(x => Within(pc, x.Path)).OrderByDescending(x => x.Path.Length).FirstOrDefault(); if (p != null) return (p.Name + "/" + pc.TrimEnd('\\').Substring(Math.Min(pc.TrimEnd('\\').Length, p.Path.TrimEnd('\\').Length)).Trim('\\').Replace('\\', '/')).TrimEnd('/');
        return Within(pc, home) ? pc.TrimEnd('\\').Substring(home.Length).Trim('\\').Replace('\\', '/') : null;
    }
    string Leads(string rel, Spot s, out int e) {      // what a link says, without your account name in it
        string sub; Dir r = RootOf(s.Side, rel, out sub); e = Err.ENOENT; string t = r == null ? null : Disk.Target(r, sub, out e); if (t == null) return null;
        if (t.StartsWith("/")) return s.Side == SIDE || Under(t, Here) ? t : "/elsewhere"; if (t.Length < 2 || t[1] != ':' && t[0] != '\\') return t.Replace('\\', '/'); string there = InCage(t); return there == null ? "/elsewhere" : there == "" ? Here : Here + "/" + there;
    }
    int MayPoint(string rel, string to) {      // a new link in your files: only to other files of yours that Claude sees too
        if (to.StartsWith("/") && !Under(to, Here)) return Err.EPERM; string full = to.StartsWith("/") ? to.Substring(Here.Length) : (rel.LastIndexOf('/') < 0 ? "" : rel.Substring(0, rel.LastIndexOf('/'))) + "/" + to; var part = new List<string>();
        foreach (string w in full.Split('/')) { if (w == "" || w == ".") continue; if (w == "..") { if (part.Count == 0) return Err.EPERM; part.RemoveAt(part.Count - 1); } else if (!Rules.NameFits(w)) return Err.EPERM; else part.Add(w); }
        string at = string.Join("/", part); return at != "" && (Judge(at, true) != FREE || Judge(at, false) != FREE) ? Err.EPERM : 0;
    }

    // ---------- the language of the pipe (linux/fuse.h, version 7.31) ----------
    const int LOOKUP = 1, FORGET = 2, GETATTR = 3, SETATTR = 4, READLINK = 5, SYMLINK = 6, MKNOD = 8, MKDIR = 9, UNLINK = 10, RMDIR = 11, RENAME = 12, LINK = 13, OPEN = 14, READ = 15, WRITE = 16, STATFS = 17, RELEASE = 18, FSYNC = 20, INIT = 26, OPENDIR = 27, READDIR = 28, RELEASEDIR = 29, CREATE = 35, INTERRUPT = 36, DESTROY = 38, BATCH_FORGET = 42, READDIRPLUS = 44, RENAME2 = 45;
    const int NOTHING = -1, HEAD = 16; Stream pipeIn, pipeOut; readonly object ears = new object(), mouth = new object(); volatile bool begun; readonly byte[] heard = new byte[65536]; int heardFrom, heardMore;
    static uint U4(byte[] b, int i) { return (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24); }
    static ulong U8(byte[] b, int i) { return U4(b, i) | (ulong)U4(b, i + 4) << 32; }
    static void P4(byte[] b, int i, uint v) { b[i] = (byte)v; b[i + 1] = (byte)(v >> 8); b[i + 2] = (byte)(v >> 16); b[i + 3] = (byte)(v >> 24); }
    static void P8(byte[] b, int i, ulong v) { P4(b, i, (uint)v); P4(b, i + 4, (uint)(v >> 32)); }
    static readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);
    static string Text(byte[] b, ref int at, int end) { int z = Array.IndexOf(b, (byte)0, at, end - at); if (z < 0) return null; string s; try { s = utf8.GetString(b, at, z - at); } catch (ArgumentException) { s = "\0"; } at = z + 1; return s; }      // \0 fits nowhere
    bool Hear(byte[] b, int at, int n) {
        while (n > 0) {
            if (heardMore == 0) { if (n >= heard.Length) { int r = pipeIn.Read(b, at, n); if (r <= 0) return false; at += r; n -= r; continue; } heardMore = pipeIn.Read(heard, 0, heard.Length); heardFrom = 0; if (heardMore <= 0) return false; }
            int t = Math.Min(heardMore, n); Buffer.BlockCopy(heard, heardFrom, b, at, t); heardFrom += t; heardMore -= t; at += t; n -= t;
        }
        return true;
    }
    static uint Good(Stat st) { return st.File && st.Links > 1 ? 0u : 1u; }      // seconds Linux need not ask again. A file with two names can change by the other one
    static readonly HashSet<string> scripts = Set("gradlew|mvnw|configure");
    void Attr(byte[] o, int i, string name, Stat s) {
        const long epoch = 116444736000000000; Array.Clear(o, i, 88); P8(o, i, s.Id); P8(o, i + 8, (ulong)s.Size); P8(o, i + 16, (ulong)((s.Room + 511) / 512)); int k = 0;
        foreach (long t in new[] { s.Read, s.Written, s.Changed }) { long u = Math.Max(0, t - epoch); P8(o, i + 24 + 8 * k, (ulong)(u / 10000000)); P4(o, i + 48 + 4 * k, (uint)(u % 10000000 * 100)); k++; }
        uint run = s.Mode != 0 ? s.Mode & 0x49 : name.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) || scripts.Contains(name) ? 0x49u : 0;      // Windows has no such mark; what a Linux program sets is kept beside the file
        P4(o, i + 60, s.Dir ? 0x41edu : s.Kind == 'l' ? 0xa1ffu : 0x81a4u & (s.Fixed ? ~0x92u : ~0u) | run); P4(o, i + 64, 1); P4(o, i + 68, me); P4(o, i + 72, mine); P4(o, i + 80, 4096);
    }
    int Entry_(byte[] o, int at, ulong up, string name, Stat st) { ulong id = 0; lock (tree) { Node n; if (nodes.TryGetValue(up, out n)) id = Enter(n, name).Id; } Array.Clear(o, at, 40); P8(o, at, id); P8(o, at + 16, 1); P8(o, at + 24, Good(st)); Attr(o, at + 40, name, st); return 128; }
    static long Time(ulong s, uint ns) { return 116444736000000000 + (long)Math.Min(s, 200000000000ul) * 10000000 + ns % 1000000000 / 100; }

    /// Answers one request: D holds what follows its head, from 0 to N. The answer goes into O after HEAD. Returns 0 or why not.
    int One(int op, ulong node, byte[] d, int n, byte[] o, out int len) {
        len = 0; int e, at = 0; string p, q, name, sub; Spot s; Open h = null; Stat st;
        try {
            switch (op) {
                case INIT:
                    if (n < 16) return Err.EINVAL; if (U4(d, 0) != 7 || U4(d, 4) < 31) { Console.Error.WriteLine("The cage's Linux is too old for this"); return Err.EPROTO; }
                    Array.Clear(o, HEAD, 64); P4(o, HEAD, 7); P4(o, HEAD + 4, 31); P4(o, HEAD + 8, U4(d, 8)); P4(o, HEAD + 12, U4(d, 12) & (1u << 0 | 1u << 3 | 1u << 5 | 1u << 12 | 1u << 13 | 1u << 14 | 1u << 18 | 1u << 22)); o[HEAD + 16] = 64; o[HEAD + 18] = 48; P4(o, HEAD + 20, SayMax); P4(o, HEAD + 24, 1); o[HEAD + 29] = 1;
                    begun = true; len = 64; return 0;
                case FORGET: lock (tree) { Node x; if (n >= 8 && nodes.TryGetValue(node, out x)) Leave(x, U8(d, 0)); } return NOTHING;
                case BATCH_FORGET: lock (tree) for (int i = 0; n >= 8 && i < U4(d, 0) && 8 + (i + 1) * 16 <= n; i++) { Node x; if (nodes.TryGetValue(U8(d, 8 + i * 16), out x)) Leave(x, U8(d, 16 + i * 16)); } return NOTHING;
                case INTERRUPT: return NOTHING;
                case LOOKUP:
                    name = Text(d, ref at, n); if (name == null) return Err.EINVAL; if ((e = PathOf(node, name, out p)) != 0) return e; s = null; e = Err.ENOENT; if (Rules.NameFits(name)) e = Find(p, out s);
                    if (e == Err.ENOENT || e == Err.ENOTDIR) { Array.Clear(o, HEAD, 128); P8(o, HEAD + 16, 1); len = 128; return 0; } if (e != 0) return e; len = Entry_(o, HEAD, node, name, s.St); return 0;
                case GETATTR:
                    if (n < 16) return Err.EINVAL; if ((U4(d, 0) & 1) != 0 && (h = Take(U8(d, 8), false)) != null) { p = h.Rel; if ((e = Disk.Look(h.File, out st)) != 0) return e; } else { if ((e = PathOf(node, null, out p)) != 0 || (e = Find(p, out s)) != 0) return e; st = s.St; }
                    return AttrOut(o, p, st, out len);
                case SETATTR: return SetAttr(node, d, n, o, ref h, out len);
                case READLINK: if ((e = PathOf(node, null, out p)) != 0 || (e = Find(p, out s)) != 0 || (e = Refuse(p, s)) != 0) return e; q = Leads(p, s, out e); if (q == null) return e; len = Math.Min(4095, Encoding.UTF8.GetByteCount(q)); Buffer.BlockCopy(Encoding.UTF8.GetBytes(q), 0, o, HEAD, len); return 0;
                case SYMLINK: {
                    name = Text(d, ref at, n); string to = name == null ? null : Text(d, ref at, n); if (to == null || to == "" || to.IndexOf('\0') >= 0) return Err.EINVAL; if ((e = PathOf(node, name, out p)) != 0) return e; if (!Rules.NameFits(name)) return Err.EINVAL; if ((e = Find(p, out s)) != Err.ENOENT) return e == 0 ? Err.EEXIST : e;
                    int side = GoesTo(p, false); if (side == YOURS && (e = MayPoint(p, to)) != 0 || (e = Ready(side, p)) != 0) return e; using (var a = Above(side, p, out sub, out e)) { if (a == null || (e = Disk.NewLink(a, sub, to)) != 0 || (e = Disk.Look(a, sub, out st)) != 0) return e; } if (side == YOURS) Made(p); len = Entry_(o, HEAD, node, name, st); return 0;
                }
                case MKDIR: {
                    at = 8; name = n < 9 ? null : Text(d, ref at, n); if (name == null) return Err.EINVAL; if ((e = PathOf(node, name, out p)) != 0) return e; if (!Rules.NameFits(name)) return Err.EINVAL; if ((e = Find(p, out s)) != Err.ENOENT) return e == 0 ? Err.EEXIST : e;
                    int side = GoesTo(p, true); if ((e = Ready(side, p)) != 0) return e; using (var a = Above(side, p, out sub, out e)) { if (a == null || (e = Disk.NewFolder(a, sub)) != 0 || (e = Disk.Look(a, sub, out st)) != 0) return e; } if (side == YOURS) Mark(p, true, false); len = Entry_(o, HEAD, node, name, st); return 0;
                }
                case MKNOD: case CREATE: {
                    at = 16; name = n < 17 ? null : Text(d, ref at, n); if (name == null) return Err.EINVAL; bool create = op == CREATE; uint mode = (create ? U4(d, 4) : U4(d, 0)) & ~0x12u, flags = create ? U4(d, 0) : 0x80; if ((mode & 0xf000) != 0 && (mode & 0xf000) != 0x8000) return Err.EPERM;
                    if ((e = PathOf(node, name, out p)) != 0) return e; if (!Rules.NameFits(name)) return Err.EINVAL; Open f; e = Find(p, out s); if (e != 0 && e != Err.ENOENT) return e;
                    if (e == 0) { if ((flags & 0x80) != 0) return Err.EEXIST; if ((e = OpenFile(p, s, flags, out f)) != 0) return e; st = s.St; }
                    else {
                        int side = GoesTo(p, false); if ((e = Ready(side, p)) != 0) return e; var file = OpenAt(side, p, Disk.NEW, out e); if (file == null) return Blocked(p, e); if ((mode & 0x49) != 0 || (mode & 0x80) == 0) Disk.Allow(file, mode & 0x1ff); if ((e = Disk.Look(file, out st)) != 0) { file.Dispose(); return e; }
                        if (side == YOURS) Made(p); f = new Open { File = file, Writes = true, Kept = true, Wrote = true, Side = side == SIDE, Rel = p };
                    }
                    len = Entry_(o, HEAD, node, name, st); if (create) { P8(o, HEAD + 128, Give(f)); P8(o, HEAD + 136, Good(st) != 0 ? 2u : 0u); len = 144; } else CloseFile(f); return 0;
                }
                case UNLINK: case RMDIR: {
                    name = Text(d, ref at, n); if (name == null) return Err.EINVAL; if ((e = PathOf(node, name, out p)) != 0 || (e = Find(p, out s)) != 0 || (e = Refuse(p, s)) != 0) return e; if (op == RMDIR != s.St.Dir) return op == RMDIR ? Err.ENOTDIR : Err.EISDIR;
                    if (op == RMDIR) e = RemoveDir(p, s); else using (var a = Above(s.Side, p, out sub, out e)) if (a != null) { string x = sub; e = Patient(() => s.Side == SIDE ? Disk.Remove(a, x) : Keep(p, a, x, true)); } if (e != 0) return Blocked(p, e);
                    lock (one) { if (s.Side == SIDE && held.Remove(p)) { Save(held); news = true; } if (op == UNLINK && own.Remove(p)) Save(own); } lock (tree) { Node up, x; if (nodes.TryGetValue(node, out up) && up.Kids != null && up.Kids.TryGetValue(name, out x)) Gone(x); } return 0;
                }
                case RENAME: case RENAME2: {
                    at = op == RENAME ? 8 : 16; if (n < at) return Err.EINVAL; uint flags = op == RENAME ? 0 : U4(d, 8); name = Text(d, ref at, n); string to = name == null ? null : Text(d, ref at, n); if (to == null) return Err.EINVAL; ulong into = U8(d, 0);
                    if ((e = PathOf(node, name, out p)) != 0 || (e = PathOf(into, to, out q)) != 0) return e; if ((e = Rename(p, q, flags)) != 0) return Blocked(q, e);
                    lock (tree) {
                        Node u1, u2, x = null, y = null; if (nodes.TryGetValue(node, out u1) && u1.Kids != null) u1.Kids.TryGetValue(name, out x); if (nodes.TryGetValue(into, out u2) && u2.Kids != null) u2.Kids.TryGetValue(to, out y);
                        if (x != null && u2 != null && x != y) { bool loop = false; for (var z = u2; z.Id != 1; z = z.Up) loop |= z == x; if (!loop) { if (y != null) Gone(y); TakeOut(x); var was = x.Up; x.Up = u2; x.Name = to; if (u2.Kids == null) u2.Kids = new Dictionary<string, Node>(StringComparer.Ordinal); u2.Kids[to] = x; Leave(was, 0); } }
                    }
                    return 0;
                }
                case LINK: return Err.EPERM;      // a second name for a file: Linux could not know when it changes by the other one. Programs copy it then
                case OPEN: { Open f; if (n < 8) return Err.EINVAL; if ((e = PathOf(node, null, out p)) != 0 || (e = Find(p, out s)) != 0) return e; if ((e = OpenFile(p, s, U4(d, 0), out f)) != 0) return Blocked(p, e); P8(o, HEAD, Give(f)); P8(o, HEAD + 8, Good(s.St) != 0 ? 2u : 0u); len = 16; return 0; }      // 2: what was read before is still good
                case READ: {
                    if (n < 40) return Err.EINVAL; if ((h = Take(U8(d, 0), false)) == null) return Err.EBADF; long from = (long)U8(d, 8); int want = (int)Math.Min(U4(d, 16), SayMax), got; if (from < 0) return Err.EINVAL;
                    while (len < want) { if ((e = Disk.ReadAt(h.File, o, HEAD + len, want - len, from + len, out got)) != 0) { len = 0; return e; } if (got == 0) break; len += got; } if (h.Seen != null && h.Seen.Patches != null) Fix(h.Seen, o, HEAD, from, len); return 0;
                }
                case WRITE: {
                    if (n < 40) return Err.EINVAL; long from = (long)U8(d, 8); uint size = U4(d, 16); if (size > n - 40 || from < 0) return Err.EINVAL; h = Take(U8(d, 0), false); if (h == null || !h.Writes) return Err.EBADF; if (!h.Kept && (e = Change(h.Rel, h.Side ? SIDE : YOURS)) != 0) return e; h.Kept = h.Wrote = true;
                    int put = 0, some; while (put < size) { e = Disk.WriteAt(h.File, d, 40 + put, (int)size - put, from + put, out some); if (e != 0) { if (put > 0) break; return e; } put += some; } Disk.Stamp(h.File, 0, DateTime.UtcNow.ToFileTimeUtc()); P8(o, HEAD, (ulong)put); len = 8; return 0;
                }
                case STATFS: {      // how much room there is, not how big your disk is
                    Array.Clear(o, HEAD, 80); ulong free = Disk.Free(home) / 4096 >> 18 << 18, all = 1ul << 28; while (all < free * 2) all *= 2; P8(o, HEAD, all); P8(o, HEAD + 8, free); P8(o, HEAD + 16, free); P8(o, HEAD + 24, 1 << 30); P8(o, HEAD + 32, 1 << 29); P4(o, HEAD + 40, 4096); P4(o, HEAD + 44, 255); P4(o, HEAD + 48, 4096); len = 80; return 0;
                }
                case RELEASE: case RELEASEDIR: if (n < 8) return Err.EINVAL; if ((h = Take(U8(d, 0), op == RELEASEDIR)) == null) return Err.EBADF; lock (hands) if (opens.Remove(U8(d, 0))) h.Uses--; return 0;
                case FSYNC: if (n < 8) return Err.EINVAL; if ((h = Take(U8(d, 0), false)) == null) return Err.EBADF; return Disk.Flush(h.File);
                case OPENDIR: {
                    if ((e = PathOf(node, null, out p)) != 0 || (e = Find(p, out s)) != 0 || (e = Refuse(p, s)) != 0) return e; if (!s.St.Dir) return Err.ENOTDIR; var all = new List<Item>(); if (s.Side == YOURS && (e = ListInto(p, YOURS, all)) != 0) return e; e = ListInto(p, SIDE, all); if (e != 0 && s.Side == SIDE) return e;
                    if (p == "") foreach (var x in places.Values) if (x.Root != null && Disk.Look(x.Root, "", out st) == 0) all.Add(new Item { Name = x.Name, St = st }); P8(o, HEAD, Give(new Open { IsDir = true, Items = all })); P8(o, HEAD + 8, 0); len = 16; return 0;
                }
                case READDIR: case READDIRPLUS: {
                    if (n < 40) return Err.EINVAL; if ((h = Take(U8(d, 0), true)) == null) return Err.EBADF; int room = (int)Math.Min(U4(d, 16), SayMax); ulong i = U8(d, 8);
                    for (; i < (ulong)h.Items.Count + 2; i++) {
                        bool dot = i < 2; var x = dot ? new Item { Name = i == 0 ? "." : "..", St = new Stat { Kind = 'd', Id = 1 } } : h.Items[(int)i - 2]; var b = Encoding.UTF8.GetBytes(x.Name); int need = (24 + b.Length + 7) / 8 * 8 + (op == READDIRPLUS ? 128 : 0); if (len + need > room) break; int k = HEAD + len; Array.Clear(o, k, need);
                        if (op == READDIRPLUS) { if (!dot) Entry_(o, k, node, x.Name, x.St); k += 128; } P8(o, k, x.St.Id); P8(o, k + 8, i + 1); P4(o, k + 16, (uint)b.Length); P4(o, k + 20, x.St.Dir ? 4u : x.St.Kind == 'l' ? 10u : 8u); Buffer.BlockCopy(b, 0, o, k + 24, b.Length); len += need;
                    }
                    return 0;
                }
                default: return Err.ENOSYS;      // there is no such thing here, and Linux does not ask again
            }
        } finally { if (h != null) LetGo(h); }
    }
    int AttrOut(byte[] o, string p, Stat st, out int len) { Array.Clear(o, HEAD, 16); P8(o, HEAD, Good(st)); Attr(o, HEAD + 16, Last(p), st); len = 104; return 0; }
    int SetAttr(ulong node, byte[] d, int n, byte[] o, ref Open h, out int len) {
        len = 0; if (n < 88) return Err.EINVAL; uint v = U4(d, 0); if ((v & 2) != 0 && U4(d, 76) != me || (v & 4) != 0 && U4(d, 80) != mine) return Err.EPERM; int e; Stat st; string p; long now = DateTime.UtcNow.ToFileTimeUtc(), size = (long)U8(d, 16); if ((v & 8) != 0 && size < 0) return Err.EINVAL;
        long read = (v & 16) == 0 ? 0 : (v & 128) != 0 ? now : Time(U8(d, 32), U4(d, 56)), written = (v & 32) == 0 ? 0 : (v & 256) != 0 ? now : Time(U8(d, 40), U4(d, 60)); if ((v & 64) != 0) h = Take(U8(d, 8), false);
        if (h != null) {
            p = h.Rel; if ((v & 8) != 0) { if (!h.Writes) return Err.EINVAL; if (!h.Kept && (e = Change(p, h.Side ? SIDE : YOURS)) != 0) return e; h.Kept = h.Wrote = true; if ((e = Disk.Cut(h.File, size)) != 0) return e; if (written == 0) written = now; }
            if (h.Writes) { if ((v & 1) != 0 && (e = Disk.Allow(h.File, U4(d, 68))) != 0 || (read | written) != 0 && (e = Disk.Stamp(h.File, read, written)) != 0) return e; if ((e = Disk.Look(h.File, out st)) != 0) return e; if (!h.Side && (v & 56) != 0) LeftAs(p, st); return AttrOut(o, p, st, out len); }
        }
        Spot s; if ((e = PathOf(node, null, out p)) != 0 || (e = Find(p, out s)) != 0) return e; if (s.Side == YOURS && (p == "" || p.IndexOf('/') < 0 && places.ContainsKey(p))) return Err.EPERM; if ((v & 0x1ff) != 0 && (e = Refuse(p, s)) != 0) return e;
        if ((v & 9) != 0 && s.Rule == WAITS && s.Side == YOURS && s.St.File && (e = CopyUp(p, s)) != 0) return e;
        if ((v & 8) != 0) { if (!s.St.File) return Err.EISDIR; if ((e = Change(p, s.Side)) != 0) return e; using (var f = OpenAt(s.Side, p, Disk.TO_WRITE, out e)) { if (f == null) return Blocked(p, e); if ((e = Disk.Cut(f, size)) != 0) return e; } if (written == 0) written = now; }
        bool his = s.Side == YOURS && ByClaude(p, s.St); string sub; Dir r = RootOf(s.Side, p, out sub); if (r == null) return Err.ENOENT;
        using (var f = Disk.Itself(r, sub, out e)) { if (f == null) return Blocked(p, e); if ((v & 1) != 0 && s.St.File && (e = Disk.Allow(f, U4(d, 68))) != 0 || (read | written) != 0 && (e = Disk.Stamp(f, read, written)) != 0 || (e = Disk.Look(f, out st)) != 0) return e; }
        if (s.Side == YOURS && (v & 56) != 0) LeftAs(p, st); if (his) MarkOwn(p, st); return AttrOut(o, p, st, out len);
    }
    bool told; int Blocked(string rel, int e) {      // Windows' protection against ransomware lets only programs it knows change anything in Documents and so on
        if (e != Err.EACCES || told) return e; told = true;
        try { using (var k = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access")) if (k != null && 1.Equals(k.GetValue("EnableControlledFolderAccess"))) Say("{\"blocked\":" + Layer.Json(rel) + "}"); } catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } return e;
    }

    void Worker() {
        var d = new byte[SayMax + 65536]; var o = new byte[SayMax + 256]; var head = new byte[40];
        while (true) {
            int n; try { lock (ears) { if (!Hear(head, 0, 40)) break; long l = U4(head, 0); if (l < 40 || l - 40 > d.Length) break; n = (int)l - 40; if (!Hear(d, 0, n)) break; } } catch (IOException) { break; } catch (ObjectDisposedException) { break; }
            int op = (int)U4(head, 4), len = 0, e; if (!begun && op != INIT) continue; if (op == DESTROY) break;
            try { e = One(op, U8(head, 16), d, n, o, out len); } catch (ObjectDisposedException) { e = Err.EIO; } catch (IOException) { e = Err.EIO; } catch (UnauthorizedAccessException) { e = Err.EACCES; } catch (Exception x) { Console.Error.WriteLine(op + ": " + x); e = Err.EIO; }
            if (e == NOTHING) continue; if (e != 0) len = 0; P4(o, 0, (uint)(HEAD + len)); P4(o, 4, (uint)-e); P8(o, 8, U8(head, 8));
            try { lock (mouth) { pipeOut.Write(o, 0, HEAD + len); pipeOut.Flush(); } } catch (IOException) { break; } catch (ObjectDisposedException) { break; }
            if (op == INIT && e == 0) Say("{\"mounted\":" + Layer.Json(Here) + "}");
        }
        Over();
    }

    // ---------- the app ----------
    void Housekeeper() {      // what is new goes into the log once it has stayed for a moment
        while (true) {
            Thread.Sleep(700); var ripe = new List<string>(); bool tell; HashSet<string> busy; lock (hands) busy = new HashSet<string>(opens.Values.Where(x => x.Writes && !x.Side).Select(x => x.Rel), Any);
            lock (one) { tell = news; long now = Now; foreach (var x in touches.ToList()) { var t = x.Value; bool b = busy.Contains(x.Key); if (t.Wait && !b && now - t.When > 2000) { t.Wait = false; ripe.Add(x.Key); } if (b) t.When = now; if (!t.Wait && now - t.When > Again * 1000) touches.Remove(x.Key); } }
            foreach (string r in ripe) WriteDown(NewId(), 'n', r, null); if (tell) Show(); foreach (var x in places.Values) x.Rest();
        }
    }
    bool Apply(string rel) {      // Claude's version of something your PC may run by itself, because you said so
        Stat st, old; if (LookAt(SIDE, rel, out st) != 0 || Judge(rel, st.Dir) == OWN) return false; bool there = LookAt(YOURS, rel, out old) == 0; if (there && (st.Dir || old.Dir) || MakeAbove(YOURS, rel) != 0) return false; string n, m; int e;
        using (var f = Above(SIDE, rel, out n, out e)) { if (f == null) return false; using (var t = Above(YOURS, rel, out m, out e)) { if (t == null || there && Keep(rel, t, m, false) != 0) return false; e = Disk.Shift(f, n, t, m, there); if (e == Err.EXDEV && !st.Dir) { if (there) Disk.Remove(t, m); e = Carry(f, n, t, m); } if (e != 0) return false; } }
        lock (one) { held.Remove(rel); Save(held); if (st.Dir && !shared.ContainsKey(rel)) { shared[rel] = new Word(); Save(shared); } news = true; } if (!there && !st.Dir) Made(rel); return true;
    }
    void Fail(string s) { Say("{\"error\":" + Layer.Json(s) + "}"); }
    volatile bool staying;
    void Obey(string line) {
        var w = line.Split('\t').Select(Layer.Dec).Concat(new[] { "", "" }).ToArray(); string c = w[0], x = w[1] == Me ? w[2] : w[1], why;
        if (c == "log") ShowLog(); else if (c == "list") Show();
        else if (c == "undo" || c == "undo-since") {
            long id; long.TryParse(x, out id); int ok = 0, bad = 0; List<Entry> all; lock (one) all = entries.ToList(); all.Reverse(); foreach (var i in all.Where(k => c == "undo" ? k.Id == id : k.Id >= id)) if (Undo(i)) ok++; else bad++;
            if (bad > 0 || ok == 0) Fail(ok > 0 ? "Not everything could be undone: some old versions are gone, or something is in the way" : "The version you had is not there any more, or something is in the way"); ShowLog();
        } else if (c == "share") { lock (one) { Word h; if (held.TryGetValue(x, out h) && !h.Claude) held.Remove(x); shared[x] = new Word(); Save(held); Save(shared); } Show(); }
        else if (c == "unshare") { lock (one) if (shared.Remove(x)) Save(shared); Show(); }
        else if (c == "apply") { if (!Apply(x)) Fail("Claude’s version cannot be put there: it is gone, or there is a folder of yours with that name"); Show(); }
        else if (c == "place") { string n = AddPlace(x, out why); Say("{\"placed\":" + (n == null ? "null,\"why\":" + Layer.Json(why) : Layer.Json(Here + "/" + n)) + "}"); Show(); }
        else if (c == "unplace") { Place p; if (places.TryGetValue(x, out p) && p.Added) { var all = new Dictionary<string, Place>(places, Any); all.Remove(x); places = all; SavePlaces(); } Show(); }
        else if (c == "where") {      // a file you chose: where the cage has it, or null, when it is not to be seen from there
            int k; int.TryParse(w[1], out k); string real = Disk.Real(w[2]), p = real == null ? null : InCage(real); Spot s; Open o; bool ok = p == "" || p != null && Find(p, out s) == 0 && s.Side == YOURS && s.Rule != LOCKED;
            if (ok && p != "" && Find(p, out s) == 0 && s.St.File) { ok = OpenFile(p, s, 0, out o) == 0; if (ok) o.File.Dispose(); } Say("{\"where\":" + k + ",\"path\":" + (ok ? Layer.Json(p == "" ? Here : Here + "/" + p) : "null") + "}");
        } else if (c == "stay") staying = true; else Fail("Unknown command");
    }

    Direct(string stateDir, string homeDirectory, uint uid, uint gid, TextWriter w) {
        home = homeDirectory; state = stateDir; me = uid; mine = gid; to = w; foreach (string d in new[] { "side", "kept" }) Directory.CreateDirectory(Path.Combine(state, d));
        homeDir = Disk.Root(home); sideDir = Disk.Root(Path.Combine(state, "side")); keptDir = Disk.Root(Path.Combine(state, "kept")); if (homeDir == null || sideDir == null || keptDir == null) throw new IOException("Cannot open " + home);
        nodes[1] = new Node { Id = 1, Refs = 1, Name = "" }; nodes[1].Up = nodes[1]; string test = Environment.GetEnvironmentVariable("CAGE_TEST_SERIAL"); serials = (test != null ? new[] { test } : Disk.Serials()).Select(x => Encoding.ASCII.GetBytes(x.ToLowerInvariant())).ToArray(); foreach (var x in serials) { serialStart[x[0]] = true; serialStart[x[0] >= 'a' && x[0] <= 'z' ? x[0] - 32 : x[0]] = true; }
    }
    static string Id(string stateDir) { using (var h = System.Security.Cryptography.SHA256.Create()) return "Local\\ClaudeCage-files-" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(stateDir.ToLowerInvariant())), 0, 12); }
    /// One that only stayed for the cage, without a window, ends.
    public static bool Leave(string stateDir) { EventWaitHandle leave; if (!EventWaitHandle.TryOpenExisting(Id(stateDir), out leave)) return false; using (leave) leave.Set(); return true; }
    /// Where the cage has a folder of this PC, or null.
    public static string Where(string stateDir, string home, string folder) {
        Directory.CreateDirectory(stateDir); string real = Disk.Real(home), at = Disk.Real(folder); if (real == null || at == null) return null; var f = new Direct(stateDir, real, 0, 0, TextWriter.Null); f.Load(f.shared); f.FindPlaces(true);
        string p = f.InCage(at); Spot s; return p == "" ? Here : p != null && f.Find(p, out s) == 0 && s.Side == YOURS && s.Rule != LOCKED && s.St.Dir ? Here + "/" + p : null;
    }
    /// STATE: what is kept between two runs. FAR: the other end of the pipe. Returns when the cage or whoever started this ends.
    public static int Run(string stateDir, string home, uint uid, uint gid, bool really, ProcessStartInfo far, string log) {
        Directory.CreateDirectory(stateDir); string real = Disk.Real(home); if (real == null) { Console.Error.WriteLine("No home folder"); return 1; }
        string id = Id(stateDir); FileStream only = null;
        for (int i = 0; only == null; i++) { try { only = new FileStream(Path.Combine(stateDir, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { if (i % 4 == 0) Leave(stateDir); if (i > 60) { Console.Error.WriteLine("Another window looks after your files already"); return 1; } Thread.Sleep(50); } }      // one that only stayed for the cage makes room
        using (only) using (var w = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false))) {
            var f = new Direct(stateDir, real, uid, gid, w); foreach (var l in new[] { f.held, f.shared, f.own }) f.Load(l); f.FindPlaces(really); f.Tidy(); f.Show();
            far.UseShellExecute = false; far.RedirectStandardInput = far.RedirectStandardOutput = true; far.RedirectStandardError = log != null; far.CreateNoWindow = true; f.other = Process.Start(far); f.pipeOut = f.other.StandardInput.BaseStream; f.pipeIn = f.other.StandardOutput.BaseStream;
            if (log != null) { File.WriteAllText(log, ""); f.other.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) try { File.AppendAllText(log, e.Data + "\n"); } catch (IOException) { } }; f.other.BeginErrorReadLine(); }
            for (int i = 0; i < 16; i++) new Thread(f.Worker, 1 << 20) { IsBackground = true, Priority = i < 4 ? ThreadPriority.AboveNormal : ThreadPriority.Normal }.Start(); new Thread(f.Housekeeper) { IsBackground = true }.Start();
            string line; using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false))) while ((line = r.ReadLine()) != null) { if (line == "") continue; try { f.Obey(line); } catch (IOException e) { f.Fail(e.Message); } catch (UnauthorizedAccessException e) { f.Fail(e.Message); } }
            if (f.staying) { bool fresh; using (var leave = new EventWaitHandle(false, EventResetMode.ManualReset, id, out fresh)) leave.WaitOne(); }
            f.Over(); return 0;
        }
    }
}
