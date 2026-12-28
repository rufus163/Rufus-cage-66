// Windows shows some things to every account: network settings in the registry, network folders, and services that act for whoever asks.
// This refuses them to Claude's account, and to nobody else. What is in the registry and on the disk stays refused; the rest is
// forgotten when Windows restarts (or that service does), so it is done again before every start and looked after while Claude runs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

class Doors {
    /// Groups that Claude's programs are no longer counted among: who sits at this PC. Many services only answer those
    public static readonly string[] Groups = { "S-1-5-4", "S-1-2-1", "S-1-2-0" };
    readonly SecurityIdentifier sid; string[] open; readonly StringBuilder said = new StringBuilder();
    /// `open`: folders of this PC that Claude may use, besides its own
    public Doors(SecurityIdentifier sid, params string[] open) { this.sid = sid; this.open = open; }
    void Say(string s) { lock (said) said.AppendLine(s); }

    /// Everything, once. Returns what it did
    public string Shut(bool on) {
        said.Clear(); if ((Part & 1) != 0) foreach (string k in Settings.Concat(Numbers || !on ? Identity : new string[0])) { if (Only != null && k != Only || Except.Contains(k)) continue; bool below = k.EndsWith("*"); int n = Key(k.TrimEnd('*', '\\'), on, below, k.EndsWith("**")); Say((on ? "closed " : "opened ") + k + ": " + n); }
        if ((Part & 2) != 0) Helpers(on); if ((Part & 4) != 0) Folders(on); Again(on); return said.ToString();
    }
    /// Other folders than before may be used
    public void Use(params string[] now) { open = now; Folders(false); Folders(true); Devices(false); Devices(true); }
    /// What Windows forgets
    public void Again(bool on) { if ((Part & 8) != 0) Devices(on); if ((Part & 16) != 0) Services(on); }
    /// Only for tests: some of it. 1 registry, 2 helpers, 4 folders, 8 devices, 16 services
    public int Part = 31; public string But, Only; public string[] Except = { };
    /// The loopback in the network of its own. Programs that ask for the list of network cards look up its settings, and there is nothing in them
    public string[] Loop = { };

    /// Also close what tells this PC from others: its name and numbers in the registry, and its disks. `Cards`: and the list of network cards
    public bool Numbers, Cards;
    static readonly string[] Identity = { @"SYSTEM\CurrentControlSet\Control\ComputerName\*", @"SYSTEM\HardwareConfig\*", @"SYSTEM\CurrentControlSet\Control\SystemInformation", @"SOFTWARE\Microsoft\SQMClient\*", @"SOFTWARE\Microsoft\Cryptography", @"SYSTEM\CurrentControlSet\Enum\USBSTOR\*", @"SYSTEM\CurrentControlSet\Enum\USB\*", @"SYSTEM\CurrentControlSet\Enum\BTHENUM\*" };

