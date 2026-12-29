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
    public const string Here = "S-1-5-4"; public static readonly string[] Groups = { Here, "S-1-2-1", "S-1-2-0" };
    readonly SecurityIdentifier sid; readonly StringBuilder said = new StringBuilder(); public Doors(SecurityIdentifier sid) { this.sid = sid; }
    void Say(string s) { lock (said) said.AppendLine(s); }

    /// Everything, once. Returns what it did
    public string Shut(bool on) {
        said.Clear(); if ((Part & 1) != 0) foreach (string k in Settings) { if (Only != null && k != Only || Except.Contains(k)) continue; bool shut = on && !(Localhost && k == Names), below = k.EndsWith("*"); int n = Key(k.TrimEnd('*', '\\'), shut, below, k.EndsWith("**")); Say((shut ? "closed " : "opened ") + k + ": " + n); }
        if ((Part & 2) != 0) Helpers(on); Again(on); return said.ToString();
    }
    /// Programs that ask for the name "localhost" need this one. It has the address of your router in it, or of your name servers, so it is closed unless you say otherwise
    const string Names = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters"; public bool Localhost;
    /// What Windows forgets
    public void Again(bool on) { if ((Part & 8) != 0) Devices(on); if ((Part & 16) != 0) Services(on); }
    /// Only for tests: some of it. 1 registry, 2 helpers, 8 devices, 16 services
    public int Part = 31; public string But, Only; public string[] Except = { };
    /// The loopback in the network of its own. Programs that ask for the list of network cards look up its settings, and there is nothing in them
    public string[] Loop = { };

    // ---------- the registry ----------
    // with * at the end: everything below it too; with **: only that. Not below Tcpip\Parameters: network programming starts there
    public static readonly string[] Settings = {
        @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\**", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\DNSRegisteredAdapters\*", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\PersistentRoutes", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\NsiObjectSecurity",
        @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\**", @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\*", @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\*", @"SYSTEM\CurrentControlSet\Services\Dhcp\*", @"SYSTEM\CurrentControlSet\Services\NlaSvc\*",
        @"SYSTEM\CurrentControlSet\Services\iphlpsvc\*", @"SYSTEM\CurrentControlSet\Services\hns\*", @"SYSTEM\CurrentControlSet\Services\WinNat\*", @"SYSTEM\CurrentControlSet\Services\SharedAccess\*", @"SYSTEM\CurrentControlSet\Services\LanmanServer\*", @"SYSTEM\CurrentControlSet\Services\bam\*", @"SYSTEM\CurrentControlSet\Services\WlanSvc\*",
        @"SYSTEM\CurrentControlSet\Control\Nsi\*", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList\*", @"SOFTWARE\Microsoft\WlanSvc\*", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Virtualization\*",
        // the parts of Windows that open network folders: its own windows ask them past the name that is closed below (see Nowhere). The list of them (Control\NetworkProvider) stays open:
        // a library of Windows (mpr.dll) reads it while it is loaded, and without it that fails, and with it whatever needs it, such as the Claude app's own native part
        @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\NetworkProvider", @"SYSTEM\CurrentControlSet\Services\WebClient\NetworkProvider",
        // and what tells this PC from any other: its name, and the numbers of Windows, of the PC itself and of what is plugged in
        @"SYSTEM\CurrentControlSet\Control\ComputerName\*", @"SYSTEM\HardwareConfig\*", @"SYSTEM\CurrentControlSet\Control\SystemInformation", @"SOFTWARE\Microsoft\SQMClient\*", @"HARDWARE\DEVICEMAP\Scsi\*", @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate", @"SOFTWARE\Microsoft\Cryptography", @"SYSTEM\CurrentControlSet\Enum\USBSTOR\*", @"SYSTEM\CurrentControlSet\Enum\USB\*", @"SYSTEM\CurrentControlSet\Enum\BTHENUM\*" };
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
    /// What is refused: 1 and 2 to start such a program, 8 to reach one that runs already, 4 and 16 the same from other PCs
    public int Mask = 0x1F;
    void Helpers(bool on) {
        using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Ole", true)) foreach (string v in new[] { "MachineLaunchRestriction" }) {
            var was = k.GetValue(v) as byte[]; if (was == null) { Say("no " + v); continue; } if (on && (Was == null || !Win.Same(was, Was, sid))) { Was = Win.Refuse(was, sid, 0) ?? was; }
            var b = Win.Refuse(was, sid, on ? Mask : 0); if (!on && b != null && Was != null && Win.Same(b, Was, sid)) b = Was; if (b != null) k.SetValue(v, b, RegistryValueKind.Binary); Say((on ? "closed " : "opened ") + v + (b == null ? ", was so already" : ""));
        }
    }

    // ---------- folders that are open to every account ----------
    /// What other programs keep for all accounts, among it VPN apps, and the list of names that some programs write your address into. Not where programs are started from
    public static IEnumerable<string> Programs() {
        string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), paths = (Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? "") + ";"; yield return Path.Combine(Environment.SystemDirectory, @"drivers\etc"); string[] all; try { all = Directory.GetDirectories(data); } catch (UnauthorizedAccessException) { yield break; }
        foreach (string d in all) if (!new[] { "Microsoft", "Package Cache", "Packages", "Git", "ssh", "chocolatey", "scoop", "Claude Guard" }.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase) && paths.IndexOf(d + "\\", StringComparison.OrdinalIgnoreCase) < 0 && (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) yield return d;
    }
    /// Opens one that version 1.0 closed, with a line that is only in that folder itself
    public static void Reopen(string d, SecurityIdentifier sid) { using (var h = Win.CreateFile(d, 0x60000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) { var was = h.IsInvalid ? null : Win.Security(h); var b = was == null ? null : Win.Refuse(was, sid, 0); if (b != null) Win.Security(h, b); } }

    // ---------- network folders, by their names ----------
    /// What \\server\folder leads to for Claude's programs, if there is nothing better: a name that does not exist
    const string Dead = @"\Device\ClaudeGuardClosed";
    /// Devices that are closed to Claude, and that Windows also closes to it with any name behind theirs
    readonly List<string> shut = new List<string>();
    /// Windows itself opens \\server\folder, for any program and past the VPN. Closing the device behind it is not enough, as every program may pass through what is closed to it.
    /// But each sign-in can have names of its own for drives, and those come first. In that of Claude's account the name for all network folders ("UNC") leads nowhere.
    /// It lasts as long as that sign-in, and only Windows itself can change it
    /// The best place for it to lead to is a device that says "no": told that a network folder is not there, some parts of Windows ask for it once more in an older way
    public string Nowhere(SafeHandle token) {
        Win.Privilege("SeCreatePermanentPrivilege", "SeImpersonatePrivilege"); var about = new byte[56]; int n; Win.Check(GetTokenInformation(token, 10, about, 56, out n), "its sign-in");
        string was = Named(token), to_ = null; Func<string, bool> says = d => { using (WindowsIdentity.Impersonate(token.DangerousGetHandle())) return Win.Tried(d + @"\server\folder") == unchecked((int)0xC0000022); };
        if (was.StartsWith(@"\Device\") && was != @"\Device\Mup" && (was == Dead || says(was))) return was; to_ = shut.OrderBy(d => d != @"\Device\Ndis").ThenBy(d => d != @"\Device\Tdx").FirstOrDefault(says) ?? Dead; string at = @"\Sessions\0\DosDevices\" + BitConverter.ToInt32(about, 12).ToString("x8") + "-" + BitConverter.ToInt32(about, 8).ToString("x8") + @"\UNC";
        var sd = new RawSecurityDescriptor("O:SYG:SYD:(A;;0xF0001;;;SY)(A;;0x20001;;;WD)"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length);
        try { using (var name = new NtName(at)) using (var to = new NtName(to_)) { Marshal.WriteInt32(name.At, 24, 0x50); Marshal.WriteIntPtr(name.At, 32, p); SafeFileHandle h; Win.Nt(NtCreateSymbolicLinkObject(out h, 0xF0001, name.At, Marshal.ReadIntPtr(to.At, 16)), "closing network folders"); h.Dispose(); } } finally { Marshal.FreeHGlobal(p); }
        if (Named(token) != to_) throw new InvalidOperationException("Network folders could not be closed to Claude."); return to_;
    }
    /// What the name for network folders leads to, for programs of this sign-in
    static string Named(SafeHandle token) { using (WindowsIdentity.Impersonate(token.DangerousGetHandle())) return Target("UNC"); }
    [DllImport("ntdll.dll")] static extern int NtCreateSymbolicLinkObject(out SafeFileHandle h, int access, IntPtr attributes, IntPtr to);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(SafeHandle token, int what, byte[] value, int size, out int need);

    // ---------- network folders, network cards and other drives, below what files and connections are ----------
    static readonly Regex Closed = new Regex(@"^(Mup|Dfs.*|PktMonDev|lxss|MQAC|HvService|VmSwitch|LLDPCTRL|Srv.*|LanmanRedirector|LanmanDatagramReceiver|WebDavRedirector|MRxDAV|RdpDr|TSClient|P9Rdr|Netb.*|NPF.*|Ndis|Ndisuio|NdisWan.*|NDMP\d+|Tcp6?|Udp6?|RawIp6?|Ip6?|Tdx|\{[0-9A-F-]{36}\}|HarddiskVolume\d+|HarddiskVolumeShadowCopy\d+|Volume.*|CdRom\d+|Floppy\d+|VeraCrypt.*|TrueCrypt.*|ImDisk.*|VBox.*|hgfs|vmhgfs.*|vsock)$", RegexOptions.IgnoreCase);
    // and whatever says that it has to do with networks, network folders or modems, except these two: programs talk to each other on this PC through them
    static readonly HashSet<int> Kinds = new HashSet<int> { 0x05, 0x06, 0x10, 0x12, 0x13, 0x14, 0x17, 0x1B, 0x21, 0x28, 0x2B, 0x2E, 0x35, 0x36, 0x38 };
    static readonly Regex Open = new Regex(@"^(Afd|Nsi|NamedPipe|Null|MountPointManager)$", RegexOptions.IgnoreCase);
    void Devices(bool on) {
        // drives too: not the drive itself, which tells its serial number, but one may pass through it to its files. Those with a letter: the others are Windows' own
        var drives = new HashSet<string>(Enumerable.Range('A', 26).Select(c => Target((char)c + ":")), StringComparer.OrdinalIgnoreCase); var well = new List<string>(); var not = new List<string>(); var passes = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var bare = new List<string>(); letters = Letters(); more = false; shut.Clear();
        foreach (string folder in new[] { @"\Device", @"\Device\NPCAP" }.Concat(Enumerable.Range(0, 16).Select(i => @"\Device\Harddisk" + i))) foreach (var o in Win.Objects(folder)) {
            string name = folder + "\\" + o.Key; if (o.Value != "Device" || Open.IsMatch(o.Key)) continue; bool named = Closed.IsMatch(o.Key) || folder.Contains("NPCAP") || Regex.IsMatch(name, @"\\Harddisk\d+\\DR\d+$");
            using (var h = Win.Object(name, false)) { if (!named && (h == null || !Kinds.Contains(Win.Device(h)))) continue; var was = h == null ? null : Win.Security(h); if (was == null) { not.Add(o.Key); continue; } bool drive = drives.Contains(name); int traits = Win.Traits(h); bool whole = drive && ((traits & 0x100) != 0 || Whole.Contains(name)); var b = Win.Refuse(was, sid, !on || whole ? 0 : drive ? 0x1F01FF & ~Pass : 0x1F01FF);
                // some drives let only those pass who sit at this PC, which Claude's programs do not count as: virtual and removable ones
                if (drive || !on) { var c = Win.Allow(b ?? was, sid, on && !whole ? Pass : 0); if (c != null) b = c; }
                bool done = b == null || Win.Security(h, b); if (!done) not.Add(o.Key); else well.Add(o.Key); if (done && on && !drive && (traits & 0x100) != 0) shut.Add(name);
                // such a drive can be read as a whole by whoever its own permissions let, past the permissions of each file
                if (whole && on && (Opening.Can(was, sid) & 1) == 1) bare.AddRange(Enumerable.Range('A', 26).Where(l => string.Equals(Target((char)l + ":"), name, StringComparison.OrdinalIgnoreCase)).Select(l => (char)l + ":"));
                if (drive && on) { var now = Win.Security(h); passes.Add(string.Join("", Enumerable.Range('A', 26).Where(l => string.Equals(Target((char)l + ":"), name, StringComparison.OrdinalIgnoreCase)).Select(l => (char)l + ":")) + " " + o.Key + " " + traits.ToString("x") + (whole ? " (its own permissions count for every file on it, so it is left as it is)" : "") + (done ? "" : " NOT SET") + " was " + new RawSecurityDescriptor(was, 0).GetSddlForm(AccessControlSections.Access) + " is " + (now == null ? "?" : new RawSecurityDescriptor(now, 0).GetSddlForm(AccessControlSections.Access))); seen.Add(name); } }
        }
        lock (Bare) { if (on && bare.Count > 0 && !bare.SequenceEqual(Bare)) Say("Windows lets every program read as a whole: " + string.Join(" ", bare)); Bare.Clear(); Bare.AddRange(bare); }
        Say((on ? "closed" : "opened") + " devices: " + string.Join(" ", well) + (not.Count > 0 ? "; NOT: " + string.Join(" ", not) : "") );
        // each drive in a line of its own, for whoever has to find out why Claude cannot open one
        foreach (string p in passes) Say("drive to pass through: " + p); foreach (int l in Enumerable.Range('A', 26)) { string to = Target((char)l + ":"); if (on && !string.IsNullOrEmpty(to) && !seen.Contains(to)) Say("drive " + (char)l + ": leads to " + to + ", which is none of the devices here"); }
    }

    const int Pass = 0x20;
    /// Drives where Windows applies the drive's own permissions to every file on it, such as virtual disks: closing the drive itself to Claude closes all its files.
    /// The device says so (see Traits in Win.cs). If one does not, and Claude still cannot open the drive, it is found by trying, and left as it is too
    static readonly HashSet<string> Whole = new HashSet<string>(StringComparer.OrdinalIgnoreCase); static bool more;
    /// Those of them that Windows lets Claude's account read as a whole: "E:"
    static readonly List<string> Bare = new List<string>(); public static List<string> Read() { lock (Bare) return Bare.ToList(); }
    public static bool Leave(string letter) { string to = Target(letter); if (string.IsNullOrEmpty(to)) return false; lock (Whole) { if (!Whole.Add(to)) return false; more = true; return true; } }
    /// Which drives there are, and where each leads
    static string Letters() { return string.Join("|", Enumerable.Range('A', 26).Select(c => Target((char)c + ":"))); }
    string letters = "";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string name, StringBuilder target, int n);
    static string Target(string drive) { var s = new StringBuilder(500); return QueryDosDevice(drive, s, 500) == 0 ? "" : s.ToString(); }

    // ---------- services: the ports that programs talk to them through ----------
    // Claude's programs may talk to these, which start programs, draw windows and letters, play sound and keep secrets. To no other. (Dhcp: programs
    // get no list of network cards without it, not even an empty one, and some then stop. It says nothing about cards in another network)
    static readonly HashSet<string> Basic = new HashSet<string>(("DcomLaunch RpcSs RpcEptMapper LSM Dhcp BrokerInfrastructure SystemEventsBroker PlugPlay Power ProfSvc UserManager Themes FontCache FontCache3.0.0.0 AudioSrv AudioEndpointBuilder SamSs KeyIso VaultSvc EFS Netlogon CryptSvc " +
        "TextInputManagementService TabletInputService StateRepository CoreMessagingRegistrar gpsvc WinDefend DeviceInstall WpnUserService WpnService").Split(' '), StringComparer.OrdinalIgnoreCase);
    static readonly string[] Pipes = { "atsvc", "wkssvc", "srvsvc", "spoolss", "eventlog", "trkwks", "tapsrv", "SessEnvPublicRpc", "W32TIME_ALT", "winreg", "ROUTER", "browser", "epmapper", "docker_engine", "docker_engine_linux", "docker_engine_windows", "dockerDesktopEngine", "openssh-ssh-agent", "cowork-vm-service", "cowork-vm-service-cli" };
    int[] last = { };
    /// Whether a service started or ended since the last time
    public bool Changed { get { return !Running().Keys.OrderBy(x => x).SequenceEqual(last) || (Part & 8) != 0 && (more || letters != "" && letters != Letters()); } }
    readonly object one = new object();
    /// Only the ports, again: a service that has just started opens its own one after the other
    public void Late() { if ((Part & 16) != 0) Services(true); }
    void Services(bool on) { lock (said) if (said.Length > 1 << 16) said.Clear(); lock (one) Services_(on); }
    void Services_(bool on) {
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

    /// Whether nothing is closed to Claude in this service anyway
    static bool Free(string s) { return Basic.Contains(s) || Basic.Contains(Regex.Replace(s, "_[0-9a-f]+$", "")); }
    /// Windows calls as soon as a service begins to start, so that nobody has to look again and again. Those that Claude may talk to do not matter
    public class Starts : IDisposable {
        delegate void Called(int what, IntPtr about); readonly Called call; readonly List<IntPtr> told = new List<IntPtr>(), open = new List<IntPtr>(); public int Count { get { return told.Count; } }
        public Starts(Action started) {
            call = (what, about) => { try { if (what == 0 || (what & 0xA) != 0) started(); } catch (Exception) { } }; IntPtr m = OpenSCManager(null, null, 4); if (m == IntPtr.Zero) return; open.Add(m); int size = 1 << 19, need, n, at = 0; IntPtr p = Marshal.AllocHGlobal(size);
            try { if (!EnumServicesStatusEx(m, 0, 0x3F0, 3, p, size, out need, out n, ref at, null)) { Marshal.FreeHGlobal(p); size += need; p = Marshal.AllocHGlobal(size); at = 0; if (!EnumServicesStatusEx(m, 0, 0x3F0, 3, p, size, out need, out n, ref at, null)) return; }
                for (int i = 0; i < n; i++) { string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(IntPtr.Add(p, i * 56))); if (Free(name)) continue; IntPtr s = OpenService(m, name, 4), t; if (s == IntPtr.Zero) continue; open.Add(s); if (SubscribeServiceChangeNotifications(s, 2, call, IntPtr.Zero, out t) == 0) told.Add(t); }
            } finally { Marshal.FreeHGlobal(p); }
        }
        public void Dispose() { foreach (IntPtr t in told) UnsubscribeServiceChangeNotifications(t); told.Clear(); foreach (IntPtr h in Enumerable.Reverse(open)) CloseServiceHandle(h); open.Clear(); }
        [DllImport("sechost.dll")] static extern int SubscribeServiceChangeNotifications(IntPtr service, int kind, Called call, IntPtr about, out IntPtr made);
        [DllImport("sechost.dll")] static extern void UnsubscribeServiceChangeNotifications(IntPtr made);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenService(IntPtr m, string name, int access);
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out SafeRegistryHandle key);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegEnumKeyEx(SafeRegistryHandle key, int index, StringBuilder name, ref int size, IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [DllImport("advapi32.dll")] static extern int RegGetKeySecurity(SafeRegistryHandle key, int what, byte[] sd, ref int size);
    [DllImport("advapi32.dll")] static extern int RegSetKeySecurity(SafeRegistryHandle key, int what, byte[] sd);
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
