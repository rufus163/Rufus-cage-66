// Files for the two layers (Direct.cs, Sync.cs), never through a link. A name is always opened relative to a folder
// that is open already, and what is a link (a symbolic link, a junction, one of WSL's) is opened as itself, so nothing the cage
// puts in its copy can lead anywhere else.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

/// What a file looked like. Kind: f file, d folder, l link, o something else, '\0' not there.
struct Sig {
    public long Size, MTime, CTime; public ulong Id; public char Kind;
    public bool There { get { return Kind != '\0'; } }
    public bool AsItWas(Sig b) { return Kind == b.Kind && Size == b.Size && MTime == b.MTime && Id == b.Id; }      // keeping the old version touches CTime
    public bool Same(Sig b) { return AsItWas(b) && CTime == b.CTime; }
}

/// A folder that is open.
sealed class Dir : IDisposable {
    public readonly SafeFileHandle Handle; public Dir(SafeFileHandle h) { Handle = h; }
    public void Dispose() { Handle.Dispose(); }
}

static partial class Disk {
    // ---------- what Windows offers for this ----------
    [StructLayout(LayoutKind.Sequential)] struct Words { public ushort Length, Room; public IntPtr Text; }
    [StructLayout(LayoutKind.Sequential)] struct Where { public int Size; public IntPtr Root, Name; public uint Flags; public IntPtr Security, Quality; }
    [StructLayout(LayoutKind.Sequential)] struct Status { public IntPtr Code, Information; }
    [StructLayout(LayoutKind.Sequential)] struct Basic { public long Created, Read, Written, Changed; public uint Attributes; }
    [StructLayout(LayoutKind.Sequential)] struct Tag { public uint Attributes, Reparse; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Facts { public uint Attributes; public long Created, Read, Written; public uint Volume, SizeHigh, SizeLow, Links, IdHigh, IdLow; }
    [DllImport("ntdll.dll")] static extern int NtCreateFile(out SafeFileHandle file, uint access, ref Where where, out Status status, IntPtr size, uint attributes, uint share, uint disposition, uint options, IntPtr ea, uint eaLength);
    [DllImport("ntdll.dll")] static extern int NtSetInformationFile(SafeFileHandle file, out Status status, IntPtr data, uint length, int kind);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle file, out Facts facts);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out Basic info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out Tag info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, byte[] info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref Basic info, int size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeFileHandle file, int what, byte[] descriptor, int length, out int needed);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(SafeFileHandle file, int what, byte[] descriptor);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern int GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, int room, int flags);

    const uint READ = 1, WRITE = 2, ATTRIBUTES = 0x80, SET_ATTRIBUTES = 0x100, DELETE = 0x10000, READ_CONTROL = 0x20000, WRITE_DAC = 0x40000, SYNC = 0x100000, TRAVERSE = 0x20, ADD = 6;
    const uint OPEN = 1, CREATE = 2, AS_FOLDER = 1, WAIT = 0x20, AS_FILE = 0x40, AS_ITSELF = 0x200000, ALL = 7;
    const uint A_READONLY = 1, A_HIDDEN = 2, A_SYSTEM = 4, A_FOLDER = 0x10, A_ARCHIVE = 0x20, A_REPARSE = 0x400;

    static SafeFileHandle Open(Dir at, string name, uint access, uint disposition, uint options, uint share = ALL) {
        if (name == "" || name == "." || name == ".." || name.IndexOfAny(new[] { '\\', '/', ':', '\0' }) >= 0) return null;       // one name, nothing else
        return Raw(at, name, access, disposition, options, share);
    }
    static SafeFileHandle Raw(Dir at, string name, uint access, uint disposition, uint options, uint share = ALL) { int r; return Raw(at.Handle, name, access, disposition, options, share, 0x40, out r); }
    static readonly int wordsSize = Marshal.SizeOf(typeof(Words)), whereSize = Marshal.SizeOf(typeof(Where));
    static SafeFileHandle Raw(SafeFileHandle at, string name, uint access, uint disposition, uint options, uint share, uint flags, out int r) {      // r: what Windows says
        IntPtr words = Marshal.AllocHGlobal(wordsSize + name.Length * 2 + 2); bool held = false;
        try {
            IntPtr text = new IntPtr(words.ToInt64() + wordsSize); Marshal.Copy(name.ToCharArray(), 0, text, name.Length); Marshal.WriteInt16(text, name.Length * 2, 0); at.DangerousAddRef(ref held);
            Marshal.StructureToPtr(new Words { Length = (ushort)(name.Length * 2), Room = (ushort)(name.Length * 2 + 2), Text = text }, words, false);
            var where = new Where { Size = whereSize, Root = at.DangerousGetHandle(), Name = words, Flags = flags };
            SafeFileHandle h; Status s; r = NtCreateFile(out h, access | SYNC, ref where, out s, IntPtr.Zero, 0x80, share, disposition, options | WAIT, IntPtr.Zero, 0); if (r >= 0) return h;
            if (h != null) h.SetHandleAsInvalid(); return null;
        } finally { if (held) at.DangerousRelease(); Marshal.FreeHGlobal(words); }
    }
    /// Which marks on a file mean "look somewhere else": those with the name-surrogate bit, and WSL's links, pipes and devices.
    /// Others, such as OneDrive's and compression, belong to ordinary files.
    static char KindOf(uint attributes, uint tag) {
        if ((attributes & A_REPARSE) != 0) {
            if ((tag & 0x20000000) != 0 || tag == 0xA000001D) return 'l';
            if (tag >= 0x80000023 && tag <= 0x80000026) return 'o';
        }
        return (attributes & A_FOLDER) != 0 ? 'd' : 'f';
    }
    static bool Marked(SafeFileHandle h, out Tag t) { return GetFileInformationByHandleEx(h, 9, out t, 8); }
    static Sig SigOf(SafeFileHandle h) {
        Facts f; Basic b; Tag t = new Tag(); if (!GetFileInformationByHandle(h, out f) || !GetFileInformationByHandleEx(h, 0, out b, 40)) return new Sig();
        if ((f.Attributes & A_REPARSE) != 0 && !Marked(h, out t)) return new Sig();
        char kind = KindOf(f.Attributes, t.Reparse);
        return new Sig { Kind = kind, Size = kind == 'd' ? 0 : (long)f.SizeHigh << 32 | f.SizeLow, MTime = b.Written, CTime = b.Changed, Id = (ulong)f.IdHigh << 32 | f.IdLow };
    }
    /// OneDrive's files carry a mark but are ordinary: read past it, while the name is held fast so that it cannot become a link meanwhile.
    static SafeFileHandle Past(Dir at, string name, uint access, uint options, SafeFileHandle itself) {
        Tag t; if (!Marked(itself, out t) || (t.Attributes & A_REPARSE) == 0) return itself;
        using (itself) using (var held = Open(at, name, ATTRIBUTES, OPEN, options | AS_ITSELF, 3)) {
            if (held == null || !Marked(held, out t) || KindOf(t.Attributes, t.Reparse) == 'l') return null;
            var h = Open(at, name, access, OPEN, options); Facts a, b; if (h == null) return null;
            if (GetFileInformationByHandle(h, out a) && GetFileInformationByHandle(held, out b) && a.IdLow == b.IdLow && a.IdHigh == b.IdHigh && a.Volume == b.Volume) return h;
            h.Dispose(); return null;
        }
    }

    // ---------- folders ----------
    const uint FOLDER = READ | TRAVERSE | ATTRIBUTES;
    /// A folder by its full path. Null if it is not there, or is a link.
    public static Dir Root(string path) {
        var h = CreateFile(@"\\?\" + path, FOLDER | SYNC, ALL, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero); Tag t;
        if (h.IsInvalid) { h.Dispose(); return null; }
        if (!Marked(h, out t) || KindOf(t.Attributes, t.Reparse) != 'd') { h.Dispose(); return null; }
        if ((t.Attributes & A_REPARSE) != 0) { h.Dispose(); h = CreateFile(@"\\?\" + path, FOLDER | SYNC, ALL, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero); if (h.IsInvalid) { h.Dispose(); return null; } }
        return new Dir(h);
    }
    public static Dir Open(Dir at, string name) {
        var h = Open(at, name, FOLDER, OPEN, AS_FOLDER | AS_ITSELF); Tag t; if (h == null) return null;
        if (!Marked(h, out t) || KindOf(t.Attributes, t.Reparse) != 'd') { h.Dispose(); return null; }
        h = Past(at, name, FOLDER, AS_FOLDER, h); return h == null ? null : new Dir(h);
    }
    public static Dir Again(Dir d) { var h = Raw(d, "", FOLDER, OPEN, AS_FOLDER | AS_ITSELF); return h == null ? null : new Dir(h); }
    public static bool Make(Dir at, string name) { using (var h = Open(at, name, FOLDER, CREATE, AS_FOLDER)) return h != null; }
    /// Which folder it is, whatever its name. 0 where Windows has no lasting numbers (exFAT sticks).
    public static ulong Id(Dir d) { return SigOf(d.Handle).Id; }
    /// The real path of a folder, without links on the way.
    public static string Real(string path) {
        using (var h = CreateFile(path, ATTRIBUTES, ALL, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) {
            if (h.IsInvalid) return null;
            var b = new StringBuilder(32768); int n = GetFinalPathNameByHandle(h, b, b.Capacity, 0); if (n <= 0 || n >= b.Capacity) return null;
            string s = b.ToString(); return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s;
        }
    }
    /// Everything in a folder. Null if it could not all be read.
    public static List<KeyValuePair<string, Sig>> List(Dir d) {
        var all = new List<KeyValuePair<string, Sig>>(); var b = new byte[1 << 16]; int kind = 11;       // from the start, then on from there
        while (GetFileInformationByHandleEx(d.Handle, kind, b, b.Length)) {
            kind = 10;
            for (int at = 0; ; ) {
                int next = BitConverter.ToInt32(b, at); uint attributes = BitConverter.ToUInt32(b, at + 56); string name = Encoding.Unicode.GetString(b, at + 104, BitConverter.ToInt32(b, at + 60));
                char k = KindOf(attributes, BitConverter.ToUInt32(b, at + 64));
                if (name != "." && name != "..") all.Add(new KeyValuePair<string, Sig>(name, new Sig { Kind = k, Size = k == 'd' ? 0 : BitConverter.ToInt64(b, at + 40), MTime = BitConverter.ToInt64(b, at + 24), CTime = BitConverter.ToInt64(b, at + 32), Id = BitConverter.ToUInt64(b, at + 96) }));
                if (next == 0) break; at += next;
            }
        }
        int e = Marshal.GetLastWin32Error(); return e == 18 || e == 2 ? all : null;
    }

    // ---------- files ----------
    public static Sig Look(Dir d, string name) { if (d == null) return new Sig(); using (var h = Open(d, name, ATTRIBUTES, OPEN, AS_ITSELF)) return h == null ? new Sig() : SigOf(h); }
    /// An ordinary file to read, and how it looks now. Null if it is anything else.
    public static FileStream Read(Dir d, string name, out Sig now) {
        now = new Sig(); var h = Open(d, name, READ | ATTRIBUTES, OPEN, AS_FILE | AS_ITSELF); if (h == null) return null;
        now = SigOf(h); if (now.Kind != 'f' || (h = Past(d, name, READ | ATTRIBUTES, AS_FILE, h)) == null) { if (h != null) h.Dispose(); return null; }
        return new FileStream(h, FileAccess.Read, 1);
    }
    public static Sig Now(FileStream f) { return SigOf(f.SafeFileHandle); }
    /// A new file. Null if there is one already, or it cannot be written.
    public static FileStream Create(Dir d, string name) { var h = Open(d, name, READ | WRITE | ATTRIBUTES, CREATE, AS_FILE, 1); return h == null ? null : new FileStream(h, FileAccess.ReadWrite, 1); }

    static bool Rename(Dir from, string name, Dir to, string newName, int kind, uint flags) {
        if (newName.IndexOfAny(new[] { '\\', '/', ':', '\0' }) >= 0) return false;
        using (var h = Open(from, name, DELETE | ATTRIBUTES | (kind == 11 ? SET_ATTRIBUTES : 0), OPEN, AS_ITSELF)) {
            if (h == null) return false;
            int at = IntPtr.Size == 8 ? 20 : 12, size = at + newName.Length * 2 + 2; IntPtr p = Marshal.AllocHGlobal(size);
            try {
                for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
                Marshal.WriteInt32(p, 0, (int)flags); Marshal.WriteIntPtr(p, IntPtr.Size == 8 ? 8 : 4, to.Handle.DangerousGetHandle()); Marshal.WriteInt32(p, IntPtr.Size == 8 ? 16 : 8, newName.Length * 2);
                Marshal.Copy(newName.ToCharArray(), 0, new IntPtr(p.ToInt64() + at), newName.Length);
                Status s; int r = NtSetInformationFile(h, out s, p, (uint)size, kind); GC.KeepAlive(to); return r >= 0;
            } finally { Marshal.FreeHGlobal(p); }
        }
    }
    /// Takes the place of what is there, in one step, even while a program has that open.
    public static bool Move(Dir from, string name, Dir to, string newName, bool replace) {
        return Rename(from, name, to, newName, 65, replace ? 0x43u : 0x42u) || Rename(from, name, to, newName, 10, replace ? 1u : 0u);       // the second where the first is unknown, as on a stick
    }
    public static bool Link(Dir from, string name, Dir to, string newName) { return Rename(from, name, to, newName, 11, 0); }
    /// One file, link or empty folder.
    public static bool Delete(Dir d, string name) {
        using (var h = Open(d, name, DELETE, OPEN, AS_ITSELF)) {
            if (h == null) return false;
            IntPtr p = Marshal.AllocHGlobal(4);
            try { Status s; Marshal.WriteInt32(p, 0x13); if (NtSetInformationFile(h, out s, p, 4, 64) >= 0) return true; Marshal.WriteInt32(p, 1); return NtSetInformationFile(h, out s, p, 1, 13) >= 0; } finally { Marshal.FreeHGlobal(p); }
        }
    }
    /// Gives a new file its date and, if it takes the place of another one, that one's rights and attributes.
    public static void Dress(Dir d, string name, string like, long written) {
        using (var h = Open(d, name, ATTRIBUTES | SET_ATTRIBUTES | (like == null ? 0 : WRITE_DAC | READ_CONTROL), OPEN, AS_FILE | AS_ITSELF)) {
            if (h == null) return;
            var b = new Basic { Written = written };
            if (like != null) using (var o = Open(d, like, ATTRIBUTES | READ_CONTROL, OPEN, AS_FILE | AS_ITSELF)) if (o != null) {
                Basic was; if (GetFileInformationByHandleEx(o, 0, out was, 40)) { b.Attributes = was.Attributes & (A_READONLY | A_HIDDEN | A_SYSTEM | A_ARCHIVE); b.Created = was.Created; }
                int need; GetKernelObjectSecurity(o, 4, null, 0, out need); var rights = new byte[need]; if (need > 0 && GetKernelObjectSecurity(o, 4, rights, need, out need)) SetKernelObjectSecurity(h, 4, rights);
            }
            SetFileInformationByHandle(h, 0, ref b, 40);
        }
    }
    /// The mark that downloads get, so that Windows asks before it runs this.
    public static void Foreign(Dir d, string name) {
        if (name.IndexOfAny(new[] { '\\', '/', ':', '\0' }) >= 0) return;
        var h = Raw(d, name + ":Zone.Identifier", WRITE, 5, AS_FILE | AS_ITSELF); if (h == null) return;
        using (var f = new FileStream(h, FileAccess.Write, 1)) { var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=about:claude-cage\r\n"); f.Write(b, 0, b.Length); }
    }
}
