// Lets the account show windows on your desktop, as Windows itself does for "Run as different user". Until you sign out.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

static class Desktop {
    /// Programs in one session find each other through a folder of names in the kernel. Claude's need to put names there too, or the app thinks it runs already
    public static void Names(int session, SecurityIdentifier sid, bool on) {
        using (var h = Win.Object(@"\Sessions\" + session + @"\BaseNamedObjects", true)) { if (h == null) return; var sd = new RawSecurityDescriptor(Win.Security(h), 0); var acl = sd.DiscretionaryAcl; if (acl == null) return;
            for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid) acl.RemoveAce(i); }
            if (on) acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x2000F, sid, false, null)); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); Win.Check(Win.Security(h, b), "names in your session"); }
    }
    public static void Open(SecurityIdentifier sid) {
        IntPtr station = OpenWindowStation("winsta0", false, 0x60000), was = GetProcessWindowStation(); Win.Check(station != IntPtr.Zero, "screen"); SetProcessWindowStation(station);
        try { Allow(station, sid, 0xF037F, true); IntPtr d = OpenDesktop("default", 0, false, 0x60000 | 0x81); Win.Check(d != IntPtr.Zero, "desktop"); try { Allow(d, sid, 0xF01FF, false); } finally { CloseDesktop(d); } } finally { SetProcessWindowStation(was); CloseWindowStation(station); }
    }
    static void Allow(IntPtr h, SecurityIdentifier sid, int access, bool below) {
        int what = 4, n; GetUserObjectSecurity(h, ref what, null, 0, out n); var b = new byte[n]; Win.Check(GetUserObjectSecurity(h, ref what, b, n, out n), "permissions of the screen"); var sd = new RawSecurityDescriptor(b, 0); var acl = sd.DiscretionaryAcl; if (acl == null) return;
        for (int i = acl.Count - 1; i >= 0; i--) { var a = acl[i] as CommonAce; if (a != null && a.SecurityIdentifier == sid) acl.RemoveAce(i); }
        acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, access, sid, false, null)); if (below) acl.InsertAce(acl.Count, new CommonAce(AceFlags.ContainerInherit | AceFlags.ObjectInherit | AceFlags.InheritOnly, AceQualifier.AccessAllowed, unchecked((int)0xF0000000), sid, false, null));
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