    // ---------- the registry ----------
    // with * at the end: everything below it too; with **: only that. Not below Tcpip\Parameters: network programming starts there
    public static readonly string[] Settings = {
        @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\**", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\DNSRegisteredAdapters\*", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\PersistentRoutes", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\NsiObjectSecurity",
        @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\**", @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\*", @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\*", @"SYSTEM\CurrentControlSet\Services\Dhcp\*", @"SYSTEM\CurrentControlSet\Services\NlaSvc\*",
        @"SYSTEM\CurrentControlSet\Services\iphlpsvc\*", @"SYSTEM\CurrentControlSet\Services\hns\*", @"SYSTEM\CurrentControlSet\Services\WinNat\*", @"SYSTEM\CurrentControlSet\Services\SharedAccess\*", @"SYSTEM\CurrentControlSet\Services\LanmanServer\*", @"SYSTEM\CurrentControlSet\Services\bam\*", @"SYSTEM\CurrentControlSet\Services\WlanSvc\*",
        @"SYSTEM\CurrentControlSet\Control\Nsi\*", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList\*", @"SOFTWARE\Microsoft\WlanSvc\*", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization\*" };
    int Key(string path, bool on, bool below, bool only = false) {
        if (on && Loop.Any(l => path.EndsWith(l, StringComparison.OrdinalIgnoreCase))) return 0; SafeRegistryHandle k; int rc = RegOpenKeyEx((IntPtr)unchecked((int)0x80000002), path, 4, 0x60119, out k); if (rc != 0) return rc == 2 ? 0 : -rc; int n = 0;
        using (k) {
            int size = 0; RegGetKeySecurity(k, 4, null, ref size); var b = new byte[size]; if (RegGetKeySecurity(k, 4, b, ref size) == 0) { b = Win.Refuse(b, sid, on ? 0xF003F : 0, below, only); if (b != null && RegSetKeySecurity(k, 4, b) == 0) n++; }
            for (int i = 0; below; i++) { var name = new StringBuilder(256); int length = 256; if (RegEnumKeyEx(k, i, name, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0) break; int m = Key(path + "\\" + name, on, true); if (m > 0) n += m; }
        }
        return n;
    }

    // ---------- programs of Windows that start for whoever asks (COM): WMI, downloads, devices at home, and hundreds more ----------
    /// The setting as it was before, to put back just that
    public byte[] Was;
    void Helpers(bool on) {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Ole", true)) foreach (string v in new[] { "MachineLaunchRestriction" }) {
            var was = k.GetValue(v) as byte[]; if (was == null) { Say("no " + v); continue; } if (on && (Was == null || !Win.Same(was, Was, sid))) { Was = Win.Refuse(was, sid, 0) ?? was; }
            var b = Win.Refuse(was, sid, on ? 0x1F : 0); if (!on && b != null && Was != null && Win.Same(b, Was, sid)) b = Was; if (b != null) k.SetValue(v, b, RegistryValueKind.Binary); Say((on ? "closed " : "opened ") + v + (b == null ? ", was so already" : ""));
        }
    }

