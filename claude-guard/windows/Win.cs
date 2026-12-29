// The parts of Windows that .NET has no words for: tokens, jobs, the empty network, and starting a program with all of them.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class Win {
    public static void Check(bool well, string what) { if (!well) { var e = new Win32Exception(); throw new Win32Exception(e.NativeErrorCode, what + ": " + e.Message + " (" + e.NativeErrorCode + ")"); } }
    public static void Zero(int rc, string what) { if (rc != 0) throw new Win32Exception(rc, what + ": " + new Win32Exception(rc).Message + " (" + rc + ")"); }
    public static void Nt(int rc, string what) { if (rc != 0) Zero(RtlNtStatusToDosError(rc), what); }
    [DllImport("ntdll.dll")] public static extern int RtlNtStatusToDosError(int status);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    /// Below normal (0x4000): the many tries do not slow down your VPN app or anything else that runs here
    [DllImport("kernel32.dll")] public static extern bool SetPriorityClass(IntPtr p, int kind);

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct One { public int count; public long luid; public int attributes; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
    [DllImport("advapi32.dll")] static extern bool AdjustTokenPrivileges(IntPtr token, bool none, ref One now, int size, IntPtr was, IntPtr n);
    public static void Privilege(params string[] names) { foreach (string name in names) { var p = new One { count = 1, attributes = 2 }; LookupPrivilegeValue(null, name, out p.luid); using (var me = WindowsIdentity.GetCurrent(TokenAccessLevels.AdjustPrivileges | TokenAccessLevels.Query)) AdjustTokenPrivileges(me.Token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero); } }

    // ---------- tokens ----------
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool OpenProcessToken(IntPtr process, int access, out SafeFileHandle token);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool DuplicateTokenEx(SafeHandle from, int access, IntPtr security, int level, int type, out SafeFileHandle made);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(SafeHandle token, int what, ref int value, int size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CreateRestrictedToken(SafeHandle token, int flags, int without, IntPtr sids, int privileges, IntPtr luids, int only, IntPtr restrict, out SafeFileHandle made);
    public static void Session(SafeHandle token, int session) { Check(SetTokenInformation(token, 12, ref session, 4), "session of the token"); }
    /// Without privileges, and no longer counted among these groups: what Windows allows to one of them is then not allowed here.
    /// One privilege stays, which every program has: to pass through folders that are closed to it. Without it Windows tells no program the real path of a file,
    /// and the Claude app then takes no file and no folder. So what is closed has to be closed itself, and not only the door before it (see Doors.Nowhere)
    public static SafeFileHandle Less(SafeHandle token, params string[] groups) {
        var keep = new List<IntPtr>(); IntPtr list = Marshal.AllocHGlobal(16 * Math.Max(1, groups.Length)); keep.Add(list);
        for (int i = 0; i < groups.Length; i++) { IntPtr p = Pointer(new SecurityIdentifier(groups[i])); keep.Add(p); Marshal.WriteIntPtr(list, i * 16, p); Marshal.WriteInt64(list, i * 16 + 8, 0); }
        try { SafeFileHandle made; Check(CreateRestrictedToken(token, 1, groups.Length, list, 0, IntPtr.Zero, 0, IntPtr.Zero, out made), "smaller token"); return made; } finally { foreach (var k in keep) Marshal.FreeHGlobal(k); }
    }
    /// The same, but it may no longer pass through closed folders. (Only to compare: up to 4.1 Claude ran like that)
    public static SafeFileHandle Kept(SafeHandle token) { SafeFileHandle less; IntPtr pass = Marshal.AllocHGlobal(16); try { long luid; LookupPrivilegeValue(null, "SeChangeNotifyPrivilege", out luid); Marshal.WriteInt64(pass, luid); Marshal.WriteInt32(pass, 8, 0); Check(CreateRestrictedToken(token, 0, 0, IntPtr.Zero, 1, pass, 0, IntPtr.Zero, out less), "smaller token, folders"); return less; } finally { Marshal.FreeHGlobal(pass); } }
    public static IntPtr Pointer(SecurityIdentifier sid) { var b = new byte[sid.BinaryLength]; sid.GetBinaryForm(b, 0); IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }
    // ---------- how far Windows trusts a program ----------
    // Your programs have 8192 ("medium"). Whatever has less can neither type into them, nor send them messages, nor follow the keys you
    // press in them. It can also only write to what is marked with its own number or a lower one.
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(SafeHandle token, int what, IntPtr value, int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int SetNamedSecurityInfo(string name, int kind, int what, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    /// Waits until everything in a job is really gone: told to end, a program still needs a moment. Returns how many are left
    public static int Emptied(SafeHandle job, int time) { for (int t = 0; ; t += 50) { int left = Count(job); if (left <= 0 || t >= time) return left; System.Threading.Thread.Sleep(50); } }
    public static void Trust(SafeHandle token, int level) { IntPtr s = Pointer(new SecurityIdentifier("S-1-16-" + level)), p = Marshal.AllocHGlobal(16); try { Marshal.WriteIntPtr(p, s); Marshal.WriteInt64(p, 8, 0x20); Check(SetTokenInformation(token, 25, p, 16), "how far it is trusted"); } finally { Marshal.FreeHGlobal(s); Marshal.FreeHGlobal(p); } }
    /// Whether that number counts for files, the registry and so on (1: may not write to what has a higher one). For windows and keys it always does
    public static void Policy(SafeHandle token, int policy) { IntPtr p = Marshal.AllocHGlobal(4); try { Marshal.WriteInt32(p, policy); Check(SetTokenInformation(token, 27, p, 4), "what trust counts for"); } finally { Marshal.FreeHGlobal(p); } }
    /// A folder, or a part of the registry (USERS\...), that programs of this trust may write to, with everything below it. 0: as others
    public static void Mark(string name, bool registry, int level) {
        var sid = new SecurityIdentifier("S-1-16-" + (level == 0 ? 8192 : level)); var acl = new byte[28]; acl[0] = 2; acl[2] = 28; acl[4] = 1; acl[8] = 0x11; acl[9] = 3; acl[10] = 20; acl[12] = 1; sid.GetBinaryForm(acl, 16); if (level == 0) { acl = new byte[] { 2, 0, 8, 0, 0, 0, 0, 0 }; }
        IntPtr p = Marshal.AllocHGlobal(acl.Length); Marshal.Copy(acl, 0, p, acl.Length); try { Zero(SetNamedSecurityInfo(name, registry ? 4 : 1, 0x10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, p), "mark on " + name); } finally { Marshal.FreeHGlobal(p); }
    }
    /// The rights of Windows itself, from one of its own programs in this session. Needs an administrator
    public static SafeFileHandle System_() {
        Privilege("SeDebugPrivilege"); int here = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("winlogon").OrderBy(p => p.SessionId == here ? 0 : 1)) {
            IntPtr h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) continue; SafeFileHandle t, made; bool well = OpenProcessToken(h, 0xE, out t); CloseHandle(h); if (!well) continue;
            using (t) { Check(DuplicateTokenEx(t, 0x2000000, IntPtr.Zero, 2, 1, out made), "token of Windows"); return made; }
        }
        throw new Win32Exception(5, "no program of Windows could be asked");
    }
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(int access, bool inherit, int id);

    // ---------- starting ----------
    [StructLayout(LayoutKind.Sequential)] struct Made { public IntPtr process, thread; public int id, tid; }
    [StructLayout(LayoutKind.Sequential)] struct How { public int cb; public IntPtr r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdin, stdout, stderr, list; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessAsUser(SafeHandle token, string app, StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr environment, string folder, ref How si, out Made pi);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateProcessW")] static extern bool CreateProcess(string app, StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr environment, string folder, ref How si, out Made pi);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr what, IntPtr value, IntPtr size, IntPtr a, IntPtr b);
    [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(SafeHandle h, int mask, int flags);

    /// Starts a program with this token (null: with the rights of this program), in these jobs and perhaps in an AppContainer. `output`: where what it says goes, or null
    public static Started Start(SafeHandle token, string line, string folder, IDictionary<string, string> environment, SafeHandle[] jobs, SafeHandle output = null, SecurityIdentifier container = null, bool window = false) {
        var keep = new List<IntPtr>(); Func<int, IntPtr> room = n => { IntPtr p = Marshal.AllocHGlobal(n); keep.Add(p); return p; };
        IntPtr size = IntPtr.Zero; InitializeProcThreadAttributeList(IntPtr.Zero, 3, 0, ref size); IntPtr list = room((int)size); Check(InitializeProcThreadAttributeList(list, 3, 0, ref size), "list");
        Action<int, IntPtr, int> add = (what, value, n) => Check(UpdateProcThreadAttribute(list, 0, (IntPtr)what, value, (IntPtr)n, IntPtr.Zero, IntPtr.Zero), "attribute " + what.ToString("x"));
        try {
            if (jobs != null && jobs.Length > 0) { IntPtr j = room(IntPtr.Size * jobs.Length); for (int i = 0; i < jobs.Length; i++) Marshal.WriteIntPtr(j, i * IntPtr.Size, jobs[i].DangerousGetHandle()); add(0x2000D, j, IntPtr.Size * jobs.Length); }
            if (container != null) { IntPtr s = Pointer(container); keep.Add(s); IntPtr c = room(24); Marshal.WriteIntPtr(c, s); Marshal.WriteInt64(c, 8, 0); Marshal.WriteInt64(c, 16, 0); add(0x20009, c, 24); }
            var si = new How(); si.cb = Marshal.SizeOf(typeof(How)); si.list = list; si.desktop = Marshal.StringToHGlobalUni(@"winsta0\default"); keep.Add(si.desktop);
            if (output != null) { SetHandleInformation(output, 1, 1); IntPtr h = room(IntPtr.Size); Marshal.WriteIntPtr(h, output.DangerousGetHandle()); add(0x20002, h, IntPtr.Size); si.flags = 0x100; si.stdout = si.stderr = output.DangerousGetHandle(); }
            IntPtr block = Marshal.StringToHGlobalUni(string.Concat(environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Select(e => e.Key + "=" + e.Value + "\0")) + "\0"); keep.Add(block);
            Made p; int flags = 0x80400 | (window ? 0 : 0x08000000); Check(token == null ? CreateProcess(null, new StringBuilder(line), IntPtr.Zero, IntPtr.Zero, output != null, flags, block, folder, ref si, out p) : CreateProcessAsUser(token, null, new StringBuilder(line), IntPtr.Zero, IntPtr.Zero, output != null, flags, block, folder, ref si, out p), "start"); CloseHandle(p.thread);
            return new Started { Process = new SafeFileHandle(p.process, true), Id = p.id };
        } finally { DeleteProcThreadAttributeList(list); foreach (var k in keep) Marshal.FreeHGlobal(k); }
    }

    /// The simple way, which an administrator may use too
    public static Started With(SafeHandle token, string line, string folder, IDictionary<string, string> environment) {
        IntPtr block = Marshal.StringToHGlobalUni(string.Concat(environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Select(e => e.Key + "=" + e.Value + "\0")) + "\0"), desktop = Marshal.StringToHGlobalUni(@"winsta0\default");
        try { var si = new Plain { cb = Marshal.SizeOf(typeof(Plain)), desktop = desktop }; Made p; Check(CreateProcessWithToken(token, 0, null, new StringBuilder(line), 0x08000400, block, folder, ref si, out p), "start"); CloseHandle(p.thread); return new Started { Process = new SafeFileHandle(p.process, true), Id = p.id }; } finally { Marshal.FreeHGlobal(block); Marshal.FreeHGlobal(desktop); }
    }
    [StructLayout(LayoutKind.Sequential)] struct Plain { public int cb; public IntPtr r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdin, stdout, stderr; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateProcessWithTokenW")] static extern bool CreateProcessWithToken(SafeHandle token, int how, string app, StringBuilder line, int flags, IntPtr environment, string folder, ref Plain si, out Made pi);

    // ---------- jobs ----------
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(SafeHandle job, int what, byte[] value, int size);
    [DllImport("kernel32.dll")] public static extern bool TerminateJobObject(SafeHandle job, int code);
    /// Everything started in it stays in it and ends with it. `alone`: only the first program does. What that one starts is yours, and stays when it ends
    public static SafeFileHandle Job(bool alone = false) { var job = CreateJobObject(IntPtr.Zero, null); Check(!job.IsInvalid, "job"); var b = new byte[144]; BitConverter.GetBytes(alone ? 0x3000 : 0x2000).CopyTo(b, 16); Check(SetInformationJobObject(job, 9, b, 144), "job, its end"); return job; }

    /// Whatever is in it cannot sign you out, or change the screen's or Windows' settings
    public static void Limit(SafeHandle job, bool alone) {
        Check(SetInformationJobObject(job, 4, BitConverter.GetBytes(alone ? 0x99 : 0x98), 4), "job, its limits"); if (!alone) return;
        // `alone`: nor can it do anything with windows that are not its own, not even read them. Only with the taskbar, for its icon there
        foreach (string kind in new[] { "Shell_TrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland" }) { IntPtr w = FindWindow(kind, null); if (w == IntPtr.Zero) continue; UserHandleGrantAccess(w, job, true); EnumChildWindows(w, (c, x) => { UserHandleGrantAccess(c, job, true); return true; }, IntPtr.Zero); }
    }
    /// Everything in a job stands still, or goes on
    public static void Freeze(SafeHandle job, bool on) { var b = new byte[16]; b[0] = 1; b[4] = (byte)(on ? 1 : 0); Check(SetInformationJobObject(job, 18, b, 16), on ? "pausing" : "going on"); }
    /// Whether a program runs in it
    public static bool In(SafeHandle job, int id) { IntPtr p = OpenProcess(0x1000, false, id); if (p == IntPtr.Zero) return false; bool is_; bool ok = IsProcessInJob(p, job, out is_); CloseHandle(p); return ok && is_; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool IsProcessInJob(IntPtr p, SafeHandle job, out bool is_);
    /// How many programs run in it
    public static int Count(SafeHandle job) { var b = new byte[48]; int n; return QueryInformationJobObject(job, 1, b, 48, out n) ? BitConverter.ToInt32(b, 40) : 0; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool QueryInformationJobObject(SafeHandle job, int what, byte[] b, int size, out int n);
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Each f, IntPtr x);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UserHandleGrantAccess(IntPtr w, SafeHandle job, bool on);

    // ---------- permissions of anything that has a handle ----------
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeHandle h, int what, byte[] sd, int n, out int need);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(SafeHandle h, int what, byte[] sd);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr template);
    public static byte[] Security(SafeHandle h) { int n; GetKernelObjectSecurity(h, 4, null, 0, out n); var b = new byte[n]; return n > 0 && GetKernelObjectSecurity(h, 4, b, n, out n) ? b : null; }
    /// Whom something belongs to
    public static SecurityIdentifier Owner(SafeHandle h) { int n; GetKernelObjectSecurity(h, 1, null, 0, out n); var b = new byte[Math.Max(n, 1)]; return n > 0 && GetKernelObjectSecurity(h, 1, b, n, out n) ? new RawSecurityDescriptor(b, 0).Owner : null; }
    public static bool Owner(SafeHandle h, SecurityIdentifier sid) { var sd = new RawSecurityDescriptor(ControlFlags.SelfRelative, sid, null, null, null); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); return SetKernelObjectSecurity(h, 1, b); }
    /// What kind of device it is, as its driver says
    /// What a device says about itself. 0x100: Windows applies the device's own permissions to every file that is opened on it
    public static int Traits(SafeHandle h) { var io = new IntPtr[2]; var b = new int[2]; return NtQueryVolumeInformationFile(h, io, b, 8, 4) == 0 ? b[1] : 0; }
    public static int Device(SafeHandle h) { var io = new IntPtr[2]; var b = new int[2]; return NtQueryVolumeInformationFile(h, io, b, 8, 4) == 0 ? b[0] : 0; }
    [DllImport("ntdll.dll")] static extern int NtQueryVolumeInformationFile(SafeHandle h, [Out] IntPtr[] io, [Out] int[] b, int size, int what);
    public static bool Security(SafeHandle h, byte[] sd) { return SetKernelObjectSecurity(h, 4, sd); }
    [DllImport("ntdll.dll")] static extern int NtOpenFile(out SafeFileHandle h, int access, IntPtr attributes, IntPtr[] status, int share, int options);
    [DllImport("ntdll.dll")] static extern int NtOpenDirectoryObject(out SafeFileHandle h, int access, IntPtr attributes);
    [DllImport("ntdll.dll")] static extern int NtQueryDirectoryObject(SafeHandle h, IntPtr buffer, int size, bool one, bool again, ref int at, out int need);
    /// Something of the kernel by its own name, to change who may use it. Null if it is not there
    public static SafeFileHandle Object(string name, bool folder, bool change = true) { using (var n = new NtName(name)) { SafeFileHandle h; int rc = folder ? NtOpenDirectoryObject(out h, change ? 0x60001 : 1, n.At) : NtOpenFile(out h, 0x160000, n.At, new IntPtr[2], 7, 0x20); return rc < 0 ? null : h; } }
    public static SafeFileHandle Section(string name, int access = 0x60000) { using (var n = new NtName(name)) { SafeFileHandle h; return NtOpenSection(out h, access, n.At) < 0 ? null : h; } }
    /// A name that leads to another one
    public static SafeFileHandle Link(string name) { using (var n = new NtName(name)) { SafeFileHandle h; return NtOpenSymbolicLinkObject(out h, 0x60000, n.At) < 0 ? null : h; } }
    [DllImport("ntdll.dll")] static extern int NtOpenSymbolicLinkObject(out SafeFileHandle h, int access, IntPtr attributes);
    /// Opens something by its own name just to see what Windows says to that: 0, or why not
    public static int Tried(string name) { using (var n = new NtName(name)) { SafeFileHandle h; int rc = NtOpenFile(out h, 0x100080, n.At, new IntPtr[2], 7, 0x20); if (rc >= 0) h.Dispose(); return rc; } }
    [DllImport("ntdll.dll")] static extern int NtOpenSection(out SafeFileHandle h, int access, IntPtr attributes);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)] struct Found { public int attributes; public long a, b, c; public int high, low, r0, r1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string old; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindFirstFile(string what, out Found f);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFile(IntPtr h, out Found f);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
    /// The names under which programs on this PC can be talked to (named pipes)
    public static List<string> Pipes() { var all = new List<string>(); Found f; IntPtr h = FindFirstFile(@"\\.\pipe\*", out f); if (h == (IntPtr)(-1)) return all; do all.Add(f.name); while (FindNextFile(h, out f)); FindClose(h); return all; }
    /// What is in a folder of the kernel: name and kind
    public static List<KeyValuePair<string, string>> Objects(string folder) {
        var all = new List<KeyValuePair<string, string>>(); using (var h = Object(folder, true, false)) { if (h == null) return all; IntPtr p = Marshal.AllocHGlobal(4096); int at = 0, need;
            try { while (NtQueryDirectoryObject(h, p, 4096, true, false, ref at, out need) == 0) all.Add(new KeyValuePair<string, string>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 8), (ushort)Marshal.ReadInt16(p) / 2), Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 24), (ushort)Marshal.ReadInt16(p, 16) / 2))); } finally { Marshal.FreeHGlobal(p); } }
        return all;
    }
    /// The same permissions, with this refused to one account at the very front (0: as before), `below`: also for what is made below later; `later`: only for that. Null: nothing to change
    /// The same permissions, with `sid` allowed this one thing here and nothing below, or no longer. Null: it is so already
    public static byte[] Allow(byte[] was, SecurityIdentifier sid, int access) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return null; var before = new byte[acl.BinaryLength]; acl.GetBinaryForm(before, 0);
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid && a.AceQualifier == AceQualifier.AccessAllowed && a.AceFlags == AceFlags.None) acl.RemoveAce(i); }
        if (access != 0) { int at = 0; while (at < acl.Count && (acl[at].AceFlags & AceFlags.Inherited) == 0) at++; acl.InsertAce(at, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, access, sid, false, null)); }
        return Changed(sd, before);
    }
    public static byte[] Changed(RawSecurityDescriptor sd, byte[] before) {
        var acl = sd.DiscretionaryAcl; var after = new byte[acl.BinaryLength]; acl.GetBinaryForm(after, 0); if (before != null && before.SequenceEqual(after)) return null;
        // without being asked to, Windows forgets that the rest came from the folder above
        if ((sd.ControlFlags & ControlFlags.DiscretionaryAclAutoInherited) != 0) sd.SetFlags(sd.ControlFlags | ControlFlags.DiscretionaryAclAutoInheritRequired); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); return b;
    }
    /// Whether two permissions say the same, apart from what is refused to `sid`
    public static bool Same(byte[] a, byte[] b, SecurityIdentifier sid) { Func<byte[], string> text = x => new RawSecurityDescriptor(Refuse(x, sid, 0) ?? x, 0).GetSddlForm(AccessControlSections.All); return text(a) == text(b); }
    public static byte[] Refuse(byte[] was, SecurityIdentifier sid, int access, bool below = false, bool later = false) {
        var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; byte[] before = null; if (acl != null) { before = new byte[acl.BinaryLength]; acl.GetBinaryForm(before, 0); } else { if (access == 0) return null; acl = new RawAcl(2, 2); acl.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x1F01FF, new SecurityIdentifier("S-1-1-0"), false, null)); sd.DiscretionaryAcl = acl; sd.SetFlags(sd.ControlFlags | ControlFlags.DiscretionaryAclPresent); }
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid && a.AceQualifier == AceQualifier.AccessDenied) acl.RemoveAce(i); }
        if (access != 0) acl.InsertAce(0, new CommonAce(later && below ? AceFlags.ContainerInherit | AceFlags.InheritOnly : later ? AceFlags.ContainerInherit | AceFlags.ObjectInherit | AceFlags.InheritOnly | AceFlags.NoPropagateInherit : below ? AceFlags.ContainerInherit : AceFlags.None, AceQualifier.AccessDenied, access, sid, false, null));
        return Changed(sd, before);
    }
}

