// What tells this PC from any other: its name, the addresses of its network cards, and the numbers that its parts and Windows have.
// Every way that a program can ask for them. Claude Guard runs these behind the wall, to say truly what stays readable.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

static class Self {
    /// The name of a way begins with what it is about: "name", "card" or "number"
    public static IEnumerable<Way> All() {
        Func<string, Func<string>, Way> w = (n, f) => new Way { Name = n, Do = f, Patience = 40 };
        yield return w("name: asked the usual way", () => Environment.MachineName);
        yield return w("name: asked for all its forms", () => string.Join("\n", Enumerable.Range(0, 8).Select(i => { var b = new StringBuilder(300); int n = 300; return i + " " + (GetComputerNameEx(i, b, ref n) ? "" + b : "(refused) " + Marshal.GetLastWin32Error()); })));
        yield return w("name: for the network", () => Dns.GetHostName());
        yield return w("name: variables", () => string.Join("\n", new[] { "COMPUTERNAME", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE", "LOGONSERVER" }.Select(v => v + "=" + Environment.GetEnvironmentVariable(v))));
        yield return w("name: who it runs as", () => { using (var i = WindowsIdentity.GetCurrent()) return i.Name; });
        yield return w("name: registry", () => Read(@"SYSTEM\CurrentControlSet\Control\ComputerName\ComputerName", "ComputerName") + "\n" + Read(@"SYSTEM\CurrentControlSet\Control\ComputerName\ActiveComputerName", "ComputerName") + "\n" + Read(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "Hostname") + "\n" + Read(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "NV Hostname"));
        foreach (string c in new[] { "hostname.exe", "whoami.exe", "systeminfo.exe" }) { string x = c; yield return w("name: command " + Path.GetFileNameWithoutExtension(x), () => Ways.Run(Ways.Sys(x), "", 30)); }
        yield return w("name: Node", () => Ways.Run("cmd.exe", "/c node -e \"const o=require('os');console.log(o.hostname())\"", 20));
        yield return w("card: list of network cards", () => { using (var p = new Room(1 << 17)) { int n = 1 << 17, rc = GetAdaptersAddresses(0, 0x1BE, IntPtr.Zero, p.At, ref n); return rc != 0 ? "(refused) " + rc : "raw:" + Convert.ToBase64String(p.Bytes(n)); } });
        yield return w("card: list of network cards, of all networks", () => { using (var p = new Room(1 << 17)) { int n = 1 << 17, rc = GetAdaptersAddresses(0, 0x3BE, IntPtr.Zero, p.At, ref n); return rc != 0 ? "(refused) " + rc : "raw:" + Convert.ToBase64String(p.Bytes(n)); } });
        yield return w("card: table of cards", () => { IntPtr p; int rc = GetIfTable2(out p); if (rc != 0) return "(refused) " + rc; int n = 8 + Marshal.ReadInt32(p) * 1352; var b = new byte[n]; Marshal.Copy(p, b, 0, n); FreeMibTable(p); return "raw:" + Convert.ToBase64String(b); });
        yield return w("card: command getmac", () => Ways.Run(Ways.Sys("getmac.exe"), "/v", 20));
        yield return w("card: Node", () => Ways.Run("cmd.exe", "/c node -e \"console.log(JSON.stringify(require('os').networkInterfaces()))\"", 20));
        yield return w("number: the PC and its board (firmware)", () => { int n = GetSystemFirmwareTable(0x52534D42, 0, null, 0); if (n <= 0) return "(refused) " + Marshal.GetLastWin32Error(); var b = new byte[n]; GetSystemFirmwareTable(0x52534D42, 0, b, n); return "raw:" + Convert.ToBase64String(b); });
        yield return w("number: disks", () => string.Join("\n", Enumerable.Range(0, 4).Select(i => i + " " + Disk(@"\\.\PhysicalDrive" + i))));
        yield return w("number: disks, through a drive", () => Disk(@"\\.\C:"));
        yield return w("number: the drive's", () => { int id, a, b; return GetVolumeInformation(@"C:\", null, 0, out id, out a, out b, null, 0) ? id.ToString("X8") : "(refused) " + Marshal.GetLastWin32Error(); });
        yield return w("number: Windows' own (MachineGuid)", () => Read(@"SOFTWARE\Microsoft\Cryptography", "MachineGuid"));
        yield return w("number: Windows' product", () => Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductId"));
        yield return w("number: the hardware's, in the registry", () => Read(@"SYSTEM\HardwareConfig", "LastConfig") + "\n" + Read(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "ComputerHardwareId") + "\n" + Read(@"SOFTWARE\Microsoft\SQMClient", "MachineId"));
        yield return w("number: USB devices and disks, in the registry", () => string.Join("\n", new[] { "USBSTOR", "USB", "SCSI", "BTHENUM" }.Select(k => { try { using (var r = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + k)) return k + " " + (r == null ? "not there" : "OPENED " + r.GetSubKeyNames().Length); } catch (Exception) { return k + " (refused)"; } })));
    }
    /// What this PC really has, to compare: kind and value. Never written down or sent anywhere
    public static List<KeyValuePair<string, string>> Own() {
        var all = new List<KeyValuePair<string, string>>(); Action<string, string> add = (k, v) => { v = (v ?? "").Trim(); if (v.Length > 3 && !v.StartsWith("(refused)") && !all.Any(x => x.Value == v)) all.Add(new KeyValuePair<string, string>(k, v)); }; add("name", Environment.MachineName);
        foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()) { var b = n.GetPhysicalAddress().GetAddressBytes(); if (b.Length == 6 && b.Any(x => x != 0)) add("card", BitConverter.ToString(b)); }
        for (int i = 0; i < 4; i++) { string d = Disk(@"\\.\PhysicalDrive" + i); if (d.StartsWith("serial ")) add("disk", d.Substring(7)); } add("Windows", Read(@"SOFTWARE\Microsoft\Cryptography", "MachineGuid")); int id, x1, x2; if (GetVolumeInformation(@"C:\", null, 0, out id, out x1, out x2, null, 0)) add("drive", id.ToString("X8"));
        int size = GetSystemFirmwareTable(0x52534D42, 0, null, 0); if (size > 8) { var b = new byte[size]; GetSystemFirmwareTable(0x52534D42, 0, b, size); for (int at = 8; at + 4 < size; ) { if (b[at] == 1 && b[at + 1] >= 24) add("PC", new Guid(b.Skip(at + 8).Take(16).ToArray()).ToString()); int end = at + b[at + 1]; while (end + 1 < size && (b[end] != 0 || b[end + 1] != 0)) end++; if (b[at] == 127) break; at = end + 2; } } return all;
    }
    /// Which of these an answer has in it, as text or as bytes
    public static List<string> Told(string got, List<KeyValuePair<string, string>> own) {
        var hit = new List<string>(); var raw = System.Text.RegularExpressions.Regex.Matches(got, "raw:([A-Za-z0-9+/=]+)").Cast<System.Text.RegularExpressions.Match>().Select(m => { try { return Convert.FromBase64String(m.Groups[1].Value); } catch (FormatException) { return new byte[0]; } }).ToList(); string low = got.ToLowerInvariant();
        foreach (var o in own) { string v = o.Value.ToLowerInvariant(); var bytes = new List<byte[]> { Encoding.ASCII.GetBytes(o.Value), Encoding.Unicode.GetBytes(o.Value) }; if (o.Key == "card") bytes = new List<byte[]> { o.Value.Split('-').Select(x => Convert.ToByte(x, 16)).ToArray() }; if (o.Key == "PC") bytes = new List<byte[]> { new Guid(o.Value).ToByteArray() };
            if (low.Contains(v) || o.Key == "card" && (low.Contains(v.Replace('-', ':')) || low.Contains(v.Replace("-", ""))) || raw.Any(r => bytes.Any(b => In(r, b)))) if (!hit.Contains(o.Key)) hit.Add(o.Key); }
        return hit;
    }
    /// Searches all of the registry and the text files outside of your own folder for these: kind and value. Says where they are, for closing that too
    public static string Search(List<KeyValuePair<string, string>> own, int seconds) {
        var clock = Stopwatch.StartNew(); var found = new SortedDictionary<string, int>(); int keys = 0, files = 0; var what = own.Select(o => new { o.Key, Text = o.Value, Wide = string.Join("\0", o.Value.ToCharArray()) }).ToList();
        Action<string, string> hit = (where, text) => { foreach (var o in what) if (text.IndexOf(o.Text, StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf(o.Wide, StringComparison.OrdinalIgnoreCase) >= 0) lock (found) { string k = o.Key + "  " + where; int n; found.TryGetValue(k, out n); found[k] = n + 1; } };
        var todo = new System.Collections.Concurrent.ConcurrentStack<string>(new[] { @"HKLM\SOFTWARE", @"HKLM\SYSTEM\CurrentControlSet", @"HKLM\HARDWARE", @"HKLM\SYSTEM\HardwareConfig", @"HKLM\SYSTEM\Setup", "HKU" }); int busy = 0; var latin = Encoding.GetEncoding(28591);
        var read = Enumerable.Range(0, 4).Select(i => new System.Threading.Thread(() => { for (string at; clock.Elapsed.TotalSeconds < seconds; ) { if (!todo.TryPop(out at)) { if (System.Threading.Thread.VolatileRead(ref busy) == 0) return; System.Threading.Thread.Sleep(5); continue; } System.Threading.Interlocked.Increment(ref busy); try { var root = at.StartsWith("HKU") ? Registry.Users : Registry.LocalMachine; string sub = at.IndexOf('\\') < 0 ? "" : at.Substring(at.IndexOf('\\') + 1); using (var k = sub == "" ? root : root.OpenSubKey(sub)) if (k != null) { System.Threading.Interlocked.Increment(ref keys);
            foreach (string v in k.GetValueNames()) { try { object o = k.GetValue(v, null, RegistryValueOptions.DoNotExpandEnvironmentNames); var b = o as byte[]; var m = o as string[]; hit(at + " : " + v, b != null ? latin.GetString(b) : m != null ? string.Join("\n", m) : "" + o); } catch (Exception) { } } foreach (string s in k.GetSubKeyNames()) todo.Push(at + "\\" + s); } } catch (Exception) { } finally { System.Threading.Interlocked.Decrement(ref busy); } } })).ToList(); read.ForEach(t => t.Start()); read.ForEach(t => t.Join()); string first = keys + " keys in " + clock.Elapsed.TotalSeconds.ToString("0") + " s"; clock.Restart();
        var find = new Finder(own); string home = Environment.GetEnvironmentVariable("CG_HOME") ?? "?"; var folders = new System.Collections.Concurrent.ConcurrentStack<string>(new[] { @"C:\Windows", @"C:\ProgramData", @"C:\Users", @"C:\Program Files", @"C:\Program Files (x86)" }); var names = new System.Text.RegularExpressions.Regex(@"\.(log|txt|xml|json|ini|cfg|conf|config|etl|evtx|dat|csv|html?|tmp|inf|dmp|db|sqlite|reg|log\d|bak|old|state)$|[\\/][^.\\/]+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        read = Enumerable.Range(0, 6).Select(i => new System.Threading.Thread(() => { for (string at; clock.Elapsed.TotalSeconds < seconds; ) { if (!folders.TryPop(out at)) { if (System.Threading.Thread.VolatileRead(ref busy) == 0) return; System.Threading.Thread.Sleep(5); continue; } System.Threading.Interlocked.Increment(ref busy); try { foreach (string s in Directory.GetDirectories(at)) if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0 && !s.StartsWith(home, StringComparison.OrdinalIgnoreCase) && !System.Text.RegularExpressions.Regex.IsMatch(s, @"WinSxS|\\servicing|\\Installer$|assembly|Fonts$|SoftwareDistribution\\Download|Android|dotnet\\", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) folders.Push(s);
            foreach (string x in Directory.GetFiles(at)) if (names.IsMatch(x)) try { using (var r = new FileStream(x, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { if (r.Length > 24 << 20) continue; var b = new byte[r.Length]; int n = 0, m; while (n < b.Length && (m = r.Read(b, n, b.Length - n)) > 0) n += m; System.Threading.Interlocked.Increment(ref files); foreach (string k in find.In(b, n)) lock (found) found[k + "  " + x] = 1; } } catch (Exception) { } } catch (Exception) { } finally { System.Threading.Interlocked.Decrement(ref busy); } } })).ToList(); read.ForEach(t => t.Start()); read.ForEach(t => t.Join());
        return first + ", " + files + " files in " + clock.Elapsed.TotalSeconds.ToString("0") + " s" + (clock.Elapsed.TotalSeconds < seconds ? ", all there are" : ", NOT FINISHED") + "\n" + string.Join("\n", found.Keys);
    }
    static bool In(byte[] all, byte[] what) { for (int i = 0; i + what.Length <= all.Length; i++) { int j = 0; while (j < what.Length && all[i + j] == what[j]) j++; if (j == what.Length) return true; } return false; }
    static string Read(string key, string value) { try { using (var k = Registry.LocalMachine.OpenSubKey(key)) return k == null ? "not there" : "" + k.GetValue(value); } catch (Exception e) { return "(refused) " + e.GetType().Name; } }
    /// The serial number that a disk says it has
    public static string Disk(string name) {
        using (var h = Win.CreateFile(name, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
            if (h.IsInvalid) return "(refused) " + Marshal.GetLastWin32Error(); var b = new byte[4096]; int n; if (!DeviceIoControl(h, 0x2D1400, new byte[12], 12, b, b.Length, out n, IntPtr.Zero)) return "(refused) " + Marshal.GetLastWin32Error();
            int at = BitConverter.ToInt32(b, 24); if (at <= 0 || at >= n) return "has none"; int end = Array.IndexOf(b, (byte)0, at); return "serial " + Encoding.ASCII.GetString(b, at, end - at).Trim();
        }
    }
    sealed class Room : IDisposable { public IntPtr At; public Room(int n) { At = Marshal.AllocHGlobal(n); } public byte[] Bytes(int n) { var b = new byte[n]; Marshal.Copy(At, b, 0, n); return b; } public void Dispose() { Marshal.FreeHGlobal(At); } }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetComputerNameEx(int kind, StringBuilder b, ref int n);
    [DllImport("kernel32.dll", SetLastError = true)] static extern int GetSystemFirmwareTable(int provider, int id, byte[] b, int n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeInformation(string root, StringBuilder name, int n, out int id, out int longest, out int flags, StringBuilder system, int m);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeHandle h, int code, byte[] a, int n, byte[] b, int m, out int got, IntPtr o);
    [DllImport("iphlpapi.dll")] static extern int GetAdaptersAddresses(int family, int flags, IntPtr r, IntPtr p, ref int size);
    [DllImport("iphlpapi.dll")] static extern int GetIfTable2(out IntPtr p);
    [DllImport("iphlpapi.dll")] static extern void FreeMibTable(IntPtr p);
}

/// Looks for many words at once in the bytes of a file, written in either of the two usual ways, large or small letters
class Finder {
    readonly List<KeyValuePair<string, byte[]>>[] begins = new List<KeyValuePair<string, byte[]>>[65536]; static readonly byte[] small = Enumerable.Range(0, 256).Select(i => (byte)(i >= 'A' && i <= 'Z' ? i + 32 : i)).ToArray();
    public Finder(IEnumerable<KeyValuePair<string, string>> words) { foreach (var w in words) foreach (var e in new[] { Encoding.ASCII, Encoding.Unicode }) { var b = e.GetBytes(w.Value).Select(x => small[x]).ToArray(); if (b.Length < 6) continue; int k = b[0] | b[1] << 8; (begins[k] ?? (begins[k] = new List<KeyValuePair<string, byte[]>>())).Add(new KeyValuePair<string, byte[]>(w.Key, b)); } }
    public HashSet<string> In(byte[] b, int n) {
        var found = new HashSet<string>(); for (int i = 0, last = n - 1; i < last; i++) { var all = begins[small[b[i]] | small[b[i + 1]] << 8]; if (all == null) continue; foreach (var w in all) { var x = w.Value; if (i + x.Length > n) continue; int j = 2; while (j < x.Length && small[b[i + j]] == x[j]) j++; if (j == x.Length) found.Add(w.Key); } } return found;
    }
}
