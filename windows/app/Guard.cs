// Some files make Windows connect to an address in them, around your VPN, as soon as Explorer shows the folder they are in:
// shortcuts, links to websites, folder settings. A program in the cage could leave one in the shared folder for that. So while
// the cage runs, such files there get ".blocked" at the end of their name, which makes them harmless.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class Guard {
    static readonly Dictionary<string, FileSystemWatcher> on = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);

    public static void Watch(IEnumerable<string> folders, Action<string> note) {
        lock (on) {
            var want = folders.Where(Directory.Exists).ToList();
            foreach (string f in on.Keys.Where(f => !want.Contains(f)).ToList()) { on[f].Dispose(); on.Remove(f); }
            foreach (string folder in want.Where(f => !on.ContainsKey(f))) {
                string root = folder; var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, InternalBufferSize = 65536, NotifyFilter = NotifyFilters.FileName };
                Action<string> look = path => { if (Rules.Leaks(Path.GetFileName(path))) ThreadPool.QueueUserWorkItem(x => Block(root, path, note)); };
                w.Created += (s, e) => look(e.FullPath); w.Renamed += (s, e) => look(e.FullPath); w.Error += (s, e) => ThreadPool.QueueUserWorkItem(x => All(root, note));
                w.EnableRaisingEvents = true; on[root] = w; ThreadPool.QueueUserWorkItem(x => All(root, note));
            }
        }
    }
    static void Block(string root, string path, Action<string> note) {
        var parts = path.Substring(root.TrimEnd('\\').Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries); string name = parts[parts.Length - 1];
        for (int n = 0; n < 20; n++) {      // the program that makes it may still hold it
            using (var top = Disk.Root(root)) {
                Dir d = top; foreach (string w in parts.Take(parts.Length - 1)) { Dir next = d == null ? null : Disk.Open(d, w); if (d != null && d != top) d.Dispose(); d = next; }
                using (d) if (d == null || Disk.Look(d, name).Kind != 'f' || Move(d, name)) { if (d != null) note("blocked: " + name); return; }
            }
            Thread.Sleep(100);
        }
        note("could not be blocked: " + name);
    }
    static bool Move(Dir d, string name) { for (int i = 1; i < 50; i++) if (Disk.Move(d, name, d, name + (i == 1 ? "" : " " + i) + ".blocked", false)) return true; else if (!Disk.Look(d, name + (i == 1 ? "" : " " + i) + ".blocked").There) return false; return false; }
    static void All(string root, Action<string> note) { using (var d = Disk.Root(root)) if (d != null) Below(d, root, root, note); }
    static void Below(Dir d, string at, string root, Action<string> note) {
        foreach (var e in Disk.List(d) ?? new List<KeyValuePair<string, Sig>>())
            if (e.Value.Kind == 'd') { if (Rules.For(e.Key, e.Key, true) != Rule.Apart) using (var x = Disk.Open(d, e.Key)) if (x != null) Below(x, at + "\\" + e.Key, root, note); }
            else if (e.Value.Kind == 'f' && Rules.Leaks(e.Key)) Block(root, at + "\\" + e.Key, note);
    }
}

/// Windows saves power on programs without a window and, on processors with two kinds of cores, moves them to the slow ones.
/// The picture passes through one of those programs, so it asks for full speed.
static class Speed {
    [StructLayout(LayoutKind.Sequential)] struct Throttling { public uint Version, Control, State; }
    [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int kind, ref Throttling t, int size);
    public static void Full(System.Diagnostics.Process x) {
        try { var t = new Throttling { Version = 1, Control = 1 }; SetProcessInformation(x.Handle, 4, ref t, 12); x.PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal; } catch (Exception) { }       // it runs either way
    }
}
