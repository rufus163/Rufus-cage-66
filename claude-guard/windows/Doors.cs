// Windows shows some things to every account: network settings in the registry, and services that act for whoever asks. This refuses
// them to Claude's account, and to nobody else.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

class Doors {
    /// Groups that Claude's programs are no longer counted among: who sits at this PC. Many services only answer those
    public static readonly string[] Groups = { "S-1-5-4", "S-1-2-1", "S-1-2-0" };
    static readonly string[] Settings = {
        @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces", @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces", @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters", @"SYSTEM\CurrentControlSet\Services\Dhcp",
        @"SYSTEM\CurrentControlSet\Services\NlaSvc", @"SYSTEM\CurrentControlSet\Control\Nsi", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList" };
    readonly SecurityIdentifier sid; public Doors(SecurityIdentifier sid) { this.sid = sid; }
    public string Shut(bool on) { var s = new StringBuilder(); foreach (string k in Settings) { int n = Key(k, on); s.AppendLine((on ? "closed " : "opened ") + k + ": " + n); } return s.ToString(); }

    int Key(string path, bool on) {
        SafeRegistryHandle k; int rc = RegOpenKeyEx((IntPtr)unchecked((int)0x80000002), path, 4, 0x60119, out k); if (rc != 0) return rc == 2 ? 0 : -rc; int n = 0;
        using (k) {
            int size = 0; RegGetKeySecurity(k, 4, null, ref size); var b = new byte[size]; if (RegGetKeySecurity(k, 4, b, ref size) == 0) { b = Win.Refuse(b, sid, on ? 0xF003F : 0, true); if (b != null && RegSetKeySecurity(k, 4, b) == 0) n++; }
            for (int i = 0; ; i++) { var name = new StringBuilder(256); int length = 256; if (RegEnumKeyEx(k, i, name, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0) break; int m = Key(path + "\\" + name, on); if (m > 0) n += m; }
        }
        return n;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out SafeRegistryHandle key);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegEnumKeyEx(SafeRegistryHandle key, int index, StringBuilder name, ref int size, IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [DllImport("advapi32.dll")] static extern int RegGetKeySecurity(SafeRegistryHandle key, int what, byte[] sd, ref int size);
    [DllImport("advapi32.dll")] static extern int RegSetKeySecurity(SafeRegistryHandle key, int what, byte[] sd);
}
