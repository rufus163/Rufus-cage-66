// The wall, put together: the account, the empty network with the passage, the rules in Windows' filter, the closed doors, and less
// trust than your own programs have. Only the service (Service.cs) can put it up, as it takes the rights of Windows itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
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
    /// Windows writes the registry to the disk when it sees fit. This waits until it has
    public static void Flush() { using (var k = Registry.LocalMachine.OpenSubKey(Key, true)) if (k != null) Win.Zero(RegFlushKey(k.Handle), "settings"); }
    [DllImport("advapi32.dll")] static extern int RegFlushKey(SafeRegistryHandle key);
    /// Encrypted for Windows itself (the account that the service runs as)
    public static string Secret(string name) { string s = Text(name); if (s == null) return null; try { return Encoding.UTF8.GetString(Crypt(Convert.FromBase64String(s), false)); } catch (System.ComponentModel.Win32Exception) { return null; } catch (FormatException) { return null; } }
    public static void Secret(string name, string value) { Text(name, value == null ? null : Convert.ToBase64String(Crypt(Encoding.UTF8.GetBytes(value), true))); }
    static byte[] Crypt(byte[] b, bool on) { var a = new Blob { n = b.Length, p = Marshal.AllocHGlobal(b.Length + 1) }; Marshal.Copy(b, 0, a.p, b.Length); Blob c; try { Win.Check(on ? CryptProtectData(ref a, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out c) : CryptUnprotectData(ref a, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out c), "secret"); } finally { Marshal.FreeHGlobal(a.p); } var d = new byte[c.n]; Marshal.Copy(c.p, d, 0, c.n); return d; }
    [StructLayout(LayoutKind.Sequential)] struct Blob { public int n; public IntPtr p; }
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptProtectData(ref Blob a, string name, IntPtr b, IntPtr c, IntPtr d, int flags, out Blob made);
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptUnprotectData(ref Blob a, IntPtr name, IntPtr b, IntPtr c, IntPtr d, int flags, out Blob made);
}