    // ---------- folders that are open to every account ----------
    static readonly string Root = Path.GetPathRoot(Environment.SystemDirectory), Data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    static readonly HashSet<string> Needed = new HashSet<string>(new[] { "Windows", "Program Files", "Program Files (x86)", "Program Files (Arm)", "ProgramData", "Users", "System Volume Information", "Documents and Settings", "PerfLogs" }, StringComparer.OrdinalIgnoreCase);
    /// What was closed on the disk, now or earlier: to be opened again when all is taken away
    public readonly HashSet<string> Did = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    void Folders(bool on) {
        int n = 0; if (on) { foreach (string d in Mine().Concat(Beside()).Distinct(StringComparer.OrdinalIgnoreCase)) if (Folder(d, true)) { n++; Did.Add(d); } foreach (string r in Roots()) if (Folder(r, true, true)) Did.Add(r); }
        else foreach (string d in Mine().Concat(Beside()).Concat(Roots()).Concat(Did).Distinct(StringComparer.OrdinalIgnoreCase)) if (Folder(d, false)) n++; Say((on ? "closed " : "opened ") + n + " folders");
    }
    /// Whatever is made there later is closed from the start
    IEnumerable<string> Roots() { return new[] { Root }.Concat(open.Where(o => !Home(o)).SelectMany(Above)).Distinct(StringComparer.OrdinalIgnoreCase); }
    static bool Home(string o) { return (o + "\\").StartsWith(Path.Combine(Root, "Users") + "\\", StringComparison.OrdinalIgnoreCase); }
    static IEnumerable<string> Above(string o) { for (string d = Path.GetDirectoryName(o.TrimEnd('\\')); d != null; d = Path.GetDirectoryName(d)) yield return d; }
    /// What lies next to a folder that Claude may use, and next to those above it. (In your own folder all is closed anyway)
    IEnumerable<string> Beside() {
        foreach (string d in open.Where(o => !Home(o)).SelectMany(Above).Concat(new[] { Root }).Distinct(StringComparer.OrdinalIgnoreCase)) { string[] all; try { all = Directory.GetFileSystemEntries(d); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
            foreach (string x in all) if (!Used(x) && !(d == Root && Needed.Contains(Path.GetFileName(x))) && !x.StartsWith(Data, StringComparison.OrdinalIgnoreCase) && !x.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase)) yield return x; }
    }
    /// Those of yours next to Windows' own, what other programs keep for all accounts, and the list of names that some programs write your address into
    IEnumerable<string> Mine() {
        foreach (string d in Directory.GetDirectories(Root)) if (!Needed.Contains(Path.GetFileName(d)) && !Used(d)) yield return d;
        foreach (string d in Directory.GetDirectories(Data)) if (!new[] { "Microsoft", "Package Cache", "Packages", "Git", "ssh" }.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase) && !Used(d)) yield return d;
        yield return Path.Combine(Environment.SystemDirectory, @"drivers\etc"); yield return Path.Combine(Root, @"Users\Public");
    }
    bool Used(string d) { return open.Any(o => (o + "\\").StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)); }
    bool Folder(string d, bool on, bool later = false) {
        try {
            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) return false; using (var h = Win.CreateFile(d, 0x60000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { if (h.IsInvalid) return false; var was = Win.Security(h); var b = was == null ? null : Win.Refuse(was, sid, on ? 0x1F01FF : 0, false, later); return b != null && Win.Security(h, b); }
        } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }

    // ---------- network folders, network cards and other drives, below what files and connections are ----------
    static readonly Regex Closed = new Regex(@"^(Mup|Dfs.*|PktMonDev|lxss|MQAC|HvService|VmSwitch|LLDPCTRL|Srv.*|LanmanRedirector|LanmanDatagramReceiver|WebDavRedirector|MRxDAV|RdpDr|TSClient|P9Rdr|Netb.*|NPF.*|Ndis|Ndisuio|NdisWan.*|NDMP\d+|Tcp6?|Udp6?|RawIp6?|Ip6?|Tdx|\{[0-9A-F-]{36}\}|HarddiskVolume\d+|HarddiskVolumeShadowCopy\d+|Volume.*|CdRom\d+|Floppy\d+|VeraCrypt.*|TrueCrypt.*|ImDisk.*|VBox.*|hgfs|vmhgfs.*|vsock)$", RegexOptions.IgnoreCase);
    // and whatever says that it has to do with networks, network folders or modems, except these two: programs talk to each other on this PC through them
    static readonly HashSet<int> Kinds = new HashSet<int> { 0x05, 0x06, 0x10, 0x12, 0x13, 0x14, 0x17, 0x1B, 0x21, 0x28, 0x2B, 0x2E, 0x35, 0x36, 0x38 };
    static readonly Regex Open = new Regex(@"^(Afd|Nsi|NamedPipe|Null|MountPointManager)$", RegexOptions.IgnoreCase);
    void Devices(bool on) {
        var keep = new HashSet<string>(new[] { Root }.Concat(open).Select(d => Target(Path.GetPathRoot(d).TrimEnd('\\'))), StringComparer.OrdinalIgnoreCase); if (Numbers) keep.Clear(); var well = new List<string>(); var not = new List<string>();
        foreach (string folder in new[] { @"\Device", @"\Device\NPCAP" }.Concat(Numbers ? Enumerable.Range(0, 16).Select(i => @"\Device\Harddisk" + i) : new string[0])) foreach (var o in Win.Objects(folder)) {
            string name = folder + "\\" + o.Key; if (o.Value != "Device" || keep.Contains(name) || Open.IsMatch(o.Key) && !(Cards && o.Key == "Nsi")) continue; bool named = Cards && o.Key == "Nsi" || Closed.IsMatch(o.Key) || folder.Contains("NPCAP") || Numbers && Regex.IsMatch(name, @"\\Harddisk\d+\\DR\d+$");
            using (var h = Win.Object(name, false)) { if (!named && (h == null || !Kinds.Contains(Win.Device(h)))) continue; var was = h == null ? null : Win.Security(h); if (was == null) { not.Add(o.Key); continue; } var b = Win.Refuse(was, sid, on ? 0x1F01FF : 0); if (b != null && !Win.Security(h, b)) not.Add(o.Key); else well.Add(o.Key); }
        }
        Say((on ? "closed" : "opened") + " devices: " + string.Join(" ", well) + (not.Count > 0 ? "; NOT: " + string.Join(" ", not) : ""));
    }
    static string Target(string drive) { var s = new StringBuilder(500); QueryDosDevice(drive, s, 500); return s.ToString(); }

    // ---------- services: the ports that programs talk to them through ----------
    // Claude's programs may talk to these, which start programs, draw windows and letters, play sound and keep secrets. To no other. (Dhcp: programs
    // get no list of network cards without it, not even an empty one, and some then stop. It says nothing about cards in another network)
    static readonly HashSet<string> Basic = new HashSet<string>(("DcomLaunch RpcSs RpcEptMapper LSM Dhcp BrokerInfrastructure SystemEventsBroker PlugPlay Power ProfSvc UserManager Themes FontCache FontCache3.0.0.0 AudioSrv AudioEndpointBuilder SamSs KeyIso VaultSvc EFS Netlogon CryptSvc " +
        "TextInputManagementService TabletInputService StateRepository CoreMessagingRegistrar gpsvc WinDefend DeviceInstall").Split(' '), StringComparer.OrdinalIgnoreCase);
    static readonly string[] Pipes = { "atsvc", "wkssvc", "srvsvc", "spoolss", "eventlog", "trkwks", "tapsrv", "SessEnvPublicRpc", "W32TIME_ALT", "winreg", "ROUTER", "browser", "epmapper", "docker_engine", "docker_engine_linux", "docker_engine_windows", "dockerDesktopEngine", "openssh-ssh-agent", "cowork-vm-service", "cowork-vm-service-cli" };
    int[] last = { };
    /// Whether a service started or ended since the last time
    public bool Changed { get { return !Running().Keys.OrderBy(x => x).SequenceEqual(last); } }
    void Services(bool on) {
        var all = Running(); last = all.Keys.OrderBy(x => x).ToArray(); var ids = new HashSet<int>(all.Where(p => !p.Value.Any(s => s == But || Basic.Contains(s) || Basic.Contains(Regex.Replace(s, "_[0-9a-f]+$", "")))).Select(p => p.Key));
        int n = Ports.Shut(ids, sid, on), pipes = 0; var there = new HashSet<string>(Win.Pipes(), StringComparer.OrdinalIgnoreCase);
        foreach (string p in Pipes) if (there.Contains(p)) using (var h = Win.Object(@"\Device\NamedPipe\" + p, false)) { var was = h == null ? null : Win.Security(h); var b = was == null ? null : Win.Refuse(was, sid, on ? 0x1F01FF : 0); if (b != null && Win.Security(h, b)) pipes++; }
        Say((on ? "closed " : "opened ") + n + " ports of " + ids.Count + " programs of services, " + pipes + " pipes; not these: " + string.Join(" ", all.Where(p => !ids.Contains(p.Key)).SelectMany(p => p.Value)));
    }
    /// Programs that services run in, with the services in each
    static Dictionary<int, List<string>> Running() {
        var made = new Dictionary<int, List<string>>(); IntPtr m = OpenSCManager(null, null, 4); if (m == IntPtr.Zero) return made; int size = 1 << 18, need, n, at = 0; IntPtr p = Marshal.AllocHGlobal(size);
        try { if (!EnumServicesStatusEx(m, 0, 0x3F0, 1, p, size, out need, out n, ref at, null)) { Marshal.FreeHGlobal(p); size += need; p = Marshal.AllocHGlobal(size); at = 0; if (!EnumServicesStatusEx(m, 0, 0x3F0, 1, p, size, out need, out n, ref at, null)) return made; }
            for (int i = 0; i < n; i++) { IntPtr one = IntPtr.Add(p, i * 56); int id = Marshal.ReadInt32(one, 44); if (id == 0) continue; List<string> l; if (!made.TryGetValue(id, out l)) made[id] = l = new List<string>(); l.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(one))); }
        } finally { Marshal.FreeHGlobal(p); CloseServiceHandle(m); } return made;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out SafeRegistryHandle key);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegEnumKeyEx(SafeRegistryHandle key, int index, StringBuilder name, ref int size, IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [DllImport("advapi32.dll")] static extern int RegGetKeySecurity(SafeRegistryHandle key, int what, byte[] sd, ref int size);
    [DllImport("advapi32.dll")] static extern int RegSetKeySecurity(SafeRegistryHandle key, int what, byte[] sd);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string name, StringBuilder target, int n);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManager(string machine, string database, int access);
    [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool EnumServicesStatusEx(IntPtr m, int level, int kind, int state, IntPtr p, int size, out int need, out int n, ref int at, string group);
}

/// Services have ports that programs on this PC talk to them through. Windows has no list of them to change, so this finds them where they are: in the services
static class Ports {
    /// Refuses all ports of these programs to one account, or allows them again. How many it changed
    public static int Shut(HashSet<int> ids, SecurityIdentifier sid, bool on) {
        int changed = 0; Win.Privilege("SeDebugPrivilege"); var kinds = new Dictionary<int, bool>(); var seen = new HashSet<long>(); var open = new Dictionary<int, SafeFileHandle>(); int n = 1 << 23, need; IntPtr all = Marshal.AllocHGlobal(n);
        try {
            while (NtQuerySystemInformation(64, all, n, out need) == unchecked((int)0xC0000004)) { Marshal.FreeHGlobal(all); n = Math.Max(n * 2, need + (1 << 20)); all = Marshal.AllocHGlobal(n); }
            const int One = 40; long count = Marshal.ReadInt64(all); IntPtr at = IntPtr.Add(all, 16);
            for (long i = 0; i < count && (i + 1) * One + 16 <= n; i++, at = IntPtr.Add(at, One)) {
                int id = (int)Marshal.ReadInt64(at, 8); if (!ids.Contains(id)) continue; int kind = (ushort)Marshal.ReadInt16(at, 30); bool port; if ((kinds.TryGetValue(kind, out port) && !port) || !seen.Add(Marshal.ReadInt64(at))) continue;
                SafeFileHandle process; if (!open.TryGetValue(id, out process)) open[id] = process = OpenProcess(0x40, false, id); if (process.IsInvalid) continue;
                SafeFileHandle h; if (!DuplicateHandle(process, (IntPtr)Marshal.ReadInt64(at, 16), Win.GetCurrentProcess(), out h, 0x60000, false, 0)) continue;
                using (h) {
                    if (!kinds.TryGetValue(kind, out port)) kinds[kind] = port = Text(h, 2) == "ALPC Port"; if (!port || string.IsNullOrEmpty(Text(h, 1))) continue;
                    var was = Win.Security(h); var b = was == null ? null : Win.Refuse(was, sid, on ? 0x1F0001 : 0); if (b != null && Win.Security(h, b)) changed++;
                }
            }
            return changed;
        } finally { Marshal.FreeHGlobal(all); foreach (var p in open.Values) p.Dispose(); }
    }
    /// Of something: its name (1) or its kind (2). Its name only if it is a port: asking a pipe for its name can take forever
    static string Text(SafeHandle h, int what) { IntPtr b = Marshal.AllocHGlobal(4096); int n; try { return NtQueryObject(h, what, b, 4096, out n) != 0 || Marshal.ReadIntPtr(b, 8) == IntPtr.Zero ? null : Marshal.PtrToStringUni(Marshal.ReadIntPtr(b, 8), (ushort)Marshal.ReadInt16(b) / 2); } finally { Marshal.FreeHGlobal(b); } }
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr value, int size, out int need);
    [DllImport("ntdll.dll")] static extern int NtQueryObject(SafeHandle h, int what, IntPtr value, int size, out int need);
    [DllImport("kernel32.dll", SetLastError = true)] static extern SafeFileHandle OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DuplicateHandle(SafeHandle from, IntPtr h, IntPtr to, out SafeFileHandle made, int access, bool inherit, int options);
}
