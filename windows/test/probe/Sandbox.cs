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
    /// Creates the identity on first use. It belongs to your account and needs no administrator.
    public Sandbox(string name) {
        IntPtr sid;
        int rc = CreateAppContainerProfile(name, "Claude Cage", "Commands that Claude runs on Windows", null, 0, out sid);
        if (rc == unchecked((int)0x800700B7)) rc = DeriveAppContainerSidFromAppContainerName(name, out sid);
        if (rc != 0) throw new Win32Exception(rc);
        Sid = new SecurityIdentifier(sid); FreeSid(sid);
    }
    public static void Forget(string name) { DeleteAppContainerProfile(name); }

    public static IntPtr Capability(string name) {
        if (name.StartsWith("S-1-")) { var s = new SecurityIdentifier(name); var b = new byte[s.BinaryLength]; s.GetBinaryForm(b, 0); IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }
        IntPtr groups, sids; int g, n;
        if (!DeriveCapabilitySidsFromName(name, out groups, out g, out sids, out n)) throw new Win32Exception();
        return Marshal.ReadIntPtr(sids);
    }

    /// `bare`: leave out even what every store app may see. `can`: capabilities by name. `Outer`: a job to be in as well.
    public int Ui = 0xFF; public IntPtr Outer; public string Desktop;
    public Started Start(string commandLine, string folder, IDictionary<string, string> environment, SafeHandle[] stdio, IntPtr console, bool bare, params string[] can) {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        var limits = new byte[IntPtr.Size == 8 ? 144 : 112]; BitConverter.GetBytes(0x2000).CopyTo(limits, 16);      // ends with goldcage.exe
        SetInformationJobObject(job, 9, limits, limits.Length);
        SetInformationJobObject(job, 4, BitConverter.GetBytes(Ui), 4);        // no clipboard, other windows, desktops, settings or signing out
        var keep = new List<IntPtr>(); Func<int, IntPtr> room = n => { IntPtr p = Marshal.AllocHGlobal(n); keep.Add(p); return p; };
        IntPtr size = IntPtr.Zero; InitializeProcThreadAttributeList(IntPtr.Zero, 5, 0, ref size); IntPtr list = room((int)size);
        if (!InitializeProcThreadAttributeList(list, 5, 0, ref size)) throw new Win32Exception();
        try {
            var sid = new byte[Sid.BinaryLength]; Sid.GetBinaryForm(sid, 0); IntPtr me = room(sid.Length); Marshal.Copy(sid, 0, me, sid.Length);
            int step = IntPtr.Size * 2; IntPtr caps = room(Math.Max(1, can.Length) * step);
            for (int i = 0; i < can.Length; i++) { Marshal.WriteIntPtr(caps, i * step, Capability(can[i])); Marshal.WriteInt32(caps, i * step + IntPtr.Size, 4); Marshal.WriteInt32(caps, i * step + IntPtr.Size + 4, 0); }
            IntPtr security = room(IntPtr.Size * 2 + 8); Marshal.WriteIntPtr(security, me); Marshal.WriteIntPtr(security, IntPtr.Size, can.Length > 0 ? caps : IntPtr.Zero); Marshal.WriteInt32(security, IntPtr.Size * 2, can.Length); Marshal.WriteInt32(security, IntPtr.Size * 2 + 4, 0);
            Action<int, IntPtr, int> add = (what, value, n) => { if (!UpdateProcThreadAttribute(list, 0, (IntPtr)what, value, (IntPtr)n, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception(); };
            add(0x20009, security, IntPtr.Size * 2 + 8);
            var both = new[] { Outer, job }.Where(j => j != IntPtr.Zero).ToArray(); IntPtr jobs = room(IntPtr.Size * both.Length); for (int i = 0; i < both.Length; i++) Marshal.WriteIntPtr(jobs, i * IntPtr.Size, both[i]); add(0x2000D, jobs, IntPtr.Size * both.Length);
            if (bare) { IntPtr one = room(4); Marshal.WriteInt32(one, 1); add(0x2000F, one, 4); }
            var si = new StartupInfoEx(); si.cb = Marshal.SizeOf(typeof(StartupInfoEx)); si.list = list; if (Desktop != null) { si.desktop = Marshal.StringToHGlobalUni(Desktop); keep.Add(si.desktop); }
            if (console != IntPtr.Zero) { add(0x20016, console, IntPtr.Size); si.flags = 0x100; }
            else {
                si.flags = 0x100; si.stdin = stdio[0].DangerousGetHandle(); si.stdout = stdio[1].DangerousGetHandle(); si.stderr = stdio[2].DangerousGetHandle();
                var three = new[] { si.stdin, si.stdout, si.stderr }.Distinct().ToArray(); IntPtr handles = room(IntPtr.Size * three.Length);
                for (int i = 0; i < three.Length; i++) { SetHandleInformation(three[i], 1, 1); Marshal.WriteIntPtr(handles, i * IntPtr.Size, three[i]); }
                add(0x20002, handles, IntPtr.Size * three.Length);
            }
            IntPtr block = Marshal.StringToHGlobalUni(string.Concat(environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Select(e => e.Key + "=" + e.Value + "\0")) + "\0"); keep.Add(block);
            ProcessInformation p;
            if (!CreateProcess(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, console == IntPtr.Zero, 0x80000 | 0x400 | (console == IntPtr.Zero ? 0x08000000 : 0), block, folder, ref si, out p)) throw new Win32Exception();
            CloseHandle(p.thread);
            return new Started { Process = new SafeFileHandle(p.process, true), Job = new SafeFileHandle(job, true) };
        } catch { CloseHandle(job); throw; } finally { DeleteProcThreadAttributeList(list); foreach (var k in keep) Marshal.FreeHGlobal(k); }
    }

    // ---------- Windows ----------
    [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr process, thread; public int id, tid; }
    [StructLayout(LayoutKind.Sequential)] struct StartupInfoEx { public int cb; public IntPtr r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdin, stdout, stderr, list; }
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int CreateAppContainerProfile(string name, string title, string about, IntPtr[] caps, int count, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int DeleteAppContainerProfile(string name);
    [DllImport("kernelbase.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeriveCapabilitySidsFromName(string name, out IntPtr groups, out int groupCount, out IntPtr sids, out int count);
    [DllImport("advapi32.dll")] static extern IntPtr FreeSid(IntPtr sid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string app, StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr environment, string folder, ref StartupInfoEx si, out ProcessInformation pi);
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
    public void Kill() { if (Job != null) TerminateJobObject(Job, 1); else TerminateProcess(Process, 1); }       // with a job: and everything it started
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
    /// A screen that nobody sees. Programs want one even if they show nothing, and yours is closed to the sandbox.
    public static string Desktop(SecurityIdentifier sid) {
        var sd = new RawSecurityDescriptor("D:(A;;GA;;;" + WindowsIdentity.GetCurrent().User.Value + ")(A;;GA;;;" + sid.Value + ")"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0);
        IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); var sa = new SecurityAttributes { n = Marshal.SizeOf(typeof(SecurityAttributes)), sd = p };
        IntPtr station = CreateWindowStation(null, 0, 0x37F | 0x60000, ref sa); if (station == IntPtr.Zero) throw new Win32Exception(); if (!SetProcessWindowStation(station)) throw new Win32Exception();
        if (CreateDesktop("Default", null, IntPtr.Zero, 0, 0x1FF | 0x60000, ref sa) == IntPtr.Zero) throw new Win32Exception();
        var name = new StringBuilder(200); int n; if (!GetUserObjectInformation(station, 2, name, 400, out n)) throw new Win32Exception(); return name + "\\Default";
    }
    [StructLayout(LayoutKind.Sequential)] struct SecurityAttributes { public int n; public IntPtr sd; public int inherit; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowStation(string name, int flags, int access, ref SecurityAttributes sa);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetProcessWindowStation(IntPtr station);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string name, string device, IntPtr mode, int flags, int access, ref SecurityAttributes sa);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetUserObjectInformation(IntPtr h, int what, StringBuilder value, int size, out int need);

    static void Name(string name, string target) { if (!DefineDosDevice(1 | 8, name, target)) throw new Win32Exception(); }

    /// Starts a program in a new one. The three handles are its input, output and errors.
    public static Started Start(string commandLine, params SafeHandle[] stdio) {
        var si = new StartupInfo { flags = 0x100, stdin = stdio[0].DangerousGetHandle(), stdout = stdio[1].DangerousGetHandle(), stderr = stdio[2].DangerousGetHandle() }; si.cb = Marshal.SizeOf(typeof(StartupInfo)); ProcessInformation p;
        // "for the network only": Windows does not check this name, and the programs in there have none of your own network logins
        IntPtr mine = Marshal.StringToHGlobalUni(string.Concat(Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().OrderBy(e => (string)e.Key, StringComparer.OrdinalIgnoreCase).Select(e => e.Key + "=" + e.Value + "\0")) + "\0");
        try { if (!CreateProcessWithLogonW("claude-cage", ".", "none", 2, null, new StringBuilder(commandLine), 0x08000400, mine, Environment.SystemDirectory, ref si, out p)) { var e = new Win32Exception(); throw e.NativeErrorCode == 1058 ? new Win32Exception(1058, "Windows' service \"Secondary Logon\" is switched off, and native commands need it.") : e; } } finally { Marshal.FreeHGlobal(mine); }
        CloseHandle(p.thread); return new Started { Process = new SafeFileHandle(p.process, true) };
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInformation { public IntPtr process, thread; public int id, tid; }
    [StructLayout(LayoutKind.Sequential)] struct StartupInfo { public int cb; public IntPtr r1, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, r2; public IntPtr r3, stdin, stdout, stderr; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessWithLogonW(string user, string domain, string password, int how, string app, StringBuilder line, int flags, IntPtr environment, string folder, ref StartupInfo si, out ProcessInformation pi);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DefineDosDevice(int flags, string name, string target);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}

/// A name in the form the kernel takes it: an OBJECT_ATTRIBUTES around a UNICODE_STRING.
class NtName : IDisposable {
    readonly IntPtr text, name, attributes;
    public IntPtr At { get { return attributes; } }
    public IntPtr Text { get { return name; } }
    public NtName(string s, IntPtr root = default(IntPtr)) {
        text = Marshal.StringToHGlobalUni(s ?? ""); name = Marshal.AllocHGlobal(16); attributes = Marshal.AllocHGlobal(48); int length = (s ?? "").Length * 2;
        for (int i = 0; i < 16; i += 4) Marshal.WriteInt32(name, i, 0); for (int i = 0; i < 48; i += 4) Marshal.WriteInt32(attributes, i, 0);
        Marshal.WriteInt16(name, (short)length); Marshal.WriteInt16(name, 2, (short)(length + 2)); Marshal.WriteIntPtr(name, IntPtr.Size, text);
        Marshal.WriteInt32(attributes, 6 * IntPtr.Size); Marshal.WriteIntPtr(attributes, IntPtr.Size, root); if (s != null) Marshal.WriteIntPtr(attributes, 2 * IntPtr.Size, name); Marshal.WriteInt32(attributes, 3 * IntPtr.Size, 0x40);
    }
    public void Dispose() { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(attributes); }
}
