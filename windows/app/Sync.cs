// The layer between a folder of yours and the cage. Runs on Windows, never in the cage; ../../macos/app/sync.c is its twin.
//
// Claude does not get your folder. It gets a copy in the shared folder, SHARED\Projects\NAME, and this keeps the two alike:
//   yours -> copy   everything but what looks secret (see Rules.cs), without the labels Windows puts on files
//   copy -> yours   what Claude changed, after keeping the version you had, so that everything can be undone
//
// The cage can put anything at all into its copy, so nothing there is trusted: every folder on the way is opened by itself and
// never through a link (see Disk.cs), and what decides is what was really copied, not what was there a moment before.
//
//   serve                         commands on stdin, one line each, words separated by tabs; news as JSON
//   add PATH | remove NAME | list | sync [NAME] | log NAME | undo NAME ID | undo-since NAME ID |
//   share NAME FILE | unshare NAME FILE | apply NAME FILE | delete NAME yes|no | copy-again NAME
//   put FILE...                   single files you chose for the cage: prints where they are in there
//   take FILE FOLDER              one file out of the cage: prints where it went
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

class Layer {
    const string Tmp = Rules.Tmp;
    const int Yours = 0, Copy = 1, KeepDays = 30, Chunk = 1 << 20;
    const long KeepBytes = 4L << 30;

    // ---------- what is known about a project ----------
    class Node {
        public string Name; public Node Up; public readonly Dictionary<string, Node> Kids = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
        public char Kind; public bool Allowed; public byte[] Hash; public readonly Sig[] Sig = new Sig[2]; public string Held; public readonly Sig[] HeldSig = new Sig[2];      // Kind: f file, d folder, '\0' nothing copied yet
        public string Rel { get { return Up == null ? "" : Up.Up == null ? Name : Up.Rel + "/" + Name; } }
        public Node Find(string n) { Node k; return Kids.TryGetValue(n, out k) ? k : null; }
        public Node Child(string n) { Node k = Find(n); if (k == null) Kids[n] = k = new Node { Name = n, Up = this }; return k; }
        public void Drop() { Up.Kids.Remove(Name); }
        public void Forget() { Kind = '\0'; Sig[0] = Sig[1] = new Sig(); }
        public int Count { get { return (Kind == 'f' ? 1 : 0) + Kids.Values.Sum(k => k.Count); } }
        public Node Walk(string rel, bool make) { Node n = this; foreach (string w in Parts(rel)) { n = make ? n.Child(w) : n.Find(w); if (n == null) break; } return n; }
    }
    class Project {
        public string Name, Path, State, Trouble = "", Said; public ulong Id; public readonly Node Root = new Node { Name = "", Kind = 'd' }; public bool Dirty, Sure; public long Last;
        public readonly List<KeyValuePair<string, bool>> Gone = new List<KeyValuePair<string, bool>>();       // deleted on one side; true: a folder
    }
    readonly string state, shared; readonly Dir sharedDir; readonly List<Project> projects = new List<Project>(); readonly TextWriter to; bool serving; volatile bool stop;

