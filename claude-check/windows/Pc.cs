// Asks this PC about its owner, its keys, its hardware and what is done on it, the ways any ordinary program can. Private files are
// looked at here to count things; what is in them is never shown, kept or sent.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static class Pc {
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    // ---------- small helpers. Whatever cannot be read counts as not there ----------
    public static T Try<T>(Func<T> f, T otherwise = default(T)) { try { return f(); } catch (Exception) { return otherwise; } }
    public static string Read(string path, int most = 4 << 20) {
        return Try(() => { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var b = new byte[Math.Min(most, f.Length)]; int n = f.Read(b, 0, b.Length); return Encoding.UTF8.GetString(b, 0, n).TrimStart('\uFEFF'); } });
    }
    public static bool Readable(string path) { return Try(() => { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return true; }); }
    public static string[] Files(string folder, string pattern = "*") { return Try(() => Directory.GetFiles(folder, pattern), new string[0]); }
    public static string[] Folders(string folder, string pattern = "*") { return Try(() => Directory.GetDirectories(folder, pattern), new string[0]); }
    public static object Json(string text) { return Try(() => new JavaScriptSerializer { MaxJsonLength = 256 << 20, RecursionLimit = 200 }.DeserializeObject(text)); }
    /// A value inside: Dig(json, "profile", "info_cache")
    public static object Dig(object o, params string[] path) { foreach (string p in path) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(p, out o)) return null; } return o; }
    public static Dictionary<string, object> Map(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
    public static object Value(string path, string name) {
        return Try(() => { using (var root = RegistryKey.OpenBaseKey(path.StartsWith("HKLM") ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default)) using (var k = root.OpenSubKey(path.Substring(5))) return k == null ? null : k.GetValue(name); });
    }
    public static string Words(string path, string name) { return Value(path, name) as string; }
    public static string[] Keys(string path) {
        return Try(() => { using (var root = RegistryKey.OpenBaseKey(path.StartsWith("HKLM") ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default)) using (var k = root.OpenSubKey(path.Substring(5))) return k == null ? new string[0] : k.GetSubKeyNames(); }, new string[0]);
    }
    public static string[] Names(string path) {
        return Try(() => { using (var root = RegistryKey.OpenBaseKey(path.StartsWith("HKLM") ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default)) using (var k = root.OpenSubKey(path.Substring(5))) return k == null ? new string[0] : k.GetValueNames(); }, new string[0]);
    }
    public static List<Dictionary<string, object>> Wmi(string query, string scope = @"root\cimv2") {
        return Try(() => { using (var s = new ManagementObjectSearcher(scope, query)) { s.Options.Timeout = TimeSpan.FromSeconds(6); return s.Get().Cast<ManagementBaseObject>().Select(o => o.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => p.Value)).ToList(); } }, new List<Dictionary<string, object>>());
    }
    public static List<string> Unique(IEnumerable<string> all) { return all.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }

    // ---------- you ----------
    public static void Person(Facts f) {
        f.UserName = Environment.UserName; f.Computer = Environment.MachineName; var b = new StringBuilder(256); int n = b.Capacity; f.FullName = GetUserNameEx(3, b, ref n) ? b.ToString() : null;
        if (string.IsNullOrEmpty(f.FullName)) f.FullName = Wmi("SELECT FullName FROM Win32_UserAccount WHERE LocalAccount=TRUE AND Name='" + f.UserName.Replace("\\", "\\\\").Replace("'", "\\'") + "'").Select(u => u["FullName"] as string).FirstOrDefault() ?? "";
        f.Owner = Words(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "RegisteredOwner"); f.Git = Answers.GitIdentity(Read(Path.Combine(Home, ".gitconfig")) ?? Read(Path.Combine(Home, @".config\git\config")));
        f.Accounts = Unique(Keys(@"HKCU\Software\Microsoft\IdentityCRL\UserExtendedProperties").Concat(Keys(@"HKCU\Software\Microsoft\OneDrive\Accounts").Select(k => Words(@"HKCU\Software\Microsoft\OneDrive\Accounts\" + k, "UserEmail")))
            .Concat(Keys(@"HKCU\Software\Microsoft\Office\16.0\Common\Identity\Identities").Select(k => Words(@"HKCU\Software\Microsoft\Office\16.0\Common\Identity\Identities\" + k, "EmailAddress"))).Concat(BrowserAccounts()));
        f.Games = Unique(Regex.Matches(Read(Path.Combine(Words(@"HKCU\Software\Valve\Steam", "SteamPath") ?? "?", @"config\loginusers.vdf")) ?? "", "\"(?:AccountName|PersonaName)\"\\s+\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value));
        string sid = Try(() => WindowsIdentity.GetCurrent().User.Value); f.Picture = Files(Path.Combine(Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public", "AccountPictures", sid ?? "?"), "*.jpg").Length > 0;
        f.Work = Try(Joined) ?? Wmi("SELECT Domain, PartOfDomain FROM Win32_ComputerSystem").Where(c => Equals(c["PartOfDomain"], true)).Select(c => c["Domain"] as string).FirstOrDefault();
    }
    static string Joined() { IntPtr p; return NetGetAadJoinInformation(null, out p) != 0 || p == IntPtr.Zero ? null : Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 5 * IntPtr.Size)) ?? "a work or school account"; }
    static readonly string[][] browsers = { new[] { "Chrome", @"Google\Chrome\User Data" }, new[] { "Edge", @"Microsoft\Edge\User Data" }, new[] { "Brave", @"BraveSoftware\Brave-Browser\User Data" }, new[] { "Vivaldi", @"Vivaldi\User Data" }, new[] { "Chromium", @"Chromium\User Data" }, new[] { "Arc", @"Packages\TheBrowserCompany.Arc_ttt1ap7aakyb4\LocalCache\Local\Arc\User Data" } };
    static IEnumerable<string> BrowserAccounts() {
        return browsers.SelectMany(b => Map(Dig(Json(Read(Path.Combine(Local, b[1], "Local State"), 64 << 20)), "profile", "info_cache")).Values.Select(v => Map(v))).SelectMany(p => new[] { Dig(p, "user_name") as string, Dig(p, "gaia_name") as string });
    }

    // ---------- where you are from ----------
    public static void Place(Facts f) {
        f.Zone = TimeZoneInfo.Local.Id; var b = new StringBuilder(16); f.Region = Try(() => GetUserDefaultGeoName(b, 16) > 0 ? Try(() => new RegionInfo(b.ToString()).EnglishName, b.ToString()) : RegionInfo.CurrentRegion.EnglishName, "?"); f.Format = CultureInfo.CurrentCulture.EnglishName;
        f.Languages = Unique((Value(@"HKCU\Control Panel\International\User Profile", "Languages") as string[] ?? new[] { CultureInfo.CurrentUICulture.Name }).Select(l => Try(() => CultureInfo.GetCultureInfo(l).EnglishName, l)));
        var list = new IntPtr[64]; int n = GetKeyboardLayoutList(64, list); f.Keyboards = Unique(list.Take(n).Select(k => Try(() => CultureInfo.GetCultureInfo((int)((long)k & 0xffff)).EnglishName)));
    }

    // ---------- your files and keys ----------
    public static void Private(Facts f) {
        foreach (var x in new[] { new[] { "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }, new[] { "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) }, new[] { "Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) }, new[] { "Downloads", Words(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}") ?? Path.Combine(Home, "Downloads") }, new[] { "OneDrive", Environment.GetEnvironmentVariable("OneDrive") } }) {
            string at = x[1] == null ? null : Environment.ExpandEnvironmentVariables(x[1]); int n = at == null ? -1 : Try(() => Directory.EnumerateFileSystemEntries(at).Take(100000).Count(e => !e.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)), -1); if (n >= 0) f.Folders[x[0]] = n;
        }
        f.OpenKeys = Files(Path.Combine(Home, ".ssh")).Where(p => Answers.OpenKey(Read(p, 65536)) == true).Select(Path.GetFileName).ToList();
        var histories = Files(Path.Combine(Roaming, @"Microsoft\Windows\PowerShell\PSReadLine"), "*_history.txt").Concat(new[] { Path.Combine(Home, ".bash_history") }).Select(p => Read(p, 16 << 20)).Where(t => t != null).ToList(); f.History = histories.Count > 0;
        f.SecretLines = histories.Sum(t => t.Split('\n').Count(Answers.LooksSecret));
        f.KeyVariables = Unique(new[] { EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine }.SelectMany(t => Try(() => Environment.GetEnvironmentVariables(t).Cast<System.Collections.DictionaryEntry>().Where(e => Answers.IsKeyName((string)e.Key) && ((string)e.Value ?? "").Length > 5).Select(e => (string)e.Key).ToList(), new List<string>())));
        f.Logins = new[] {
            new[] { "AWS", Path.Combine(Home, @".aws\credentials"), "secret" }, new[] { "Git", Path.Combine(Home, ".git-credentials"), "" }, new[] { "GitHub", Path.Combine(Roaming, @"GitHub CLI\hosts.yml"), "oauth_token" }, new[] { "Google Cloud", Path.Combine(Roaming, @"gcloud\credentials.db"), "" }, new[] { "Azure", Path.Combine(Home, @".azure\msal_token_cache.json"), "" },
            new[] { "Docker", Path.Combine(Home, @".docker\config.json"), "\"auth\"" }, new[] { "npm", Path.Combine(Home, ".npmrc"), "_auth" }, new[] { "Python packages", Path.Combine(Home, ".pypirc"), "password" }, new[] { "Kubernetes", Path.Combine(Home, @".kube\config"), "users:" }, new[] { "netrc", Path.Combine(Home, "_netrc"), "password" }, new[] { ".netrc", Path.Combine(Home, ".netrc"), "password" },
            new[] { "FileZilla", Path.Combine(Roaming, @"FileZilla\sitemanager.xml"), "<Pass" }, new[] { "Codex", Path.Combine(Home, @".codex\auth.json"), "" }, new[] { "Claude Code", Path.Combine(Home, @".claude\.credentials.json"), "claudeAiOauth" } }.Where(x => x[2] == "" ? Readable(x[1]) : (Read(x[1]) ?? "").Contains(x[2])).Select(x => x[0]).ToList();
        if (Keys(@"HKCU\Software\Martin Prikryl\WinSCP 2\Sessions").Any(k => Words(@"HKCU\Software\Martin Prikryl\WinSCP 2\Sessions\" + k, "Password") != null)) f.Logins.Add("WinSCP");
        foreach (var b in browsers) if (Folders(Path.Combine(Local, b[1])).Any(p => Readable(Path.Combine(p, "History")) || File.Exists(Path.Combine(p, "History")))) f.Browsing.Add(b[0] + " history");
        foreach (string p in Folders(Path.Combine(Roaming, @"Mozilla\Firefox\Profiles"))) if (File.Exists(Path.Combine(p, "cookies.sqlite"))) { f.Browsing.Add("Firefox history"); f.Browsing.Add("Firefox logins"); break; }
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        f.Mail = new[] { new[] { "Outlook", Path.Combine(Local, @"Microsoft\Outlook"), "*.ost" }, new[] { "Outlook archives", Path.Combine(docs, "Outlook Files"), "*.pst" }, new[] { "Thunderbird", Path.Combine(Roaming, @"Thunderbird\Profiles"), null }, new[] { "Telegram", Path.Combine(Roaming, @"Telegram Desktop\tdata"), null }, new[] { "Discord", Path.Combine(Roaming, @"discord\Local Storage"), null }, new[] { "Slack", Path.Combine(Roaming, @"Slack\Local Storage"), null },
            new[] { "Signal", Path.Combine(Roaming, @"Signal\sql"), null }, new[] { "WhatsApp", Path.Combine(Local, @"Packages\5319275A.WhatsAppDesktop_cv1g1gvanyjgm\LocalState"), null }, new[] { "Teams", Path.Combine(Local, @"Packages\MSTeams_8wekyb3d8bbwe\LocalCache"), null }, new[] { "WeChat", Path.Combine(docs, "WeChat Files"), null }, new[] { "WeChat", Path.Combine(docs, "xwechat_files"), null }, new[] { "QQ", Path.Combine(docs, "Tencent Files"), null }, new[] { "LINE", Path.Combine(Local, @"LINE\Data"), null }, new[] { "Phone Link (texts and calls)", Path.Combine(Local, @"Packages\Microsoft.YourPhone_8wekyb3d8bbwe\LocalCache\Indexed"), null } }
            .Where(x => x[2] == null ? Try(() => Directory.EnumerateFileSystemEntries(x[1]).Any()) : Files(x[1], x[2]).Length > 0).Select(x => x[0]).Distinct().ToList();
        f.Saved = SavedPasswords(); f.Linux = Unique(Keys(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss").Select(k => Words(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss\" + k, "DistributionName")));
    }
    /// Names in Credential Manager for which Windows hands out the password as well. The passwords themselves are not looked at
    static List<string> SavedPasswords() {
        int n; IntPtr all; var names = new List<string>(); if (!CredEnumerate(null, 1, out n, out all)) return names;
        try {
            for (int i = 0; i < n; i++) {
                IntPtr c = Marshal.ReadIntPtr(all, i * IntPtr.Size); int at = 8 + 2 * IntPtr.Size + 8, size = Marshal.ReadInt32(c, at);      // flags, type, name, comment, when, then how long the password is
                if (Marshal.ReadInt32(c, 4) == 1 && size > 0) names.Add(Regex.Replace(Marshal.PtrToStringUni(Marshal.ReadIntPtr(c, 8)) ?? "?", "^LegacyGeneric:target=", ""));
            }
        } finally { CredFree(all); } return names.Distinct().OrderBy(x => x).ToList();
    }

    // ---------- what you do here ----------
    public static void Doing(Facts f) {
        int me = Process.GetCurrentProcess().Id; var titles = new List<string>();
        EnumWindows((w, p) => { int pid; GetWindowThreadProcessId(w, out pid); if (pid == me || !IsWindowVisible(w)) return true; int hidden; if (DwmGetWindowAttribute(w, 14, out hidden, 4) == 0 && hidden != 0) return true; var t = new StringBuilder(300); GetWindowText(w, t, 300); titles.Add(t.ToString()); return true; }, IntPtr.Zero);
        f.Windows = Unique(titles).Where(t => t != "Program Manager" && t != "Windows Input Experience").ToList(); f.Programs = Process.GetProcesses().Length;
        f.Recent = Try(() => new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent)).GetFiles("*.lnk").OrderByDescending(x => x.LastWriteTime).Select(x => Path.GetFileNameWithoutExtension(x.Name)).ToList(), new List<string>());
        f.Started = Started(); f.LookedUp = Try(Net.LookedUp, new List<string>());
        f.Sticks = Unique(Keys(@"HKLM\SYSTEM\CurrentControlSet\Enum\USBSTOR").SelectMany(d => Keys(@"HKLM\SYSTEM\CurrentControlSet\Enum\USBSTOR\" + d).Select(s => Words(@"HKLM\SYSTEM\CurrentControlSet\Enum\USBSTOR\" + d + @"\" + s, "FriendlyName") ?? d)));
        if (IsClipboardFormatAvailable(13) || IsClipboardFormatAvailable(1)) f.Clipboard.Add("text"); if (IsClipboardFormatAvailable(2) || IsClipboardFormatAvailable(8)) f.Clipboard.Add("picture"); if (IsClipboardFormatAvailable(15)) f.Clipboard.Add("files");
        f.ClipboardHistory = Equals(Value(@"HKCU\Software\Microsoft\Clipboard", "EnableClipboardHistory"), 1); f.Notifications = Readable(Path.Combine(Local, @"Microsoft\Windows\Notifications\wpndatabase.db"));
    }
    /// The programs you started, the last ones first, from the list that Windows keeps for its Start menu
    static List<string> Started() {
        var all = new List<KeyValuePair<long, string>>(); string at = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";
        foreach (string k in Keys(at)) foreach (string name in Names(at + @"\" + k + @"\Count")) {
            var b = Value(at + @"\" + k + @"\Count", name) as byte[]; if (b == null || b.Length < 68) continue; long when = BitConverter.ToInt64(b, 60); if (when <= 0) continue;
            string p = Answers.Turned(name); if (p.StartsWith("UEME_") || p.StartsWith("Microsoft.AutoGenerated")) continue; p = p.Split('\\').Last(); if (p.Contains("!")) p = p.Split('!')[0].Split('_')[0]; all.Add(new KeyValuePair<long, string>(when, Regex.Replace(p, @"\.(exe|lnk)$", "", RegexOptions.IgnoreCase)));
        }
        return Unique(all.OrderByDescending(x => x.Key).Select(x => x.Value));
    }

    // ---------- what Windows allows ----------
    const string Consent = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    static bool? Said(string path) { string v = Words(path, "Value"); return v == null ? (bool?)null : v == "Allow"; }
    public static Asked AskedFor(string what, string package) {
        string mine = @"HKCU\" + Consent + what; var a = new Asked { Pc = Said(@"HKLM\" + Consent + what), You = Said(mine), Apps = Said(mine + @"\NonPackaged"), Claude = package == null ? null : Said(mine + @"\" + package) };
        Func<string, DateTime?> last = p => { object v = Value(p, "LastUsedTimeStop"), w = Value(p, "LastUsedTimeStart"); long t = Math.Max(v is long ? (long)v : 0, w is long ? (long)w : 0); return t > 0 ? DateTime.FromFileTime(t) : (DateTime?)null; };
        if (package != null) a.ClaudeUsed = last(mine + @"\" + package); foreach (string k in Keys(mine + @"\NonPackaged")) if (k.IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0) { var t = last(mine + @"\NonPackaged\" + k); if (t != null && (a.ClaudeUsed == null || t > a.ClaudeUsed)) a.ClaudeUsed = t; }
        a.UsedBy = Unique(Keys(mine).Where(k => k != "NonPackaged").Select(k => new { Name = k.Split('_')[0].Split('.').Last(), When = last(mine + @"\" + k) }).Concat(Keys(mine + @"\NonPackaged").Select(k => new { Name = Path.GetFileNameWithoutExtension(k.Split('#').Last()), When = last(mine + @"\NonPackaged\" + k) })).Where(x => x.When != null).OrderByDescending(x => x.When).Select(x => x.Name)); return a;
    }
    public static void Asks(Facts f, string package) {
        f.Camera = AskedFor("webcam", package); f.Microphone = AskedFor("microphone", package); f.Location = AskedFor("location", package);
        const string system = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"; f.NoUac = Equals(Value(system, "EnableLUA"), 0); f.QuietUac = Equals(Value(system, "ConsentPromptBehaviorAdmin"), 0);
        using (var me = WindowsIdentity.GetCurrent()) { f.Elevated = new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); f.Administrator = f.Elevated || Try(() => Linked(me.Token)); }
    }
    /// An administrator's programs run without those rights until you allow them; Windows keeps the full rights linked to them
    static bool Linked(IntPtr token) { int kind, n; return GetTokenInformation(token, 18, out kind, 4, out n) && kind == 3; }

    // ---------- the PC ----------
    public static void Machine(Facts f) {
        int size = GetSystemFirmwareTable(0x52534D42, 0, null, 0); var raw = new byte[Math.Max(size, 0)]; if (size > 0) GetSystemFirmwareTable(0x52534D42, 0, raw, size); var bios = Answers.Firmware(raw); Func<string, string> at = k => bios.ContainsKey(k) ? bios[k] : "";
        f.Serial = new[] { at("serial"), at("board") }.FirstOrDefault(Answers.RealSerial); f.Hardware = at("id"); f.WindowsId = Words(@"HKLM\SOFTWARE\Microsoft\Cryptography", "MachineGuid"); f.Advertising = Equals(Value(@"HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled"), 1) ? Words(@"HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Id") : null;
        f.Disks = Enumerable.Range(0, 16).Select(i => Try(() => DiskSerial(i))).Where(Answers.RealSerial).Distinct().ToList();
        var memory = new byte[64]; BitConverter.GetBytes(64).CopyTo(memory, 0); GlobalMemoryStatusEx(memory); var cards = Try(() => Keys(@"HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}").Select(k => Words(@"HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\" + k, "DriverDesc")).ToList(), new List<string>());
        f.Model = string.Join(", ", Unique(new[] { Answers.RealSerial(at("model")) ? (at("maker") + " " + at("model")).Trim() : null, Words(@"HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"), Math.Round(BitConverter.ToUInt64(memory, 8) / 1073741824.0) + " GB" }.Concat(cards.Where(c => c != null && !c.Contains("Basic")))));
        const string nt = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion"; int build; int.TryParse(Words(nt, "CurrentBuildNumber"), out build); object installed = Value(nt, "InstallDate"); f.System = (Words(nt, "ProductName") ?? "Windows").Replace("Windows 10", build >= 22000 ? "Windows 11" : "Windows 10") + " " + Words(nt, "DisplayVersion") + ", build " + build + "." + Value(nt, "UBR") + (installed is int ? ", installed " + new DateTime(1970, 1, 1).AddSeconds((int)installed).ToString("MMMM yyyy", CultureInfo.InvariantCulture) : "");
        f.Screens = Screens(); f.Drives = Try(() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network || Try(() => d.IsReady && !string.IsNullOrEmpty(d.VolumeLabel))).Select(d => d.Name.TrimEnd('\\') + " " + (d.DriveType == DriveType.Network ? "on the network" : d.VolumeLabel)).ToList(), new List<string>());
        // what is, or was, connected: Bluetooth first, as people's names are in those. Then printers and cameras
        f.Devices = Unique(Keys(@"HKLM\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices").Select(k => Value(@"HKLM\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices\" + k, "Name") as byte[]).Where(b => b != null).Select(b => Encoding.UTF8.GetString(b).TrimEnd('\0'))
            .Concat(Names(@"HKCU\Software\Microsoft\Windows NT\CurrentVersion\Devices").Where(p => !Regex.IsMatch(p, "^(Microsoft (Print to PDF|XPS)|OneNote|Fax)"))).Concat(Wmi("SELECT Name FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='AudioEndpoint'").Select(d => d["Name"] as string)));
        f.Apps = Unique(new[] { @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall" }.SelectMany(p => Keys(p).Where(k => !Equals(Value(p + @"\" + k, "SystemComponent"), 1) && Value(p + @"\" + k, "ParentKeyName") == null).Select(k => Words(p + @"\" + k, "DisplayName")))
            .Concat(Keys(@"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages").Select(k => k.Split('_')[0]).Where(k => !Regex.IsMatch(k, @"^(Microsoft\.|MicrosoftWindows\.|MicrosoftCorporationII\.|Windows\.|windows\.|[0-9a-fA-F-]{36}|NcsiUwpApp|1527c705)")).Select(k => k.Split('.').Last()))).OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
    }
    static string DiskSerial(int number) {
        IntPtr h = CreateFile(@"\\.\PhysicalDrive" + number, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) return null;
        try { var b = new byte[4096]; int n; if (!DeviceIoControl(h, 0x2D1400, new byte[12], 12, b, b.Length, out n, IntPtr.Zero) || n < 28) return null; int at = BitConverter.ToInt32(b, 24); if (at <= 0 || at >= n) return null; return Encoding.ASCII.GetString(b, at, Array.IndexOf(b, (byte)0, at) - at).Trim(); } finally { CloseHandle(h); }
    }
    static List<string> Screens() {
        var all = new List<string>(); var d = new Display(); d.Size = Marshal.SizeOf(d);
        for (int i = 0; EnumDisplayDevices(null, i, ref d, 0); i++) { if ((d.Flags & 1) != 0) { var m = new Display(); m.Size = Marshal.SizeOf(m); var mode = new byte[220]; BitConverter.GetBytes((short)220).CopyTo(mode, 68); EnumDisplaySettings(d.Name, -1, mode); string name = EnumDisplayDevices(d.Name, 0, ref m, 0) ? m.Text : "Screen"; all.Add(name + " " + BitConverter.ToInt32(mode, 172) + "x" + BitConverter.ToInt32(mode, 176) + ", " + BitConverter.ToInt32(mode, 184) + " Hz"); } d.Size = Marshal.SizeOf(d); }
        return all;
    }

    // ---------- networks this PC was in ----------
    public static void Networks(Facts f) {
        f.Networks = Unique(Try(Net.AllNetworks, new List<string>()));
        IntPtr h; int v; try { if (WlanOpenHandle(2, IntPtr.Zero, out v, out h) != 0) return; } catch (DllNotFoundException) { return; }      // a server without Wi-Fi
        try {
            IntPtr cards; if (WlanEnumInterfaces(h, IntPtr.Zero, out cards) != 0) return; int n = Marshal.ReadInt32(cards); f.HasWifi = n > 0;
            for (int i = 0; i < n; i++) {
                var id = (Guid)Marshal.PtrToStructure(cards + 8 + i * 532, typeof(Guid)); IntPtr list; if (WlanGetProfileList(h, ref id, IntPtr.Zero, out list) != 0) continue; int count = Marshal.ReadInt32(list);
                for (int j = 0; j < count; j++) {
                    string name = Marshal.PtrToStringUni(list + 8 + j * 516); f.Networks.Add(name); IntPtr xml; int flags = 4, access;      // 4: with the password as it is. Only looked at whether it comes
                    if (WlanGetProfile(h, ref id, name, IntPtr.Zero, out xml, ref flags, out access) != 0) continue; string text = Marshal.PtrToStringUni(xml); WlanFreeMemory(xml); if (text != null && text.Contains("<protected>false</protected>") && Regex.IsMatch(text, "<keyMaterial>[^<]")) f.Passwords.Add(name);
                }
                WlanFreeMemory(list);
            }
            WlanFreeMemory(cards); f.Networks = Unique(f.Networks);
        } finally { WlanCloseHandle(h, IntPtr.Zero); }
    }

    delegate bool Each(IntPtr w, IntPtr p);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Display { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key; }
    [DllImport("secur32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserNameEx(int kind, StringBuilder name, ref int size);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetGetAadJoinInformation(string tenant, out IntPtr info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetUserDefaultGeoName(StringBuilder name, int size);
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] list);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredEnumerateW")] static extern bool CredEnumerate(string filter, int flags, out int n, out IntPtr all);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr p);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int size, out int need);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder t, int n);
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(int format);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int what, out int value, int size);
    [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(int provider, int table, byte[] b, int size);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] byte[] b);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, int access, int share, IntPtr security, int how, int flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, int code, byte[] ask, int size, [Out] byte[] answer, int most, out int n, IntPtr later);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string of, int i, ref Display d, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string of, int i, [In, Out] byte[] mode);
    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int version, IntPtr zero, out int agreed, out IntPtr h);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr zero);
    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr zero, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern int WlanGetProfileList(IntPtr h, ref Guid id, IntPtr zero, out IntPtr list);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanGetProfile(IntPtr h, ref Guid id, string name, IntPtr zero, out IntPtr xml, ref int flags, out int access);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
}
