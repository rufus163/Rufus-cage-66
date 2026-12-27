// Files for the filter (Direct.cs): whole paths below a folder that is open already, and Linux's numbers for what went wrong.
// A path is opened in one step in which Windows itself follows no link (OBJ_DONT_REPARSE), so nobody can put one there in between.
// See Disk.cs for the rest.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

/// What a file is, as Windows says it. Kind as in Sig; times in Windows' count; Mode: the rights Linux programs left on it, 0 if none did.
struct Stat {
    public char Kind; public long Size, Room, Read, Written, Changed; public ulong Id; public uint Links, Mode; public bool Fixed;      // Fixed: read-only
    public bool Dir { get { return Kind == 'd'; } } public bool File { get { return Kind == 'f'; } }
}
struct Item { public string Name; public Stat St; }

static class Err { public const int EPERM = 1, ENOENT = 2, EIO = 5, EBADF = 9, EACCES = 13, EBUSY = 16, EEXIST = 17, EXDEV = 18, ENOTDIR = 20, EISDIR = 21, EINVAL = 22, ENOSPC = 28, EROFS = 30, ENAMETOOLONG = 36, ENOSYS = 38, ENOTEMPTY = 39, ELOOP = 40, EPROTO = 71, ESTALE = 116; }

static partial class Disk {
    [StructLayout(LayoutKind.Sequential)] struct AllOf { public long Id, Created, Read, Written, Changed, Room, Size; public uint Attributes, Reparse, Links, Access, LxFlags, Uid, Gid, Mode, Major, Minor; }
    [DllImport("ntdll.dll")] static extern int NtQueryInformationFile(SafeFileHandle file, out Status status, out AllOf data, int length, int kind);
    [DllImport("ntdll.dll")] static extern int NtSetEaFile(SafeFileHandle file, out Status status, byte[] data, int length);
    [DllImport("ntdll.dll")] static extern char RtlUpcaseUnicodeChar(char c);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
    internal static void End() { TerminateProcess(new IntPtr(-1), 0); }      // at once: nothing is left to tidy up, and .NET's own way can wait for threads that are waiting for the cage
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle file, IntPtr to, int n, out int got, ref Overlapped at);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle file, IntPtr from, int n, out int put, ref Overlapped at);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref long size, int length);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool FlushFileBuffers(SafeFileHandle file);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle file, uint code, byte[] input, int n, byte[] output, int size, out int got, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool GetDiskFreeSpaceEx(string folder, out ulong free, IntPtr all, IntPtr total);
    [DllImport("kernel32.dll")] static extern uint GetSystemFirmwareTable(uint from, uint which, byte[] table, uint size);
    [StructLayout(LayoutKind.Sequential)] struct Overlapped { public IntPtr A, B; public uint Low, High; public IntPtr Event; }
    const uint READ_EA = 8, WRITE_EA = 16, NOLINKS = 0x1040; const uint EDIT = READ | WRITE | ATTRIBUTES | SET_ATTRIBUTES | READ_EA | WRITE_EA;

    static int Why(int status) {
        switch ((uint)status) {
            case 0xC000000F: case 0xC0000034: case 0xC000003A: case 0xC0000056: case 0xC0000039: return Err.ENOENT;
            case 0xC0000035: return Err.EEXIST; case 0xC0000022: case 0xC0000121: return Err.EACCES; case 0xC0000043: case 0xC0000054: return Err.EBUSY;
            case 0xC0000101: return Err.ENOTEMPTY; case 0xC00000BA: return Err.EISDIR; case 0xC0000103: return Err.ENOTDIR; case 0xC000007F: return Err.ENOSPC; case 0xC0000044: return Err.ENOSPC;
            case 0xC0000033: case 0xC000000D: return Err.EINVAL; case 0xC0000106: return Err.ENAMETOOLONG; case 0xC000050B: case 0xC0000279: return Err.ELOOP; case 0xC00000D4: return Err.EXDEV; case 0xC00000A2: return Err.EROFS; case 0xC0000061: return Err.EPERM;
        }
        return Err.EIO;
    }
    static int Last() {      // the same, for the functions that keep it to themselves
        switch (Marshal.GetLastWin32Error()) { case 2: case 3: return Err.ENOENT; case 5: return Err.EACCES; case 32: case 33: case 1224: return Err.EBUSY; case 39: case 112: return Err.ENOSPC; case 19: return Err.EROFS; case 87: return Err.EINVAL; default: return Err.EIO; }
    }

    // ---------- names ----------
    static char[] same;      // characters that Windows takes for one of a to z in a name, such as a dotless i, as that one
    public static string Plain(string s) {
        int i = 0; while (i < s.Length && s[i] < 128) i++; if (i == s.Length) return s;
        if (same == null) { var t = new char[65536]; for (int c = 128; c < 65536; c++) { char u = RtlUpcaseUnicodeChar((char)c); if (u < 128) t[c] = u; } same = t; }
        var o = s.ToCharArray(); for (; i < o.Length; i++) if (o[i] >= 128 && same[o[i]] != 0) o[i] = same[o[i]]; return new string(o);
    }
    /// Windows gives long names a second, short one, GIT~1 for .git. Whoever asks by that wants to get around something.
    static bool ByItsName(SafeFileHandle h, string name) {
        int i = 0; while (i < name.Length && name[i] < 128 && name[i] != '~') i++; if (i == name.Length) return true;
        var b = new StringBuilder(32768); int n = GetFinalPathNameByHandle(h, b, b.Capacity, 4); if (n <= 0 || n >= b.Capacity) return false;
        string s = b.ToString(); return string.Equals(s.Substring(s.LastIndexOf('\\') + 1), name, StringComparison.OrdinalIgnoreCase);
    }
    static string Name(string rel) { return rel.Substring(rel.LastIndexOf('/') + 1); }
    static SafeFileHandle Reach(Dir root, string rel, uint access, uint disposition, uint options, out int e) {
        if (rel.IndexOf('\\') >= 0 || rel.IndexOf(':') >= 0) { e = Err.EINVAL; return null; }
        int r; var h = Raw(root.Handle, rel.Replace('/', '\\'), access, disposition, options, ALL, NOLINKS, out r); e = h == null ? Why(r) : 0;
        if (h == null || rel == "" || ByItsName(h, Name(rel))) return h; h.Dispose(); e = Err.EACCES; return null;
    }

    // ---------- looking ----------
    static Stat From(SafeFileHandle h, out int e) {
        AllOf a; Status s; e = 0;
        if (NtQueryInformationFile(h, out s, out a, 96, 70) >= 0) return new Stat { Kind = KindOf(a.Attributes, a.Reparse), Size = a.Size, Room = a.Room, Read = a.Read, Written = a.Written, Changed = a.Changed, Id = (ulong)a.Id, Links = a.Links, Mode = (a.LxFlags & 4) != 0 ? a.Mode : 0, Fixed = (a.Attributes & A_READONLY) != 0 };
        Facts f; Basic b; Tag t = new Tag(); if (!GetFileInformationByHandle(h, out f) || !GetFileInformationByHandleEx(h, 0, out b, 40) || (f.Attributes & A_REPARSE) != 0 && !Marked(h, out t)) { e = Last(); return new Stat(); }      // a stick, which has no such thing
        long size = (long)f.SizeHigh << 32 | f.SizeLow; return new Stat { Kind = KindOf(f.Attributes, t.Reparse), Size = size, Room = size, Read = b.Read, Written = b.Written, Changed = b.Changed, Id = (ulong)f.IdHigh << 32 | f.IdLow, Links = f.Links, Fixed = (f.Attributes & A_READONLY) != 0 };
    }
    /// 0, or why not. A link is not followed.
    public static int Look(Dir root, string rel, out Stat st) {
        int e; var h = Reach(root, rel, ATTRIBUTES | READ_EA, OPEN, AS_ITSELF, out e); if (h == null && e == Err.EACCES) h = Reach(root, rel, ATTRIBUTES, OPEN, AS_ITSELF, out e); if (h == null) { st = new Stat(); return e; }
        using (h) st = From(h, out e); return e;
    }
    public static int Look(SafeFileHandle h, out Stat st) { int e; st = From(h, out e); return e; }
    public static Dir Folder(Dir root, string rel, out int e) { var h = Reach(root, rel, FOLDER, OPEN, AS_FOLDER, out e); return h == null ? null : new Dir(h); }
    /// Everything in a folder: names, and what they are.
    public static int All(Dir d, List<Item> into) {
        var b = new byte[1 << 16]; int kind = 11;
        while (GetFileInformationByHandleEx(d.Handle, kind, b, b.Length)) {
            kind = 10;
            for (int at = 0; ; ) {
                int next = BitConverter.ToInt32(b, at); uint attributes = BitConverter.ToUInt32(b, at + 56), more = BitConverter.ToUInt32(b, at + 64); string name = Encoding.Unicode.GetString(b, at + 104, BitConverter.ToInt32(b, at + 60));
                var i = new Item { Name = name, St = new Stat { Kind = KindOf(attributes, more), Size = BitConverter.ToInt64(b, at + 40), Room = BitConverter.ToInt64(b, at + 48), Read = BitConverter.ToInt64(b, at + 16), Written = BitConverter.ToInt64(b, at + 24), Changed = BitConverter.ToInt64(b, at + 32), Id = BitConverter.ToUInt64(b, at + 96), Links = 1, Fixed = (attributes & A_READONLY) != 0 } };
                if (name != "." && name != "..") { Stat s; if (more != 0 && (attributes & A_REPARSE) == 0 && i.St.File && Rules.NameFits(name) && Look(d, name, out s) == 0) i.St = s; into.Add(i); }      // it has notes of its own: maybe Linux's rights
                if (next == 0) break; at += next;
            }
        }
        int e = Marshal.GetLastWin32Error(); return e == 18 || e == 2 ? 0 : Last();
    }
    public static ulong Free(string folder) { ulong n; return GetDiskFreeSpaceEx(folder, out n, IntPtr.Zero, IntPtr.Zero) ? n : 0; }

    // ---------- reading and writing ----------
    public const int TO_READ = 0, TO_WRITE = 1, NEW = 2;
    public static SafeFileHandle File(Dir root, string rel, int how, out int e) {
        return Reach(root, rel, how == TO_READ ? READ | ATTRIBUTES : EDIT, how == NEW ? CREATE : OPEN, AS_FILE, out e);
    }
    public static int ReadAt(SafeFileHandle h, byte[] b, int at, int n, long from, out int got) {
        got = 0; if (n == 0) return 0; var o = new Overlapped { Low = (uint)from, High = (uint)(from >> 32) }; var pin = GCHandle.Alloc(b, GCHandleType.Pinned);
        try { return ReadFile(h, new IntPtr(pin.AddrOfPinnedObject().ToInt64() + at), n, out got, ref o) || Marshal.GetLastWin32Error() == 38 ? 0 : Last(); } finally { pin.Free(); }      // 38: the end of the file
    }
    public static int WriteAt(SafeFileHandle h, byte[] b, int at, int n, long to, out int put) {
        put = 0; if (n == 0) return 0; var o = new Overlapped { Low = (uint)to, High = (uint)(to >> 32) }; var pin = GCHandle.Alloc(b, GCHandleType.Pinned);
        try { return WriteFile(h, new IntPtr(pin.AddrOfPinnedObject().ToInt64() + at), n, out put, ref o) ? 0 : Last(); } finally { pin.Free(); }
    }
    public static int Cut(SafeFileHandle h, long size) { return SetFileInformationByHandle(h, 6, ref size, 8) ? 0 : Last(); }
    /// Sets the times. Windows itself puts the one of the last change off until a file is closed, and Linux programs look earlier.
    public static int Stamp(SafeFileHandle h, long read, long written) { var b = new Basic { Read = read, Written = written }; return SetFileInformationByHandle(h, 0, ref b, 40) ? 0 : Last(); }
    public static int Flush(SafeFileHandle h) { return FlushFileBuffers(h) || Marshal.GetLastWin32Error() == 5 ? 0 : Last(); }
    /// Something to change the times or rights of, a link itself if it is one.
    public static SafeFileHandle Itself(Dir root, string rel, out int e) { return Reach(root, rel, ATTRIBUTES | SET_ATTRIBUTES | READ_EA | WRITE_EA, OPEN, AS_ITSELF, out e); }
    /// Linux's rights, where WSL keeps them too, and Windows' read-only for a file nobody may write to.
    public static int Allow(SafeFileHandle h, uint mode) {
        int e; var was = From(h, out e); if (e != 0 || !was.File) return e; bool tight = (mode & 0x80) == 0; Basic b;
        if (tight != was.Fixed && GetFileInformationByHandleEx(h, 0, out b, 40)) { b = new Basic { Attributes = tight ? b.Attributes | A_READONLY : (b.Attributes & ~A_READONLY) == 0 ? 0x80 : b.Attributes & ~A_READONLY }; if (!SetFileInformationByHandle(h, 0, ref b, 40)) return Last(); }
        var ea = new byte[20]; ea[5] = 6; ea[6] = 4; Encoding.ASCII.GetBytes("$LXMOD").CopyTo(ea, 8); BitConverter.GetBytes(mode & 0x1ff | 0x8000).CopyTo(ea, 15);      // next 0, flags 0, lengths, the name and a zero, four bytes
        Status s; NtSetEaFile(h, out s, ea, ea.Length); return 0;      // a stick has no room for that, and goes by the name
    }
    /// The mark that downloads get, so that Windows asks before it runs this. The file's date stays.
    public static void Foreign(SafeFileHandle file) {
        int r, e, put; var was = From(file, out e); using (var h = Raw(file, ":Zone.Identifier", WRITE, 5, AS_FILE, ALL, 0x40, out r)) { if (h == null) return; var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=about:claude-cage\r\n"); WriteAt(h, b, 0, b.Length, 0, out put); }
        if (e == 0) Stamp(file, 0, was.Written);
    }

    // ---------- moving and deleting: names in a folder that is open ----------
    static int Told(Dir d, string name, uint access, Func<SafeFileHandle, int> what) {
        int e; using (var h = Reach(d, name, access, OPEN, AS_ITSELF, out e)) return h == null ? e : what(h);
    }
    /// 0, or why not. In one step, even while a program has what was there before open.
    public static int Shift(Dir from, string name, Dir to, string newName, bool replace) {
        if (newName.IndexOfAny(new[] { '\\', '/', ':', '\0' }) >= 0) return Err.EINVAL; Stat was; if (replace && Look(to, newName, out was) == Err.EACCES) return Err.EACCES;      // by a short name
        return Told(from, name, DELETE | ATTRIBUTES, h => {
            int at = IntPtr.Size == 8 ? 20 : 12, size = at + newName.Length * 2 + 2; IntPtr p = Marshal.AllocHGlobal(size); bool held = false;
            try {
                for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0); to.Handle.DangerousAddRef(ref held);
                Marshal.WriteInt32(p, 0, replace ? 0x43 : 0x42); Marshal.WriteIntPtr(p, IntPtr.Size == 8 ? 8 : 4, to.Handle.DangerousGetHandle()); Marshal.WriteInt32(p, IntPtr.Size == 8 ? 16 : 8, newName.Length * 2); Marshal.Copy(newName.ToCharArray(), 0, new IntPtr(p.ToInt64() + at), newName.Length);
                Status s; int r = NtSetInformationFile(h, out s, p, (uint)size, 65); if ((uint)r == 0xC0000003 || (uint)r == 0xC000000D || (uint)r == 0xC0000010 || (uint)r == 0xC00000BB) { Marshal.WriteInt32(p, 0, replace ? 1 : 0); r = NtSetInformationFile(h, out s, p, (uint)size, 10); }      // where that is unknown, as on a stick
                return r >= 0 ? 0 : Why(r);
            } finally { if (held) to.Handle.DangerousRelease(); Marshal.FreeHGlobal(p); }
        });
    }
    /// One file, link or empty folder.
    public static int Remove(Dir d, string name) {
        return Told(d, name, DELETE, h => {
            IntPtr p = Marshal.AllocHGlobal(4);
            try { Status s; Marshal.WriteInt32(p, 0x13); int r = NtSetInformationFile(h, out s, p, 4, 64); if (r >= 0 || (uint)r == 0xC0000101) return r >= 0 ? 0 : Err.ENOTEMPTY; Marshal.WriteInt32(p, 1); r = NtSetInformationFile(h, out s, p, 1, 13); return r >= 0 ? 0 : Why(r); } finally { Marshal.FreeHGlobal(p); }
        });
    }
    public static int NewFolder(Dir d, string name) { int e; using (var h = Reach(d, name, FOLDER, CREATE, AS_FOLDER, out e)) return e; }
    /// A copy next to it or elsewhere, with its date and rights.
    public static int Twin(Dir from, string name, Dir to, string newName) {
        int e, got, put; using (var i = File(from, name, TO_READ, out e)) {
            if (i == null) return e; Stat st; if ((e = Look(i, out st)) != 0) return e; if (Free(Real(to)) < (ulong)st.Size + (64 << 20)) return Err.ENOSPC;
            using (var o = File(to, newName, NEW, out e)) {
                if (o == null) return e; var b = new byte[(int)Math.Min(1 << 20, Math.Max(4096, st.Size + 1))];
                for (long at = 0; e == 0; at += got) { e = ReadAt(i, b, 0, b.Length, at, out got); if (e != 0 || got == 0) break; e = WriteAt(o, b, 0, got, at, out put); }
                if (e == 0) { if (st.Mode != 0) Allow(o, st.Mode); Stamp(o, st.Read, st.Written); return 0; }
            }
        }
        Remove(to, newName); return e;
    }
    static string Real(Dir d) { var b = new StringBuilder(32768); int n = GetFinalPathNameByHandle(d.Handle, b, b.Capacity, 0); return n > 0 && n < b.Capacity ? b.ToString() : ""; }

    // ---------- links ----------
    /// Where a link leads, as it says so itself: C:\..., ..\x, or in Linux's own way for one of its links.
    public static string Target(Dir root, string rel, out int e) {
        using (var h = Reach(root, rel, ATTRIBUTES, OPEN, AS_ITSELF, out e)) {
            if (h == null) return null; var b = new byte[16384]; int n; if (!DeviceIoControl(h, 0x900A8, null, 0, b, b.Length, out n, IntPtr.Zero) || n < 12) { e = Err.EINVAL; return null; }
            uint tag = BitConverter.ToUInt32(b, 0); if (tag == 0xA000001D) return Encoding.UTF8.GetString(b, 12, Math.Min(n, 8 + BitConverter.ToUInt16(b, 4)) - 12);
            if (tag != 0xA000000C && tag != 0xA0000003) { e = Err.EINVAL; return null; } int at = tag == 0xA000000C ? 20 : 16, from = BitConverter.ToUInt16(b, 8), len = BitConverter.ToUInt16(b, 10); if (at + from + len > n) { e = Err.EIO; return null; }
            string s = Encoding.Unicode.GetString(b, at + from, len); return s.StartsWith(@"\??\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\??\") ? s.Substring(4) : s;
        }
    }
    /// One of Linux's links, as WSL makes them. Windows' own would need an administrator.
    public static int NewLink(Dir d, string name, string to) {
        int e, got; using (var h = Reach(d, name, WRITE | ATTRIBUTES | SET_ATTRIBUTES, CREATE, AS_FILE | AS_ITSELF, out e)) {
            if (h == null) return e; var t = Encoding.UTF8.GetBytes(to); var b = new byte[12 + t.Length]; BitConverter.GetBytes(0xA000001D).CopyTo(b, 0); BitConverter.GetBytes((ushort)(4 + t.Length)).CopyTo(b, 4); b[8] = 2; t.CopyTo(b, 12);
            if (DeviceIoControl(h, 0x900A4, b, b.Length, null, 0, out got, IntPtr.Zero)) return 0; e = Last();
        }
        Remove(d, name); return e == Err.EIO ? Err.EPERM : e;
    }

    // ---------- which PC this is ----------
    static readonly string[] nobody = "none default o.e.m. oem serial number system string filled invalid unknown 123456 00000000 ffffffff 03000200".Split(' ');
    /// The numbers that name this PC, as they could stand in a file: its serial number, its board's, and those of Windows.
    public static string[] Serials() {
        var all = new List<string>(); try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Cryptography")) all.Add(k == null ? null : k.GetValue("MachineGuid") as string); using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) all.Add(k == null ? null : k.GetValue("ProductId") as string); } catch (Exception e) { if (!(e is System.Security.SecurityException || e is IOException || e is UnauthorizedAccessException)) throw; }
        uint size = GetSystemFirmwareTable(0x52534D42, 0, null, 0); var b = new byte[size]; if (size > 8 && GetSystemFirmwareTable(0x52534D42, 0, b, size) == size)
            for (int at = 8; at + 4 < b.Length; ) {      // what the maker wrote into the board: a head, then its words
                int kind = b[at], head = b[at + 1], w = at + head; if (head < 4) break; var words = new List<string>(); while (w + 1 < b.Length && b[w] != 0) { int z = Array.IndexOf(b, (byte)0, w); if (z < 0) z = b.Length; words.Add(Encoding.ASCII.GetString(b, w, z - w).Trim()); w = z + 1; } if (words.Count == 0) w++;
                Action<int> take = o => { if (o < head && at + o < b.Length && b[at + o] > 0 && b[at + o] <= words.Count) all.Add(words[b[at + o] - 1]); };
                if (kind == 1 && head >= 24) { take(7); var id = new byte[16]; Buffer.BlockCopy(b, at + 8, id, 0, 16); all.Add(new Guid(id).ToString()); } else if (kind == 2 || kind == 3) take(7); if (kind == 127) break; at = w + 1;
            }
        return all.Where(x => x != null && x.Length >= 7 && x.Distinct().Count() > 3 && !nobody.Any(n => x.ToLowerInvariant().Contains(n))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
