// Windows' own services have ports that programs on this PC talk to them through. Ten or so are open to every sandbox with a network,
// even one with nothing in it, and some of those services then act on the real network for it: the DNS service sends questions to all
// devices at home, the DHCP one asks the router, another tells the names of your networks. This closes them to one sandbox, by its mark
// (see Session.Mark in Sandbox.cs). Windows has no list of such ports by name to change, so this finds them where they are: in the services.
// Lasts until the service or Windows restarts, so it is done again whenever native commands start, and inside.exe does not run
// anything while the DNS service answers it. As SYSTEM.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

static class Ports {
    static readonly string[] Networks = { "S-1-15-3-1", "S-1-15-3-2", "S-1-15-3-3" };        // the three permissions to use a network
    public static string Only = ""; public static readonly SortedDictionary<string, string> Seen = new SortedDictionary<string, string>();
    /// Returns the names of those it closed now, or opened again.
    public static List<string> Shut(SecurityIdentifier sid, bool on) {
        var changed = new List<string>(); Doors.Privilege("SeDebugPrivilege"); var kinds = new Dictionary<int, bool>(); var seen = new HashSet<long>(); int n = 1 << 22, need; IntPtr all = Marshal.AllocHGlobal(n);
        try {
            while (NtQuerySystemInformation(64, all, n, out need) == unchecked((int)0xC0000004)) { Marshal.FreeHGlobal(all); n = Math.Max(n * 2, need + (1 << 20)); all = Marshal.AllocHGlobal(n); }
            const int One = 40; long count = Marshal.ReadInt64(all); IntPtr at = IntPtr.Add(all, 16); int open = -1; SafeFileHandle process = null;
            for (long i = 0; i < count && (i + 1) * One + 16 <= n; i++, at = IntPtr.Add(at, One)) {
                int kind = (ushort)Marshal.ReadInt16(at, 30), id = (int)Marshal.ReadInt64(at, 8); bool port; if (id <= 4 || (kinds.TryGetValue(kind, out port) && !port) || !seen.Add(Marshal.ReadInt64(at))) continue;
                if (id != open) { if (process != null) process.Dispose(); process = OpenProcess(0x40, false, id); open = id; } if (process.IsInvalid) continue;
                SafeFileHandle h; if (!DuplicateHandle(process, (IntPtr)Marshal.ReadInt64(at, 16), GetCurrentProcess(), out h, 0x60000, false, 0)) continue;
                using (h) {
                    if (!kinds.TryGetValue(kind, out port)) kinds[kind] = port = Text(h, 2) == "ALPC Port"; if (!port) continue;
                    string name = Text(h, 1); if (string.IsNullOrEmpty(name) ) continue;
                    int size; GetKernelObjectSecurity(h, 4, null, 0, out size); var b = new byte[size]; if (size == 0 || !GetKernelObjectSecurity(h, 4, b, size, out size)) continue;
                    Seen[name] = new RawSecurityDescriptor(b, 0).GetSddlForm(AccessControlSections.Access); var acl = new RawSecurityDescriptor(b, 0).DiscretionaryAcl; if (!name.Contains(Only)) continue; if (acl == null || !acl.OfType<CommonAce>().Any(a => Networks.Contains(a.SecurityIdentifier.Value))) continue;
                    b = Doors.Change(b, sid, on ? 0x1F0001 : 0, true); if (b != null && SetKernelObjectSecurity(h, 4, b)) changed.Add(name);
                }
            }
            if (process != null) process.Dispose(); return changed;
        } finally { Marshal.FreeHGlobal(all); }
    }
    /// Of an object: its name (1) or its kind (2). Asked of ports only after the kind, as asking a pipe for its name can take forever.
    static string Text(SafeHandle h, int what) {
        IntPtr b = Marshal.AllocHGlobal(4096); int n; try { return NtQueryObject(h, what, b, 4096, out n) != 0 || Marshal.ReadIntPtr(b, 8) == IntPtr.Zero ? null : Marshal.PtrToStringUni(Marshal.ReadIntPtr(b, 8), Marshal.ReadInt16(b) / 2); } finally { Marshal.FreeHGlobal(b); }
    }
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr value, int size, out int need);
    [DllImport("ntdll.dll")] static extern int NtQueryObject(SafeHandle h, int what, IntPtr value, int size, out int need);
    [DllImport("kernel32.dll", SetLastError = true)] static extern SafeFileHandle OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DuplicateHandle(SafeHandle from, IntPtr h, IntPtr to, out SafeFileHandle made, int access, bool inherit, int options);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeHandle h, int what, byte[] sd, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(SafeHandle h, int what, byte[] sd);
}
