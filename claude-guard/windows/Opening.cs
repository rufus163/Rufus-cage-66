// Your files, opened to Claude's account and to nobody else: one line in the permissions of each file and folder, which says what Claude may
// do there. Windows can do that by itself, but takes many minutes for a whole user folder. This takes seconds, as it sets many files at once
// and works out each kind of permissions only one time. Taken back the same way, everything is as it was.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

enum Way_ { As, Read, Closed, Skip }
static class Opening {
    /// Read, change, make and delete; and what is taken off that in places which can only be read
    public const int Use = 0x1301BF, Change = 0xD0156, All = 0x1F01FF;
    sealed class Work { public string Path; public int Allow, Deny; }
    /// `access`: what Claude's account may do in this folder and everything below it, 0: nothing more, as before. `rule`: places that are different
    public static void Tree(string root, SecurityIdentifier sid, int access, Action<int, int> done, Func<string, bool, Way_> rule = null, Func<bool> stop = null) {
        rule = rule ?? ((p, d) => Way_.As); var todo = new BlockingCollection<Work>(new ConcurrentStack<Work>()); var known = new ConcurrentDictionary<string, byte[]>(); int left = 1, all = 0, failed = 0;
        // the folder itself: here the permission begins. (If it was taken back, there is nothing that begins here)
        root = root.TrimEnd('\\'); if (!One(root, true, sid, 0, 0, access, rule(root, true) == Way_.Read ? Change : 0, known)) failed++; all++; todo.Add(new Work { Path = root, Allow = access, Deny = rule(root, true) == Way_.Read ? Change : 0 });
        var hands = Enumerable.Range(0, Math.Max(2, Environment.ProcessorCount)).Select(i => new Thread(() => {
            foreach (var w in todo.GetConsumingEnumerable()) {
                if (stop == null || !stop()) foreach (var g in In(w.Path)) {
                    string p = w.Path + "\\" + g.name; bool folder = (g.attributes & 0x10) != 0, link = (g.attributes & 0x400) != 0 && (g.r0 & 0x20000000) != 0; var what = link ? Way_.Skip : rule(p, folder); if (what == Way_.Skip) continue;
                    int deny = access == 0 ? 0 : what == Way_.Closed ? All : what == Way_.Read ? Change : 0; if (!One(p, folder, sid, w.Allow, w.Deny, 0, deny, known)) Interlocked.Increment(ref failed); int n = Interlocked.Increment(ref all); if (n % 2000 == 0) done(n, failed);
                    if (folder) { Interlocked.Increment(ref left); todo.Add(new Work { Path = p, Allow = w.Allow, Deny = w.Deny | deny }); }
                }
                if (Interlocked.Decrement(ref left) == 0) todo.CompleteAdding();
            }
        }, 1 << 20) { IsBackground = true, Priority = ThreadPriority.BelowNormal }).ToList();
        hands.ForEach(t => t.Start()); hands.ForEach(t => t.Join()); done(all, failed);
    }
    static readonly IntPtr None = (IntPtr)(-1);
    /// What is in a folder, as fast as Windows can say it. Nothing if it cannot be opened
    public static IEnumerable<Found> In(string folder) { Found f; IntPtr h = FindFirstFileEx(Long(folder + "\\*"), 1, out f, 0, IntPtr.Zero, 2); if (h == None) yield break; try { do if (f.name != "." && f.name != "..") yield return f; while (FindNextFile(h, out f)); } finally { FindClose(h); } }
    /// One file or folder. `from`, `less`: what it has from the folder above; `here`, `not`: what begins here
    public static bool One(string path, bool folder, SecurityIdentifier sid, int from, int less, int here, int not, ConcurrentDictionary<string, byte[]> known) {
        using (var h = Win.CreateFile(Long(path), 0x60000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) {
            if (h.IsInvalid) return Marshal.GetLastWin32Error() == 2; var was = Win.Security(h); if (was == null) return false; string key = (folder ? "d" : "f") + from + "," + less + "," + here + "," + not + "," + Convert.ToBase64String(was); byte[] now;
            if (!known.TryGetValue(key, out now)) known[key] = now = Made(was, folder, sid, from, less, here, not) ?? new byte[0]; return now.Length == 0 || Win.Security(h, now);
        }
    }
    /// The same permissions with these for `sid`, and no others for it. Null: it is so already
    public static byte[] Made(byte[] was, bool folder, SecurityIdentifier sid, int from, int less, int here, int not) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return null; var before = new byte[acl.BinaryLength]; acl.GetBinaryForm(before, 0); bool own = (sd.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0;
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as KnownAce; if (a != null && a.SecurityIdentifier == sid) acl.RemoveAce(i); } var below = folder ? AceFlags.ContainerInherit | AceFlags.ObjectInherit : AceFlags.None; Action<int, AceQualifier, int, AceFlags> add = (at, kind, mask, flags) => { if (mask != 0) acl.InsertAce(at, new CommonAce(below | flags, kind, mask, sid, false, null)); };
        // one that does not take over from the folder above has them as its own
        if (own) { here |= from; not |= less; from = less = 0; }
        add(acl.Count, AceQualifier.AccessAllowed, from, AceFlags.Inherited); int first = 0; while (first < acl.Count && (acl[first].AceFlags & AceFlags.Inherited) == 0) first++; add(first, AceQualifier.AccessDenied, less, AceFlags.Inherited); add(first, AceQualifier.AccessAllowed, here, AceFlags.None); add(0, AceQualifier.AccessDenied, not, AceFlags.None);
        return Win.Changed(sd, before);
    }
    /// Paths may be longer than old Windows programs can
    public static string Long(string p) { return p.StartsWith(@"\\") ? p : @"\\?\" + p; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)] public struct Found { public int attributes; public long made, used, written; public int high, low, r0, r1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string old; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr FindFirstFileEx(string what, int level, out Found f, int how, IntPtr r, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool FindNextFile(IntPtr h, out Found f);
    [DllImport("kernel32.dll")] public static extern bool FindClose(IntPtr h);
}
