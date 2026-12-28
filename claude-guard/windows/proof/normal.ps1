# Starts programs with the rights that a person has on an ordinary PC: Windows takes the administrator's rights out of them until it has asked. The test PCs
# don't do that by themselves, there everything is an administrator. Part of test.ps1
Add-Type -TypeDefinition @'
using System; using System.ComponentModel; using System.IO; using System.Runtime.InteropServices; using System.Text; using Microsoft.Win32.SafeHandles;
public static class Normal {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Si { public int cb; public string a, desk, title; public int x, y, w, h, cw, ch, fill, flags; public short show, more; public IntPtr r, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct Pi { public IntPtr p, t; public int id, thread; }
    [StructLayout(LayoutKind.Sequential)] struct Sa { public int n; public IntPtr sd; public bool inherit; }
    [StructLayout(LayoutKind.Sequential)] struct Label { public IntPtr sid; public int how; }
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, int access, out IntPtr t);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CreateRestrictedToken(IntPtr t, int how, int a, IntPtr b, int c, IntPtr d, int e, IntPtr f, out IntPtr made);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSidToSid(string s, out IntPtr sid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr t, int kind, ref Label l, int size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr t, int kind, ref IntPtr p, int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string s, int version, out IntPtr sd, IntPtr size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetSecurityDescriptorDacl(IntPtr sd, out bool there, out IntPtr acl, out bool usual);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessAsUser(IntPtr t, string exe, StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr env, string folder, ref Si si, out Pi pi);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string f, int access, int share, ref Sa sa, int how, int flags, IntPtr t);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h, int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    static void Check(bool ok, string what) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), what + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message); }
    static IntPtr made = IntPtr.Zero;
    static IntPtr Token() {
        if (made != IntPtr.Zero) return made; IntPtr mine, less, sid; Check(OpenProcessToken(GetCurrentProcess(), 0xF01FF, out mine), "own rights"); Check(CreateRestrictedToken(mine, 4, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, out less), "fewer rights");
        Check(ConvertStringSidToSid("S-1-16-8192", out sid), "trust"); var l = new Label { sid = sid, how = 0x20 }; Check(SetTokenInformation(less, 25, ref l, Marshal.SizeOf(typeof(Label)) + 12), "ordinary trust");
        // what it makes belongs to the person, and not to the administrators it no longer counts among: without this, no program with a terminal would start
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; IntPtr owner, sd, acl; bool there, usual; Check(ConvertStringSidToSid(me, out owner), "owner"); Check(SetTokenInformation(less, 4, ref owner, IntPtr.Size), "owner");
        Check(ConvertStringSecurityDescriptorToSecurityDescriptor("D:(A;;GA;;;" + me + ")(A;;GA;;;SY)(A;;GXGR;;;IU)", 1, out sd, IntPtr.Zero), "permissions"); Check(GetSecurityDescriptorDacl(sd, out there, out acl, out usual), "permissions"); Check(SetTokenInformation(less, 6, ref acl, IntPtr.Size), "permissions"); return made = less;
    }
    public static int Code;
    /// Runs it, and returns what it says. `wait` 0: only starts it, and returns its number
    public static string Run(string line, string folder, int wait) {
        var si = new Si { desk = "winsta0\\default" }; si.cb = Marshal.SizeOf(typeof(Si)); Pi pi; string file = Path.GetTempFileName(); var sa = new Sa { inherit = true }; sa.n = Marshal.SizeOf(typeof(Sa)); IntPtr o = IntPtr.Zero;
        if (wait > 0) { o = CreateFile(file, 0x40000000, 3, ref sa, 2, 0, IntPtr.Zero); si.flags = 0x100; si.o = si.e = o; }
        try { Check(CreateProcessAsUser(Token(), null, new StringBuilder(line), IntPtr.Zero, IntPtr.Zero, wait > 0, wait > 0 ? 0x08000000 : 0, IntPtr.Zero, folder, ref si, out pi), line); if (wait == 0) return "" + pi.id; Code = WaitForSingleObject(pi.p, wait * 1000) == 0 ? 0 : -1; if (Code == 0) GetExitCodeProcess(pi.p, out Code); CloseHandle(pi.p); CloseHandle(pi.t); }
        finally { if (o != IntPtr.Zero) CloseHandle(o); }
        try { using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); } finally { try { File.Delete(file); } catch (IOException) { } }
    }
}
'@
