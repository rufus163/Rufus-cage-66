// Photos say where they were taken. In the cage they do not: the place is taken out of what goes in there, in
// the camera's own notes (EXIF) and in the ones editing programs add (XMP). The picture itself is not touched.
using System;
using System.IO;
using System.Linq;
using System.Text;

static class Photos {
    public static bool Named(string file) { return kinds.Contains(Path.GetExtension(file.Substring(file.LastIndexOf('/') + 1)).ToLowerInvariant()); }
    public static bool Looks(byte[] b, int n) { Func<int, string, bool> at = (i, s) => { for (int k = 0; k < s.Length; k++) if (b[i + k] != s[k]) return false; return true; }; return n > 12 && (at(0, "\u00ff\u00d8\u00ff") || at(4, "ftyp") || at(0, "\u0089PNG") || at(0, "II*\0") || at(0, "MM\0*") || at(8, "WEBP")); }
    static readonly string[] kinds = { ".jpg", ".jpeg", ".jpe", ".png", ".heic", ".heif", ".hif", ".avif", ".webp", ".tif", ".tiff", ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".raf", ".jxl" };
    /// Where to copy a file from: itself, or for a photo with a place in it a cleaned copy, which `done` deletes.
    public static string Clean(string file, out Action done) {
        done = () => { }; if (!kinds.Contains(Path.GetExtension(file).ToLowerInvariant()) || new FileInfo(file).Length > 500 << 20) return file;
        byte[] b = File.ReadAllBytes(file); if (!Clean(b)) return file;
        string dir = Path.Combine(Path.GetTempPath(), "cage-" + Guid.NewGuid().ToString("N")), to = Path.Combine(dir, Path.GetFileName(file)); Directory.CreateDirectory(dir);
        done = () => Directory.Delete(dir, true); File.WriteAllBytes(to, b); File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(file)); return to;
    }
    public static bool Clean(byte[] b) {
        bool found = false;
        for (int i = 0; i + 8 < b.Length; i++) {
            if (b[i] == 'I' && b[i + 1] == 'I' && b[i + 2] == 42 && b[i + 3] == 0) found |= Notes(b, i, true); else if (b[i] == 'M' && b[i + 1] == 'M' && b[i + 2] == 0 && b[i + 3] == 42) found |= Notes(b, i, false);
            else if (b[i] == ':' && b[i + 1] == 'G' && b[i + 2] == 'P' && b[i + 3] == 'S') found |= Words(b, i + 1);
        }
        if (found && b[0] == 0x89 && b[1] == 'P') Sums(b); return found;
    }
    /// EXIF: a list of numbered notes. Number 0x8825 leads to another list, with the place.
    static bool Notes(byte[] b, int start, bool little) {
        Func<long, int, uint> num = (at, n) => { uint v = 0; for (int k = 0; k < n; k++) v |= (uint)b[at + k] << 8 * (little ? k : n - 1 - k); return v; };
        long list = start + num(start + 4, 4); if (list + 2 > b.Length) return false; long count = num(list, 2), end = list + 2 + count * 12; if (count < 1 || count > 400 || end + 4 > b.Length) return false;
        for (long k = 1; k < count; k++) if (num(list + 2 + k * 12, 2) < num(list - 10 + k * 12, 2)) return false;       // they are in order, or this only looks like such a list
        for (long e = list + 2; e < end; e += 12) {
            if (num(e, 2) != 0x8825) continue;
            long place = start + num(e + 8, 4), n = place + 2 <= b.Length ? num(place, 2) : 0;
            if (n <= 64 && place + 2 + n * 12 + 4 <= b.Length) {
                for (long x = place + 2; x < place + 2 + n * 12; x += 12) {
                    long type = num(x + 2, 2), size = num(x + 4, 4) * (type == 5 || type == 10 || type == 12 ? 8 : type == 4 || type == 9 || type == 11 ? 4 : type == 3 || type == 8 ? 2 : 1), at = start + num(x + 8, 4);
                    if (size > 4 && size < 65536 && at + size <= b.Length) Array.Clear(b, (int)at, (int)size);
                }
                Array.Clear(b, (int)place, (int)(2 + n * 12));
            }
            Buffer.BlockCopy(b, (int)e + 12, b, (int)e, (int)(end + 4 - e - 12)); Array.Clear(b, (int)end - 8, 12);
            b[list + (little ? 0 : 1)] = (byte)(count - 1); b[list + (little ? 1 : 0)] = (byte)(count - 1 >> 8); return true;
        }
        return false;
    }
    /// XMP: text, as GPSLatitude="40,26.4N" or as <exif:GPSLatitude>40,26.4N</...>
    static bool Words(byte[] b, int i) {
        int n = i; while (n < b.Length && (b[n] >= 'A' && b[n] <= 'Z' || b[n] >= 'a' && b[n] <= 'z')) n++;
        if (n + 1 >= b.Length) return false; int end = b[n] == '=' ? b[n + 1] : b[n] == '>' ? '<' : 0, at = b[n] == '=' ? n + 2 : n + 1; if (end != '"' && end != '\'' && end != '<') return false;
        bool any = false; for (; at < b.Length && b[at] != end && at - n < 200; at++) if (b[at] != ' ') { b[at] = (byte)' '; any = true; } return any;
    }
    /// PNG: each part ends with a checksum.
    static void Sums(byte[] b) {
        for (long i = 8; i + 12 <= b.Length; ) {
            long size = (long)b[i] << 24 | (long)b[i + 1] << 16 | (long)b[i + 2] << 8 | b[i + 3]; if (i + 12 + size > b.Length) return; string kind = Encoding.ASCII.GetString(b, (int)i + 4, 4);
            if (kind != "IDAT") { uint c = 0xffffffff; for (long k = i + 4; k < i + 8 + size; k++) { c ^= b[k]; for (int bit = 0; bit < 8; bit++) c = c >> 1 ^ ((c & 1) != 0 ? 0xEDB88320 : 0); } c = ~c; for (int k = 0; k < 4; k++) b[i + 8 + size + k] = (byte)(c >> 24 - 8 * k); }
            i += 12 + size;
        }
    }
}
