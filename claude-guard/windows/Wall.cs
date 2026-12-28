// The wall, put together: the account, the empty network with the passage, the rules in Windows' filter, the closed doors, and less
// trust than your own programs have. Only the service (Service.cs) can put it up, as it takes the rights of Windows itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

/// What is kept between two starts, where only Windows and administrators can read it
static class Kept {
    public const string Key = @"SOFTWARE\Claude Guard";
    public static string Text(string name) { using (var k = Registry.LocalMachine.OpenSubKey(Key)) return k == null ? null : k.GetValue(name) as string; }
    public static void Text(string name, string value) { using (var k = Registry.LocalMachine.CreateSubKey(Key)) if (value == null) k.DeleteValue(name, false); else k.SetValue(name, value); }
    public static List<string> List(string name) { return (Text(name) ?? "").Split('\n').Where(x => x != "").ToList(); }
    public static void List(string name, IEnumerable<string> all) { Text(name, string.Join("\n", all.Distinct())); }
    public static byte[] Bytes(string name) { string s = Text(name); try { return s == null ? null : Convert.FromBase64String(s); } catch (FormatException) { return null; } }
    /// Encrypted for Windows itself (the account that the service runs as)
    public static string Secret(string name) { string s = Text(name); if (s == null) return null; try { return Encoding.UTF8.GetString(Crypt(Convert.FromBase64String(s), false)); } catch (System.ComponentModel.Win32Exception) { return null; } catch (FormatException) { return null; } }
    public static void Secret(string name, string value) { Text(name, value == null ? null : Convert.ToBase64String(Crypt(Encoding.UTF8.GetBytes(value), true))); }
    static byte[] Crypt(byte[] b, bool on) { var a = new Blob { n = b.Length, p = Marshal.AllocHGlobal(b.Length + 1) }; Marshal.Copy(b, 0, a.p, b.Length); Blob c; try { Win.Check(on ? CryptProtectData(ref a, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out c) : CryptUnprotectData(ref a, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out c), "secret"); } finally { Marshal.FreeHGlobal(a.p); } var d = new byte[c.n]; Marshal.Copy(c.p, d, 0, c.n); return d; }
    [StructLayout(LayoutKind.Sequential)] struct Blob { public int n; public IntPtr p; }
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptProtectData(ref Blob a, string name, IntPtr b, IntPtr c, IntPtr d, int flags, out Blob made);
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptUnprotectData(ref Blob a, IntPtr name, IntPtr b, IntPtr c, IntPtr d, int flags, out Blob made);
}

class Wall : IDisposable {
    public const string Name = "ClaudeGuard", About = "Claude runs in this account. Made by Claude Guard; its uninstaller removes it."; public const int Door = 7171, Trust = 8000;
    public readonly SecurityIdentifier Sid; public readonly int Session; public readonly Dictionary<string, string> Variables; public readonly string Home; public readonly StringBuilder Said = new StringBuilder();
    readonly SafeFileHandle entered, token; readonly IntPtr hive; readonly int network; readonly Passage passage; readonly Doors doors; readonly object one = new object();
    public Passage Passage { get { return passage; } }

