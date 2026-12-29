// Links as they stand on the disk: a folder that leads to another one ("junction"), and a symbolic link. To make one again somewhere else, with the same target or a changed one.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class Reparse {
    const uint Junction = 0xA0000003, Symbolic = 0xA000000C;
    static byte[] Read(string p) { using (var h = Win.CreateFile(@"\\?\" + p, 0x80, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { if (h.IsInvalid) return null; var b = new byte[16384]; int n; if (!DeviceIoControl(h, 0x900A8, null, 0, b, b.Length, out n, IntPtr.Zero)) return null; Array.Resize(ref b, n); return b; } }
    static bool Known(byte[] b) { uint tag = b == null || b.Length < 20 ? 0 : BitConverter.ToUInt32(b, 0); return tag == Junction || tag == Symbolic; }
    /// Whether it is such a link. Windows marks other things in the same way, such as a file that a cloud keeps
    public static bool Leads(string p) { return Known(Read(p)); }
    /// Makes the link at `from` again at `to`. `change` gets its target, unless that is said from where the link is
    public static void Again(string from, string to, bool folder, Func<string, string> change) {
        var b = Read(from); if (!Known(b)) throw new IOException("it is no link"); b = Changed(b, change); string at = @"\\?\" + to; if (folder) Directory.CreateDirectory(at); else File.Create(at).Dispose();
        try { using (var h = Win.CreateFile(at, 0x40000000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { int n; Win.Check(!h.IsInvalid && DeviceIoControl(h, 0x900A4, b, b.Length, null, 0, out n, IntPtr.Zero), "a link"); } } catch { if (folder) Directory.Delete(at); else File.Delete(at); throw; }
    }
    /// What stands on the disk: the kind, the length of the rest, where the two names are (the real one and the one to be shown), and for symbolic links whether it is said from where the link is
    public static byte[] Changed(byte[] b, Func<string, string> change) {
        bool soft = BitConverter.ToUInt32(b, 0) == Symbolic; int names = soft ? 20 : 16; Func<int, string> name = i => Encoding.Unicode.GetString(b, names + BitConverter.ToUInt16(b, i), BitConverter.ToUInt16(b, i + 2)); string real = name(8), shown = name(12);
        if (!soft || (BitConverter.ToInt32(b, 16) & 1) == 0) { real = real.StartsWith(@"\??\") ? @"\??\" + change(real.Substring(4)) : change(real); shown = change(shown); }
        byte[] r = Encoding.Unicode.GetBytes(real), s = Encoding.Unicode.GetBytes(shown); using (var m = new MemoryStream()) using (var w = new BinaryWriter(m)) {
            w.Write(BitConverter.ToUInt32(b, 0)); w.Write((ushort)(names - 8 + r.Length + 2 + s.Length + 2)); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)r.Length); w.Write((ushort)(r.Length + 2)); w.Write((ushort)s.Length); if (soft) w.Write(BitConverter.ToInt32(b, 16)); w.Write(r); w.Write((ushort)0); w.Write(s); w.Write((ushort)0); w.Flush(); return m.ToArray();
        }
    }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, int what, byte[] a, int n, byte[] b, int size, out int got, IntPtr later);
}
