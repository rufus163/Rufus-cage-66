// Runs a program on Windows itself, but in an AppContainer: the sandbox Windows uses for its own store apps and browsers. It can
// open only what was opened to it by name, has no network, and sits in a job without access to the clipboard or other windows.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

class Sandbox {
    // ---------- who the programs are ----------
    public readonly SecurityIdentifier Sid;
    static readonly Dictionary<string, SecurityIdentifier> known = new Dictionary<string, SecurityIdentifier>();
    /// Creates the identity on first use. It belongs to your account and needs no administrator. One at a time: Windows fails when two do it at once.
    public Sandbox(string name) {
        lock (known) if (!known.TryGetValue(name, out Sid)) {
            IntPtr sid;
            int rc = CreateAppContainerProfile(name, "Claude Cage", "Commands that Claude runs on Windows", null, 0, out sid);
            if (rc == unchecked((int)0x800700B7)) rc = DeriveAppContainerSidFromAppContainerName(name, out sid);
            if (rc != 0) throw new Win32Exception(rc);
            known[name] = Sid = new SecurityIdentifier(sid); FreeSid(sid);
        }
    }
    public static void Forget(string name) { lock (known) known.Remove(name); DeleteAppContainerProfile(name); }

    public static IntPtr Capability(string name) {
        if (name.StartsWith("S-1-")) { var s = new SecurityIdentifier(name); var b = new byte[s.BinaryLength]; s.GetBinaryForm(b, 0); IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }
        IntPtr groups, sids; int g, n;
        if (!DeriveCapabilitySidsFromName(name, out groups, out g, out sids, out n)) throw new Win32Exception();
        return Marshal.ReadIntPtr(sids);
    }

