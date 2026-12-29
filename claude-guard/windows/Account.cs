// The account that Claude runs in: an ordinary one without rights of its own, and with its own folders. Windows keeps accounts
// apart by itself, so your files, logins and browsers are closed to it, and it cannot get into your programs.
using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class Account {
    public static SecurityIdentifier Sid(string name) { try { return (SecurityIdentifier)new NTAccount(Environment.MachineName, name).Translate(typeof(SecurityIdentifier)); } catch (IdentityNotMappedException) { return null; } }
    /// The folder that Windows made for an account, or null
    public static string Home(SecurityIdentifier sid) { if (sid == null) return null; using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid.Value)) return k == null ? null : k.GetValue("ProfileImagePath") as string; }
    public static string Password() { var r = new byte[24]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(r); return "aA1!" + Convert.ToBase64String(r); }
    /// Makes it. If it is there it keeps its password, unless that is `anew`: what programs of the account keep encrypted, such as a sign-in, would be lost with it
    public static void Make(string name, string about, string password, bool anew) {
        if (Sid(name) == null) {
            var u = new User { name = name, password = password, priv = 1, comment = about, flags = 0x10241 }; int bad; Win.Zero(NetUserAdd(null, 1, ref u, out bad), "account");
            string users = new SecurityIdentifier("S-1-5-32-545").Translate(typeof(NTAccount)).Value.Split('\\').Last(); IntPtr s = Win.Pointer(Sid(name)); IntPtr at = Marshal.AllocHGlobal(8); Marshal.WriteIntPtr(at, s); int rc = NetLocalGroupAddMembers(null, users, 0, at, 1); Marshal.FreeHGlobal(at); Marshal.FreeHGlobal(s); if (rc != 0 && rc != 1378) Win.Zero(rc, "group");
        } else if (anew) { var p = new Password_ { password = password }; int bad; Win.Zero(NetUserSetInfo(null, name, 1003, ref p, out bad), "password"); }
        // nobody signs in with it, at the start screen or over the network, and nothing runs by itself in its name
        using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList")) k.SetValue(name, 0, RegistryValueKind.DWord);
        Rights(Sid(name), true, "SeDenyBatchLogonRight", "SeDenyServiceLogonRight", "SeDenyNetworkLogonRight", "SeDenyRemoteInteractiveLogonRight");
    }
    /// `first`: what is to be done with its folder before that goes, such as taking out links that lead elsewhere
    public static void Remove(string name, Action<string> first = null) {
        var sid = Sid(name); using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList", true)) if (k != null) k.DeleteValue(name, false); if (sid == null) return;
        Loose(name, sid); Rights(sid, false); Func<string> home = () => Home(sid); if (first != null && home() != null) first(home());
        // its folder first: as long as that is there the account is needed to find it again
        for (int i = 0; home() != null; i++) { if (DeleteProfile(sid.Value, null, null)) break; int why = Marshal.GetLastWin32Error(); if (why == 2) break; if (i == 15) throw new System.ComponentModel.Win32Exception(why);
            // a service that was ended by force could not close the account's settings any more
            if (why == 32 && i > 1) { Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege"); foreach (string s in new[] { "_Classes", "" }) RegUnLoadKey((IntPtr)unchecked((int)0x80000003), sid.Value + s); } System.Threading.Thread.Sleep(1000); }
        int rc = NetUserDel(null, name); if (rc != 2221) Win.Zero(rc, "removing the account");
    }
    /// A service that was ended by force could not give the account's settings back, and Windows still counts it among those who use them. Then the account cannot be removed.
    /// So they are given back for it, with a new password, as the account has no use for the old one any more
    static void Loose(string name, SecurityIdentifier sid) {
        try {
            for (int i = 0; i < 6; i++) { using (var k = Registry.Users.OpenSubKey(sid.Value)) if (k == null) return; System.Threading.Thread.Sleep(500); }      // the usual way: the service has just ended, and Windows is still at it
            var p = new Password_ { password = Password() }; int bad; Win.Zero(NetUserSetInfo(null, name, 1003, ref p, out bad), "password"); Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege");
            using (var t = Enter(name, p.password)) for (int i = 0; i < 9; i++) { IntPtr h; if (RegOpenKeyEx((IntPtr)unchecked((int)0x80000003), sid.Value, 0, 0x20019, out h) != 0) return; UnloadUserProfile(t, h); System.Threading.Thread.Sleep(300); }
        } catch (System.ComponentModel.Win32Exception) { }
    }
    public static SafeFileHandle Enter(string name, string password) { SafeFileHandle t; Win.Check(LogonUser(name, ".", password, 2, 0, out t), "signing in"); return t; }
    /// Its settings (registry) and folders; made the first time
    public static IntPtr Load(SafeHandle token, string name) { var p = new Profile { size = Marshal.SizeOf(typeof(Profile)), flags = 1, name = name }; Win.Check(LoadUserProfile(token, ref p), "its settings"); return p.hive; }
    public static void Unload(SafeHandle token, IntPtr hive) { UnloadUserProfile(token, hive); }
    public static Dictionary<string, string> Variables(SafeHandle token) {
        IntPtr p; Win.Check(CreateEnvironmentBlock(out p, token, false), "its variables"); var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { for (IntPtr at = p; ; ) { string s = Marshal.PtrToStringUni(at); if (s.Length == 0) break; int i = s.IndexOf('=', 1); if (i > 0) all[s.Substring(0, i)] = s.Substring(i + 1); at = IntPtr.Add(at, (s.Length + 1) * 2); } } finally { DestroyEnvironmentBlock(p); } return all;
    }
    static void Rights(SecurityIdentifier sid, bool add, params string[] rights) {
        var o = new int[12]; IntPtr h; Win.Nt(LsaOpenPolicy(IntPtr.Zero, o, 0x811, out h), "rights"); IntPtr s = Win.Pointer(sid);
        try { if (add) foreach (string r in rights) { var u = new Lsa { a = (short)(r.Length * 2), b = (short)(r.Length * 2 + 2), text = r }; Win.Nt(LsaAddAccountRights(h, s, ref u, 1), r); } else LsaRemoveAccountRights(h, s, true, IntPtr.Zero, 0); } finally { LsaClose(h); Marshal.FreeHGlobal(s); }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct User { public string name, password; public int age, priv; public string home, comment; public int flags; public string script; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Password_ { public string password; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Profile { public int size, flags; public string name, path, standard, server, policy; public IntPtr hive; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Lsa { public short a, b; public string text; }
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserAdd(string server, int level, ref User u, out int bad);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserSetInfo(string server, string name, int level, ref Password_ p, out int bad);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserDel(string server, string name);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupAddMembers(string server, string group, int level, IntPtr members, int count);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LogonUser(string name, string domain, string password, int kind, int provider, out SafeFileHandle token);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LoadUserProfile(SafeHandle token, ref Profile p);
    [DllImport("userenv.dll")] static extern bool UnloadUserProfile(SafeHandle token, IntPtr hive);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegUnLoadKey(IntPtr root, string name);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out IntPtr k);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteProfile(string sid, string path, string server);
    [DllImport("userenv.dll", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr block, SafeHandle token, bool inherit);
    [DllImport("userenv.dll")] static extern bool DestroyEnvironmentBlock(IntPtr block);
    [DllImport("advapi32.dll")] static extern int LsaOpenPolicy(IntPtr system, int[] attributes, int access, out IntPtr h);
    [DllImport("advapi32.dll")] static extern int LsaAddAccountRights(IntPtr h, IntPtr sid, ref Lsa rights, int count);
    [DllImport("advapi32.dll")] static extern int LsaRemoveAccountRights(IntPtr h, IntPtr sid, bool all, IntPtr rights, int count);
    [DllImport("advapi32.dll")] static extern int LsaClose(IntPtr h);
}