    static string[] Parts(string rel) { return rel.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); }
    static string Folder(string rel) { int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }
    static string Last(string rel) { return rel.Substring(rel.LastIndexOf('/') + 1); }
    static string N(long n) { return n.ToString(CultureInfo.InvariantCulture); }
    static long L(string s) { long n; return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0; }

    // ---------- words in our own files: tab, newline and % are written as %XX ----------
    public static string Enc(string s) { return string.Concat(s.Select(c => c == '%' || c < 32 ? "%" + ((int)c).ToString("X2") : c.ToString())); }
    public static string Dec(string s) {
        var o = new StringBuilder(); int v; for (int i = 0; i < s.Length; i++) if (s[i] == '%' && i + 2 < s.Length && int.TryParse(s.Substring(i + 1, 2), NumberStyles.HexNumber, null, out v)) { o.Append((char)v); i += 2; } else o.Append(s[i]);
        return o.ToString();
    }
    public static string Json(string s) { return "\"" + string.Concat(s.Select((c, i) => c == '"' || c == '\\' ? "\\" + c : c < 32 || char.IsSurrogate(c) && !(char.IsHighSurrogate(c) ? i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) : i > 0 && char.IsHighSurrogate(s[i - 1])) ? "\\u" + ((int)(c < 32 ? c : '\ufffd')).ToString("x4") : c.ToString())) + "\""; }
    void Say(string line) { lock (to) { to.WriteLine(line); to.Flush(); } }

    // ---------- on the way to a folder ----------
    static Dir Walk(Dir at, string rel, bool make) {       // null when a part is missing or is a link. `at` stays open
        Dir now = at;
        foreach (string w in Parts(rel)) {
            Dir next = Disk.Open(now, w); if (next == null && make && !Disk.Look(now, w).There && Disk.Make(now, w)) next = Disk.Open(now, w);
            if (now != at) now.Dispose(); if (next == null) return null; now = next;
        }
        return now == at ? Disk.Again(at) : now;
    }
    Dir RootOf(Project p, int side) {
        if (side == Copy) return Walk(sharedDir, "Projects/" + p.Name, false);
        Dir d = Disk.Root(p.Path); if (d != null && p.Id != 0 && Disk.Id(d) != p.Id) { d.Dispose(); d = null; }      // another folder with the same name
        return d;
    }

    // ---------- copying one file ----------
    enum Done { Yes, Later, Secret, No }
    [ThreadStatic] static byte[] buffer;
    static readonly int mine = Process.GetCurrentProcess().Id; static int made;
    class Facts { public byte[] Hash; public string Secret; public bool Mentions; }
    static byte[] Buffer { get { return buffer ?? (buffer = new byte[Chunk + Rules.Overlap]); } }
    static SHA256 Sha() { return new SHA256CryptoServiceProvider(); }

    static byte[] HashOf(Stream f) { using (var h = Sha()) { var b = Buffer; int n; while ((n = f.Read(b, 0, Chunk)) > 0) h.TransformBlock(b, 0, n, null, 0); h.TransformFinalBlock(b, 0, 0); return h.Hash; } }
    /// Copies NAME in the folder FROM to a hidden temporary file in TO. `facts` describe the copy itself, not what was there before.
    static Done CopyInto(Dir from, string name, Sig want, Dir into, out string tmp, Facts facts, bool search, bool mentions, bool flush) {
        tmp = null; Sig now;
        try {
            using (var src = Disk.Read(from, name, out now)) {
                if (src == null) return Disk.Look(from, name).Kind == 'f' ? Done.No : Done.Later;
                if (want.There && !now.AsItWas(want)) return Done.Later;
                tmp = Tmp + mine + "-" + Interlocked.Increment(ref made); bool ok = false;
                try {
                    using (var dst = Disk.Create(into, tmp)) using (var h = Sha()) {
                        if (dst == null) return Done.No;
                        var b = Buffer; int keep = 0, r;
                        while ((r = src.Read(b, keep, Chunk)) > 0) {
                            dst.Write(b, keep, r); h.TransformBlock(b, keep, r, null, 0); int n = keep + r;
                            if (search && (facts.Secret = Rules.Secret(b, n)) != null) return Done.Secret;
                            if (mentions && !facts.Mentions) facts.Mentions = Rules.Mentions(b, n);
                            if (search || mentions) { keep = Math.Min(n, Rules.Overlap); System.Buffer.BlockCopy(b, n - keep, b, 0, keep); }
                        }
                        h.TransformFinalBlock(b, 0, 0); facts.Hash = h.Hash;
                        if (!Disk.Now(src).Same(now)) return Done.Later;       // it changed while it was read
                        if (flush) dst.Flush(true); else dst.Flush();
                    }
                    Disk.Dress(into, tmp, null, now.MTime); ok = true; return Done.Yes;
                } finally { if (!ok && tmp != null) Disk.Delete(into, tmp); }
            }
        } catch (IOException) { return Done.No; } catch (UnauthorizedAccessException) { return Done.No; }
    }
    static bool Content(Dir d, string name, Sig s, out byte[] hash) {
        hash = null; Sig now;
        try { using (var f = Disk.Read(d, name, out now)) { if (f == null || !now.AsItWas(s)) return false; hash = HashOf(f); return Disk.Now(f).Same(now); } } catch (IOException) { return false; }
    }
    static bool Alike(byte[] a, byte[] b) { return a != null && b != null && a.SequenceEqual(b); }

    // ---------- the log, and the versions kept for undo ----------
    static string Old(Project p) { return System.IO.Path.Combine(p.State, "old"); }
    static long NewId(Project p) { long id = (DateTime.UtcNow.Ticks - 621355968000000000L) / 10000; return p.Last = id > p.Last ? id : p.Last + 1; }
    void Log(Project p, long id, string what, string rel) {
        File.AppendAllText(System.IO.Path.Combine(p.State, "log"), N(id) + "\t" + what + "\t" + Enc(rel) + "\n");
        if (serving) Say("{\"change\":" + N(id) + ",\"project\":" + Json(p.Name) + ",\"what\":\"" + what + "\",\"file\":" + Json(rel) + ",\"time\":" + N(id / 1000) + "}");
    }
    static bool KeepOld(Project p, long id, Dir d, string name) {      // your version, before Claude's takes its place. Not kept: nothing is changed
        Directory.CreateDirectory(Old(p)); string tmp;
        using (var old = Disk.Root(Old(p))) return old != null && (Disk.Link(d, name, old, N(id)) || CopyInto(d, name, new Sig(), old, out tmp, new Facts(), false, false, false) == Done.Yes && Disk.Move(old, tmp, old, N(id), false));      // the second on another disk
    }
    static void Unkeep(Project p, long id) { try { File.Delete(System.IO.Path.Combine(Old(p), N(id))); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    // ---------- making a change ----------
    /// k.Name goes from the other side to `side`.
    bool Put(Project p, Node k, int side, Dir from, Dir into, Sig want, Sig target, string name = null) {
        string tmp; var facts = new Facts(); name = name ?? k.Name; string rel = k.Rel; var r = CopyInto(from, name, want, into, out tmp, facts, side == Copy && !k.Allowed, side == Copy, side == Yours);
        if (r == Done.Secret) { k.Held = facts.Secret; k.HeldSig[Yours] = want; k.HeldSig[Copy] = Disk.Look(into, name); p.Dirty = true; return false; }
        if (r != Done.Yes) return false;
        long id = 0; bool ok = Disk.Look(into, name).AsItWas(target), kept = false;     // did it change in the meantime? Then look again later
        if (ok && side == Yours) {
            id = NewId(p); kept = target.Kind == 'f'; ok = !kept || KeepOld(p, id, into, name);
            Disk.Dress(into, tmp, target.Kind == 'f' ? name : null, want.MTime); if (Rules.Program(name)) Disk.Foreign(into, tmp);
            ok = ok && Disk.Look(into, name).AsItWas(target);
        }
        if (!ok || !Disk.Move(into, tmp, into, name, target.There)) { Disk.Delete(into, tmp); if (kept) Unkeep(p, id); return false; }
        k.Kind = 'f'; k.Hash = facts.Hash; k.Sig[side] = Disk.Look(into, name); k.Sig[1 - side] = want; k.Held = null; p.Dirty = true;
        if (side == Yours) Log(p, id, target.There ? "changed" : "created", rel);
        if (facts.Mentions && serving) Say("{\"mentions\":" + Json(rel) + ",\"project\":" + Json(p.Name) + "}");
        return true;
    }
    static string Beside(Dir a, Dir b, string name) {      // "report (Claude's version).txt", or with a number
        int dot = name.LastIndexOf('.'); if (dot <= 0) dot = name.Length;
        for (int i = 1; ; i++) { string n = name.Substring(0, dot) + " (Claude’s version" + (i == 1 ? "" : " " + i) + ")" + name.Substring(dot); if (!Disk.Look(a, n).There && !Disk.Look(b, n).There) return n; }
    }
    // Files the copy does not have yet are written by many threads at once
    class Job { public Node Node; public Dir From, Into; public Sig Want; public string Name; }
    readonly List<Job> jobs = new List<Job>(); readonly List<Dir> closing = new List<Dir>();
    void Flush(Project p) {
        if (jobs.Count > 0) Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(16, Environment.ProcessorCount) }, j => { if (!stop) Put(p, j.Node, Copy, j.From, j.Into, j.Want, new Sig(), j.Name); });
        foreach (var j in jobs) if (j.Node.Kind == 0 && j.Node.Held == null && !j.Node.Allowed) j.Node.Drop();
        jobs.Clear(); foreach (var d in closing) d.Dispose(); closing.Clear();
    }
    void Close(Dir d) { if (d == null) return; if (jobs.Count > 0) closing.Add(d); else d.Dispose(); }

    // ---------- comparing one folder ----------
    class Seen { public readonly string[] Name = new string[2]; public readonly Sig[] Sig = new Sig[2]; public bool Twice; }
    static void Hold(Project p, Node k, string why, Seen s) { if (k.Held != why || !k.HeldSig[0].Same(s.Sig[0]) || !k.HeldSig[1].Same(s.Sig[1])) { k.Held = why; k.HeldSig[0] = s.Sig[0]; k.HeldSig[1] = s.Sig[1]; p.Dirty = true; } }

    void Compare(Project p, Node n, Dir[] fd, bool deep) {
        var seen = new SortedDictionary<string, Seen>(StringComparer.OrdinalIgnoreCase); bool project = false;
        for (int side = 0; side < 2; side++) {
            if (fd[side] == null) continue;
            var list = Disk.List(fd[side]); if (list == null) return;      // could not read all of it: change nothing on half an answer
            foreach (var e in list) {
                Seen s; if (!seen.TryGetValue(e.Key, out s)) seen[e.Key] = s = new Seen();
                if (s.Name[side] != null) { s.Twice = true; continue; }
                s.Name[side] = e.Key; s.Sig[side] = e.Value; project |= e.Key.EndsWith("proj", StringComparison.OrdinalIgnoreCase);
            }
        }
        foreach (var k in n.Kids.Values.Where(k => !seen.ContainsKey(k.Name)).ToList()) {
            if (k.Kind == 'd' && fd[0] != null && fd[1] != null) k.Kids.Clear();
            if (k.Allowed) { k.Forget(); k.Held = null; } else k.Drop();
            p.Dirty = true;
        }
        string up = n.Rel;
        foreach (var x in seen) {
            if (stop) return;
            Seen s = x.Value; Sig a = s.Sig[0], b = s.Sig[1]; bool dir = a.Kind == 'd' || b.Kind == 'd'; string name = s.Name[0] ?? s.Name[1], why; Node k = n.Find(name);
            Rule rule = Rules.For(up == "" ? name : up + "/" + name, name, dir, out why);
            if (rule == Rule.Litter && name.StartsWith(Tmp) && !name.StartsWith(Tmp + mine + "-")) for (int i = 0; i < 2; i++) if (s.Sig[i].Kind == 'f') Disk.Delete(fd[i], s.Name[i]);      // cut off in the middle once
            if (rule == Rule.Plain && dir && project && (name.Equals("bin", StringComparison.OrdinalIgnoreCase) || name.Equals("obj", StringComparison.OrdinalIgnoreCase))) rule = Rule.Apart;       // what .NET builds
            if (rule == Rule.Plain && dir) for (int i = 0; i < 2 && rule == Rule.Plain; i++) if (s.Sig[i].Kind == 'd') using (var d = Disk.Open(fd[i], s.Name[i])) if (d != null && Disk.Look(d, "CACHEDIR.TAG").Kind == 'f') rule = Rule.Apart;      // how tools mark what they can make again
            if (rule == Rule.Litter || rule == Rule.Apart) { if (k != null && !k.Allowed) { k.Drop(); p.Dirty = true; } continue; }
            if (k == null) k = n.Child(name);
            if (rule == Rule.Stays) { Hold(p, k, why, s); continue; }
            if (rule == Rule.Secret && !k.Allowed) { Hold(p, k, a.There ? why : "made by Claude, and named like something secret", s); continue; }
            if (s.Twice) { Hold(p, k, "there are two with this name, apart from capitals", s); continue; }
            if (a.Kind == 'l' || b.Kind == 'l') { Hold(p, k, "a link. Links are not followed, so that they cannot lead out of the project", s); continue; }
            if (a.Kind == 'o' || b.Kind == 'o') { if (k.Kind == 0) k.Drop(); continue; }     // sockets and such
            if (!a.There && !Rules.NameFits(name)) { Hold(p, k, "a name that Windows cannot use", s); continue; }

            if (dir) {
                if (a.There && a.Kind != 'd' || b.There && b.Kind != 'd') { Hold(p, k, "a file on one side and a folder on the other", s); continue; }
                var f = new[] { a.There ? Disk.Open(fd[0], s.Name[0]) : null, b.There ? Disk.Open(fd[1], s.Name[1]) : null }; bool was = k.Kind == 'd', fresh = !was;
                if (!(a.There && f[0] == null || b.There && f[1] == null)) {
                    bool go = true;
                    if (!a.There || !b.There) {
                        int miss = a.There ? Copy : Yours;
                        if (was) { Compare(p, k, f, true); p.Gone.Add(new KeyValuePair<string, bool>(k.Rel, true)); go = false; }       // deleted on the other side: its files one by one, then the folder if nothing is left
                        else if (fd[miss] == null || !Disk.Make(fd[miss], name) || (f[miss] = Disk.Open(fd[miss], name)) == null) go = false;
                        fresh = true;
                    }
                    if (go) { if (!was) { k.Kind = 'd'; k.Held = null; p.Dirty = true; } if (deep || fresh) Compare(p, k, f, true); Capitals(p, k, fd, s); }
                }
                Close(f[0]); Close(f[1]);
                if (k.Kind == 0 && k.Held == null && k.Kids.Count == 0) k.Drop();
                continue;
            }

            if (k.Kind == 'd') { k.Kids.Clear(); k.Forget(); }       // was a folder, is a file now
            if (k.Held != null && k.HeldSig[0].Same(a) && k.HeldSig[1].Same(b)) continue;               // nothing new about what is held back
            bool had = k.Kind != 0, da = a.There && !(had && a.Same(k.Sig[0])), db = b.There && !(had && b.Same(k.Sig[1])); byte[] ha, hb;
            if (da && had && Content(fd[0], s.Name[0], a, out ha) && Alike(ha, k.Hash)) { k.Sig[0] = a; p.Dirty = true; da = false; }     // only touched
            if (db && had && Content(fd[1], s.Name[1], b, out hb) && Alike(hb, k.Hash)) { k.Sig[1] = b; p.Dirty = true; db = false; }
            if (a.There && b.There) {
                if (!da && !db) { if (k.Held != null) { k.Held = null; p.Dirty = true; } Capitals(p, k, fd, s); continue; }
                if (da && !db) { Put(p, k, Copy, fd[0], fd[1], a, b); continue; }
                if (db && !da) { if (rule == Rule.Runs && !k.Allowed) { Hold(p, k, why, s); continue; } Put(p, k, Yours, fd[1], fd[0], b, a); continue; }
                if (!Content(fd[0], s.Name[0], a, out ha) || !Content(fd[1], s.Name[1], b, out hb)) continue;
                if (Alike(ha, hb)) { k.Kind = 'f'; k.Hash = ha; k.Sig[0] = a; k.Sig[1] = b; k.Held = null; p.Dirty = true; continue; }
                if (rule == Rule.Runs && !k.Allowed) { Hold(p, k, why, s); continue; }
                string beside = Beside(fd[0], fd[1], s.Name[1]);                   // both changed it: yours stays, Claude's version goes next to it
                if (Disk.Move(fd[1], s.Name[1], fd[1], beside, false)) { Put(p, n.Child(beside), Yours, fd[1], fd[0], Disk.Look(fd[1], beside), new Sig()); Put(p, k, Copy, fd[0], fd[1], a, new Sig()); }
                continue;
            }
            if (a.There) {
                if (had && !da) { p.Gone.Add(new KeyValuePair<string, bool>(k.Rel, false)); continue; }
                if (fd[1] != null) { jobs.Add(new Job { Node = k, From = fd[0], Into = fd[1], Want = a, Name = name }); if (jobs.Count >= 512) Flush(p); continue; }
                k.Kind = '\0';
            } else {
                if (had && !db) { p.Gone.Add(new KeyValuePair<string, bool>(k.Rel, false)); continue; }
                if (rule == Rule.Runs && !k.Allowed) { Hold(p, k, why, s); continue; }
                if (fd[0] != null) Put(p, k, Yours, fd[1], fd[0], b, a); else k.Kind = '\0';
            }
            if (k.Kind == 0 && k.Held == null && !k.Allowed) k.Drop();
        }
    }
    /// "readme" became "README" on one side: so it does on the other. The rest of Windows takes the two for the same.
    void Capitals(Project p, Node k, Dir[] fd, Seen s) {
        if (s.Name[0] == null || s.Name[1] == null || s.Name[0] == s.Name[1]) return;
        int side = k.Name == s.Name[0] ? 0 : 1; string now = s.Name[1 - side]; if (!Disk.Move(fd[side], s.Name[side], fd[side], now, false)) return;
        Node up = k.Up; k.Drop(); k.Name = now; up.Kids[now] = k; p.Dirty = true;
    }

    // ---------- what one side deleted goes on the other, once it is clear that it was meant ----------
    static bool Kept(KeyValuePair<string, Sig> e) { Rule r = Rules.For(e.Key, e.Key, e.Value.Kind == 'd'); return r != Rule.Litter && r != Rule.Apart; }
    bool TakeAway(Project p, Node k, int side, Dir d) {
        Sig s = Disk.Look(d, k.Name); byte[] h; if (!s.Same(k.Sig[side]) && (s.Kind != 'f' || !Content(d, k.Name, s, out h) || !Alike(h, k.Hash))) return false;
        if (side == Copy) return Disk.Delete(d, k.Name);
        string rel = k.Rel; long id = NewId(p); if (!KeepOld(p, id, d, k.Name)) return false;
        if (!Disk.Look(d, k.Name).AsItWas(s) || !Disk.Delete(d, k.Name)) { Unkeep(p, id); return false; }
        Log(p, id, "deleted", rel); return true;
    }
    static void RemoveTree(Dir at, string name) {      // only for what is made again by itself, and only in the copy
        using (var d = Disk.Open(at, name)) if (d != null) foreach (var e in Disk.List(d) ?? new List<KeyValuePair<string, Sig>>()) if (e.Value.Kind == 'd') RemoveTree(d, e.Key); else Disk.Delete(d, e.Key);
        Disk.Delete(at, name);
    }
    static void RemoveFolder(int side, Dir at, string name) {      // a folder the other side deleted: goes too, unless something is left in it
        using (var d = Disk.Open(at, name)) {
            var list = d == null ? null : Disk.List(d); if (list == null || list.Any(Kept) || side == Yours && list.Any(e => e.Value.Kind == 'd')) return;
            foreach (var e in list) if (e.Value.Kind == 'd') RemoveTree(d, e.Key); else Disk.Delete(d, e.Key);
        }
        Disk.Delete(at, name);
    }
    bool TakeAll(Project p, Dir[] root) {
        if (p.Gone.Count > 20 && !p.Sure) {      // that many of your files at once: ask first
            int total = p.Root.Count, away = 0;
            foreach (var g in p.Gone) if (!g.Value) { var d = Walk(root[0], Folder(g.Key), false); if (d != null) using (d) if (Disk.Look(d, Last(g.Key)).There) away++; }
            if (away > 20 && away * 4 > total) { p.Trouble = "delete\t" + away; p.Gone.Clear(); return false; }
        }
        for (int pass = 0; pass < 2; pass++) foreach (var g in p.Gone) {      // files, then folders: they were noted from the inside out
            if (g.Value != (pass == 1)) continue;
            Node k = p.Root.Walk(g.Key, false); if (k == null) continue;
            var d = new[] { Walk(root[0], Folder(g.Key), false), Walk(root[1], Folder(g.Key), false) };
            Sig s0 = Disk.Look(d[0], k.Name), s1 = Disk.Look(d[1], k.Name); int side = s0.There ? Yours : Copy;
            if (s0.There != s1.There) {
                if (pass == 1) RemoveFolder(side, d[side], k.Name); else TakeAway(p, k, side, d[side]);
                if (pass == 1 || !Disk.Look(d[side], k.Name).There) { k.Drop(); p.Dirty = true; }       // a folder that stays, with something held back in it, is new again
            }
            foreach (var x in d) if (x != null) x.Dispose();
        }
        bool did = p.Gone.Count > 0; p.Gone.Clear(); p.Sure = false; if (p.Trouble.StartsWith("delete")) p.Trouble = ""; return did;
    }

    void SyncDir(Project p, string rel, bool deep) {
        var root = new[] { RootOf(p, Yours), RootOf(p, Copy) };
        try {
            if (root[Yours] == null) { p.Trouble = "missing"; return; }
            if (root[Copy] == null) { p.Trouble = "copy"; return; }      // Claude removed the whole copy, or it is a link now. Your folder stays as it is
            if (p.Trouble == "missing" || p.Trouble == "copy") p.Trouble = "";
            if (p.Trouble != "") { rel = ""; deep = true; }         // waiting for an answer about deleted files: look at everything, it may be over
            for (int round = 0; round < 3 && !stop; round++) {          // again after deleting: a name may have been waiting for its place
                for (string r = rel; ; r = Folder(r)) {                    // the closest folder that both sides have and that is known
                    var fd = new[] { Walk(root[0], r, false), Walk(root[1], r, false) }; Node n = p.Root.Walk(r, false); bool here = fd[0] != null && fd[1] != null && n != null && n.Kind == 'd';
                    try { if (here) { Compare(p, n, fd, deep); Flush(p); } } finally { foreach (var d in fd) if (d != null) d.Dispose(); }
                    if (here || r == "") break;
                }
                if (!TakeAll(p, root)) break;
            }
        } finally { foreach (var d in root) if (d != null) d.Dispose(); }
    }
    void SyncAll(Project p) { SyncDir(p, "", true); Save(p); }

    // ---------- news ----------
    static void Each(Node n, Action<Node> act) { act(n); foreach (var k in n.Kids.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)) Each(k, act); }
    static string About(Project p) {
        var held = new List<string>(); var allowed = new List<string>();
        Each(p.Root, k => { if (k.Held != null) held.Add("{\"file\":" + Json(k.Rel) + ",\"why\":" + Json(k.Held) + ",\"claude\":" + (k.HeldSig[Copy].Kind == 'f' && !k.HeldSig[Copy].Same(k.Sig[Copy]) && Rules.For(k.Rel, k.Name, false) != Rule.Stays ? "true" : "false") + (Rules.For(k.Rel, k.Name, false) == Rule.Stays ? ",\"never\":true" : "") + "}"); if (k.Allowed) allowed.Add(Json(k.Rel)); });
        return "{\"project\":" + Json(p.Name) + ",\"path\":" + Json(p.Path) + ",\"files\":" + p.Root.Count + ",\"trouble\":" + Json(p.Trouble) + ",\"held\":[" + string.Join(",", held) + "],\"shared\":[" + string.Join(",", allowed) + "]}";
    }
    void Show(Project p) { p.Said = About(p); Say(p.Said); }

    // ---------- remembering ----------
    static string Write(Sig s) { return "\t" + N(s.Size) + " " + N(s.MTime) + " " + N(s.CTime) + " " + s.Id.ToString(CultureInfo.InvariantCulture) + " " + (s.There ? s.Kind : '-'); }
    static Sig ReadSig(string t) { var f = t.Split(' '); ulong id; if (f.Length != 5 || !ulong.TryParse(f[3], out id) || f[4] == "-") return new Sig(); return new Sig { Size = L(f[0]), MTime = L(f[1]), CTime = L(f[2]), Id = id, Kind = f[4][0] }; }
    void Save(Project p) {
        if (!p.Dirty) return;
        string file = System.IO.Path.Combine(p.State, "base");
        try {
            using (var f = new FileStream(file + ".new", FileMode.Create)) using (var w = new StreamWriter(f, new UTF8Encoding(false))) {
                Each(p.Root, k => { if (k.Up != null && (k.Kind != 0 || k.Allowed)) w.Write((k.Kind == 0 ? '-' : k.Kind).ToString() + (k.Allowed ? '+' : '.') + "\t" + (k.Hash == null ? "-" : Convert.ToBase64String(k.Hash)) + Write(k.Sig[0]) + Write(k.Sig[1]) + "\t" + Enc(k.Rel) + "\n"); });
                w.Flush(); f.Flush(true);
            }
            if (File.Exists(file)) File.Replace(file + ".new", file, null); else File.Move(file + ".new", file);
            p.Dirty = false;
        } catch (IOException) { } catch (UnauthorizedAccessException) { }       // tried again with the next change
    }
    static void Load(Project p) {
        string file = System.IO.Path.Combine(p.State, "base"); if (!File.Exists(file)) return;
        foreach (string l in File.ReadLines(file)) {
            var f = l.Split('\t'); if (f.Length != 5 || f[0].Length != 2) continue;
            Node k = p.Root.Walk(Dec(f[4]), true); if (k.Up == null) continue;
            k.Kind = f[0][0] == '-' ? '\0' : f[0][0]; k.Allowed = f[0][1] == '+'; k.Hash = f[1] == "-" ? null : Convert.FromBase64String(f[1]); k.Sig[0] = ReadSig(f[2]); k.Sig[1] = ReadSig(f[3]);
        }
    }
    static void Prune(Project p) {      // old versions: 30 days, 4 GB
        if (!Directory.Exists(Old(p))) return;
        var all = new DirectoryInfo(Old(p)).GetFiles().Where(f => f.Name.All(char.IsDigit)).OrderByDescending(f => L(f.Name)).ToList(); long total = 0, limit = (DateTime.UtcNow.AddDays(-KeepDays).Ticks - 621355968000000000L) / 10000;
        foreach (var f in all) { total += f.Length; if (total > KeepBytes || L(f.Name) < limit) try { f.Attributes = FileAttributes.Normal; f.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // ---------- projects ----------
    Project Named(string n) { return projects.FirstOrDefault(p => p.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); }
    void OpenProject(string name) {
        string dir = System.IO.Path.Combine(state, name), config = System.IO.Path.Combine(dir, "config"); if (!File.Exists(config)) return;
        var f = File.ReadAllText(config).TrimEnd('\n').Split('\t'); ulong id; if (f.Length != 2 || !ulong.TryParse(f[0], out id)) return;
        var p = new Project { Name = name, Path = Dec(f[1]), Id = id, State = dir }; Load(p); Prune(p); projects.Add(p);
    }
    static bool Within(string x, string y) { return (x.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar).StartsWith(y.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); }
    /// Folders that would hand over far more than one project.
    string Refuse(string path) {
        string home = Places.Home; Func<string, bool> same = x => Within(path, x) && Within(x, path);
        if (path.StartsWith(@"\\")) return "That is on another computer. Only folders on this PC’s own drives can be connected";
        if (System.IO.Path.GetPathRoot(path).TrimEnd('\\', '/').Equals(path.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return "That is a whole drive. Pick the folder of one project";
        if (home != "" && Within(home, path)) return "That holds your whole home folder. Pick the folder of one project";
        if (Places.Main.Any(same)) return "That is one of your main folders. Pick, or make, a folder for one project inside it";
        if (Places.Apps.Any(x => Within(path, x))) return "That belongs to your apps and Windows";
        if (home != "" && Within(path, home) && path.Substring(home.TrimEnd('\\', '/').Length + 1).StartsWith(".")) return "Hidden folders in your home folder hold settings and keys";
        if (Places.Shared.Any(same)) return "That is a shared area of this PC. Pick the folder of one project";
        if (Within(path, shared) || Within(shared, path)) return "That is the cage’s own shared folder. Claude can use it already";
        if (path.Split('\\', '/').Any(x => x.Equals(".git", StringComparison.OrdinalIgnoreCase))) return "That is the inside of a Git repository. Pick the folder it is in";
        foreach (var p in projects) if (Within(path, p.Path) || Within(p.Path, path)) return same(p.Path) ? "That folder is connected already" : "That overlaps a folder that is connected already";
        return null;
    }
    Project Add(string given, out string why) {
        why = "That folder is not there"; string path = null; try { path = Directory.Exists(given) ? Disk.Real(System.IO.Path.GetFullPath(given)) : null; } catch (ArgumentException) { } catch (NotSupportedException) { } if (path == null) return null;
        if ((why = Refuse(path)) != null) return null;
        string start = new string(System.IO.Path.GetFileName(path.TrimEnd('\\', '/')).Where(c => c >= 32 && "/\\:*?\"<>|".IndexOf(c) < 0).ToArray()).TrimStart('.', ' ').TrimEnd('.', ' '); if (start == "" || !Rules.NameFits(start)) start = "Project";
        why = "The shared folder cannot be written to"; string name = start;
        using (var all = Walk(sharedDir, "Projects", true)) using (var own = Disk.Root(path)) {
            if (all == null) return null; if (own == null) { why = "That folder is not there"; return null; }
            for (int i = 2; Named(name) != null || Disk.Look(all, name).There || Directory.Exists(System.IO.Path.Combine(state, name)); i++) name = start + " " + i;
            if (!Disk.Make(all, name)) return null;
            Directory.CreateDirectory(System.IO.Path.Combine(state, name)); File.WriteAllText(System.IO.Path.Combine(state, name, "config"), Disk.Id(own).ToString(CultureInfo.InvariantCulture) + "\t" + Enc(path) + "\n");
        }
        OpenProject(name); why = null; return Named(name);
    }
    bool Forget(Project p) {      // Claude's copy is set aside, never deleted, and your folder is not touched
        Save(p); string to = p.Name + " " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture);
        using (var all = Walk(sharedDir, "Projects", false)) using (var rest = Walk(sharedDir, "Disconnected Projects", true))
            if (all != null && Disk.Look(all, p.Name).There && (rest == null || !Disk.Move(all, p.Name, rest, to, false))) return false;
        string removed = System.IO.Path.Combine(state, ".removed"); Directory.CreateDirectory(removed); Directory.Move(p.State, System.IO.Path.Combine(removed, to)); projects.Remove(p); return true;
    }

    // ---------- undo ----------
    bool Undo(Project p, long id, string what, string rel) {
        string name = Last(rel), tmp;
        using (var root = RootOf(p, Yours)) using (var dir = root == null ? null : Walk(root, Folder(rel), true)) {
            if (dir == null) return false;
            Sig now = Disk.Look(dir, name); long next = NewId(p); string did = now.There ? "changed" : "created"; if (now.There && (now.Kind != 'f' || !KeepOld(p, next, dir, name))) return false;      // so that undo can be undone
            bool ok;
            if (what == "created") { ok = !now.There || Disk.Delete(dir, name); did = "deleted"; if (!now.There) return true; }
            else {
                Directory.CreateDirectory(Old(p));
                using (var old = Disk.Root(Old(p))) ok = old != null && CopyInto(old, N(id), new Sig(), dir, out tmp, new Facts(), false, false, true) == Done.Yes && (Disk.Move(dir, tmp, dir, name, true) || !Disk.Delete(dir, tmp));
            }
            if (ok) Log(p, next, did, rel); else if (now.There) Unkeep(p, next); return ok;
        }
    }
    static List<string[]> ReadLog(Project p) { string f = System.IO.Path.Combine(p.State, "log"); return File.Exists(f) ? File.ReadLines(f).Select(l => l.Split('\t')).Where(x => x.Length == 3).Select(x => new[] { x[0], x[1], Dec(x[2]) }).ToList() : new List<string[]>(); }
    int UndoFrom(Project p, long id, bool since) {
        int did = 0, bad = 0; foreach (var e in ReadLog(p).AsEnumerable().Reverse().Where(e => since ? L(e[0]) >= id : L(e[0]) == id).ToList()) if (Undo(p, L(e[0]), e[1], e[2])) did++; else bad++;
        SyncAll(p); return bad > 0 ? -bad : did;
    }
    void ShowLog(Project p) {      // the newest 300, newest first
        Say("{\"log\":" + Json(p.Name) + ",\"changes\":[" + string.Join(",", ReadLog(p).AsEnumerable().Reverse().Take(300).Select(e => "{\"id\":" + e[0] + ",\"what\":\"" + e[1] + "\",\"file\":" + Json(e[2]) + ",\"undo\":" + (e[1] == "created" || File.Exists(System.IO.Path.Combine(Old(p), e[0])) ? "true" : "false") + "}")) + "]}");
    }
    bool Share(Project p, string rel, bool yes) {
        Node k = p.Root.Walk(rel, false); if (k == null || k.Up == null || Rules.For(rel, k.Name, false) == Rule.Stays) return false;
        k.Allowed = yes; if (yes) { k.Held = null; k.HeldSig[0] = k.HeldSig[1] = new Sig(); } p.Dirty = true;
        if (!yes) { using (var root = RootOf(p, Copy)) using (var d = root == null ? null : Walk(root, Folder(rel), false)) if (d != null) { if (Disk.Look(d, k.Name).Kind == 'd') RemoveTree(d, k.Name); else Disk.Delete(d, k.Name); } k.Forget(); k.Kids.Clear(); }      // taken back out of the copy
        SyncAll(p); return true;
    }
    bool Apply(Project p, string rel) {      // Claude's version of something held back, because you said so
        Node k = p.Root.Walk(rel, false); if (k == null || k.Held == null || k.HeldSig[Copy].Kind != 'f' || Rules.For(rel, k.Name, false) == Rule.Stays) return false;
        bool ok; using (var a = RootOf(p, Yours)) using (var b = RootOf(p, Copy)) using (var x = a == null ? null : Walk(a, Folder(rel), true)) using (var y = b == null ? null : Walk(b, Folder(rel), false)) {
            Sig theirs = Disk.Look(y, k.Name), own = Disk.Look(x, k.Name); ok = x != null && y != null && theirs.Kind == 'f' && (!own.There || own.Kind == 'f') && Rules.NameFits(k.Name) && Put(p, k, Yours, y, x, theirs, own);
        }
        SyncAll(p); return ok;
    }
    void AnswerDelete(Project p, bool yes) {
        if (!p.Trouble.StartsWith("delete")) return;
        p.Trouble = ""; if (yes) { p.Sure = true; SyncAll(p); return; }
        var root = new[] { RootOf(p, Yours), RootOf(p, Copy) };          // no: what is missing in the copy counts as new, so it is copied again
        try { if (root[0] != null && root[1] != null) Missing(p.Root, root); } finally { foreach (var d in root) if (d != null) d.Dispose(); }
        p.Dirty = true; SyncAll(p);
    }
    static void Missing(Node n, Dir[] fd) {
        foreach (var k in n.Kids.Values.ToList()) {
            Sig a = Disk.Look(fd[0], k.Name), b = Disk.Look(fd[1], k.Name);
            if (a.There && !b.There) { k.Kids.Clear(); k.Forget(); k.Hash = null; }
            else if (a.Kind == 'd' && b.Kind == 'd') { var f = new[] { Disk.Open(fd[0], k.Name), Disk.Open(fd[1], k.Name) }; if (f[0] != null && f[1] != null) Missing(k, f); foreach (var d in f) if (d != null) d.Dispose(); }
        }
    }

    // ---------- single files ----------
    static string Place(Dir d, string tmp, string name) {      // under its name, or with a number when that is taken
        int dot = name.LastIndexOf('.'); if (dot <= 0) dot = name.Length;
        for (int i = 1; i < 10000; i++) { string n = i == 1 ? name : name.Substring(0, dot) + " " + i + name.Substring(dot); if (Disk.Move(d, tmp, d, n, false)) return n; if (!Disk.Look(d, n).There) break; }
        Disk.Delete(d, tmp); return null;
    }
    public static int PutSingle(string sharedPath, string where, IEnumerable<string> files) {
        int rc = 0;
        using (var root = Disk.Root(sharedPath)) using (var up = root == null ? null : Walk(root, where, true)) {
            if (up == null) { Console.Error.WriteLine("The shared folder cannot be written to"); return 1; }
            foreach (string f in files) {
                Action done = () => { }; string real = File.Exists(f) ? Disk.Real(Photos.Clean(System.IO.Path.GetFullPath(f), out done)) : null, tmp, name = null;
                using (var d = real == null ? null : Disk.Root(System.IO.Path.GetDirectoryName(real))) if (d != null && CopyInto(d, System.IO.Path.GetFileName(real), new Sig(), up, out tmp, new Facts(), false, false, false) == Done.Yes) name = Place(up, tmp, System.IO.Path.GetFileName(f));
                if (name == null) { Console.Error.WriteLine(System.IO.Path.GetFileName(f) + " could not be copied"); rc = 1; } else Console.WriteLine("/workspace/" + where + "/" + name);
                done();
            }
        }
        return rc;
    }
    public static int TakeSingle(string sharedPath, string rel, string folder) {      // REL is in the shared folder, and nothing on the way may be a link
        string name = Last(rel), tmp; if (Rules.Leaks(name)) { Console.Error.WriteLine(name + " was not saved: Windows connects to the address in such a file just by showing it"); return 1; }
        if (!Rules.NameFits(name)) name = new string(name.Select(c => c < 32 || "<>:\"/\\|?*".IndexOf(c) >= 0 || c >= 0xF001 && c <= 0xF07F ? '_' : c).ToArray()).TrimEnd('.', ' '); if (name == "" || !Rules.NameFits(name)) name = "Download " + name;
        using (var root = Disk.Root(sharedPath)) using (var from = root == null ? null : Walk(root, Folder(rel), false)) using (var into = Disk.Root(Disk.Real(folder) ?? folder)) {
            if (from == null || into == null || CopyInto(from, Last(rel), new Sig(), into, out tmp, new Facts(), false, false, true) != Done.Yes) { Console.Error.WriteLine(name + " could not be copied"); return 1; }
            Disk.Foreign(into, tmp); string n = Place(into, tmp, name); if (n == null) { Console.Error.WriteLine(name + " could not be saved"); return 1; }
            Console.WriteLine(System.IO.Path.Combine(folder, n)); return 0;
        }
    }

    // ---------- serving ----------
    readonly BlockingCollection<Action> work = new BlockingCollection<Action>(); readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
    readonly HashSet<string> changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool everything, told;
    void Changed(string path) {      // from another thread: remember the folder it is in, and ring once
        lock (changed) { if (path == null || changed.Count > 400) everything = true; else changed.Add(System.IO.Path.GetDirectoryName(path)); if (told) return; told = true; }
        try { work.Add(Look); } catch (InvalidOperationException) { }
    }
    void Watch() {
        foreach (var w in watchers) w.Dispose(); watchers.Clear();
        foreach (string dir in projects.Select(p => p.Path).Concat(new[] { System.IO.Path.Combine(shared, "Projects") })) {
            string root = dir; FileSystemEventHandler one = (s, e) => { if (!Rules.OnPath(e.FullPath.Substring(root.Length)) && e.FullPath.IndexOf(Tmp, StringComparison.Ordinal) < 0) Changed(e.FullPath); };
            try {
                var w = new FileSystemWatcher(dir) { IncludeSubdirectories = true, InternalBufferSize = 65536, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                w.Created += one; w.Changed += one; w.Deleted += one; w.Renamed += (s, e) => { if (Rules.OnPath(e.FullPath.Substring(root.Length)) && Rules.OnPath(e.OldFullPath.Substring(root.Length))) return; Changed(e.OldFullPath); Changed(e.FullPath); }; w.Error += (s, e) => Changed(null);
                w.EnableRaisingEvents = true; watchers.Add(w);
            } catch (ArgumentException) { } catch (IOException) { }       // not there now: the look every half minute finds it when it is back
        }
    }
    void Look() {
        Thread.Sleep(40); List<string> now; bool all; lock (changed) { now = changed.ToList(); all = everything; changed.Clear(); everything = told = false; }      // a moment, so that many changes are one look
        foreach (var p in projects.ToList()) {
            string copy = System.IO.Path.Combine(shared, "Projects", p.Name); if (all) { SyncDir(p, "", true); continue; }
            foreach (string at in now.Where(x => x != null).Select(x => Within(x, p.Path) ? x.Substring(Math.Min(x.Length, p.Path.TrimEnd('\\', '/').Length)) : Within(x, copy) ? x.Substring(Math.Min(x.Length, copy.Length)) : null).Where(x => x != null).Select(x => x.Replace('\\', '/').Trim('/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList()) SyncDir(p, at, false);
        }
    }
    int Serve(TextReader from) {
        serving = true; using (var all = Walk(sharedDir, "Projects", true)) { } Watch();
        foreach (var p in projects) { SyncAll(p); Show(p); } Say("{\"ready\":true}");
        new Thread(() => { string l; try { while ((l = from.ReadLine()) != null) { string line = l; work.Add(() => Do(line.Split('\t').Select(Dec).ToArray())); } } catch (IOException) { } stop = true; work.CompleteAdding(); }) { IsBackground = true }.Start();
        long every = 30000; var clock = Stopwatch.StartNew(); long next = every;       // everything is compared again now and then, should Windows ever leave something out
        while (!work.IsCompleted) {
            Action act; bool got; try { got = work.TryTake(out act, projects.Any(p => p.Dirty) ? 1500 : (int)Math.Max(0, next - clock.ElapsedMilliseconds)); } catch (ObjectDisposedException) { break; }
            if (got) act();
            else {
                if (clock.ElapsedMilliseconds >= next) { long t = clock.ElapsedMilliseconds; foreach (var p in projects.ToList()) SyncDir(p, "", true); next = clock.ElapsedMilliseconds + Math.Max(every, (clock.ElapsedMilliseconds - t) * 300); if (watchers.Count <= projects.Count) Watch(); }
                foreach (var p in projects) Save(p);
            }
            foreach (var p in projects) if (About(p) != p.Said) Show(p);      // tell only what is new
        }
        foreach (var w in watchers) w.Dispose(); foreach (var p in projects) Save(p); return 0;
    }
    int Fail(string why) { if (serving) Say("{\"error\":" + Json(why) + "}"); else Console.Error.WriteLine(why); return 1; }
    int Do(string[] w) {
        string c = w[0], why; Project p;
        if (c == "") return 0;
        if (c == "add" && w.Length > 1) { p = Add(w[1], out why); if (p == null) return Fail(why); if (serving) Watch(); SyncAll(p); Show(p); if (serving) Say("{\"added\":" + Json(p.Name) + "}"); return 0; }
        if (c == "list") { foreach (var x in projects) { SyncAll(x); Show(x); } return 0; }
        if (c == "sync") { foreach (var x in projects.ToList()) if (w.Length < 2 || Named(w[1]) == x) SyncAll(x); return 0; }
        if (w.Length < 2 || (p = Named(w[1])) == null) return Fail("There is no such project");
        if (c == "remove") { if (serving) foreach (var x in watchers) x.Dispose(); bool ok = false; try { ok = Forget(p); } catch (IOException) { } if (serving) Watch(); if (ok && serving) Say("{\"removed\":" + Json(p.Name) + "}"); return ok ? 0 : Fail("It could not be disconnected while something in the cage uses it. Close Claude’s or the terminal’s session in that folder first"); }
        if (c == "log") { ShowLog(p); return 0; }
        if (c == "copy-again") { using (var all = Walk(sharedDir, "Projects", true)) if (all != null) Disk.Make(all, p.Name); using (var root = RootOf(p, Copy)) if (root != null) { p.Root.Kids.Clear(); p.Dirty = true; } SyncAll(p); Show(p); return 0; }
        if (w.Length < 3) return Fail("Something is missing after that");
        SyncAll(p);      // what is held back, or waits for an answer, is found out anew each time
        switch (c) {
            case "undo": case "undo-since": int r = UndoFrom(p, L(w[2]), c != "undo"); if (r > 0) { ShowLog(p); return 0; } return Fail(r < 0 ? "Not everything could be undone: some old versions are gone, or a folder is in the way" : "There is nothing to undo there");
            case "share": case "unshare": return Share(p, w[2], c == "share") ? 0 : Fail("There is no such file, or it is one that never goes across");
            case "apply": return Apply(p, w[2]) ? 0 : Fail("Claude’s version is not there any more");
            case "delete": AnswerDelete(p, w[2] == "yes"); Show(p); return 0;
            default: return Fail("Unknown command");
        }
    }

    Layer(string stateDir, string sharedPath, TextWriter w) { state = stateDir; shared = sharedPath; to = w; sharedDir = Disk.Root(shared); }
    public static int Run(string[] a) {      // STATE SHARED COMMAND ...
        Directory.CreateDirectory(a[0]); string sharedPath = Directory.Exists(a[1]) ? Disk.Real(a[1]) : null; if (sharedPath == null) { Console.Error.WriteLine("Cannot open " + a[1]); return 1; }
        if (a[2] == "put") { bool desk = a.Length > 3 && a[3] == "--desktop"; return PutSingle(sharedPath, desk ? "Desktop" : "Uploads", a.Skip(desk ? 4 : 3)); }
        if (a[2] == "take" && a.Length == 5) return TakeSingle(sharedPath, a[3], a[4]);
        FileStream only; try { only = new FileStream(System.IO.Path.Combine(a[0], ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { Console.Error.WriteLine("A Claude Cage app is looking after your folders right now. Use the window of Claude Cage Native, or quit the app first."); return 4; }
        using (only) using (var o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false))) {
            var l = new Layer(a[0], sharedPath, o); if (l.sharedDir == null) { Console.Error.WriteLine("Cannot open " + a[1]); return 1; }
            foreach (string d in Directory.GetDirectories(a[0])) { string n = System.IO.Path.GetFileName(d); if (!n.StartsWith(".")) l.OpenProject(n); }
            if (a[2] == "serve") return l.Serve(new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)));
            int rc = l.Do(a.Skip(2).ToArray()); foreach (var p in l.projects) l.Save(p); return rc;
        }
    }
}

/// Folders of Windows that are never handed over as a whole.
static class Places {
    static IEnumerable<string> Known(params Environment.SpecialFolder[] f) { return f.Select(Environment.GetFolderPath).Where(x => !string.IsNullOrEmpty(x)); }
    public static readonly string Home = Environment.GetEnvironmentVariable("CAGE_TEST_HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string[] Main = Known(Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic)
        .Concat(new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).Where(x => !string.IsNullOrEmpty(x)).SelectMany(x => new[] { x, x + @"\Documents", x + @"\Desktop", x + @"\Pictures" }))
        .Concat("Desktop Documents Downloads Pictures Videos Music Favorites Contacts Links Searches".Split(' ').Concat(new[] { "Saved Games", "OneDrive" }).Select(x => Path.Combine(Home, x))).ToArray();
    public static readonly string[] Apps = Known(Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData).Concat(new[] { Path.Combine(Home, "AppData") }).ToArray();
    public static readonly string[] Shared = new[] { Environment.GetEnvironmentVariable("PUBLIC") }.Where(x => !string.IsNullOrEmpty(x)).ToArray();
}
