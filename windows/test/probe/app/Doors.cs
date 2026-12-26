// The sandbox around native commands starts out closed: no settings of Windows, no devices, not even NUL. This opens what ordinary
// tools cannot do without, for the sandbox's own identity (its SID) and nobody else. The list below is all it can read of Windows'
// registry, so it holds nothing that says which PC this is. Needs an administrator, once; NUL and pipes again at every start of Windows.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

static class Doors {
    // ---------- goldcage doors open|close SID, as administrator ----------
    // What has to be done again after a restart is done by a copy of goldcage.exe in Program Files, which only an administrator can change.
    public static readonly string Safe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Claude Cage"), Me = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), Task = "Claude Cage";
    public static readonly string Log = Path.Combine(Safe, "log.txt");
    const string Known = @"SOFTWARE\Claude Cage\Sandboxes";

    public static int Do(string[] a) {
        if (a.Length == 1 && a[0] == "again") {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Known)) if (k != null) foreach (string id in k.GetValueNames()) try { var one = new SecurityIdentifier(id); Close(one, true); Devices(one); Network.Make(one); Ports.Shut(one, true); Session.Mark(one); } catch (Exception e) { File.WriteAllText(Path.Combine(Safe, "again.txt"), DateTime.Now + " " + e); }
            return 0;
        }
        SecurityIdentifier sid; if (a.Length != 2 || (a[0] != "open" && a[0] != "close") || !a[1].StartsWith("S-1-15-2-", StringComparison.Ordinal) || a[1].Split('-').Length != 11) return 2;
        bool open = a[0] == "open"; sid = new SecurityIdentifier(a[1]); Directory.CreateDirectory(Safe); bool bad = false;
        using (var log = new StreamWriter(Log)) {
            Say = s => { log.WriteLine(s); }; Action<string, Action> step = (what, act) => { var time = Stopwatch.StartNew(); try { act(); log.WriteLine(what + ", " + time.ElapsedMilliseconds / 1000 + " s: done"); } catch (Exception e) { log.WriteLine(what + ": " + e); bad = true; } };
            step("settings", () => { if (Registry(sid, open) == 0 && open && !Readable(sid)) throw new Exception("none could be changed"); }); step("folders", () => { Folders(sid, open); Tools(sid, open); });
            if (!open) { step("network", () => Network.Remove(sid)); step("services", () => Ports.Shut(sid, false)); }
            int left = 0; step("list", () => { using (var k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(Known)) { if (open) k.SetValue(sid.Value, ""); else k.DeleteValue(sid.Value, false); left = k.ValueCount; } });
            string copy = Path.Combine(Safe, "goldcage.exe");
            if (open) {
                step("programs", () => { foreach (string d in new[] { "bin", "shims" }) Directory.CreateDirectory(Path.Combine(Safe, d)); foreach (string f in new[] { "inside.exe", @"bin\powershell.exe", "dotnet-shim.dll", @"shims\node-shim.cjs", @"shims\sitecustomize.py", @"shims\hosts", @"shims\java.security" }) Put(Path.Combine(Me, "sandbox", f), Path.Combine(Safe, f)); Put(Path.Combine(Me, "sandbox", "inside.exe"), Path.Combine(Safe, "bin", "where.exe")); });
                step("devices", () => Devices(sid));
                step("again after a restart", () => {
                    Put(System.Reflection.Assembly.GetExecutingAssembly().Location, copy);
                    string plan = Path.Combine(Safe, "task.xml"); File.WriteAllText(plan, string.Format(Plan, System.Security.SecurityElement.Escape(copy)), System.Text.Encoding.Unicode);
                    var x = Run.Get(Run.Info(Run.System32("schtasks.exe"), "/create", "/f", "/tn", Task, "/xml", plan)); if (!x.Ok) throw new Exception(x.Text + x.Errors);
                });
                step("network", () => {       // by the same task, as SYSTEM
                    var x = Run.Get(Run.Info(Run.System32("schtasks.exe"), "/run", "/tn", Task)); if (!x.Ok) throw new Exception(x.Text + x.Errors);
                    for (int i = 0; ; i++) try { Network.Mine(sid); return; } catch (Problem e) { string why = Path.Combine(Safe, "again.txt"); if (i == 100) throw new Exception(e.Message + (File.Exists(why) ? "\n" + File.ReadAllText(why) : "")); System.Threading.Thread.Sleep(200); }
                });
            } else if (left == 0) { Run.Get(Run.Info(Run.System32("schtasks.exe"), "/delete", "/f", "/tn", Task)); Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Claude Cage", false); }
            if (!open && left == 0) File.Delete(copy);
        }
        if (!open && !bad && !File.Exists(Path.Combine(Safe, "goldcage.exe"))) Directory.Delete(Safe, true);
        return bad ? 1 : 0;
    }
    /// A program that is running, as when a newer version is installed, cannot be overwritten, but it can be moved aside.
    static void Put(string file, string to) {
        foreach (string old in Directory.GetFiles(Path.GetDirectoryName(to), Path.GetFileName(to) + ".*.old")) try { File.Delete(old); } catch (UnauthorizedAccessException) { } catch (IOException) { }
        if (File.Exists(to)) File.Move(to, to + "." + Files.Random(3) + ".old"); File.Copy(file, to);
    }
    /// When anyone signs in, as SYSTEM, and also on battery, which is not what schtasks.exe does by itself. Everyone may start it (GX):
    /// it takes no orders, and does nothing but this.
    public static void Again() { Run.Get(Run.Info(Run.System32("schtasks.exe"), "/run", "/tn", Task)); }
    const string Plan = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><SecurityDescriptor>D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;AU)</SecurityDescriptor></RegistrationInfo><Triggers><LogonTrigger /></Triggers>"
        + "<Principals><Principal id=\"A\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>Queue</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
        + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT5M</ExecutionTimeLimit><Priority>4</Priority></Settings><Actions Context=\"A\"><Exec><Command>{0}</Command><Arguments>doors again</Arguments></Exec></Actions></Task>";
    static bool Readable(SecurityIdentifier sid) { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Settings[0].TrimEnd('*', '\\'))) return k.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access).Contains(sid.Value); }

    /// Below HKEY_LOCAL_MACHINE. With \* at the end: everything below it too.
    static readonly string[] Settings = {
        // network programming, not network addresses
        @"SYSTEM\CurrentControlSet\Services\WinSock2\*", @"SYSTEM\CurrentControlSet\Services\Winsock\*", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Winsock", @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Winsock", @"SYSTEM\CurrentControlSet\Services\AFD\Parameters",
        // languages, time zones, encryption methods, certificates
        @"SYSTEM\CurrentControlSet\Control\Nls\*", @"SYSTEM\CurrentControlSet\Control\TimeZoneInformation", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\*", @"SYSTEM\CurrentControlSet\Control\Cryptography\*", @"SYSTEM\CurrentControlSet\Control\SecurityProviders\*",
        @"SOFTWARE\Microsoft\Cryptography\Defaults\*", @"SOFTWARE\Microsoft\Cryptography\OID\*", @"SOFTWARE\Microsoft\Cryptography\Providers\*", @"SOFTWARE\Microsoft\SystemCertificates\ROOT\*", @"SOFTWARE\Microsoft\SystemCertificates\AuthRoot\*", @"SOFTWARE\Microsoft\SystemCertificates\CA\*", @"SOFTWARE\Microsoft\SystemCertificates\Disallowed\*", @"SOFTWARE\Microsoft\SystemCertificates\SmartCardRoot\*", @"SOFTWARE\Microsoft\SystemCertificates\trust\*", @"SOFTWARE\Microsoft\SystemCertificates\TrustedPeople\*", @"SOFTWARE\Microsoft\SystemCertificates\TrustedPublisher\*", @"SOFTWARE\Microsoft\SystemCertificates\TrustedDevices\*", @"SOFTWARE\Microsoft\SystemCertificates\FlightRoot\*", @"SOFTWARE\Microsoft\SystemCertificates\TestSignRoot\*", @"SOFTWARE\Microsoft\EnterpriseCertificates\*", @"SOFTWARE\Policies\Microsoft\SystemCertificates\*",
        // where programs, .NET, PowerShell and compilers are
        @"SOFTWARE\Microsoft\Windows\CurrentVersion", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion", @"SOFTWARE\Microsoft\.NETFramework\*", @"SOFTWARE\WOW6432Node\Microsoft\.NETFramework\*", @"SOFTWARE\Microsoft\NET Framework Setup\*", @"SOFTWARE\Microsoft\Fusion\*", @"SOFTWARE\dotnet\*", @"SOFTWARE\WOW6432Node\dotnet\*",
        @"SOFTWARE\Microsoft\PowerShell\*", @"SOFTWARE\Microsoft\PowerShellCore\*", @"SOFTWARE\Microsoft\MSBuild\*", @"SOFTWARE\Microsoft\Windows Kits\*", @"SOFTWARE\WOW6432Node\Microsoft\Windows Kits\*", @"SOFTWARE\WOW6432Node\Microsoft\Microsoft SDKs\*", @"SOFTWARE\Microsoft\VisualStudio\*", @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\*",
        @"SOFTWARE\Python\*", @"SOFTWARE\Node.js\*", @"SOFTWARE\GitForWindows", @"SOFTWARE\JavaSoft\*",
        // how the processor and memory are to be used
        @"SYSTEM\CurrentControlSet\Control\Session Manager", @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", @"HARDWARE\DESCRIPTION\System\CentralProcessor\*",
        @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\*", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\GRE_Initialize", @"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers\*", @"SYSTEM\CurrentControlSet\Control\SrpExtensionConfig\*", @"SYSTEM\CurrentControlSet\Control\FileSystem", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SideBySide\*", @"SOFTWARE\Classes\Installer\Assemblies\Global", @"SYSTEM\CurrentControlSet\Control\MUI\Settings", @"SYSTEM\CurrentControlSet\Control\Srp\GP\*", @"SOFTWARE\Policies\Microsoft\Windows\Appx", @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", @"SOFTWARE\Microsoft\AMSI\*", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Server\*", @"SYSTEM\CurrentControlSet\Control\ProductOptions", @"SYSTEM\CurrentControlSet\Services\EventLog\*", @"SOFTWARE\Microsoft\Windows\CurrentVersion\WSMAN\*", @"SOFTWARE\Policies\Microsoft\Windows\System", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FolderDescriptions\*", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\FolderDescriptions\*", @"SOFTWARE\Microsoft\Windows\CurrentVersion\SMI\WinSxs Settings\*", @"SOFTWARE\Microsoft\Windows\CurrentVersion\KnownPackageManagers\*",
        @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Console\*", @"SOFTWARE\Microsoft\Command Processor", @"SYSTEM\CurrentControlSet\Control\Lsa", @"SYSTEM\CurrentControlSet\Control\Lsa\FipsAlgorithmPolicy", @"SOFTWARE\Policies\Microsoft\Cryptography\*", @"SOFTWARE\Microsoft\Rpc\SecurityService",
        @"SOFTWARE\Microsoft\Ole", @"SOFTWARE\Microsoft\Ole\AppCompat", @"SOFTWARE\Microsoft\Rpc", @"SOFTWARE\Microsoft\Rpc\Extensions", @"SOFTWARE\Microsoft\COM3" };

    /// Windows shows these to every sandbox, or to every one with a network, even one with nothing in it: this PC's name, its addresses, a
    /// number for Microsoft's statistics. Not to this one.
    /// (Of Interfaces only its list and what is below: programs that ask for the network cards of their own network start there.)
    static readonly string[] Shut = { @"SYSTEM\CurrentControlSet\Services\Tcpip", @"SYSTEM\CurrentControlSet\Services\Tcpip6", @"SYSTEM\CurrentControlSet\Services\Dnscache", @"SYSTEM\CurrentControlSet\Control\Nsi", @"SOFTWARE\Microsoft\SQMClient", @"SYSTEM\CurrentControlSet\Services\EventLog\State" };

    public static IEnumerable<string> Opened { get { return Settings.Select(s => s.TrimEnd('*').TrimEnd('\\')); } }

    // ---------- registry ----------
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out SafeRegistryHandle key);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegEnumKeyEx(SafeRegistryHandle key, int index, System.Text.StringBuilder name, ref int size, IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [DllImport("advapi32.dll")] static extern int RegGetKeySecurity(SafeRegistryHandle key, int what, byte[] sd, ref int size);
    [DllImport("advapi32.dll")] static extern int RegSetKeySecurity(SafeRegistryHandle key, int what, byte[] sd);
    public static int Registry(SecurityIdentifier sid, bool open) {
        Privilege("SeRestorePrivilege"); Privilege("SeBackupPrivilege"); int n = 0;
        foreach (string s in Settings) { var time = Stopwatch.StartNew(); int one = Key(s.TrimEnd('*').TrimEnd('\\'), s.EndsWith("*"), sid, open); n += one; if (time.ElapsedMilliseconds > 2000) Say(s + ": " + one + " settings in " + time.ElapsedMilliseconds / 1000 + " s"); }
        return n + Close(sid, open);
    }
    static int Close(SecurityIdentifier sid, bool on) { return Shut.Sum(s => Key(s, true, sid, on, true)); }
    /// Whether a certificate has this PC's name in it. Windows keeps it as a row of parts: a number, 4 bytes, a length, the part.
    static bool Tells(byte[] b) {
        string all = "";
        for (int at = 0, n; at + 12 <= b.Length; at += 12 + n) {
            int what = BitConverter.ToInt32(b, at); n = BitConverter.ToInt32(b, at + 8); if (n < 0 || n > b.Length - at - 12) break;
            if (what == 11) all += System.Text.Encoding.Unicode.GetString(b, at + 12, n) + "\n";       // the name shown for it
            if (what == 32) try { var c = new X509Certificate2(b.Skip(at + 12).Take(n).ToArray()); all += c.Subject + "\n" + c.Issuer + "\n" + string.Join("\n", c.Extensions.Cast<X509Extension>().Where(x => x.Oid.Value == "2.5.29.17").Select(x => x.Format(false))) + "\n"; } catch (System.Security.Cryptography.CryptographicException) { }
        }
        return System.Text.RegularExpressions.Regex.IsMatch(all, @"(?<!\w)" + System.Text.RegularExpressions.Regex.Escape(Environment.MachineName) + @"(?!\w)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    public static int Key(string path, bool below, SecurityIdentifier sid, bool open, bool shut = false) {
        if (shut && Settings.Any(s => path.Equals(s.TrimEnd('*').TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return 0;
        SafeRegistryHandle k; if (RegOpenKeyEx((IntPtr)unchecked((int)0x80000002), path, 4, 0x60119, out k) != 0) return 0;     // as a backup program: some keys belong to Windows' installer
        int n = 0;
        using (k) {
            if (open && !shut && path.Contains(@"\Certificates\")) { var made = Microsoft.Win32.RegistryKey.FromHandle(k).GetValue("Blob") as byte[]; if (made != null && Tells(made)) open = false; }      // Hyper-V and others make one in this PC's name
            int size = 0; RegGetKeySecurity(k, 4, null, ref size); var b = new byte[size];
            if (RegGetKeySecurity(k, 4, b, ref size) == 0) { b = Change(b, sid, !open ? 0 : !shut ? 0x20019 : path.EndsWith(@"\Parameters\Interfaces") ? 8 : 0xF003F, shut, open && shut ? 0xF003F : 0); if (b != null && RegSetKeySecurity(k, 4, b) == 0) n++; }
            bool parts = path.EndsWith(@"\SideBySide\Winners");       // of the tens of thousands here, those that programs name: Windows' controls and the C++ libraries
            if (below) for (int i = 0; ; i++) { var name = new System.Text.StringBuilder(256); int length = 256; if (RegEnumKeyEx(k, i, name, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0) break; if (!parts || name.ToString().Contains("_6595b64144ccf1df_") || name.ToString().Contains("_1fc8b3b9a1e18e3b_")) n += Key(path + "\\" + name, true, sid, open, shut); }
        }
        return n;
    }
    /// The same permissions, with this allowed or refused to one identity (0: neither), and with that refused below, also for what is
    /// made there later. Null if that is how they are already.
    public static byte[] Change(byte[] was, SecurityIdentifier sid, int access, bool refuse = false, int below = 0) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return null;
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (refuse ? Session.Refuses(acl[i], sid) : a != null && a.SecurityIdentifier == sid && (a.AceFlags & AceFlags.Inherited) == 0) acl.RemoveAce(i); }
        int at = 0; while (!refuse && at < acl.Count && (acl[at].AceFlags & AceFlags.Inherited) == 0) at++;
        if (access != 0) acl.InsertAce(at, refuse ? Session.Refuse(sid, access, AceFlags.None) : new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, access, sid, false, null));
        if (below != 0) acl.InsertAce(0, Session.Refuse(sid, below, AceFlags.ContainerInherit | AceFlags.InheritOnly));
        var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); return b.SequenceEqual(was) ? null : b;
    }

    // ---------- the drive itself: that it exists, not what is on it. Programs look at it on the way to themselves ----------
    public static void Folders(SecurityIdentifier sid, bool open) { string d = Path.GetPathRoot(Environment.SystemDirectory); using (var h = CreateFile(d, 0x60000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) Object(h, d, sid, open ? 0x100080 : 0); }

    // ---------- programs that are meant for everyone: the folders in Windows' own PATH ----------
    public static void Tools(SecurityIdentifier sid, bool open) {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), users = Path.GetDirectoryName(Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public"); var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string x in ((string)Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "Path", "")).Split(';')) {
            string d; try { d = Path.GetFullPath(x.Trim()).TrimEnd('\\'); } catch (ArgumentException) { continue; } catch (NotSupportedException) { continue; }
            if (new[] { "bin", "cmd", "scripts" }.Contains(Path.GetFileName(d).ToLowerInvariant())) d = Path.GetDirectoryName(d);
            if (d == null || d.Length < 4 || !Directory.Exists(d) || !done.Add(d) || new[] { windows, users }.Any(o => (d + "\\").StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase)) || d.Equals(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase)) continue;
            try {
                var acl = Directory.GetAccessControl(d, AccessControlSections.Access); string now = acl.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
                if (open ? now.Contains("S-1-15-2-2)") || now.Contains(sid.Value) : !now.Contains(sid.Value)) continue;       // open to every sandbox already, as programs in Program Files usually are
                acl.PurgeAccessRules(sid); if (open) acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(d, acl); Say(d);
            } catch (Exception e) { Say(d + ": " + e.Message); }
        }
    }

    // ---------- until Windows restarts ----------
    public static void Devices(SecurityIdentifier sid) {
        using (var h = CreateFile(@"\\.\NUL", 0x60000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) Object(h, "NUL", sid, 0x12019F);
        // Tells the numbers of the drives, and Windows 11 tells every sandbox. Git and others also ask it what W: is, and then lose their way in the folders above.
        using (var h = CreateFile(@"\\.\MountPointManager", 0x60000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) Object(h, "drive numbers", sid, 0x1F01FF, true);
        Key("", false, sid, true);      // the registry's own top, which Windows makes anew at every start
        foreach (string d in new[] { @"\BaseNamedObjects" }.Concat(Process.GetProcesses().Select(p => p.SessionId).Distinct().Where(n => n > 0).Select(n => @"\Sessions\" + n + @"\BaseNamedObjects"))) {      // Git Bash's own
            SafeFileHandle h; int rc = Directory_(d, 0x60000, out h); using (h) if (rc == 0) Object(h, d, sid, 0x2000F);
        }
    }
    public static Action<string> Say = delegate { };
    public static void Object(SafeHandle h, string name, SecurityIdentifier sid, int access, bool refuse = false) {
        if (h.IsInvalid) { Say(name + ": " + new Win32Exception().Message); return; }
        int n; GetKernelObjectSecurity(h, 4, null, 0, out n); var b = new byte[n]; if (!GetKernelObjectSecurity(h, 4, b, n, out n)) { Say(name + ": " + new Win32Exception().Message); return; }
        b = Change(b, sid, access, refuse); if (b != null && !SetKernelObjectSecurity(h, 4, b)) Say(name + ": " + new Win32Exception().Message);
    }
    public static int Directory_(string name, uint access, out SafeFileHandle h) { using (var o = new NtName(name)) return NtOpenDirectoryObject(out h, access, o.At); }
    [DllImport("ntdll.dll")] static extern int NtOpenDirectoryObject(out SafeFileHandle h, uint access, IntPtr attributes);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr template);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeHandle h, int what, byte[] sd, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(SafeHandle h, int what, byte[] sd);

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct One { public int count; public long luid; public int attributes; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
    [DllImport("advapi32.dll")] static extern bool AdjustTokenPrivileges(IntPtr token, bool none, ref One now, int size, IntPtr was, IntPtr n);
    public static void Privilege(string name) { var p = new One { count = 1, attributes = 2 }; LookupPrivilegeValue(null, name, out p.luid); using (var me = WindowsIdentity.GetCurrent(TokenAccessLevels.AdjustPrivileges | TokenAccessLevels.Query)) AdjustTokenPrivileges(me.Token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero); }
}
