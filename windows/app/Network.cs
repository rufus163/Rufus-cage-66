// The network of the programs in the sandbox around native commands: one of their own with nothing in it but 127.0.0.1, where the way
// to the proxy is and where servers under development listen. Windows calls that a compartment. No network card is in it, so there is
// no other address to reach or to read, and nothing outside can reach in. A program gets there by being started in a job that belongs
// to the compartment, and cannot leave. Both last until Windows restarts and are made by goldcage.exe as SYSTEM ("goldcage doors again").
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

static class Network {
    static string Name(SecurityIdentifier sid) { return @"Global\ClaudeCage " + sid.Value; }

    /// As SYSTEM, which alone may make things that stay without a program holding them.
    public static void Make(SecurityIdentifier sid) {
        using (var there = Open(sid, All)) if (there != null) return;
        var about = new byte[540]; Guid.NewGuid().ToByteArray().CopyTo(about, 0); Encoding.Unicode.GetBytes("Claude Cage, native commands").CopyTo(about, 20);        // identity, its number once made, description
        Doors.Privilege("SeCreatePermanentPrivilege"); Check(CreateCompartment(about)); int number = BitConverter.ToInt32(about, 16);
        try {
            // Whoever is signed in may start programs in it (1) and ask about it (4), administrators may remove it. ML: what SYSTEM makes
            // is for SYSTEM alone unless it says otherwise; this says ordinary programs (medium), so not those in a sandbox.
            using (var name = new NtName(@"\BaseNamedObjects\" + Name(sid).Substring(7), IntPtr.Zero, "O:SYD:P(A;;0x1F003F;;;SY)(A;;0x1F003F;;;BA)(A;;0x20005;;;AU)S:(ML;;NW;;;ME)", 0x10)) {
                Job h; int rc = NtCreateJobObject(out h, All, name.At); if (rc != 0) throw new Win32Exception(RtlNtStatusToDosError(rc));
                using (h) Check(SetJobCompartmentId(h, number));
            }
        } catch { DeleteCompartment(number); throw; }
    }
    /// As administrator.
    public static void Remove(SecurityIdentifier sid) {
        int number; using (var h = Open(sid, All)) { if (h == null) return; number = GetJobCompartmentId(h); NtMakeTemporaryObject(h); }
        int rc = number > 1 ? DeleteCompartment(number) : 0; if (rc != 0) Doors.Say("an empty network that nothing can use any more stays until Windows restarts (" + rc + ")");
    }
    /// The job to start programs in. Only one that Windows itself made counts, and only with a network of its own.
    public static SafeHandle Mine(SecurityIdentifier sid) {
        var h = Open(sid, 0x20005); if (h == null) throw new Problem("the sandbox's own network is not there: " + new Win32Exception().Message);
        int n; GetKernelObjectSecurity(h, 1, null, 0, out n); var b = new byte[n]; string by = n > 0 && GetKernelObjectSecurity(h, 1, b, n, out n) ? new RawSecurityDescriptor(b, 0).Owner.Value : new Win32Exception().Message; int number = GetJobCompartmentId(h);
        if (by == "S-1-5-18" && number > 1) return h; h.Dispose(); throw new Problem("the sandbox's own network is not as it should be: number " + number + ", made by " + by);
    }

    const int All = 0x1F003F;
    static Job Open(SecurityIdentifier sid, int access) { var h = OpenJobObject(access, false, Name(sid)); if (!h.IsInvalid) return h; h.Dispose(); return null; }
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
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(SafeHandle h, int what, byte[] sd, int n, out int need);
}
