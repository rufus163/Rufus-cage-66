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
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

static class Doors {
    /// Below HKEY_LOCAL_MACHINE. With \* at the end: everything below it too.
    static readonly string[] Settings = {
        // network programming, not network addresses
        @"SYSTEM\CurrentControlSet\Services\WinSock2\*", @"SYSTEM\CurrentControlSet\Services\Winsock\*", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Winsock", @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Winsock", @"SYSTEM\CurrentControlSet\Services\AFD\Parameters",
        // languages, time zones, encryption methods, certificates
        @"SYSTEM\CurrentControlSet\Control\Nls\*", @"SYSTEM\CurrentControlSet\Control\TimeZoneInformation", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones\*", @"SYSTEM\CurrentControlSet\Control\Cryptography\*", @"SYSTEM\CurrentControlSet\Control\SecurityProviders\*",
        @"SOFTWARE\Microsoft\Cryptography\Defaults\*", @"SOFTWARE\Microsoft\Cryptography\OID\*", @"SOFTWARE\Microsoft\SystemCertificates\ROOT\*", @"SOFTWARE\Microsoft\SystemCertificates\AuthRoot\*", @"SOFTWARE\Microsoft\SystemCertificates\CA\*", @"SOFTWARE\Microsoft\SystemCertificates\Disallowed\*",
        // where programs, .NET, PowerShell and compilers are
        @"SOFTWARE\Microsoft\Windows\CurrentVersion", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion", @"SOFTWARE\Microsoft\.NETFramework\*", @"SOFTWARE\WOW6432Node\Microsoft\.NETFramework\*", @"SOFTWARE\Microsoft\NET Framework Setup\*", @"SOFTWARE\Microsoft\Fusion\*", @"SOFTWARE\dotnet\*", @"SOFTWARE\WOW6432Node\dotnet\*",
        @"SOFTWARE\Microsoft\PowerShell\*", @"SOFTWARE\Microsoft\PowerShellCore\*", @"SOFTWARE\Microsoft\MSBuild\*", @"SOFTWARE\Microsoft\Windows Kits\*", @"SOFTWARE\WOW6432Node\Microsoft\Windows Kits\*", @"SOFTWARE\WOW6432Node\Microsoft\Microsoft SDKs\*", @"SOFTWARE\Microsoft\VisualStudio\*", @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\*",
        @"SOFTWARE\Python\*", @"SOFTWARE\Node.js\*", @"SOFTWARE\GitForWindows", @"SOFTWARE\JavaSoft\*",
        // how the processor and memory are to be used
        @"SYSTEM\CurrentControlSet\Control\Session Manager", @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", @"HARDWARE\DESCRIPTION\System\CentralProcessor\*",
        @"SOFTWARE\Microsoft\Ole", @"SOFTWARE\Microsoft\Rpc", @"SOFTWARE\Microsoft\COM3" };

