// Lets the account show windows on your desktop, as Windows itself does for "Run as different user". Until you sign out.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

static class Desktop {
    // What a program needs of the kernel's own folders to have a window at all. Claude's programs may pass through folders as yours do (see Less in
    // Win.cs), but that does not count for programs with less than these rights, such as the ones that show a page. So each folder on the way is opened by name
    static readonly string[] Through = { @"\Sessions", @"\Sessions\0", @"\Sessions\0\DosDevices", @"\Sessions\N", @"\Sessions\N\Windows", @"\Sessions\N\Windows\WindowStations", @"\Windows", @"\Device", @"\GLOBAL??", @"\KnownDlls", @"\RPC Control", @"\BaseNamedObjects", @"\Sessions\N\AppContainerNamedObjects", @"\Sessions\BNOLINKS", @"\NLS" };
    /// Until Windows restarts. Also lets Claude's programs put names where those of one session find each other: without, the app thinks that it runs already
    public static void Names(int session, SecurityIdentifier sid, bool on) { foreach (string f in Through) Name(f.Replace(@"\N\", @"\" + session + @"\").Replace(@"Sessions\N", @"Sessions\" + session), sid, on ? 0x20003 : 0); Name(@"\Sessions\" + session + @"\BaseNamedObjects", sid, on ? 0x2000F : 0); }
    static void Name(string folder, SecurityIdentifier sid, int access) {
        using (var h = Win.Object(folder, true)) {
            var was = h == null ? null : Win.Security(h); if (was == null) return; var sd = new RawSecurityDescriptor(was, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return;
            for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid) acl.RemoveAce(i); }
            if (access != 0) acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, access, sid, false, null)); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); Win.Check(Win.Security(h, b), "names in your session, " + folder);
        }
    }
    /// How Windows' own windows look: shared memory that belongs to you. Without it Claude's dialogs look as they did in the year 2000. Returns how many
    public static int Theme(int session, SecurityIdentifier sid, bool on) {
        int n = 0; foreach (string f in new[] { @"\Sessions\" + session + @"\Windows", @"\Windows" }) foreach (var o in Win.Objects(f)) if (o.Value == "Section" && o.Key.StartsWith("Theme")) using (var h = Win.Section(f + "\\" + o.Key)) { var was = h == null ? null : Win.Security(h); var b = was == null ? null : Win.Allow(was, sid, on ? 0x20005 : 0); if (b != null && Win.Security(h, b)) n++; }
        Counters(session, sid, on); return n;
    }
    /// A few numbers by which Windows' windows notice that a setting of theirs has changed. Without them Windows' dialog for choosing a file reads those settings again for every single file in it, and hangs for seconds
    public static bool Counters(int session, SecurityIdentifier sid, bool on) { using (var h = Win.Section(@"\Sessions\" + session + @"\BaseNamedObjects\windows_shell_global_counters")) { var was = h == null ? null : Win.Security(h); var b = was == null ? null : Win.Allow(was, sid, on ? 6 : 0); return was != null && (b == null || Win.Security(h, b)); } }
    /// With `less`: without what is needed to photograph the screen (0x200) or follow keys (8, 10 and 20 of the desktop). A program gets a keyboard shortcut only with 0x10 of the screen
    public static void Open(SecurityIdentifier sid, bool less) { Open(sid, less ? 0x2017F : 0xF037F, less ? 0x200C7 : 0xF01FF); }
    /// The same, and it may see the screen: Windows draws its own dialogs, for choosing a file, black in programs that may not
    public static void See(SecurityIdentifier sid) { Open(sid, 0x2037F, 0x200C7); }
    public static void Open(SecurityIdentifier sid, int onStation, int onDesktop) {
        IntPtr station = OpenWindowStation("winsta0", false, 0x60000), was = GetProcessWindowStation(); Win.Check(station != IntPtr.Zero, "screen"); SetProcessWindowStation(station);
        try { Allow(station, sid, onStation); IntPtr d = OpenDesktop("default", 0, false, 0x60000 | 0x81); Win.Check(d != IntPtr.Zero, "desktop"); try { Allow(d, sid, onDesktop); } finally { CloseDesktop(d); } } finally { SetProcessWindowStation(was); CloseWindowStation(station); }
    }
    /// Tells Claude's windows that Windows looks different now, light or dark: Windows said it before Claude's account knew
    public static void Look(SecurityIdentifier sid) {
        EnumWindows((w, x) => { int id; GetWindowThreadProcessId(w, out id); IntPtr p = Win.OpenProcess(0x1000, false, id); if (p == IntPtr.Zero) return true; Microsoft.Win32.SafeHandles.SafeFileHandle t; bool his = false; if (Win.OpenProcessToken(p, 8, out t)) using (t) using (var who = new WindowsIdentity(t.DangerousGetHandle())) his = who.User == sid; Win.CloseHandle(p); IntPtr n; if (his) SendMessageTimeout(w, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 500, out n); return true; }, IntPtr.Zero);
    }
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, string b, int how, int ms, out IntPtr n);
    public static void Close(SecurityIdentifier sid) { Open(sid, 0, 0); }
    static void Allow(IntPtr h, SecurityIdentifier sid, int access) {
        int what = 4, n; GetUserObjectSecurity(h, ref what, null, 0, out n); var b = new byte[n]; Win.Check(GetUserObjectSecurity(h, ref what, b, n, out n), "permissions of the screen"); var sd = new RawSecurityDescriptor(b, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return;
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid) acl.RemoveAce(i); }
        if (access != 0) acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, access, sid, false, null));
        b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); Win.Check(SetUserObjectSecurity(h, ref what, b), "permissions of the screen");
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenWindowStation(string name, bool inherit, int access);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenDesktop(string name, int flags, bool inherit, int access);
    [DllImport("user32.dll")] static extern IntPtr GetProcessWindowStation();
    [DllImport("user32.dll")] static extern bool SetProcessWindowStation(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseWindowStation(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] static extern bool GetUserObjectSecurity(IntPtr h, ref int what, byte[] sd, int n, out int need);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetUserObjectSecurity(IntPtr h, ref int what, byte[] sd);
}