    /// `open`: null while websites may be asked for, or why not. `allowed`: the same for one website
    public Wall(int session, Func<int> vpn, Func<string> open, Func<string, string> allowed) {
        Session = session; Win.Privilege("SeTcbPrivilege", "SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege", "SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeDebugPrivilege");
        string password = Kept.Secret("account"); bool anew = password == null; if (anew) password = Account.Password(); Account.Make(Name, About, password, anew); if (anew) Kept.Secret("account", password);
        try { entered = Account.Enter(Name, password); } catch (System.ComponentModel.Win32Exception) { password = Account.Password(); Account.Make(Name, About, password, true); Kept.Secret("account", password); entered = Account.Enter(Name, password); }
        Sid = Account.Sid(Name); try {
            hive = Account.Load(entered, Name); Variables = Account.Variables(entered); Home = Variables["USERPROFILE"]; Win.Session(entered, session);
            token = Win.Less(entered, Doors.Groups); Win.Trust(token, Trust); if (Kept.Text("marked") != Sid.Value) { Gently(Home); Win.Mark(Home, false, Trust); Win.Mark(@"USERS\" + Sid.Value, true, Trust); Win.Mark(@"USERS\" + Sid.Value + "_Classes", true, Trust); Kept.Text("marked", Sid.Value); }
            There(session, Sid, "on"); Desktop.Names(session, Sid, true);
            network = Old(); if (network == 0) { network = Network.Make("Claude Guard"); Kept.Text("network", network + "@" + Boot); } passage = new Passage(network, Door, vpn, open, allowed); Firewall.Shut(Sid, network, s => Said.AppendLine(s));
            doors = new Doors(Sid, Mine()) { Loop = Network.Cards(network) }; foreach (string d in Kept.List("closed")) doors.Did.Add(d); doors.Was = Kept.Bytes("programs"); Said.Append(doors.Shut(true)); Kept.List("closed", doors.Did); Kept.Text("programs", doors.Was == null ? null : Convert.ToBase64String(doors.Was)); Settings();
        } catch { Dispose(); throw; }
    }
    /// The desktop belongs to your session, and a service is in one of its own: a helper over there opens it for the account, or takes that back
    static void There(int session, SecurityIdentifier sid, string how) {
        if (System.Diagnostics.Process.GetCurrentProcess().SessionId == session) { if (how == "on") Desktop.Open(sid, true); else if (how == "see") Desktop.See(sid); else Desktop.Close(sid); return; }
        SafeFileHandle me, there; Win.Check(Win.OpenProcessToken(Win.GetCurrentProcess(), 0xF01FF, out me), "own rights"); using (me) { Win.Check(Win.DuplicateTokenEx(me, 0x2000000, IntPtr.Zero, 2, 1, out there), "own rights"); using (there) { Win.Session(there, session); using (var p = Win.Start(there, "\"" + Program.Exe + "\" --desktop " + sid.Value + " " + how, Program.Folder, Account.Variables(there), new SafeHandle[0])) if (!p.Wait(20000) || p.Code != 0) throw new InvalidOperationException("Your desktop could not be opened for Claude (" + p.Code.ToString("x") + ")."); } }
    }
    /// How programs of the account learn about the passage. Everything else is refused, so this is only so that they need not find out the hard way
    void Settings() {
        string by = "http://127.0.0.1:" + Door, no = "localhost,127.0.0.1,::1"; foreach (string v in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" }) { Variables[v] = by; } Variables["NO_PROXY"] = no; Variables["NODE_USE_ENV_PROXY"] = "1"; Variables["GIT_CONFIG_COUNT"] = "1"; Variables["GIT_CONFIG_KEY_0"] = "http.schannelCheckRevoke"; Variables["GIT_CONFIG_VALUE_0"] = "false"; Variables.Remove("OneDrive"); Variables.Remove("COWORK_DISABLED");
        using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings")) { k.SetValue("ProxyEnable", 1); k.SetValue("ProxyServer", "127.0.0.1:" + Door); k.SetValue("ProxyOverride", "localhost;127.0.0.1;[::1]"); k.DeleteValue("AutoConfigURL", false); k.SetValue("AutoDetect", 0); }
        using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\Software\Policies\Microsoft\Edge")) { k.SetValue("HideFirstRunExperience", 1); k.SetValue("StartupBoostEnabled", 0); k.SetValue("BackgroundModeEnabled", 0); k.SetValue("WebRtcLocalhostIpHandling", "disable_non_proxied_udp"); }
    }
    /// Windows cannot ask from in here whether a certificate was called back. curl and Git would then refuse every website; browsers go on, and so do these now
    /// Once, before anything ran in there: later this folder is Claude's, and nothing with the rights of Windows should write in it
    static void Gently(string home) { string f = Path.Combine(home, ".curlrc"); if (!File.Exists(f)) File.WriteAllText(f, "ssl-revoke-best-effort\n"); }
    /// The link by which the browser hands a sign-in back to Claude leads to the Claude in here
    public void Links(string exe) { using (var k = Registry.Users.CreateSubKey(Sid.Value + @"_Classes\claude")) { k.SetValue("", "URL:Claude"); k.SetValue("URL Protocol", ""); using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" " + Flags + " \"%1\""); }
        // links to websites: Windows is "undecided" about the browser of a new account, and may not ask in there. So for this account that word means a browser
        string browser = new[] { "msedge.exe", "chrome.exe", "brave.exe", "firefox.exe" }.Select(b => Pc.Words(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + b, "")).FirstOrDefault(b => b != null && File.Exists(b.Trim('"'))); if (browser == null) return;
        foreach (string c in new[] { "Undecided", "http", "https" }) using (var k = Registry.Users.CreateSubKey(Sid.Value + @"_Classes\" + c + @"\shell\open\command")) { k.SetValue("", "\"" + browser.Trim('"') + "\"" + (browser.IndexOf("firefox", StringComparison.OrdinalIgnoreCase) < 0 ? " --no-first-run" : "") + " \"%1\""); k.SetValue("DelegateExecute", ""); }
    }
    public const string Flags = "--proxy-server=http://127.0.0.1:7171 --force-webrtc-ip-handling-policy=disable_non_proxied_udp";

    /// Starts a program behind the wall. It and all that it starts are in one job, and end with it
    public Started Start(string line, string folder, SafeHandle output, bool window, out SafeFileHandle job, Dictionary<string, string> more = null) {
        lock (one) { var j = Win.Job(); try { Network.Join(j, network); var v = new Dictionary<string, string>(Variables, StringComparer.OrdinalIgnoreCase); if (more != null) foreach (var p in more) v[p.Key] = p.Value; var made = Win.Start(token, line, folder, v, new SafeHandle[] { j }, output, null, window); job = j; return made; } catch { j.Dispose(); throw; } }
    }
    /// What Claude itself needs for Windows' dialogs, while it starts: how they look, and to see the screen (see Desktop.See). Then taken away again
    public void Ready(bool sees) { Desktop.Theme(Session, Sid, true); if (sees) There(Session, Sid, "see"); }
    public void Steady() { There(Session, Sid, "on"); }
    /// To be called again and again: Windows forgets a part of it when a service starts anew or a network card comes. Returns whether it had to do something
    public bool Again() { if (!doors.Changed) return false; doors.Again(true); return true; }
    public void Folders() { doors.Use(Mine()); Kept.List("closed", doors.Did); }
    static string[] Mine() { return Kept.List("folders").Concat(new[] { Program.Folder }).ToArray(); }
    /// Counts up each time Windows starts. Networks of their own are gone then, and their numbers may belong to somebody else
    static string Boot { get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters")) return "" + (k == null ? null : k.GetValue("BootId")); } }
    /// The network of its own from last time, if Windows has not been restarted since and nothing but the loopback is in it. 0: none.
    /// It is kept, as Windows takes up to minutes to remove one whose connections ended only just now, and stops everything that waits for it
    static int Old() { int old = Left(); if (old > 1) try { if (Network.Cards(old).Length == 1) return old; } catch (System.ComponentModel.Win32Exception) { } return 0; }
    static int Left() { var was = (Kept.Text("network") ?? "").Split('@'); int old; return was.Length == 2 && was[1] == Boot && was[1] != "" && int.TryParse(was[0], out old) && old > 1 ? old : 0; }
    /// A program of Windows removes it, so that nothing of Claude Guard has to wait. Should even that not work: it is empty, and gone when Windows restarts
    static void Gone(Action<string> say) {
        int old = Left(); Kept.Text("network", null); if (old == 0) return; string line = "-NoProfile -NonInteractive -Command \"Add-Type -Namespace W -Name N -MemberDefinition '[DllImport(\\\"iphlpapi.dll\\\")] public static extern int DeleteCompartment(int n);'; [void][W.N]::DeleteCompartment(" + old + ")\"";
        try { using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), line) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory })) say("network of its own: " + (p.WaitForExit(8000) ? "removed" : "Windows still removes it")); } catch (System.ComponentModel.Win32Exception e) { say("network of its own: " + e.Message); }
    }

    public Action<string> Step = s => { };
    public void Dispose() {
        if (passage != null) passage.Dispose(); Step("passage closed"); if (hive != IntPtr.Zero) Account.Unload(entered, hive); Step("its settings closed"); if (token != null) token.Dispose(); if (entered != null) entered.Dispose();
    }
    /// Takes away everything that Windows would otherwise keep. The account's own folder goes with it, and with that Claude's sign-in and chats kept on this PC
    public static void Remove(Action<string> say) {
        Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeDebugPrivilege"); Gone(say);
        var sid = Account.Sid(Name); Firewall.Open(false, say); if (sid == null) return;
        var doors = new Doors(sid, Kept.List("folders").ToArray()); foreach (string d in Kept.List("closed")) doors.Did.Add(d); doors.Was = Kept.Bytes("programs"); say(doors.Shut(false)); foreach (var s in System.Diagnostics.Process.GetProcesses().Select(p => p.SessionId).Distinct()) { try { Desktop.Names(s, sid, false); Desktop.Theme(s, sid, false); } catch (Exception e) { say(e.Message); } if (s != 0) try { There(s, sid, "off"); } catch (Exception e) { say(e.Message); } } 
        say("your desktop closed"); foreach (string f in Kept.List("folders")) try { Shared.Folder(f, sid, false); } catch (Exception e) { say("a folder: " + e.Message); } say("folders taken back"); Account.Remove(Name); say("account removed");
    }
}
