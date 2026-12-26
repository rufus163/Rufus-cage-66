// The network of the programs in the sandbox around native commands: one of their own with nothing in it but 127.0.0.1, where the way
// to the proxy is and where servers under development listen. Windows calls that a compartment. No network card is in it, so there is
// no other address to reach or to read, and nothing outside can reach in. A program gets there by being started in a job that belongs
// to the compartment, and cannot leave. Both last until Windows restarts and are made by goldcage.exe as SYSTEM ("goldcage doors again").
//
// Such a job becomes part of the job that the goldcage.exe using it is in itself, and stays that. So every goldcage.exe that starts
// programs there needs one that nobody has used before. There are always some, and Doors.Again makes more.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

static class Network {
    const int Most = 200, Spare = 4;
    static string Name(SecurityIdentifier sid, int i) { return @"Global\ClaudeCage " + sid.Value + " " + i; }

    /// As SYSTEM, which alone may make things that stay without a program holding them. Removes the used ones as well.
    public static void Make(SecurityIdentifier sid) {
        Doors.Privilege("SeCreatePermanentPrivilege"); int number = 0, fresh = 0;
        for (int i = 0; i < Most; i++) using (var h = Open(sid, i, All)) {
            if (h == null) continue; if (GetJobCompartmentId(h) > 1) number = GetJobCompartmentId(h);
            int all, now; Count(h, out all, out now); if (all == 0) fresh++; else if (now == 0) NtMakeTemporaryObject(h);        // gone when the goldcage.exe that used it is
        }
        if (fresh >= Spare) return; bool first = number == 0;
        if (first) {
            var about = new byte[540]; Guid.NewGuid().ToByteArray().CopyTo(about, 0); Encoding.Unicode.GetBytes("Claude Cage, native commands").CopyTo(about, 20);        // identity, its number once made, description
            Check(CreateCompartment(about)); number = BitConverter.ToInt32(about, 16);
        }
        try {
            for (int i = 0; i < Most && fresh < Spare; i++)
                // Whoever is signed in may start programs in it (1) and ask about it (4), administrators may remove it. ML: what SYSTEM makes
                // is for SYSTEM alone unless it says otherwise; this says ordinary programs (medium), so not those in a sandbox.
                using (var name = new NtName(@"\BaseNamedObjects\" + Name(sid, i).Substring(7), IntPtr.Zero, "O:SYD:P(A;;0x1F003F;;;SY)(A;;0x1F003F;;;BA)(A;;0x20005;;;AU)S:(ML;;NW;;;ME)", 0x10)) {
                    Job h; int rc = NtCreateJobObject(out h, All, name.At); if (rc == unchecked((int)0xC0000035)) continue; if (rc != 0) throw new Win32Exception(RtlNtStatusToDosError(rc));       // the first: there is one
                    using (h) { rc = SetJobCompartmentId(h, number); if (rc != 0) { NtMakeTemporaryObject(h); throw new Win32Exception(rc); } } fresh++; first = false;
                }
        } catch { if (first) DeleteCompartment(number); throw; }
    }
    /// As administrator.
    public static void Remove(SecurityIdentifier sid) {
        int number = 0; for (int i = 0; i < Most; i++) using (var h = Open(sid, i, All)) if (h != null) { if (GetJobCompartmentId(h) > 1) number = GetJobCompartmentId(h); NtMakeTemporaryObject(h); }
        int rc = number > 1 ? DeleteCompartment(number) : 0; if (rc != 0) Doors.Say("an empty network that nothing can use any more stays until Windows restarts (" + rc + ")");
    }

    static SafeHandle mine; static readonly object one = new object();
    /// The job for this goldcage.exe to start programs in. Only one that Windows itself made counts, and only with a network of its own.
    /// (With the mark, see Session, it cannot ask about that. inside.exe looks at it as well, in the sandbox, before it runs anything.)
    public static SafeHandle Mine(SecurityIdentifier sid) {
        lock (one) {
            string why = "it is not there";
            for (int i = 0; mine == null && i < Most; i++) {
                var h = Open(sid, i, 0x20005); if (h == null) { int e = Marshal.GetLastWin32Error(); if (e != 2) why = new Win32Exception(e).Message; continue; }
                int all, now; Count(h, out all, out now); if (all > 0) { why = "all are in use"; h.Dispose(); continue; }
                int n; GetKernelObjectSecurity(h, 1, null, 0, out n); var b = new byte[n]; string by = n > 0 && GetKernelObjectSecurity(h, 1, b, n, out n) ? new RawSecurityDescriptor(b, 0).Owner.Value : "nobody"; int number = GetJobCompartmentId(h);
                if (by == "S-1-5-18" && (number > 1 || Session.Has(sid))) mine = h; else { h.Dispose(); why = "it is not as it should be: number " + number + ", made by " + by; }
            }
            if (mine == null) throw new Problem("the sandbox's own network cannot be used: " + why); return mine;
        }
    }
    /// Another goldcage.exe was faster, so not this one.
    public static void Next(SafeHandle not) { lock (one) if (mine == not) mine = null; }

    static void Count(SafeHandle job, out int all, out int now) { var b = new byte[48]; int n; if (!QueryInformationJobObject(job, 1, b, 48, out n)) throw new Win32Exception(); all = BitConverter.ToInt32(b, 36); now = BitConverter.ToInt32(b, 40); }
    const int All = 0x1F003F;
    static Job Open(SecurityIdentifier sid, int i, int access) { var h = OpenJobObject(access, false, Name(sid, i)); if (!h.IsInvalid) return h; h.SetHandleAsInvalid(); return null; }
    static void Check(int rc) { if (rc != 0) throw new Win32Exception(rc); }
    sealed class Job : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid { Job() : base(true) { } protected override bool ReleaseHandle() { return CloseHandle(handle); } }
    [DllImport("iphlpapi.dll")] static extern int CreateCompartment(byte[] about);
    [DllImport("iphlpapi.dll")] static extern int DeleteCompartment(int number);
    [DllImport("iphlpapi.dll")] static extern int SetJobCompartmentId(SafeHandle job, int number);
    [DllImport("iphlpapi.dll")] static extern int GetJobCompartmentId(SafeHandle job);
    [DllImport("ntdll.dll")] static extern int NtCreateJobObject(out Job h, int access, IntPtr attributes);
    [DllImport("ntdll.dll")] static extern int NtMakeTemporaryObject(SafeHandle h);
    [DllImport("ntdll.dll")] static extern int RtlNtStatusToDosError(int status);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Job OpenJobObject(int access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool QueryInformationJobObject(SafeHandle job, int what, byte[] value, int size, out int n);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeHandle h, int what, byte[] sd, int n, out int need);
}