/// What you can switch, and how each begins. What could get your account banned is protected first (part A). Then come Claude's features: a protection that would cost one
/// is off until you switch it on (part B). What costs no feature is always on
static class Options {
    static bool Is(string name, string other) { return Path.DirectorySeparatorChar == '\\' && Kept.Text(name) == other; }
    public static bool Keys { get { return !Is("keys", "closed"); } } public static bool Screen { get { return !Is("screen", "closed"); } } public static bool Localhost { get { return Is("localhost", "open"); } } public static bool Microphone { get { return !Is("microphone", "closed"); } }
    /// Whether Claude goes on with an address of your VPN's that you have not confirmed
    public static bool Unpaused { get { return Is("pause", "open"); } }
    /// Whether links open in your own browser
    public static bool Links { get { return !Is("links", "closed"); } }
    /// Whether Claude sees this PC's own time zone and region, and not those of your home
    public static bool Zone { get { return Is("zone", "open"); } } public static bool Region { get { return Is("region", "open"); } }
    public static List<Switch> All() {
        return new List<Switch> {
            new Switch { Id = "vpn", Part = "A", Title = "Only through my VPN", Text = "Claude's only way to the internet is your VPN app. While your VPN is off, Claude has no internet.", Lock = "Always on: this is the wall itself" },
            new Switch { Id = "address", Part = "A", Title = "Hide my real IPv4 and IPv6 address", Text = "And your router. Claude runs in a network of its own that has none of them in it. IPv6 stays on for you and your other apps.", Lock = "Always on: it is the same wall" },
            new Switch { Id = "pause", Part = "A", Open = Unpaused, Title = "Pause Claude when my VPN's address changes", Text = "Claude is only let out with addresses that you confirmed as your VPN's. With any other it is paused, until you say that it is your VPN's.", Off = "Claude goes on with whatever address your VPN app gives it, also one in another country. With your real address it is still stopped." },
            new Switch { Id = "zone", Part = "A", Open = Zone, Title = "Always show Los Angeles time", Text = "Claude, its pages and Claude Code see the time zone America/Los_Angeles, wherever you are. The time zone and the clock of this PC stay as they are.", Off = "Claude sees the time zone of this PC, and so roughly where you are." },
            new Switch { Id = "region", Part = "A", Open = Region, Title = "Always show the United States as region", Text = "Your languages and their order stay the same. Only their region is another one for Claude: English (Singapore) becomes English (United States).", Off = "Claude sees the region that is set on this PC, and dates and numbers as they are written there." },
            new Switch { Id = "location", Part = "A", Title = "Where I am, and my Wi-Fi", Text = "Claude can ask neither Windows' location service nor the Wi-Fi card, which shows the networks around you. Both could tell another place than Los Angeles.", Lock = "Always on" },
            new Switch { Id = "localhost", Part = "A", Open = Localhost, Title = "Hide my name servers and my network's name", Text = "Away from home they can be those of a provider there, which would tell the country. Node, Python and browsers still know the name \"localhost\", some other programs do not. 127.0.0.1 always works.", Off = "Local servers work in every program by the name \"localhost\". Programs can then look up the addresses of your name servers and the name of your network." },
            new Switch { Id = "vpnfiles", Part = "A", Title = "My VPN app's own files", Text = "Your servers and their passwords are in there, and lists of connections, some with your real address.", Lock = "Always on" },
            new Switch { Id = "others", Part = "A", Title = "Ways around the wall through my other programs", Text = "Claude cannot look into your running programs, type into them or make something start with Windows. Those would run outside of the wall, and so past your VPN.", Lock = "Always on" },
            new Switch { Id = "keys", Open = Keys, Title = "Hide my keys, logins and history", Text = "SSH keys, saved logins in files, and the history of your browsers and terminal. Your other files stay open to Claude either way.", Off = "Claude can use them for you, for example for Git. What it reads can end up with Anthropic, and there can be passwords in it, or traces of your real address." },
            new Switch { Id = "microphone", Open = Microphone, Title = "Keep my microphone from Claude", Text = "Claude and the programs it starts cannot listen.", Off = "Speaking with Claude works. Claude and the programs it starts can listen, and what they hear can end up with Anthropic. Windows' own microphone setting has to be on as well. A change counts from the next start of Claude." },
            new Switch { Id = "screen", Open = Screen, Title = "Keep my screen from Claude", Text = "Claude cannot take a picture of your screen. But then Windows' own dialogs in Claude, such as choosing a file or a folder, stay black, and the terminal with Claude Code cannot be opened.", Off = "Screenshots, choosing files and folders, and the terminal work. Claude and the programs it starts could take a picture of your screen, with whatever is on it." },
            new Switch { Id = "links", Open = Links, Title = "Open links behind the wall", Text = "Links from Claude open in a browser that is behind your VPN as Claude is. It has none of your sign-ins, bookmarks and extensions.", Off = "Links open in your own browser, and websites see whatever address that has. Claude's own pages, such as signing in, only open there while your browser goes through your VPN too." },
            new Switch { Id = "account", Title = "Passwords that Windows keeps", Text = "Claude runs in a Windows account of its own and cannot read them. Only your sign-ins to Git and GitHub are given to it, and only while your keys and logins are open to Claude.", Lock = "Always on" } };
    }
    /// `begins`: whether it is open as long as you say nothing
    public static void Set(string name, bool open) { bool begins = name == "links" || name == "keys" || name == "screen" || name == "microphone"; Kept.Text(name, open == begins ? null : open ? "open" : "closed"); }
}

class Wall : IDisposable {
    public const string Name = "ClaudeGuard", About = "Claude runs in this account. Made by Claude Guard; its uninstaller removes it."; public const int Door = 7171, Trust = 8000;
    public readonly SecurityIdentifier Sid; public readonly int Session; public readonly Dictionary<string, string> Variables; public readonly string Home; public readonly StringBuilder Said = new StringBuilder();
    readonly SafeFileHandle entered, token, hears; readonly IntPtr hive; readonly int network; readonly Passage passage; readonly Doors doors; readonly object one = new object();
    public Passage Passage { get { return passage; } } public readonly Lent Lent;

