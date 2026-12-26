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

class Sandbox : IDisposable {
    // ---------- who the programs are ----------
    readonly string name; public readonly SecurityIdentifier Sid;
    /// Creates the identity on first use. It belongs to your account and needs no administrator.
    public Sandbox(string name) {
        this.name = name; IntPtr sid;
        int rc = CreateAppContainerProfile(name, "Claude Cage", "Commands that Claude runs on Windows", null, 0, out sid);
        if (rc == unchecked((int)0x800700B7)) rc = DeriveAppContainerSidFromAppContainerName(name, out sid);
        if (rc != 0) throw new Win32Exception(rc);
        Sid = new SecurityIdentifier(sid); FreeSid(sid);
    }
    public static void Forget(string name) { DeleteAppContainerProfile(name); }

    /// Names that mean something else in there. `drive` is the shared folder, so nothing sees where it is, nor the folders on the way
    /// to it. And pipes have to be made in a place of the sandbox's own; programs that do not know that ask for \\.\pipe\name.
    IntPtr Names; readonly List<IntPtr> links = new List<IntPtr>();       // they last as long as they are held on to here
    public void Dispose() { foreach (var l in links) CloseHandle(l); links.Clear(); if (Names != IntPtr.Zero) CloseHandle(Names); Names = IntPtr.Zero; }
    public void OwnNames(string drive, string folder) {
        using (var o = new NtName(null)) {
            int rc = NtCreateDirectoryObject(out Names, 0xF000F, o.At); if (rc != 0) throw new Win32Exception("directory " + rc.ToString("x"));
            var sd = new RawSecurityDescriptor("D:(A;;GA;;;OW)(A;;GA;;;" + WindowsIdentity.GetCurrent().User.Value + ")(A;;0x20003;;;" + Sid.Value + ")(A;;0x20003;;;WD)"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); if (!SetKernelObjectSecurity(Names, 4, b)) throw new Win32Exception();
        }
        Name("pipe", @"\Device\NamedPipe\LOCAL");
        var device = new StringBuilder(1000); if (QueryDosDevice(folder.Substring(0, 2), device, 1000) == 0) throw new Win32Exception();
        Name(drive, (device + folder.Substring(2)).TrimEnd('\\'));
    }
    public void Name(string name, string target) {
        using (var o = new NtName(name, Names)) using (var t = new NtName(target)) {
            IntPtr link; int rc = NtCreateSymbolicLinkObject(out link, 0xF0001, o.At, t.Text); if (rc != 0) throw new Win32Exception(name + " " + rc.ToString("x")); links.Add(link);
            var sd = new RawSecurityDescriptor("D:(A;;GA;;;OW)(A;;0x20001;;;" + Sid.Value + ")(A;;0x20001;;;WD)"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); if (!SetKernelObjectSecurity(link, 4, b)) throw new Win32Exception();
        }
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int QueryDosDevice(string name, StringBuilder target, int size);
    [DllImport("ntdll.dll")] static extern int NtCreateDirectoryObject(out IntPtr h, uint access, IntPtr attributes);
    [DllImport("ntdll.dll")] static extern int NtCreateSymbolicLinkObject(out IntPtr h, uint access, IntPtr attributes, IntPtr target);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(IntPtr h, int what, byte[] sd);

    static IntPtr Capability(string name) {
        IntPtr groups, sids; int g, n;
        if (!DeriveCapabilitySidsFromName(name, out groups, out g, out sids, out n)) throw new Win32Exception();
        return Marshal.ReadIntPtr(sids);
    }

    public class Started : IDisposable {
        public SafeFileHandle Process, Job; public int Id;
        public bool Wait(int ms) { return WaitForSingleObject(Process, ms) == 0; }
        public int Code { get { int c; GetExitCodeProcess(Process, out c); return c; } }
        public void Kill() { TerminateJobObject(Job, 1); }       // and everything it started
        public void Dispose() { Process.Dispose(); Job.Dispose(); }
    }

    /// `bare`: leave out even what every store app may see. `can`: capabilities by name.
    public Started Start(string commandLine, string folder, IDictionary<string, string> environment, SafeHandle[] stdio, IntPtr console, bool bare, params string[] can) {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        var limits = new byte[IntPtr.Size == 8 ? 144 : 112]; BitConverter.GetBytes(0x2000).CopyTo(limits, 16);      // ends with goldcage.exe
        SetInformationJobObject(job, 9, limits, limits.Length);
        SetInformationJobObject(job, 4, BitConverter.GetBytes(0xFF), 4);        // no clipboard, other windows, desktops, settings or signing out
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
            IntPtr jobs = room(IntPtr.Size); Marshal.WriteIntPtr(jobs, job); add(0x2000D, jobs, IntPtr.Size);
            if (bare) { IntPtr one = room(4); Marshal.WriteInt32(one, 1); add(0x2000F, one, 4); }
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
            if (!CreateProcess(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, console == IntPtr.Zero, 0x80000 | 0x400 | 4 | (console == IntPtr.Zero ? 0x08000000 : 0), block, folder, ref si, out p)) throw new Win32Exception();
            int rc = Names == IntPtr.Zero ? 0 : NtSetInformationProcess(p.process, 23, ref Names, IntPtr.Size);
            if (rc != 0) { TerminateJobObject(job, 1); CloseHandle(p.thread); CloseHandle(p.process); throw new Win32Exception("Windows did not accept the sandbox's names: " + rc.ToString("x")); }
            ResumeThread(p.thread); CloseHandle(p.thread);
            return new Started { Process = new SafeFileHandle(p.process, true), Job = new SafeFileHandle(job, true), Id = p.id };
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
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(SafeFileHandle job, int code);
    [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, int code);
    [DllImport("kernel32.dll")] static extern int ResumeThread(IntPtr thread);
    [DllImport("ntdll.dll")] static extern int NtSetInformationProcess(IntPtr process, int what, ref IntPtr value, int size);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(SafeFileHandle h, int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(SafeFileHandle h, out int code);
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