    // ---------- registry ----------
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out SafeRegistryHandle key);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegEnumKeyEx(SafeRegistryHandle key, int index, System.Text.StringBuilder name, ref int size, IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [DllImport("advapi32.dll")] static extern int RegGetKeySecurity(SafeRegistryHandle key, int what, byte[] sd, ref int size);
    [DllImport("advapi32.dll")] static extern int RegSetKeySecurity(SafeRegistryHandle key, int what, byte[] sd);
    public static int Registry(SecurityIdentifier sid, bool open) {
        Privilege("SeRestorePrivilege"); Privilege("SeBackupPrivilege"); int n = 0;
        foreach (string s in Settings) n += Key(s.TrimEnd('*').TrimEnd('\\'), s.EndsWith("*"), sid, open);
        return n;
    }
    static int Key(string path, bool below, SecurityIdentifier sid, bool open) {
        SafeRegistryHandle k; if (RegOpenKeyEx((IntPtr)unchecked((int)0x80000002), path, 4, 0x60119, out k) != 0) return 0;     // as a backup program: some keys belong to Windows' installer
        int n = 0;
        using (k) {
            int size = 0; RegGetKeySecurity(k, 4, null, ref size); var b = new byte[size];
            if (RegGetKeySecurity(k, 4, b, ref size) == 0) { b = Change(b, sid, open ? 0x20019 : 0); if (b != null && RegSetKeySecurity(k, 4, b) == 0) n++; }
            if (below) for (int i = 0; ; i++) { var name = new System.Text.StringBuilder(256); int length = 256; if (RegEnumKeyEx(k, i, name, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0) break; n += Key(path + "\\" + name, true, sid, open); }
        }
        return n;
    }
    /// The same permissions, with this for the sandbox (0: nothing). Null if that is how they are already.
    static byte[] Change(byte[] was, SecurityIdentifier sid, int access) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return null;
        bool there = false, changed = false;
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a == null || a.SecurityIdentifier != sid || (a.AceFlags & AceFlags.Inherited) != 0) continue; if (access != 0 && a.AccessMask == access) there = true; else { acl.RemoveAce(i); changed = true; } }
        if (access != 0 && !there) { int at = 0; while (at < acl.Count && (acl[at].AceFlags & AceFlags.Inherited) == 0) at++; acl.InsertAce(at, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, access, sid, false, null)); changed = true; }
        if (!changed) return null;
        var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); return b;
    }

    // ---------- folders on the way to the shared one: that they exist, not what is in them ----------
    public static void Folders(SecurityIdentifier sid, string shared, bool open) {
        for (string d = Path.GetDirectoryName(shared.TrimEnd('\\')); d != null; d = Path.GetDirectoryName(d)) using (var h = CreateFile(d, 0x60000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) Object(h, d, sid, open ? 0x100080 : 0);
    }

    // ---------- until Windows restarts ----------
    public static void Devices(SecurityIdentifier sid) {
        using (var h = CreateFile(@"\\.\NUL", 0x60000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) Object(h, "NUL", sid, 0x12019F);
        using (var h = CreateFile(@"\\.\pipe\", 0x60000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) Object(h, "pipes", sid, 0x120087);
        foreach (string d in new[] { @"\BaseNamedObjects" }.Concat(Process.GetProcesses().Select(p => p.SessionId).Distinct().Where(n => n > 0).Select(n => @"\Sessions\" + n + @"\BaseNamedObjects"))) {      // Git Bash's own
            SafeFileHandle h; int rc = Directory_(d, 0x60000, out h); using (h) if (rc == 0) Object(h, d, sid, 0x2000F);
        }
    }
    public static Action<string> Say = delegate { };
    static void Object(SafeHandle h, string name, SecurityIdentifier sid, int access) {
        if (h.IsInvalid) { Say(name + ": " + new Win32Exception().Message); return; }
        int n; GetKernelObjectSecurity(h, 4, null, 0, out n); var b = new byte[n]; if (!GetKernelObjectSecurity(h, 4, b, n, out n)) { Say(name + ": " + new Win32Exception().Message); return; }
        b = Change(b, sid, access); if (b != null && !SetKernelObjectSecurity(h, 4, b)) Say(name + ": " + new Win32Exception().Message);
    }
    static int Directory_(string name, uint access, out SafeFileHandle h) {
        IntPtr text = Marshal.StringToHGlobalUni(name), u = Marshal.AllocHGlobal(16), oa = Marshal.AllocHGlobal(48);
        try {
            for (int i = 0; i < 16; i += 4) Marshal.WriteInt32(u, i, 0); for (int i = 0; i < 48; i += 4) Marshal.WriteInt32(oa, i, 0);
            Marshal.WriteInt16(u, (short)(name.Length * 2)); Marshal.WriteInt16(u, 2, (short)(name.Length * 2 + 2)); Marshal.WriteIntPtr(u, IntPtr.Size, text);
            Marshal.WriteInt32(oa, 6 * IntPtr.Size); Marshal.WriteIntPtr(oa, 2 * IntPtr.Size, u); Marshal.WriteInt32(oa, 3 * IntPtr.Size, 0x40);
            return NtOpenDirectoryObject(out h, access, oa);
        } finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(u); Marshal.FreeHGlobal(oa); }
    }
    [DllImport("ntdll.dll")] static extern int NtOpenDirectoryObject(out SafeFileHandle h, uint access, IntPtr attributes);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr template);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeHandle h, int what, byte[] sd, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(SafeHandle h, int what, byte[] sd);

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct One { public int count; public long luid; public int attributes; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
    [DllImport("advapi32.dll")] static extern bool AdjustTokenPrivileges(IntPtr token, bool none, ref One now, int size, IntPtr was, IntPtr n);
    static void Privilege(string name) { var p = new One { count = 1, attributes = 2 }; LookupPrivilegeValue(null, name, out p.luid); using (var me = WindowsIdentity.GetCurrent(TokenAccessLevels.AdjustPrivileges | TokenAccessLevels.Query)) AdjustTokenPrivileges(me.Token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero); }
}