    /// `open`: null while websites may be asked for, or why not. `sure`: the same, found out only now. `allowed`: the same for one website
    public Wall(int session, Func<int> vpn, Func<string> open, Func<string> sure, Func<string, string> allowed) {
        Session = session; Win.Privilege("SeTcbPrivilege", "SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege", "SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeDebugPrivilege");
        string password = Kept.Secret("account"); bool anew = password == null; if (anew) password = Account.Password(); Account.Make(Name, About, password, anew); if (anew) Kept.Secret("account", password);
        try { entered = Account.Enter(Name, password); } catch (System.ComponentModel.Win32Exception) { password = Account.Password(); Account.Make(Name, About, password, true); Kept.Secret("account", password); entered = Account.Enter(Name, password); }
        Sid = Account.Sid(Name); try {
            hive = Account.Load(entered, Name); Variables = Account.Variables(entered); string windows = Variables["USERPROFILE"]; Win.Session(entered, session);
            // network folders have no name for it (see Doors.Nowhere). Less trust than your programs have counts for windows and keys, and not for files,
            // or Claude could change none of yours
            token = Win.Less(entered, Doors.Groups); Win.Trust(token, Trust); Win.Policy(token, 0);
            // the engine that the Claude app is built on only gets a microphone if its account counts among those who sit at this PC
            hears = Win.Less(entered, Doors.Groups.Where(g => g != Doors.Here).ToArray()); Win.Trust(hears, Trust); Win.Policy(hears, 0);
            if (Kept.Text("marked") != Sid.Value) { Gently(windows); Win.Mark(windows, false, Trust); Win.Mark(@"USERS\" + Sid.Value, true, Trust); Win.Mark(@"USERS\" + Sid.Value + "_Classes", true, Trust); Kept.Text("marked", Sid.Value); }
            Home = Store.Home(Sid, windows); if (Home != windows) Store.Tell(Variables, Home); Store.Follow(Variables, Home, windows);
            There(session, Sid, "on"); Desktop.Names(session, Sid, true);
            network = Old(); if (network == 0) { network = Network.Make("Claude Guard"); Kept.Text("network", network + "@" + Boot); } passage = new Passage(network, Door, vpn, open, sure, allowed); Lent = new Lent(network); Rules();
            doors = new Doors(Sid) { Loop = Network.Cards(network), Localhost = Options.Localhost }; doors.Was = Kept.Bytes("programs"); Said.Append(doors.Shut(true)); Said.AppendLine("network folders lead to " + doors.Nowhere(entered)); Kept.Text("programs", doors.Was == null ? null : Convert.ToBase64String(doors.Was)); Settings();
        } catch { Dispose(); throw; }
    }
    /// The desktop belongs to your session, and a service is in one of its own: a helper over there opens it for the account, or takes that back
    static void There(int session, SecurityIdentifier sid, string how) {
        if (System.Diagnostics.Process.GetCurrentProcess().SessionId == session) { if (how == "on") Desktop.Open(sid, true); else if (how == "see") Desktop.See(sid); else if (how == "look") Desktop.Look(sid); else Desktop.Close(sid); return; }
        SafeFileHandle me, there; Win.Check(Win.OpenProcessToken(Win.GetCurrentProcess(), 0xF01FF, out me), "own rights"); using (me) { Win.Check(Win.DuplicateTokenEx(me, 0x2000000, IntPtr.Zero, 2, 1, out there), "own rights"); using (there) { Win.Session(there, session); using (var p = Win.Start(there, "\"" + Program.Exe + "\" --desktop " + sid.Value + " " + how, Program.Folder, Account.Variables(there), new SafeHandle[0])) if (!p.Wait(20000) || p.Code != 0) throw new InvalidOperationException("Your desktop could not be opened for Claude (" + p.Code.ToString("x") + ")."); } }
    }
    /// Windows' own permission for desktop apps to listen, in Claude's account. It may read it and not change it
    public void Microphone(bool open) {
        foreach (string x in new[] { "microphone", @"microphone\NonPackaged" }) using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + x)) {
            k.SetValue("Value", open ? "Allow" : "Deny"); var a = new System.Security.AccessControl.RegistrySecurity(); a.SetSecurityDescriptorSddlForm("O:SYG:SYD:P(A;CI;KA;;;SY)(A;CI;KA;;;BA)(A;CI;KR;;;" + Sid.Value + ")"); k.SetAccessControl(a); }
    }
    /// How programs of the account learn about the passage. Everything else is refused, so this is only so that they need not find out the hard way
    void Settings() {
        string by = "http://127.0.0.1:" + Door, no = "localhost,127.0.0.1,::1"; foreach (string v in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" }) { Variables[v] = by; } Variables["NO_PROXY"] = no; Variables["NODE_USE_ENV_PROXY"] = "1"; Variables.Remove("OneDrive"); Variables.Remove("COWORK_DISABLED"); Variables["DISABLE_AUTOUPDATER"] = "1"; Variables["BROWSER"] = Program.Exe; Git("");
        // programs are told a name for this PC that every PC could have
        foreach (string v in new[] { "_CLUSTER_NETWORK_NAME_", "_CLUSTER_NETWORK_HOSTNAME_", "_CLUSTER_NETWORK_FQDN_", "COMPUTERNAME", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE" }) Variables[v] = "PC"; Variables.Remove("LOGONSERVER");
        // Node and Python get the name "localhost" from a few lines of ours, as Windows' own answer needs what is closed
        string more = Path.Combine(Program.Folder, "localhost"); foreach (string f in new[] { "localhost.js", "sitecustomize.py", "zone.sh" }) { string to = Path.Combine(more, f); using (var s = new StreamReader(Program.Resource(f))) { string text = s.ReadToEnd().Replace("\r\n", "\n"); if (!File.Exists(to) || File.ReadAllText(to) != text) { Directory.CreateDirectory(more); File.WriteAllText(to, text); } } }
        if (Options.Localhost) Variables["CLAUDE_GUARD_LOCALHOST"] = "windows"; else Variables.Remove("CLAUDE_GUARD_LOCALHOST"); if (Options.Localhost && Options.Zone) { Variables.Remove("NODE_OPTIONS"); Variables.Remove("PYTHONPATH"); } else { Variables["NODE_OPTIONS"] = "--require \"" + Path.Combine(more, "localhost.js").Replace('\\', '/') + "\""; Variables["PYTHONPATH"] = more; }
        // the time zone of your home, for the programs that look at this variable: the Claude app and Claude Code do. Git's own programs and Python would take it for that of
        // Greenwich, and get it said in another way (see zone.sh). A file of your own for BASH_ENV still gets its turn there
        string file = Path.Combine(more, "zone.sh").Replace('\\', '/'), own; if (Variables.TryGetValue("BASH_ENV", out own) && own != file) Variables["CLAUDE_GUARD_BASH_ENV"] = own;
        if (!Options.Zone) { Variables["TZ"] = Shown.Zone; Variables["BASH_ENV"] = file; } else { Variables.Remove("TZ"); if (Variables.TryGetValue("CLAUDE_GUARD_BASH_ENV", out own)) Variables["BASH_ENV"] = own; else Variables.Remove("BASH_ENV"); }
        if (!Options.Region) foreach (string v in Variables.Keys.Where(Shown.Speaks).ToList()) Variables[v] = Shown.Variable(Variables[v]);
        using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings")) { k.SetValue("ProxyEnable", 1); k.SetValue("ProxyServer", "127.0.0.1:" + Door); k.SetValue("ProxyOverride", "localhost;127.0.0.1;[::1]"); k.DeleteValue("AutoConfigURL", false); k.SetValue("AutoDetect", 0); }
        // a folder that Claude opens comes up in your own Explorer (see Hand.cs), as the Explorer of another account shows nothing
        foreach (string kind in new[] { "Directory", "Drive", "Folder" }) using (var k = Registry.Users.CreateSubKey(Sid.Value + @"_Classes\" + kind + @"\shell")) { k.SetValue("", "open"); foreach (string word in new[] { "open", "explore" }) using (var c = k.CreateSubKey(word + @"\command")) { c.SetValue("", "\"" + Program.Exe + "\" --open \"%1\""); c.SetValue("DelegateExecute", ""); } }
        // and a document or picture in your own program. Its name and icon in the dialogs stay as they are
        foreach (string kind in Hand.Kinds) { string was = Words(kind, ""), ours = "ClaudeGuard" + kind; using (var k = Registry.Users.CreateSubKey(Sid.Value + @"_Classes\" + ours)) { k.SetValue("", (was == null ? null : Words(was, "")) ?? kind.Substring(1).ToUpperInvariant() + " file"); string icon = was == null ? null : Words(was + @"\DefaultIcon", ""); if (icon != null) using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", icon, RegistryValueKind.ExpandString); using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + Program.Exe + "\" --open \"%1\""); } using (var k = Registry.Users.CreateSubKey(Sid.Value + @"_Classes\" + kind)) k.SetValue("", ours);
            // some PCs come with a choice of program for every new account, which would go first. It is taken out, and as some write it back, it leads to your own program as well
            string chosen = null, at = Sid.Value + @"\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + kind; try { using (var k = Registry.Users.OpenSubKey(at + @"\UserChoice")) chosen = k == null ? null : k.GetValue("ProgId") as string; } catch (Exception) { }
            foreach (string c in new[] { was, chosen }) if (c != null && Regex.IsMatch(c, @"^[\w.]+$") && !c.StartsWith("ClaudeGuard")) using (var k = Registry.Users.CreateSubKey(Sid.Value + @"_Classes\" + c + @"\shell\open\command")) { k.SetValue("", "\"" + Program.Exe + "\" --open \"%1\""); k.SetValue("DelegateExecute", ""); }
            try { Registry.Users.DeleteSubKeyTree(at, false); } catch (Exception) { } }
        // the picture that stands with a notification of the guard's
        string picture = Path.Combine(Program.Folder, "icon.png"); if (!File.Exists(picture)) try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(Program.Exe)) using (var b = i.ToBitmap()) b.Save(picture, System.Drawing.Imaging.ImageFormat.Png); } catch (Exception) { }
        using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\Software\Policies\Microsoft\Edge")) { k.SetValue("HideFirstRunExperience", 1); k.SetValue("StartupBoostEnabled", 0); k.SetValue("BackgroundModeEnabled", 0); k.SetValue("WebRtcLocalhostIpHandling", "disable_non_proxied_udp"); }
        Microphone(Options.Microphone);
        // the terminal: a letter that has the signs Claude Code uses, drawn in a way that borrows missing ones from other letters
        using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\Console")) if (k.GetValue("UseDx") == null) {
            k.SetValue("UseDx", 1); if (File.Exists(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\Fonts\CascadiaMono.ttf"))) k.SetValue("FaceName", "Cascadia Mono"); k.SetValue("FontFamily", 0x36); k.SetValue("FontSize", 18 << 16); k.SetValue("WindowSize", 34 << 16 | 120); k.SetValue("ScreenBufferSize", 9000 << 16 | 120); }
        // the extra container that these browsers put around each page does not work for a second account: pages stay blank. The rest of their own sandbox stays on
        foreach (string b in new[] { @"Microsoft\Edge", @"Google\Chrome", @"BraveSoftware\Brave" }) using (var k = Registry.Users.CreateSubKey(Sid.Value + @"\Software\Policies\" + b)) k.SetValue("RendererAppContainerEnabled", 0);
    }
    /// Windows cannot ask from in here whether a certificate was called back. curl and Git would then refuse every website; browsers go on, and so do these now
    /// Once, before anything ran in there: later this folder is Claude's, and nothing with the rights of Windows should write in it
    public static void Gently(string home) { string f = Path.Combine(home, ".curlrc"); if (!File.Exists(f)) File.WriteAllText(f, "ssl-revoke-best-effort\n"); }
    /// The link by which the browser hands a sign-in back to Claude leads to the Claude in here
    /// The app writes this anew at each start, without the switch that says where its data is. With the data on another drive that would open a second, empty Claude, so there only Claude Guard can change it
    public void Links(string exe) { string at = Sid.Value + @"_Classes\claude"; Registry.Users.DeleteSubKeyTree(at, false); using (var k = Registry.Users.CreateSubKey(at)) { k.SetValue("", "URL:Claude"); k.SetValue("URL Protocol", ""); using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" " + App + " \"%1\"");
        if (Store.Place != null) { var a = new System.Security.AccessControl.RegistrySecurity(); a.SetSecurityDescriptorSddlForm("O:SYG:SYD:P(A;CI;KA;;;SY)(A;CI;KA;;;BA)(A;CI;KR;;;" + Sid.Value + ")"); k.SetAccessControl(a); } }
    }
    /// A terminal of Windows with Claude Code in it. When Claude Code ends, the terminal stays. (Started this way it is Windows' own old one: the newer one starts only for you.)
    /// The few lines are in a file, as that terminal takes a command apart wherever there is a space in a path
    public static string Terminal { get {
        string s = Environment.SystemDirectory + "\\", file = Path.Combine(Code.Folder, "claude-here.cmd"); File.WriteAllText(file, "@echo off\r\ntitle Claude Code, behind your VPN\r\n\"%~dp0claude.exe\"\r\n"); return "\"" + s + "conhost.exe\" \"" + s + "cmd.exe\" /d /k claude-here";
    } }
    public const string Flags = "--proxy-server=http://127.0.0.1:7171 --force-webrtc-ip-handling-policy=disable_non_proxied_udp";
    /// The same for the Claude app, which also has to be told where its data is if that is on another drive: it asks Windows and not a variable. The switch is one of its own
    public string App { get { return Flags + (Store.Place == null ? "" : " --user-data-dir=" + Home + @"\AppData\Roaming\Claude"); } }

    static string Words(string key, string name) { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + key)) { var s = k == null ? null : k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; return string.IsNullOrEmpty(s) ? null : s; } }
    /// The app is to write down what Windows refuses it, such as showing a file in its folder: see Bell.cs. It begins this file anew at each start
    public Dictionary<string, string> Tells() { return new Dictionary<string, string> { { "ELECTRON_ENABLE_LOGGING", "file" }, { "ELECTRON_LOG_FILE", Bell.Engine(Home) } }; }
    /// The extensions of your own Claude app, each once. Only while the app in here is closed
    /// Before the app opens: its MCP servers get the way through the VPN as well
    public void Servers() { Habits.Ways(entered, Home, Variables); }
    public void Extensions(string yours) { if (Options.Keys) Kept.List("extensions", Habits.Extensions(entered, yours, Home, Kept.List("extensions"))); }

    /// Starts a program behind the wall. It and all that it starts are in one job, and end with it
    public Started Start(string line, string folder, SafeHandle output, bool window, out SafeFileHandle job, Dictionary<string, string> more = null) {
        lock (one) { var j = Win.Job(); try { Network.Join(j, network); var v = new Dictionary<string, string>(Variables, StringComparer.OrdinalIgnoreCase); if (more != null) foreach (var p in more) v[p.Key] = p.Value; var made = Win.Start(Options.Microphone ? hears : token, line, folder, v, new SafeHandle[] { j }, output, null, window); job = j; return made; } catch { j.Dispose(); throw; } }
    }
    /// What Claude needs for Windows' dialogs: how they look, and to see the screen (see Desktop.See), unless you keep it from Claude
    public void Ready(bool sees) { Theme(); There(Session, Sid, sees ? "see" : "on"); }
    public void Theme() { Desktop.Theme(Session, Sid, true); }
    /// Light or dark was changed while Claude is open
    public void Look() { Theme(); There(Session, Sid, "look"); }
    /// To be called again and again: Windows forgets a part of it when a service starts anew or a network card comes. Returns whether it had to do something
    public bool Again() { if (!doors.Changed) return false; doors.Again(true); return true; }
    /// Again only what services open to everybody when they start
    public void Late() { doors.Late(); }
    void Rules() { Firewall.Shut(Sid, network, s => Said.AppendLine(s)); }
    /// Whether the rules in Windows' filter are all still there. If something took them out, they are put back
    public bool Whole() { if (Firewall.Whole()) return true; Rules(); return false; }
    /// The name "localhost" for every program, or no longer
    public void Localhost(bool on) { doors.Localhost = on; Said.Append(doors.Shut(true)); Settings(); }

    // ---------- your files ----------
    /// Opens your files to Claude's account, and closes what stays closed. The first time that takes a while, later only a moment. `vpn`: folders of your VPN app
    public void Files(string yours, string userSid, IEnumerable<string> vpn, Action<int> far, Func<bool> stop, Action<string> say) {
        First(Sid, say); string last = Kept.Text("home"); if (last != null && !Shared.Same(last, yours)) { say("somebody else's files are closed again"); Shut(Sid, last, say, far); } Kept.Text("home", yours);
        var y = new Yours(Sid, yours) { Say = say, Far = far, Stop = stop, Unfinished = Kept.Text("unfinished"), Begin = p => Kept.Text("unfinished", p), Anew = Kept.Text("closing") != "2" }; var closed = Doors.Programs().Concat(vpn).ToList(); var was = Kept.List("shut"); Kept.List("shut", was.Concat(closed)); var now = y.Open(Options.Keys, closed, was); Kept.List("shut", stop() ? was.Concat(now) : now); if (stop()) return; Kept.Text("closing", "2"); Unpass(Sid);
        var given = Kept.List("folders"); foreach (string f in Known(userSid, yours).Concat(given).Where(f => !Inside(f, yours) && Directory.Exists(f))) if (Opening.Has(f, Sid, false) != Opening.Use) { Kept.List("given", Kept.List("given").Concat(new[] { f })); Opening.Allow(f, Sid, Opening.Use, (n, bad) => far(n), stop, given.Contains(f) ? new SecurityIdentifier(userSid) : null); }
        // and folders on your drives that their permissions keep for you alone: Claude's account gets its line there as well, as if you had given them
        var you = new SecurityIdentifier(userSid); string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows); var apart = new[] { windows, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Path.Combine(Path.GetPathRoot(windows), "Users"), yours, Home, Store.Place }.Where(d => !string.IsNullOrEmpty(d)).ToList();
        foreach (string drive in Drives(true).Where(Due)) foreach (string f in Looked(drive, () => Opening.Lonely(drive, you, Sid, p => apart.Any(d => Inside(p, d) || Inside(d, p)))).Where(f => Shared.Wrong(f, yours) == null)) { if (stop()) return; say("a folder that is yours alone is opened to Claude, on " + drive); Kept.List("given", Kept.List("given").Concat(new[] { f })); Opening.Allow(f, Sid, Opening.Use, (n, bad) => far(n), stop, you); }
        Kept.List("copied", Copies.Copy(entered, yours, Home, Options.Keys, Kept.List("copied"))); Kept.List("habits", Habits.Copy(entered, yours, Home, Options.Keys, Kept.List("habits"))); Yours_(userSid, yours);
        SafeFileHandle yourself; if (Service.WTSQueryUserToken(Session, out yourself)) using (yourself) Kept.List("logins", Logins.Copy(yourself, entered, Options.Keys, Kept.List("logins")));
    }
    /// When each drive was looked through, and how long that took. A folder that you make later is found at the next check;
    /// a drive that takes long is not looked through again before ten minutes are over
    static readonly Dictionary<string, long[]> looked = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
    static readonly System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
    static bool Due(string drive) { long[] l; lock (looked) return !looked.TryGetValue(drive, out l) || l[1] < 1500 || since.ElapsedMilliseconds - l[0] > 600000; }
    static List<string> Looked(string drive, Func<List<string>> look) { var clock = System.Diagnostics.Stopwatch.StartNew(); var found = look(); lock (looked) looked[drive] = new[] { since.ElapsedMilliseconds, clock.ElapsedMilliseconds }; return found; }
    /// The drives of this PC that Claude can use: those with a letter, built in or plugged in. `rights`: only those that have permissions for each folder
    public static List<string> Drives(bool rights) {
        var all = new List<string>(); foreach (var d in DriveInfo.GetDrives()) try { if ((d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady && (!rights || d.DriveFormat == "NTFS" || d.DriveFormat == "ReFS")) all.Add(d.Name.TrimEnd('\\')); } catch (IOException) { } catch (UnauthorizedAccessException) { } return all;
    }
    /// What Claude should be able to open, each with a name that tells nothing about you: "Desktop=C:\Users\...\Desktop|drive D:=D:\"
    public static string Open(string userSid, string yours) {
        var all = new List<string> { "your own folder=" + yours }; foreach (var p in new[] { "Desktop", "Documents=Personal", "Downloads={374DE290-123F-4565-9164-39C4925E467B}" }) { string name = p.Split('=')[0], at = null; try { at = Of(userSid, p.Split('=').Last(), yours); } catch (Exception) { } at = at ?? Path.Combine(yours, name); if (Directory.Exists(at)) all.Add(name + "=" + at); }
        foreach (string d in Drives(false)) all.Add("drive " + d + "=" + d + "\\"); return string.Join("|", all.Where(a => !a.Substring(a.IndexOf('=') + 1).Contains("|")));
    }
    /// Lines in the folders above given ones, from a version up to 4.1, are taken back (see NoPass in Opening.cs)
    static void Unpass(SecurityIdentifier sid) { foreach (string p in Kept.List("passed")) Opening.NoPass(p, sid); Kept.Text("passed", null); }
    static bool Inside(string f, string d) { return (f.TrimEnd('\\') + "\\").StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
    static readonly string[] Places = { "Desktop", "Personal", "{374DE290-123F-4565-9164-39C4925E467B}", "My Pictures", "My Music", "My Video" }; const string Shell = @"\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
    static string Of(string userSid, string name, string yours) { using (var k = Registry.Users.OpenSubKey(userSid + Shell)) { string s = k == null ? null : k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; if (s == null) return null; s = Regex.Replace(s, "%USERPROFILE%", yours.Replace("$", "$$"), RegexOptions.IgnoreCase); return s.Contains("%") || s.StartsWith(@"\\") ? null : s; } }
    /// Your documents, downloads and so on, wherever you keep them
    static IEnumerable<string> Known(string userSid, string yours) { return Places.Select(p => Of(userSid, p, yours)).Where(p => p != null && Shared.Wrong(p, yours) == null); }
    /// Claude's dialogs show your folders, and what it downloads goes to yours. Programs of yours are found, and Git knows your name
    void Yours_(string userSid, string yours) {
        using (var k = Registry.Users.CreateSubKey(Sid.Value + Shell)) foreach (string p in Places) { string at = Of(userSid, p, yours); if (at != null && Directory.Exists(at)) k.SetValue(p, at, RegistryValueKind.ExpandString); }
        lock (one) { foreach (var v in Taste.Variables(userSid, yours, Options.Keys)) Variables[v.Key] = v.Value; string more = Taste.Paths(userSid, yours); Variables["PATH"] = string.Join(";", new[] { Code.Folder, Path.Combine(Home, @"AppData\Roaming\npm"), Path_, more }.Where(x => !string.IsNullOrEmpty(x))); Settings(); Git(Path.Combine(yours, ".gitconfig")); }
    }
    string Path_ { get { return path ?? (path = Variables.ContainsKey("PATH") ? Variables["PATH"] : ""); } } string path;
    /// Git's own settings for these programs, in variables so that no file is changed: your folders belong to you and not to Claude's account, which Git would refuse to work in
    void Git(string yours) {
        var all = new List<string[]> { new[] { "http.schannelCheckRevoke", "false" }, new[] { "safe.directory", "*" } }; if (File.Exists(yours)) { all.Add(new[] { "include.path", yours.Replace('\\', '/') }); foreach (string key in Proxies(File.ReadAllText(yours))) all.Add(new[] { key, "http://127.0.0.1:" + Door }); }
        Variables["GIT_CONFIG_COUNT"] = "" + all.Count; for (int i = 0; i < all.Count; i++) { Variables["GIT_CONFIG_KEY_" + i] = all[i][0]; Variables["GIT_CONFIG_VALUE_" + i] = all[i][1]; }
    }
    /// A way by a port of this PC, as one sets it in Git for a VPN app, leads nowhere behind the wall: the names of those settings, so that they can lead through the passage
    public static List<string> Proxies(string settings) {
        var all = new List<string>(); string part = ""; foreach (string l in settings.Split('\n')) { var m = Regex.Match(l, @"^\s*\[(https?)(?:\s+""([^""]+)"")?\s*\]", RegexOptions.IgnoreCase); if (m.Success) part = m.Groups[1].Value.ToLowerInvariant() + (m.Groups[2].Success ? "." + m.Groups[2].Value : ""); else if (Regex.IsMatch(l, @"^\s*\[")) part = "";
            if (part != "" && Regex.IsMatch(l, @"^[^#;]*\bproxy\s*=.*(127\.0\.0\.1|localhost)", RegexOptions.IgnoreCase)) all.Add(part + ".proxy"); } return all.Distinct().ToList();
    }
    /// What version 1.0 did is taken back once: it closed the folders next to Windows' own, and marked those that you gave to Claude
    static void First(SecurityIdentifier sid, Action<string> say) {
        // first the folders around them: a folder of yours takes over from the one above it
        if (Kept.Text("files") == "2") return; foreach (string d in Kept.List("closed")) try { Doors.Reopen(d, sid); } catch (Exception e) { say("closed by 1.0: " + e.Message); } foreach (string f in Kept.List("folders")) try { Shared.Old(f, sid); } catch (Exception e) { say("a folder of 1.0: " + e.Message); } Kept.Text("closed", null); Kept.Text("files", "2");
    }
    /// Your files, closed to Claude again as they were before
    static void Shut(SecurityIdentifier sid, string yours, Action<string> say, Action<int> far) {
        new Yours(sid, yours) { Say = say, Far = far }.Close(Kept.List("shut")); foreach (string f in Kept.List("given")) Opening.Allow(f, sid, 0, (n, bad) => far(n)); Unpass(sid); Kept.Text("shut", null); Kept.Text("closing", null); Kept.Text("given", null); Kept.Text("home", null); Kept.Text("unfinished", null);
    }
    /// Counts up each time Windows starts. Networks of their own are gone then, and their numbers may belong to somebody else
    static string Boot { get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters")) return "" + (k == null ? null : k.GetValue("BootId")); } }
    /// The network of its own from last time, if Windows has not been restarted since and nothing but the loopback is in it. 0: none.
    /// It is kept, as Windows takes up to minutes to remove one whose connections ended only just now, and stops everything that waits for it
    static int Old() { int old = Left(); if (old > 1) try { if (Network.Cards(old).Length == 1) return old; } catch (System.ComponentModel.Win32Exception) { } return 0; }
    static int Left() { var was = (Kept.Text("network") ?? "").Split('@'); int old; return was.Length == 2 && was[1] == Boot && was[1] != "" && int.TryParse(was[0], out old) && old > 1 ? old : 0; }
    /// A program of Windows removes it, so that nothing of Claude Guard has to wait. Should even that not work: it is empty, and gone when Windows restarts
    static void Gone(Action<string> say) {
        int old = Left(); Kept.Text("network", null); if (old == 0) return; string line = "-NoProfile -NonInteractive -Command \"Add-Type -Namespace W -Name N -MemberDefinition '[DllImport(\\\"iphlpapi.dll\\\")] public static extern int DeleteCompartment(int n);'; [void][W.N]::DeleteCompartment(" + old + ")\"";
        try { using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), line) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory })) say("network of its own: " + (p.WaitForExit(3000) ? "removed" : "Windows still removes it")); } catch (System.ComponentModel.Win32Exception e) { say("network of its own: " + e.Message); }
    }

    public Action<string> Step = s => { };
    public void Dispose() {
        if (passage != null) passage.Dispose(); if (Lent != null) Lent.Close(); Step("passage closed"); if (hive != IntPtr.Zero) Account.Unload(entered, hive); Step("its settings closed"); if (token != null) token.Dispose(); if (hears != null) hears.Dispose(); if (entered != null) entered.Dispose();
    }
    /// Takes away everything that Windows would otherwise keep. The account's own folder goes with it, and with that Claude's sign-in and chats kept on this PC
    public static void Remove(Action<string> say) {
        Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeDebugPrivilege"); Gone(say);
        var sid = Account.Sid(Name); Firewall.Open(false, say); if (sid == null) return;
        First(sid, say); string yours = Kept.Text("home"); int files = 0; if (yours != null) Shut(sid, yours, say, n => files = n); say("your files closed again: " + files);
        var doors = new Doors(sid); doors.Was = Kept.Bytes("programs"); say(doors.Shut(false)); foreach (var s in System.Diagnostics.Process.GetProcesses().Select(p => p.SessionId).Distinct()) { try { Desktop.Names(s, sid, false); Desktop.Theme(s, sid, false); } catch (Exception e) { say(e.Message); } if (s != 0) try { There(s, sid, "off"); } catch (Exception e) { say(e.Message); } } 
        say("your desktop closed"); Account.Remove(Name, Store.Unjoin); say("account removed");
    }
}