class Started : IDisposable {
    public SafeFileHandle Process; public int Id;
    public bool Wait(int ms) { return WaitForSingleObject(Process, ms) == 0; }
    public int Code { get { int c; GetExitCodeProcess(Process, out c); return c; } }
    public void Dispose() { Process.Dispose(); }
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(SafeHandle h, int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeHandle h, out int code);
}

/// A name in the form the kernel takes it: an OBJECT_ATTRIBUTES around a UNICODE_STRING. (From Claude Cage)
class NtName : IDisposable {
    readonly IntPtr text, name, attributes; public IntPtr At { get { return attributes; } }
    public NtName(string s) {
        text = Marshal.StringToHGlobalUni(s); name = Marshal.AllocHGlobal(16); attributes = Marshal.AllocHGlobal(48); for (int i = 0; i < 16; i += 4) Marshal.WriteInt32(name, i, 0); for (int i = 0; i < 48; i += 4) Marshal.WriteInt32(attributes, i, 0);
        Marshal.WriteInt16(name, (short)(s.Length * 2)); Marshal.WriteInt16(name, 2, (short)(s.Length * 2 + 2)); Marshal.WriteIntPtr(name, 8, text); Marshal.WriteInt32(attributes, 48); Marshal.WriteIntPtr(attributes, 16, name); Marshal.WriteInt32(attributes, 24, 0x40);
    }
    public void Dispose() { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(attributes); }
}