    /// `bare`: leave out even what every store app may see. `can`: capabilities by name. `network`: the job that puts them in one, see Network.cs.
    public Started Start(string commandLine, string folder, IDictionary<string, string> environment, SafeHandle[] stdio, IntPtr console, bool bare, SafeHandle network, params string[] can) {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        var limits = new byte[IntPtr.Size == 8 ? 144 : 112]; BitConverter.GetBytes(0x2000).CopyTo(limits, 16);      // ends with goldcage.exe
        SetInformationJobObject(job, 9, limits, limits.Length);
        SetInformationJobObject(job, 4, BitConverter.GetBytes((Without & 16) != 0 ? 0 : 0xFF), 4);        // no clipboard, other windows, desktops, settings or signing out
        var keep = new List<IntPtr>(); Func<int, IntPtr> room = n => { IntPtr p = Marshal.AllocHGlobal(n); keep.Add(p); return p; };
        IntPtr size = IntPtr.Zero; InitializeProcThreadAttributeList(IntPtr.Zero, 5, 0, ref size); IntPtr list = room((int)size);
        if (!InitializeProcThreadAttributeList(list, 5, 0, ref size)) throw new Win32Exception();
        try {
            var sid = new byte[Sid.BinaryLength]; Sid.GetBinaryForm(sid, 0); IntPtr me = room(sid.Length); Marshal.Copy(sid, 0, me, sid.Length);
            int step = IntPtr.Size * 2; IntPtr caps = room(Math.Max(1, can.Length) * step);
            for (int i = 0; i < can.Length; i++) { Marshal.WriteIntPtr(caps, i * step, Capability(can[i])); Marshal.WriteInt32(caps, i * step + IntPtr.Size, 4); Marshal.WriteInt32(caps, i * step + IntPtr.Size + 4, 0); }
            IntPtr security = room(IntPtr.Size * 2 + 8); Marshal.WriteIntPtr(security, me); Marshal.WriteIntPtr(security, IntPtr.Size, can.Length > 0 ? caps : IntPtr.Zero); Marshal.WriteInt32(security, IntPtr.Size * 2, can.Length); Marshal.WriteInt32(security, IntPtr.Size * 2 + 4, 0);
            Action<int, IntPtr, int> add = (what, value, n) => { if (!UpdateProcThreadAttribute(list, 0, (IntPtr)what, value, (IntPtr)n, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception(); };
            if ((Without & 8) == 0) add(0x20009, security, IntPtr.Size * 2 + 8);
            var both = network == null || (Without & 1) != 0 ? new[] { job } : new[] { network.DangerousGetHandle(), job }; IntPtr jobs = room(IntPtr.Size * both.Length); for (int i = 0; i < both.Length; i++) Marshal.WriteIntPtr(jobs, i * IntPtr.Size, both[i]); add(0x2000D, jobs, IntPtr.Size * both.Length);
            if (bare && (Without & 12) == 0) { IntPtr one = room(4); Marshal.WriteInt32(one, 1); add(0x2000F, one, 4); }
            var si = new StartupInfoEx(); si.cb = Marshal.SizeOf(typeof(StartupInfoEx)); si.list = list;
            if (console != IntPtr.Zero) { add(0x20016, console, IntPtr.Size); si.flags = 0x100; }
            else {
                si.flags = 0x100; si.stdin = stdio[0].DangerousGetHandle(); si.stdout = stdio[1].DangerousGetHandle(); si.stderr = stdio[2].DangerousGetHandle();
                var three = new[] { si.stdin, si.stdout, si.stderr }.Distinct().ToArray(); IntPtr handles = room(IntPtr.Size * three.Length);
                for (int i = 0; i < three.Length; i++) { SetHandleInformation(three[i], 1, 1); Marshal.WriteIntPtr(handles, i * IntPtr.Size, three[i]); }
                add(0x20002, handles, IntPtr.Size * three.Length);
            }
            IntPtr block = Marshal.StringToHGlobalUni(string.Concat(environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Select(e => e.Key + "=" + e.Value + "\0")) + "\0"); keep.Add(block);
            ProcessInformation p;
            using (var account = Token()) if (!CreateProcessAsUser(account, null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, console == IntPtr.Zero, 0x80000 | 0x400 | (console == IntPtr.Zero ? 0x08000000 : 0), block, folder, ref si, out p)) throw new Win32Exception();
            CloseHandle(p.thread); Share();
            return new Started { Process = new SafeFileHandle(p.process, true), Job = new SafeFileHandle(job, true) };
        } catch { CloseHandle(job); throw; } finally { DeleteProcThreadAttributeList(list); foreach (var k in keep) Marshal.FreeHGlobal(k); }
    }

    /// Windows makes a place for the names of the sandbox's own events and such, and only for the logon session that comes first (see Session
    /// below). This lets you use it from your others, or nothing more would start in the sandbox.
    void Share() {
        var me = WindowsIdentity.GetCurrent().User; string place = @"\Sessions\" + System.Diagnostics.Process.GetCurrentProcess().SessionId + @"\AppContainerNamedObjects\" + Sid.Value;
        foreach (string s in new[] { "", @"\RPC Control" }) { SafeFileHandle h; if (Doors.Directory_(place + s, 0x60000, out h) == 0) using (h) Doors.Object(h, place + s, me, 0xF000F); }
        foreach (string s in new[] { @"\Local", @"\Global", @"\Session" }) { SafeFileHandle h; using (var o = new NtName(place + s)) if (NtOpenSymbolicLinkObject(out h, 0x60000, o.At) == 0) using (h) Doors.Object(h, place + s, me, 0xF0001); }
    }
    [DllImport("ntdll.dll")] static extern int NtOpenSymbolicLinkObject(out SafeFileHandle h, int access, IntPtr attributes);

    /// Your account without its privileges, with the mark (see Session.Mark).
    public static int Without;
    static SafeFileHandle Token() {
        SafeFileHandle mine, made; if (!OpenProcessToken(GetCurrentProcess(), 0x8B, out mine)) throw new Win32Exception();
        using (mine) if (!CreateRestrictedToken(mine, (Without & 2) != 0 ? 0 : 1, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, out made)) throw new Win32Exception(); return made;
    }

    // ---------- Windows ----------
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out SafeFileHandle token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CreateRestrictedToken(SafeHandle token, int flags, int without, IntPtr sids, int privileges, IntPtr luids, int only, IntPtr restrict, out SafeFileHandle made);
    [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr process, thread; public int id, tid; }
    [StructLayout(LayoutKind.Sequential)] struct StartupInfoEx { public int cb; public IntPtr r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdin, stdout, stderr, list; }
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int CreateAppContainerProfile(string name, string title, string about, IntPtr[] caps, int count, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int DeleteAppContainerProfile(string name);
    [DllImport("kernelbase.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeriveCapabilitySidsFromName(string name, out IntPtr groups, out int groupCount, out IntPtr sids, out int count);
    [DllImport("advapi32.dll")] static extern IntPtr FreeSid(IntPtr sid);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessAsUser(SafeHandle token, string app, StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr environment, string folder, ref StartupInfoEx si, out ProcessInformation pi);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr what, IntPtr value, IntPtr size, IntPtr a, IntPtr b);
    [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int what, byte[] value, int size);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}

class Started : IDisposable {
    public SafeFileHandle Process, Job;
    public bool Wait(int ms) { return WaitForSingleObject(Process, ms) == 0; }
    public int Code { get { int c; GetExitCodeProcess(Process, out c); return c; } }
    public void Kill() { try { if (Job != null) TerminateJobObject(Job, 1); else TerminateProcess(Process, 1); } catch (ObjectDisposedException) { } }       // with a job: and everything it started
    public void Dispose() { Process.Dispose(); if (Job != null) Job.Dispose(); }
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(SafeFileHandle job, int code);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(SafeFileHandle process, int code);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(SafeFileHandle h, int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeFileHandle h, out int code);
}

/// A logon session of its own, still as you: names of drives and devices made in it exist only there, for every program started there.
static class Session {
    /// The shared folder as a drive, so programs need not see their way to it. And pipes have to be made in a place of the sandbox's
    /// own; programs that do not know that ask for \\.\pipe\name.
    public static void Names(string drive, string folder) { Name(drive, (@"\??\" + folder).TrimEnd('\\')); Name("pipe", @"\Device\NamedPipe\LOCAL"); }
    /// A link in the session's own list of names, gone with this program. Not with DefineDosDevice: that may change names for the whole PC.
    static void Name(string name, string target) {
        using (var here = new NtName(@"\??\" + name, IntPtr.Zero, "D:P(A;;GR;;;WD)(A;;GR;;;AC)(A;;GR;;;S-1-15-2-2)(A;;GA;;;" + WindowsIdentity.GetCurrent().User.Value + ")")) using (var there = new NtName(target)) {
            SafeFileHandle h; int rc = NtCreateSymbolicLinkObject(out h, 0xF0001, here.At, there.Text); if (rc != 0) throw new Win32Exception(RtlNtStatusToDosError(rc)); links.Add(h);
        }
    }
    static readonly List<SafeFileHandle> links = new List<SafeFileHandle>();

    /// Starts a program in a new one. The three handles are its input, output and errors.
    public static Started Start(string commandLine, params SafeHandle[] stdio) {
        var si = new StartupInfo { flags = 0x100, stdin = stdio[0].DangerousGetHandle(), stdout = stdio[1].DangerousGetHandle(), stderr = stdio[2].DangerousGetHandle() }; si.cb = Marshal.SizeOf(typeof(StartupInfo)); ProcessInformation p;
        // "for the network only": Windows does not check this name, and the programs in there have none of your own network logins
        IntPtr mine = Marshal.StringToHGlobalUni(string.Concat(Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().OrderBy(e => (string)e.Key, StringComparer.OrdinalIgnoreCase).Select(e => e.Key + "=" + e.Value + "\0")) + "\0");
        try { if (!CreateProcessWithLogonW("claude-cage", ".", "none", 2, null, new StringBuilder(commandLine), 0x08000400, mine, Environment.SystemDirectory, ref si, out p)) { var e = new Win32Exception(); throw e.NativeErrorCode == 1058 ? new Win32Exception(1058, "Windows' service \"Secondary Logon\" is switched off, and native commands need it.") : e; } } finally { Marshal.FreeHGlobal(mine); }
        CloseHandle(p.thread); return new Started { Process = new SafeFileHandle(p.process, true) };
    }

    // ---------- the mark ----------
    // Some things Windows shows to every sandbox, and it ignores rules that refuse something to a sandbox by its SID. It heeds rules about
    // what is written on a program's account, though, and only Windows itself can write there. So a goldcage.exe that is about to start
    // programs in the sandbox asks for the mark, and goldcage.exe as SYSTEM writes it on that one. Whatever it starts has it too, and can
    // neither remove nor change it. Doors.cs and Ports.cs refuse things to those that have it.
    static string Name(SecurityIdentifier sid) { return "CLAUDECAGE://" + string.Join("-", sid.Value.Split('-').Skip(4)); }
    static string Question(SecurityIdentifier sid, int id) { return @"Global\ClaudeCage " + sid.Value + " mark " + id; }
    static readonly HashSet<string> marked = new HashSet<string>();
    public static bool Has(SecurityIdentifier sid) { lock (marked) return marked.Contains(sid.Value); }
    public static void Marked(SecurityIdentifier sid) {
        lock (marked) {
            if (marked.Contains(sid.Value)) return;
            using (var answer = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, Question(sid, System.Diagnostics.Process.GetCurrentProcess().Id))) { Doors.Again(); if (!answer.WaitOne(60000)) throw new Problem("Windows' task \"" + Doors.Task + "\" did not answer. Try: goldcage native on"); }
            marked.Add(sid.Value);
        }
    }
    /// As SYSTEM: writes it on those that ask. It only ever takes something away, and nobody can have it written on a program of someone else's.
    public static void Mark(SecurityIdentifier sid) {
        Doors.Privilege("SeTcbPrivilege");
        foreach (var x in System.Diagnostics.Process.GetProcessesByName("goldcage")) using (x) {
            System.Threading.EventWaitHandle answer; try { if (!System.Threading.EventWaitHandle.TryOpenExisting(Question(sid, x.Id), EventWaitHandleRights.ReadPermissions | EventWaitHandleRights.Modify, out answer)) continue; } catch (UnauthorizedAccessException) { continue; }
            using (answer) {
                SafeFileHandle token; try { if (!OpenProcessToken(x.Handle, 0x8A, out token)) throw new Win32Exception(); } catch (InvalidOperationException) { continue; }       // it ended meanwhile
                using (token) using (var who = new WindowsIdentity(token.DangerousGetHandle())) {
                    if (!answer.GetAccessControl().GetOwner(typeof(SecurityIdentifier)).Equals(who.Owner)) continue;
                    int rc = Write(token, Name(sid)); if (rc != 0) throw new Win32Exception(RtlNtStatusToDosError(rc)); answer.Set();
                }
            }
        }
    }
    static int Write(SafeHandle token, string name) {
        IntPtr text = Marshal.StringToHGlobalUni(name), all = Marshal.AllocHGlobal(96); for (int i = 0; i < 96; i++) Marshal.WriteByte(all, i, 0);
        try {
            IntPtr info = all, one = IntPtr.Add(all, 16), value = IntPtr.Add(all, 56), how = IntPtr.Add(all, 64), both = IntPtr.Add(all, 72);
            Marshal.WriteInt16(info, 1); Marshal.WriteInt32(info, 4, 1); Marshal.WriteIntPtr(info, 8, one);                // version 1, one of them
            Marshal.WriteInt16(one, (short)(name.Length * 2)); Marshal.WriteInt16(one, 2, (short)(name.Length * 2 + 2)); Marshal.WriteIntPtr(one, 8, text); Marshal.WriteInt16(one, 16, 2); Marshal.WriteInt32(one, 24, 1); Marshal.WriteIntPtr(one, 32, value);       // its name, a number, one of those
            Marshal.WriteInt64(value, 1); Marshal.WriteInt32(how, 4); Marshal.WriteIntPtr(both, info); Marshal.WriteIntPtr(both, 8, how);      // 4: in the place of one with that name
            return NtSetInformationToken(token, 39, both, 16);
        } finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(all); }
    }
    /// The rule: everyone, if the mark is there. In SDDL: (XD;;...;;;WD;(Exists CLAUDECAGE://...))
    public static CommonAce Refuse(SecurityIdentifier sid, int access, AceFlags flags) { return new CommonAce(flags, AceQualifier.AccessDenied, access, new SecurityIdentifier(WellKnownSidType.WorldSid, null), true, When(sid)); }
    public static bool Refuses(GenericAce a, SecurityIdentifier sid) { var c = a as CommonAce; return c != null && c.IsCallback && (c.GetOpaque() ?? new byte[0]).SequenceEqual(When(sid)); }
    static byte[] When(SecurityIdentifier sid) {
        var name = Encoding.Unicode.GetBytes(Name(sid)); var b = new byte[(4 + 1 + 4 + name.Length + 1 + 3) / 4 * 4];
        Encoding.ASCII.GetBytes("artx").CopyTo(b, 0); b[4] = 0xF8; BitConverter.GetBytes(name.Length).CopyTo(b, 5); name.CopyTo(b, 9); b[9 + name.Length] = 0x87; return b;       // something of the program's own, by name, that exists
    }
    [DllImport("ntdll.dll")] static extern int NtSetInformationToken(SafeHandle token, int what, IntPtr value, int size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out SafeFileHandle token);

    [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr process, thread; public int id, tid; }
    [StructLayout(LayoutKind.Sequential)] struct StartupInfo { public int cb; public IntPtr r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdin, stdout, stderr; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessWithLogonW(string user, string domain, string password, int how, string app, StringBuilder line, int flags, IntPtr environment, string folder, ref StartupInfo si, out ProcessInformation pi);
    [DllImport("ntdll.dll")] static extern int NtCreateSymbolicLinkObject(out SafeFileHandle h, int access, IntPtr attributes, IntPtr target);
    [DllImport("ntdll.dll")] static extern int RtlNtStatusToDosError(int status);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}

/// A name in the form the kernel takes it: an OBJECT_ATTRIBUTES around a UNICODE_STRING.
class NtName : IDisposable {
    readonly IntPtr text, name, attributes;
    public IntPtr At { get { return attributes; } }
    public IntPtr Text { get { return name; } }
    readonly IntPtr security;
    public NtName(string s, IntPtr root = default(IntPtr), string permissions = null, int kind = 0) {
        text = Marshal.StringToHGlobalUni(s ?? ""); name = Marshal.AllocHGlobal(16); attributes = Marshal.AllocHGlobal(48); int length = (s ?? "").Length * 2;
        for (int i = 0; i < 16; i += 4) Marshal.WriteInt32(name, i, 0); for (int i = 0; i < 48; i += 4) Marshal.WriteInt32(attributes, i, 0);
        Marshal.WriteInt16(name, (short)length); Marshal.WriteInt16(name, 2, (short)(length + 2)); Marshal.WriteIntPtr(name, IntPtr.Size, text);
        Marshal.WriteInt32(attributes, 6 * IntPtr.Size); Marshal.WriteIntPtr(attributes, IntPtr.Size, root); if (s != null) Marshal.WriteIntPtr(attributes, 2 * IntPtr.Size, name); Marshal.WriteInt32(attributes, 3 * IntPtr.Size, 0x40 | kind);
        if (permissions == null) return; var sd = new RawSecurityDescriptor(permissions); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); security = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, security, b.Length); Marshal.WriteIntPtr(attributes, 4 * IntPtr.Size, security);
    }
    public void Dispose() { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(attributes); Marshal.FreeHGlobal(security); }
}
