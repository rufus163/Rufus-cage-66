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
    public static void Remove(string name) {
        var sid = Sid(name); using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList", true)) if (k != null) k.DeleteValue(name, false); if (sid == null) return;
        Rights(sid, false); string at = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid.Value; Func<string> home = () => { using (var k = Registry.LocalMachine.OpenSubKey(at)) return k == null ? null : k.GetValue("ProfileImagePath") as string; };
        // its folder first: as long as that is there the account is needed to find it again
        for (int i = 0; home() != null; i++) { if (DeleteProfile(sid.Value, null, null)) break; int why = Marshal.GetLastWin32Error(); if (why == 2) break; if (i == 15) throw new System.ComponentModel.Win32Exception(why); System.Threading.Thread.Sleep(1000); }
        int rc = NetUserDel(null, name); if (rc != 2221) Win.Zero(rc, "removing the account");
    }
    public static SafeFileHandle Enter(string name, string password) { SafeFileHandle t; Win.Check(LogonUser(name, ".", password, 2, 0, out t), "signing in"); return t; }
    /// The same, and it also counts among these groups. For that Windows wants to be told the group that stands for this one sign-in
    public static SafeFileHandle Enter(string name, string password, params string[] more) {
        long id; AllocateLocallyUniqueId(out id); var all = more.Select(g => new KeyValuePair<string, int>(g, 7)).Concat(new[] { new KeyValuePair<string, int>("S-1-2-0", 7), new KeyValuePair<string, int>("S-1-5-5-" + (int)(id >> 32) + "-" + (uint)id, unchecked((int)0xC0000007)) }).ToList();
        IntPtr list = Marshal.AllocHGlobal(8 + 16 * all.Count); var keep = new List<IntPtr> { list }; Marshal.WriteInt64(list, all.Count); for (int i = 0; i < all.Count; i++) { IntPtr p = Win.Pointer(new SecurityIdentifier(all[i].Key)); keep.Add(p); Marshal.WriteIntPtr(list, 8 + i * 16, p); Marshal.WriteInt64(list, 16 + i * 16, (uint)all[i].Value); }
        try { SafeFileHandle t; Win.Check(LogonUserExEx(name, ".", password, 2, 0, list, out t, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), "signing in"); return t; } finally { foreach (var k in keep) Marshal.FreeHGlobal(k); }
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "LogonUserExExW")] static extern bool LogonUserExEx(string name, string domain, string password, int type, int provider, IntPtr groups, out SafeFileHandle token, IntPtr sid, IntPtr profile, IntPtr size, IntPtr limits);
    [DllImport("advapi32.dll")] static extern bool AllocateLocallyUniqueId(out long id);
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
    [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteProfile(string sid, string path, string server);
    [DllImport("userenv.dll", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr block, SafeHandle token, bool inherit);
    [DllImport("userenv.dll")] static extern bool DestroyEnvironmentBlock(IntPtr block);
    [DllImport("advapi32.dll")] static extern int LsaOpenPolicy(IntPtr system, int[] attributes, int access, out IntPtr h);
    [DllImport("advapi32.dll")] static extern int LsaAddAccountRights(IntPtr h, IntPtr sid, ref Lsa rights, int count);
    [DllImport("advapi32.dll")] static extern int LsaRemoveAccountRights(IntPtr h, IntPtr sid, bool all, IntPtr rights, int count);
    [DllImport("advapi32.dll")] static extern int LsaClose(IntPtr h);
}
