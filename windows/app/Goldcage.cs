// goldcage.exe, which you call as claudecage: sets up and runs the desktop. Compiled on your PC by install.cmd with the C# compiler that is part of Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

[assembly: AssemblyTitle("Claude Cage")]
[assembly: AssemblyProduct("Claude Cage")]
[assembly: AssemblyVersion("2.1.0.0")]

/// Where things are: everything in one folder of your account, %LOCALAPPDATA%\ClaudeCage.
static class Place {
    static readonly string me = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    public static readonly string Home = Directory.Exists(Path.Combine(me, "..", "src")) && Path.GetFileName(me) == "app" ? Path.GetFullPath(Path.Combine(me, ".."))
        : Environment.GetEnvironmentVariable("GOLDCAGE_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeCage");
    public static string Src { get { return Path.Combine(Home, "src"); } }
    public static string App { get { return Path.Combine(Home, "app"); } }
    public static string Command { get { return Path.Combine(App, "goldcage.exe"); } }
    public static string Typed { get { return Path.Combine(App, "claudecage.exe"); } }       // the same program, under the name you use
    public static string Window { get { return Path.Combine(App, "Claude Cage.exe"); } }
    public static string Alone { get { return Path.Combine(App, "Claude Cage Native.exe"); } }
    public static bool Arm { get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment")) return "ARM64".Equals(k == null ? null : k.GetValue("PROCESSOR_ARCHITECTURE")); } }
}

/// A desktop of its own: logins, folder, proxy and identity.
class Profile {
    public readonly string Name, Dir; readonly Settings settings;
    public Profile(string name) {
        if (!Regex.IsMatch(name, "^[a-z0-9-]{1,40}$")) throw new Problem("Profile names use a-z, 0-9 and -");
        Name = name; Dir = Path.Combine(Place.Home, "profiles", name); settings = new Settings(Path.Combine(Dir, "config"));
    }
    public static IEnumerable<Profile> All() {
        string d = Path.Combine(Place.Home, "profiles"); if (!Directory.Exists(d)) yield break;
        foreach (string x in Directory.GetDirectories(d)) if (File.Exists(Path.Combine(x, "config"))) yield return new Profile(Path.GetFileName(x));
    }
    public string this[string k] { get { return settings[k]; } set { settings[k] = value; } }
    public bool Exists { get { return settings.Exists; } }
    public IEnumerable<string> Show() { return settings.Show(); }
    public int Number(string k) { int n; return int.TryParse(this[k], out n) ? n : 0; }
    public bool Default { get { return Name == "default"; } }
    public string Prefix { get { return "claudecage" + (Default ? "" : " -p " + Name); } }
    public string Project { get { return Default ? "goldcage" : "goldcage-" + Name; } }
    public bool Native { get { return this["NATIVE"] == "on"; } }
    public bool Files { get { return this["PC_FILES"] != "off"; } }      // Claude works in your real files, see Direct.cs
    public bool Card { get { return this["GPU"] == "on"; } }                // the cage may use your graphics card
    public string FilesDir { get { return Path.Combine(Dir, "pc"); } }
    public IEnumerable<int> HostPorts { get { return this["HOST_PORTS"].Split(',').Where(x => x != "").Select(int.Parse); } }

    public bool ProxyIsHere { get { return IsHere(this["PROXY_HOST"]); } }
    public static bool IsHere(string h) { return h == "localhost" || h == "127.0.0.1"; }
    string Kind { get { return this["PROXY_TYPE"] == "http" ? "http" : "socks5h"; } }
    public string ProxyFromHere { get { return Kind + "://" + (ProxyIsHere ? "127.0.0.1" : this["PROXY_HOST"]) + ":" + this["PROXY_PORT"]; } }
    public string ProxyFromEngine { get { return Engine.FromEngine(this["PROXY_TYPE"], Number("RELAY_PORT")); } }

    /// What compose.yaml asks for.
    public string Environment(long memory) {
        double scale = Scale;
        var e = new Dictionary<string, string> {
            { "PROJECT", Project }, { "ENGINE_PROXY", ProxyFromEngine }, { "BUILD_PROXY", Kind + "://host.docker.internal:" + this["RELAY_PORT"] },
            { "PROXY_HOST", "host.docker.internal" }, { "PROXY_PORT", this["RELAY_PORT"] }, { "PROXY_TYPE", this["PROXY_TYPE"] }, { "HOST_PORTS", string.Join(",", (Native ? new[] { this["NATIVE_PORT"] } : new string[0]).Concat(HostPorts.Select(x => x.ToString()))) },
            { "NATIVE", this["NATIVE"] }, { "CARD", Card ? "on" : "off" }, { "GATEWAY_PORT", this["GATEWAY_PORT"] },
            { "WORKSPACE", "/run/cage/share/" + Name }, { "BOX_UID", "1000" }, { "MEM_LIMIT", memory.ToString() },
            { "MIC", File.Exists(Place.Window) ? "true" : this["MICROPHONE"] },       // the app asks you, and hands it over only while its own switch is on
            { "SCALE", scale >= 2 ? "2" : "1" }, { "DPI", ((int)(96 * scale)).ToString() } };
        foreach (string k in new[] { "DESKTOP_PORT", "WINDOW_PASSWORD", "BOX_HOSTNAME", "DATA_VOLUME", "CAGE_TZ", "CAGE_LANG", "WAYLAND", "DNS_SERVER" }) if (this[k] != "") e[k] = this[k];
        return string.Concat(e.Select(x => x.Key + "=" + x.Value + "\n"));
    }
    public double Scale { get { double s; return double.TryParse(this["SCALE"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out s) ? s : 1; } }
}

static partial class Goldcage {
    const string Help = @"claudecage setup                 first-time setup (asks for your proxy)
claudecage open                  start it if needed and open the window
claudecage start | stop | restart | status
claudecage files                 the shared folder, in Explorer
claudecage pc on | off           Claude works in your real files, without what says who you are; off: only in folders you connect
claudecage claude                Claude Code right here in the terminal, in the folder you are in; no window needed
claudecage shell                 a shell inside the cage
claudecage check                 every privacy check. Nothing goes online until all of them have passed
claudecage sync                  folders you connect while pc is off: sync add FOLDER | list | log NAME | undo NAME ID | remove NAME
claudecage vpn                   the VPN you confirmed; vpn forget ""AS20473 US"" takes one back
claudecage update                update Claude Desktop, Claude Code, Chrome and your own apps
claudecage apps                  the apps you installed yourself; they come back after an update (apps forget NAME: not this one)
claudecage rebuild               build a fresh image (your data stays)
claudecage native on | off       let Claude run commands on Windows itself, sandboxed
claudecage native gpu on | off   also allow the graphics card there
claudecage gpu on | off          let the cage itself use your NVIDIA graphics card: smoother, but it has an ID number programs can read
claudecage config [NAME VALUE]   show or change settings
claudecage tune                  let WSL use most of the memory
claudecage login on | off        start when you sign in to Windows
claudecage backup [FILE] | restore FILE
claudecage profiles | profile new NAME | profile rm NAME
claudecage logs
claudecage uninstall             remove everything of Claude Cage from this PC. Lists it first
claudecage docker ...            Docker commands for Claude Cage's own engine

Add -p NAME before a command to use another profile: its own logins, folder, proxy and identity.";

    static Profile p; static string folder = "";      // -d: where a shell or Claude Code starts

    static int Main(string[] all) {
        try { if (Console.IsOutputRedirected || Console.IsErrorRedirected) Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { }
        try {
            var a = all.ToList(); string name = "default";
            while (a.Count > 0 && (a[0] == "-p" || a[0] == "-y" || a[0] == "-d")) {
                if (a[0] == "-y") { Ui.Yes = true; a.RemoveAt(0); }
                else if (a[0] == "-d") { if (a.Count < 2 || !Regex.IsMatch(a[1], "^/(workspace|home/me)(/|$)")) throw new Problem("-d takes a folder in /home/me or /workspace"); folder = a[1]; a.RemoveRange(0, 2); }
                else { if (a.Count < 2) throw new Problem("-p needs a profile name"); name = a[1]; a.RemoveRange(0, 2); }
            }
            p = new Profile(name);
            string cmd = a.Count > 0 ? a[0] : "help"; var rest = a.Skip(1).ToArray();
            if (cmd == "layer") return Layer.Run(rest);       // for the tests, like the next: filter STATE HOME UID GID COMMAND...
            if (cmd == "filter") { Run.NoMark(); return Direct.Run(rest[0], rest[1], uint.Parse(rest[2]), uint.Parse(rest[3]), false, Run.Info(rest[4], rest.Skip(5).ToArray()), null); }
            if (cmd == "doors") return Doors.Do(rest);        // the one thing that needs an administrator, see NativeCommands.cs
            if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator) && Environment.GetEnvironmentVariable("GOLDCAGE_ALLOW_ADMIN") == null)
                throw new Problem("Please run this as yourself, not as administrator.");
            return Do(cmd, rest);
        } catch (Problem e) { Ui.Fail(e.Message); return 1; }
    }

    static int Do(string cmd, string[] a) {
        switch (cmd) {
            case "install": return Install(a);
            case "setup": Setup(a); return 0;
            case "start": Start(a.Contains("--locked")); return 0;
            case "stop": Stop(true); return 0;
            case "restart": Stop(false); Start(a.Contains("--locked")); return 0;
            case "status": return Status() ? 0 : 1;
            case "open": Open(); return 0;
            case "files": NeedSetup(); CheckWorkspace(); Process.Start("explorer.exe", Run.Quote(new[] { p["WORKSPACE"] })); return 0;
            case "pc": return Pc(a.FirstOrDefault());
            case "claude": NeedSetup(); if (!Running) Start(true); NeedOpen(); using (new System.Threading.Mutex(false, "Local\\ClaudeCage-terminal-" + p.Name)) using (BringFiles()) return Inside(new[] { "cage-shell", "claude-code" }.Concat(a));
            case "shell": NeedSetup(); if (!Running) Start(); using (BringFiles()) return Inside(new[] { "cage-shell" }.Concat(a));
            case "check": NeedSetup(); if (!Running) Start(true); return CheckGate(false);
            case "gate": NeedSetup(); return GateCommand(a);
            case "vpn": NeedSetup(); Vpn(a); if (a.Length > 0) Ui.Say("Remembered."); return 0;
            case "bridge": NeedSetup(); string box = Box; return box == "" ? 1 : Engine.Here("docker", "exec", "-i", "-u", "abc", box, "/usr/local/lib/cage/bridge", a.FirstOrDefault() ?? "desktop");      // for the app
            case "sync": NeedSetup(); CheckWorkspace(); return Layer.Run(new[] { Path.Combine(p.Dir, "sync"), p["WORKSPACE"] }.Concat(a.Length > 0 ? a : new[] { "list" }).ToArray());
            case "update": NeedSetup(); if (!Running) Start(true); NeedOpen(); return InBox("box-update");
            case "apps": NeedSetup(); if (!Running) Start(); return InBox(new[] { "/usr/local/lib/cage/apps" }.Concat(a.Length > 0 ? a : new[] { "show" }).ToArray());
            case "rebuild": NeedSetup(); Engine.Up(p, true); Build("--pull", "--no-cache"); QuitApps(); Start(); return 0;
            case "upgrade": NeedSetup(); var open = CloseWindows(); Engine.Renew(p); BuildWindow(); Engine.Up(p, true); Build(); QuitApps(); More(); if (p.Native) { Ui.Yes = true; NativeOn(); } else Start(); Ready(); WhereItWent(); foreach (string x in open) if (File.Exists(x)) Process.Start(new ProcessStartInfo(x) { UseShellExecute = true }).Dispose(); return 0;
            case "native": return NativeCommands(a);
            case "gpu": return Card(a.FirstOrDefault());
            case "native-host": return Native.Host(p);
            case "native-test": Session.Names(Native.Drive, p["WORKSPACE"]); return NativeTries(Console.In.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList()) ? 0 : 1;
            case "config": Config(a); return 0;
            case "tune": Tune(); return 0;
            case "login": Login(a.FirstOrDefault()); return 0;
            case "backup": Backup(a.FirstOrDefault()); return 0;
            case "restore": Restore(a.FirstOrDefault()); return 0;
            case "profiles": foreach (var x in Profile.All()) Ui.Say(x.Name); return 0;
            case "profile": return Profiles(a);
            case "app-info": AppInfo(); return 0;
            case "docker": Engine.Up(p); return Engine.Here(new[] { "docker" }.Concat(a).ToArray());
            case "logs": NeedSetup(); if (File.Exists(FilesLog) && new FileInfo(FilesLog).Length > 0) { Ui.Say("Your files:"); Ui.Say(File.ReadAllText(FilesLog)); } Engine.Up(p); PushEnvironment(); return Engine.Here("compose", p.Name, "logs", "--tail", "100");
            case "uninstall": return Uninstall();
            case "keeper": return Engine.Keep(new Profile(a[0]));
            case "help": case "-h": case "--help": case "/?": Ui.Say(Help); return 0;
            default: Ui.Say(Help); return 2;
        }
    }
    static void NeedSetup() { if (!p.Exists) throw new Problem("Not set up yet. Run: " + p.Prefix + " setup"); }

    // ---------- installing ----------
    static int Install(string[] a) {        // install FOLDER [options for setup]: run by install.cmd from the unpacked download
        int build; using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) int.TryParse((k.GetValue("CurrentBuildNumber") ?? "").ToString(), out build);
        if (build < 19045) throw new Problem("Claude Cage needs Windows 11, or Windows 10 22H2.");
        if (a.Contains("-y")) { Ui.Yes = true; a = a.Where(x => x != "-y").ToArray(); }
        if (a.Contains("--remove")) return Uninstall();      // remove.cmd
        string from = Path.GetFullPath(a[0]), mac = Path.Combine(from, "..", "macos"), fresh = Place.Src + "-new", payload = Path.Combine(fresh, "payload");
        if (!File.Exists(Path.Combine(mac, "compose.yaml"))) throw new Problem("The folder macos is missing next to windows. It holds the parts both versions share, so unpack the whole download.");
        if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
        Files.CopyTree(Path.Combine(from, "engine"), payload);
        Files.CopyTree(Path.Combine(mac, "gateway"), Path.Combine(payload, "gateway")); Files.CopyTree(Path.Combine(mac, "desktop"), Path.Combine(payload, "desktop"));
        foreach (string f in new[] { "compose.yaml", "compose.nodmi.yaml", "compose.native.yaml" }) File.Copy(Path.Combine(mac, f), Path.Combine(payload, f));
        foreach (string f in new[] { "compose.wsl.yaml", "compose.card.yaml" }) File.Copy(Path.Combine(from, f), Path.Combine(payload, f));
        Files.CopyTree(Path.Combine(from, "desktop"), Path.Combine(payload, "desktop"));      // on top of it: the hostrun that speaks to Windows, and what a whole Linux desktop needs
        Files.CopyTree(Path.Combine(from, "app"), Path.Combine(fresh, "app"));
        File.Copy(Path.Combine(from, "engine.list"), Path.Combine(fresh, "engine.list")); File.Copy(Path.Combine(from, "..", "LICENSE"), Path.Combine(fresh, "LICENSE.txt"));
        if (Directory.Exists(Place.Src)) Directory.Delete(Place.Src, true);
        Directory.Move(fresh, Place.Src);
        foreach (string to in new[] { Place.Command, Place.Typed }) Replace(Assembly.GetExecutingAssembly().Location, to);
        BuildInside(); OnPath(true);
        // from here on it is the installed one that works
        bool upgrade = a.Length == 1 && new Profile("default").Exists && Engine.Complete;       // else setup goes on where it stopped
        if (upgrade) Ui.Say("Upgraded. Rebuilding the desktop with your data kept...");
        return Run.Here(Run.Info(Place.Command, (Ui.Yes ? new[] { "-y" } : new string[0]).Concat(upgrade ? new[] { "upgrade" } : new[] { "setup" }.Concat(a.Skip(1))).ToArray()));
    }
    /// A program that is running cannot be overwritten, but it can be moved aside.
    static void Replace(string file, string to) {
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        foreach (string old in Directory.GetFiles(Path.GetDirectoryName(to), "*.old")) try { File.Delete(old); } catch (UnauthorizedAccessException) { } catch (IOException) { }
        if (File.Exists(to)) File.Move(to, to + "." + Files.Random(3) + ".old");
        File.Copy(file, to);
    }
    /// A window that stays open while its program is replaced would go on being the old one, and be shown again whenever you open Claude Cage.
    static List<string> CloseWindows(bool back = true) {
        var were = new List<string>(); int here; using (var me = Process.GetCurrentProcess()) here = me.SessionId;
        foreach (string to in new[] { Place.Window, Place.Alone }) foreach (var x in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(to))) using (x) try {
            if (x.SessionId != here || !Files.Within(x.MainModule.FileName, Place.App)) continue;
            if (were.Count == 0) Ui.Say("Closing Claude Cage's window." + (back ? " It opens again at the end." : ""));
            if (to == Place.Alone || !x.CloseMainWindow() || !x.WaitForExit(6000)) { x.Kill(); x.WaitForExit(6000); }       // the second one would stop the cage or ask you, and that restarts anyway
            if (!were.Contains(to)) were.Add(to);
        } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }       // it closed by itself, or belongs to somebody else
        string asked = Environment.GetEnvironmentVariable("CLAUDECAGE_REOPEN"), by = asked == "native" ? Place.Alone : asked == "desktop" ? Place.Window : null;      // the one you chose Install Update in has closed itself
        if (by != null && !were.Contains(by)) were.Add(by);
        return were;
    }
    /// The programs that run within the sandbox around native commands.
    static void BuildInside() {
        string src = Path.Combine(Place.Src, "app"), made = Path.Combine(Place.Home, "made");
        Action<string, string[]> build = (name, sources) => {
            var r = Run.Get(Run.Info(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe"), new[] { "/nologo", "/optimize+", "/codepage:65001", name.EndsWith(".dll") ? "/target:library" : "/target:exe", "/out:" + made }.Concat(sources.Select(s => Path.Combine(src, s))).ToArray()));
            if (!r.Ok) throw new Problem("Could not build " + name + ":\n" + r.Text.Trim());
            Replace(made, Path.Combine(Place.App, "sandbox", name)); File.Delete(made);
        };
        build("inside.exe", new[] { "Inside.cs", "Relay.cs" }); build(@"bin\powershell.exe", new[] { "PowerShell.cs", "Shims.cs" }); build("dotnet-shim.dll", new[] { "Shims.cs" });
        string shims = Path.Combine(Place.App, "sandbox", "shims"); Directory.CreateDirectory(shims); foreach (string f in Directory.GetFiles(Path.Combine(src, "shims"))) File.Copy(f, Path.Combine(shims, Path.GetFileName(f)), true);
    }
    static void OnPath(bool on) {
        using (var k = Registry.CurrentUser.CreateSubKey("Environment")) {
            string now = (string)k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames);
            var parts = now.Split(';').Where(x => x != "" && !x.TrimEnd('\\').Equals(Place.App, StringComparison.OrdinalIgnoreCase)).ToList(); if (on) parts.Add(Place.App);
            string then = string.Join(";", parts); if (then == now) return;
            k.SetValue("Path", then, RegistryValueKind.ExpandString);
        }
        IntPtr r; NativeMethods.SendMessageTimeout((IntPtr)0xffff, 0x1A, IntPtr.Zero, "Environment", 2, 2000, out r);      // tell Explorer, so new terminals know
    }
    static string Shortcut(string app) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Path.GetFileNameWithoutExtension(app) + ".lnk"); }
    /// The window is compiled here too. It needs Microsoft's WebView2 library, which comes from nuget.org.
    static void BuildWindow() {
        string src = Path.Combine(Place.Src, "app"), dir = Path.Combine(Place.Home, "webview2"), sum = Engine.Parts().First(x => x[2] == "webview2")[1], note = Path.Combine(dir, "sum");
        if (!File.Exists(note) || File.ReadAllText(note) != sum || !File.Exists(Path.Combine(dir, "Microsoft.Web.WebView2.Wpf.dll"))) {
            Ui.Say("Fetching what the window is made with:"); string zip = Engine.Fetch("webview2", p); Directory.CreateDirectory(dir);
            using (var z = ZipFile.OpenRead(zip)) foreach (var want in new Dictionary<string, string> {
                { "lib/net462/Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Core.dll" }, { "lib/net462/Microsoft.Web.WebView2.Wpf.dll", "Microsoft.Web.WebView2.Wpf.dll" },
                { "runtimes/win-x64/native/WebView2Loader.dll", @"runtimes\win-x64\native\WebView2Loader.dll" }, { "runtimes/win-arm64/native/WebView2Loader.dll", @"runtimes\win-arm64\native\WebView2Loader.dll" } }) {
                string to = Path.Combine(dir, want.Value); Directory.CreateDirectory(Path.GetDirectoryName(to)); z.GetEntry(want.Key).ExtractToFile(to, true);
            }
            File.WriteAllText(note, sum);
        }
        var parts = new[] { "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Wpf.dll", @"runtimes\win-x64\native\WebView2Loader.dll", @"runtimes\win-arm64\native\WebView2Loader.dll" };
        string net = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var jobs = new[] { Place.Window, Place.Alone }.Select(to => System.Threading.Tasks.Task.Run(() => {      // the same source twice; the second one is Claude Cage Native
            bool alone = to == Place.Alone; string made = Path.Combine(Place.Home, Path.GetFileName(to));
            var r = Run.Get(Run.Info(Path.Combine(net, "csc.exe"), new[] { "/nologo", "/optimize+", "/target:winexe", "/codepage:65001", "/platform:anycpu", "/out:" + made, "/define:" + (alone ? "NATIVE" : "DESKTOP"),
                "/win32icon:" + Path.Combine(src, alone ? "native.ico" : "cage.ico"), "/win32manifest:" + Path.Combine(src, "window.manifest"), "/resource:" + Path.Combine(src, "page.js") + ",page.js", "/lib:" + Path.Combine(net, "WPF") }
                .Concat("System.Windows.Forms System.Drawing System.Web.Extensions System.IO.Compression System.IO.Compression.FileSystem Microsoft.VisualBasic PresentationFramework PresentationCore WindowsBase System.Xaml".Split(' ').Select(x => "/r:" + x + ".dll"))
                .Concat(parts.Take(2).Select(x => "/r:" + Path.Combine(dir, x))).Concat("Window.cs Home.cs Look.cs Alone.cs Rules.cs Disk.cs".Split(' ').Select(x => Path.Combine(src, x))).ToArray()));
            if (r.Ok) { Replace(made, to); File.Delete(made); File.WriteAllText(to + ".config", File.ReadAllText(Path.Combine(src, "window.config"))); }
            return r;
        })).ToArray();
        var bad = jobs.Select(j => j.Result).FirstOrDefault(r => !r.Ok); if (bad != null) { Ui.Warn("The window could not be built, so the desktop will open in Microsoft Edge instead.\n" + bad.Text.Trim()); return; }
        foreach (string f in parts) { string to = Path.Combine(Place.App, f); if (!File.Exists(to) || Files.Sum(to) != Files.Sum(Path.Combine(dir, f))) Replace(Path.Combine(dir, f), to); }
        Type shell = Type.GetTypeFromProgID("WScript.Shell"); object ws = Activator.CreateInstance(shell);
        foreach (string to in new[] { Place.Window, Place.Alone }) {
            object link = shell.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, ws, new object[] { Shortcut(to) }); Type t = link.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { to }); t.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { to == Place.Alone ? "Claude, sealed off from your PC, without a desktop" : "Claude in a sealed desktop" });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }

    // ---------- proxy ----------
    static bool ProxyWorks(string url, int seconds = 8) {
        foreach (string site in new[] { "https://www.gstatic.com/generate_204", "https://claude.ai/robots.txt", "https://example.com" })
            if (Curl(seconds, "-x", url, "--noproxy", "", "-o", "NUL", site).Ok) return true;
        return false;
    }
    static Output Curl(int seconds, params string[] args) { return Run.Get(Run.Info(Run.System32("curl.exe"), new[] { "-s", "--ssl-no-revoke", "-m", seconds.ToString() }.Concat(args).ToArray())); }
    /// The ones on this PC that really work.
    static List<string> FindProxies() {
        var ports = new List<int>();
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
            foreach (Match m in Regex.Matches(((k == null ? null : k.GetValue("ProxyServer")) ?? "").ToString(), @"(?:127\.0\.0\.1|localhost):(\d{1,5})")) ports.Add(int.Parse(m.Groups[1].Value));
        ports.AddRange(new[] { 1080, 7890, 7891, 7897, 7898, 1086, 1087, 1089, 2080, 2081, 8889, 9050, 9150, 10808, 10809, 12334, 20170, 33210, 40000 });
        var open = Engine.Listening();
        return ports.Distinct().Where(open.Contains).Select(port => Task.Run(() =>
            ProxyWorks("socks5h://127.0.0.1:" + port, 6) ? "socks5://127.0.0.1:" + port : ProxyWorks("http://127.0.0.1:" + port, 6) ? "http://127.0.0.1:" + port : null)).ToList().Select(t => t.Result).Where(x => x != null).ToList();
    }
    static void SetProxy(string v) {       // socks5://host:port, http://host:port, host:port or port
        if (v.Contains("@")) throw new Problem("Proxies with a user name are not supported directly. Use the local port of your proxy app.");
        var m = Regex.Match(v.Trim(), @"^(?:(https?|socks5h?|socks)://)?(?:([^:/]+):)?(\d{1,5})/?$"); int port = m.Success ? int.Parse(m.Groups[3].Value) : 0;
        if (port < 1 || port > 65535) throw new Problem("That does not look like a proxy. Examples: 7890, socks5://127.0.0.1:1080, http://192.168.1.5:8080");
        string host = m.Groups[2].Success ? m.Groups[2].Value : "127.0.0.1"; IPAddress ip;
        if (Profile.IsHere(host)) host = "127.0.0.1";
        else if (!Regex.IsMatch(host, @"^\d+\.\d+\.\d+\.\d+$") || !IPAddress.TryParse(host, out ip)) throw new Problem("Give the proxy's IP address rather than a name; looking the name up would go around the proxy.");
        p["PROXY_HOST"] = host; p["PROXY_PORT"] = port.ToString(); p["PROXY_TYPE"] = m.Groups[1].Value.StartsWith("http") ? "http" : "socks";
    }

    // ---------- setting up ----------
    static int FreePort(int from) {        // nothing uses it, and no profile has claimed it
        var open = Engine.Listening(); foreach (var x in Profile.All()) foreach (string k in new[] { "DESKTOP_PORT", "RELAY_PORT", "GATEWAY_PORT", "NATIVE_PORT" }) open.Add(x.Number(k));
        while (open.Contains(from)) from++;
        return from;
    }
    static string MonitorScale() {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop\WindowMetrics")) {
            int dpi = (k == null ? null : k.GetValue("AppliedDPI")) as int? ?? 96;
            return (Math.Max(1, Math.Min(2, Math.Round(dpi / 24.0) / 4))).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
    static void Setup(string[] a) {
        string proxy = "", folder = ""; bool first = !p.Exists;
        for (int i = 0; i < a.Length; i += 2) {
            if (i + 1 >= a.Length || (a[i] != "--proxy" && a[i] != "--workspace")) throw new Problem("Usage: " + p.Prefix + " setup [--proxy PORT] [--workspace FOLDER]");
            if (a[i] == "--proxy") proxy = a[i + 1]; else folder = a[i + 1];
        }
        if (proxy == "" && (first || Ui.Interactive)) {
            Ui.Step("Looking for a working proxy on this PC...");
            var found = FindProxies();
            if (found.Count > 0) {
                for (int i = 0; i < found.Count; i++) Ui.Say("  " + (i + 1) + ") " + found[i]);
                string pick = Ui.Yes ? "" : Ui.Read("Which one? [1, or type another address] "); int n;
                proxy = pick == "" ? found[0] : int.TryParse(pick, out n) && n >= 1 && n <= found.Count ? found[n - 1] : pick;
            } else if (first) {
                Ui.Say("None found. Turn on the local SOCKS5 or HTTP port in your VPN or proxy app, or run one yourself, for example:"); Ui.Say("  ssh -N -D 1080 you@your-server");
                proxy = Ui.Read("Proxy address (e.g. 1080 or socks5://127.0.0.1:1080): ");
            }
        }
        if (proxy == "" && first) throw new Problem("Claude Cage has no way out without a proxy, on purpose. Set one up, then run: " + p.Prefix + " setup --proxy PORT");
        if (first) p["RELAY_PORT"] = FreePort(17890).ToString();
        if (proxy != "") SetProxy(proxy);
        while (!ProxyWorks(p.ProxyFromHere)) {
            if (Ui.Yes || !Ui.Interactive) throw new Problem("No answer through " + p.ProxyFromHere + ". Check that the proxy is running, then run: " + p.Prefix + " setup");
            string other = Ui.Read("No answer through " + p.ProxyFromHere + ". Turn on your VPN or proxy app and press Enter to try again, or type another address: ");
            if (other != "") SetProxy(other);
        }
        if (p["DATA_VOLUME"] == "") {
            p["DESKTOP_PORT"] = FreePort(3000).ToString(); p["WINDOW_PASSWORD"] = Files.Random(16); p["BOX_HOSTNAME"] = "debian"; p["SCALE"] = MonitorScale();
            p["CAGE_TZ"] = "America/Los_Angeles"; p["CAGE_LANG"] = "en_US.UTF-8"; p["MEM_LIMIT"] = "auto"; p["MICROPHONE"] = "false"; p["HOST_PORTS"] = "";
            p["GATEWAY_PORT"] = FreePort(3900).ToString(); p["NATIVE_PORT"] = FreePort(22022).ToString(); p["NATIVE"] = p["NATIVE_GPU"] = p["NATIVE_TRUST"] = "off";
            p["DATA_VOLUME"] = "desktop_config" + (p.Default ? "" : "_" + Files.Random(3));
        }
        if (folder != "" || p["WORKSPACE"] == "") p["WORKSPACE"] = folder != "" ? folder : Path.Combine(Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public", "cage" + (p.Default ? "" : "-" + p.Name));
        CheckWorkspace();
        if (!File.Exists(Place.Window) || !File.Exists(Place.Alone)) BuildWindow();
        Engine.Renew(p); Engine.Up(p, !ImagesReady());
        if (!Engine.Docker("volume", "create", p["DATA_VOLUME"]).Ok) throw new Problem("Could not create the data volume.");
        if (!ImagesReady()) Build();
        More(); Start();
        Ready();
        Ui.Say(p.Files ? "Claude works in your files where they are, through a filter that keeps back passwords, keys and what says who you are. To turn that off: " + p.Prefix + " pc off" : "Files in " + p["WORKSPACE"] + " are shared with the cage. Nothing else on this PC is.");
    }
    static void Ready() { Ui.Say(); Ui.Step("Ready. In the Start menu: Claude Cage Native is just Claude, Claude Cage is the whole desktop."); }
    static void CheckWorkspace() {
        string w = p["WORKSPACE"].Trim().TrimEnd('\\', '/'); if (w.Length == 2 && w[1] == ':') w += "\\";
        if (!Regex.IsMatch(w, @"^[A-Za-z]:\\") || w.IndexOfAny("\"'$`&;|<>*?,%=".ToCharArray()) >= 0) throw new Problem("The shared folder must be a full path on a drive of this PC, without quotes or symbols: " + w);
        w = Path.GetFullPath(w); string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), pub = Environment.GetEnvironmentVariable("PUBLIC") ?? "";
        var tooMuch = new[] { Path.GetPathRoot(w), home, pub, Path.GetDirectoryName(home), Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) };
        Func<string, string, bool> within = Files.Within;
        if (tooMuch.Any(x => !string.IsNullOrEmpty(x) && within(x, w)) || within(Place.Home, w) || within(w, Place.Home)) throw new Problem("Sharing " + w + " would hand over far too much. Pick a folder made for this.");
        if (!Directory.Exists(w)) {        // yours alone, even under C:\Users\Public
            var only = new DirectorySecurity(); only.SetAccessRuleProtection(true, false);
            foreach (IdentityReference who in new IdentityReference[] { WindowsIdentity.GetCurrent().User, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
                only.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            try { Directory.CreateDirectory(w, only); } catch (Exception e) { throw new Problem("Could not create " + w + ": " + e.Message); }
        }
        if (p["WORKSPACE"] != w) p["WORKSPACE"] = w;
        if (within(w, home)) Ui.Warn("Note: programs in the cage will be able to read your account name in the path " + w);
    }

    // ---------- the desktop ----------
    static string[] BoxFilter { get { return new[] { "--filter", "label=com.docker.compose.project=" + p.Project, "--filter", "label=com.docker.compose.service=desktop", "--filter", "label=com.docker.compose.oneoff=False" }; } }      // the last one only the cage itself has: whatever else is made from its image carries the first two as well
    static string Box { get { return Engine.IsUp ? Engine.Docker(new[] { "ps", "-q" }.Concat(BoxFilter).ToArray()).Text.Split('\n')[0].Trim() : ""; } }
    static bool Running { get { return Box != ""; } }
    static bool ImagesReady() { return Engine.IsUp && Engine.Docker("image", "inspect", "goldcage-desktop").Ok && Engine.Docker("image", "inspect", "goldcage-gateway").Ok; }
    static int InBox(params string[] words) { return Engine.Here(new[] { "docker", "exec", Box }.Concat(words).ToArray()); }
    static void QuitApps() { string b = Box; if (b != "") Engine.Docker("exec", b, "/usr/local/lib/cage/quit-apps"); }
    static void PushEnvironment() {
        string m = p["MEM_LIMIT"]; long memory = 0;
        if (m == "" || m == "auto") {        // everything WSL has, less 1 GB so it can never starve the gateway
            long.TryParse(Engine.Docker("info", "--format", "{{.MemTotal}}").Line, out memory); memory -= 1L << 30; if (memory < 2L << 30) memory = 0;
        } else memory = long.Parse(m.TrimEnd('g', 'm')) << (m.EndsWith("g") ? 30 : 20);
        byte[] b = Encoding.UTF8.GetBytes(p.Environment(memory));
        var r = Engine.Get(s => s.Write(b, 0, b.Length), null, "env", p.Name); if (!r.Ok) throw new Problem("The engine did not accept the settings: " + r.Errors);
    }
    static int Compose(params string[] words) { return Engine.Here(new[] { "compose", p.Name }.Concat(words).ToArray()); }

    static void Build(params string[] options) {
        Ui.Step("Building (several minutes the first time; downloads go through your proxy)...");
        if (!ProxyWorks(p.ProxyFromHere)) throw new Problem("No answer through your proxy, " + p.ProxyFromHere + ".");
        Engine.Up(p, true); PushEnvironment();
        if (Compose(new[] { "build" }.Concat(options).ToArray()) != 0)
            throw new Problem("The build failed. The lines above say why; a slow proxy is the usual reason, and running it again continues where it stopped. What you had before still works.");
    }
    /// `locked`: without the check that would let it go online, which comes next.
    static void Start(bool locked = false) {
        NeedSetup(); if (!Engine.Complete) throw new Problem("Setup has not finished yet. Open Terminal and run: " + p.Prefix + " setup");
        CheckWorkspace();
        var taken = Engine.Up(p); int port = p.Number("DESKTOP_PORT");
        if (taken.Contains(port)) {
            p["DESKTOP_PORT"] = FreePort(port + 1).ToString(); Ui.Say("Another program uses port " + port + ", so the window now uses " + p["DESKTOP_PORT"] + "."); Engine.Up(p);
        }
        if (!Engine.Docker("volume", "inspect", p["DATA_VOLUME"]).Ok) {
            // Setup may have stopped before there was one. Once a desktop has run it can only have been lost, and an empty one should not pass for it
            if (p["HAD_DATA"] == "yes") throw new Problem("Your data volume " + p["DATA_VOLUME"] + " is missing. Restore a backup (claudecage restore FILE), or start over with: claudecage docker volume create " + p["DATA_VOLUME"]);
            if (!Engine.Docker("volume", "create", p["DATA_VOLUME"]).Ok) throw new Problem("Could not create the data volume.");
        }
        if (p["HAD_DATA"] != "yes") p["HAD_DATA"] = "yes";
        if (!ImagesReady()) Build();
        if (!ProxyWorks(p.ProxyFromHere, 5)) Ui.Warn("Your proxy (" + p.ProxyFromHere + ") is not answering. The desktop will start, but stays offline until it does.");
        string box = Box; if (box != "") {        // it may be about to be replaced: keep your files outside the home folder
            var k = Engine.Docker("exec", box, "/usr/local/lib/cage/files", "keep"); if (!k.Ok) Ui.Warn("Some files outside your home folder could not be kept: " + k.Errors.Trim());
        }
        PushEnvironment();
        var up = BringUp(); if (!up.Ok) throw new Problem((up.Text + up.Errors).Trim() + "\nIt did not start. See: " + p.Prefix + " logs");
        for (int n = 0; !WindowAnswers(); n++) { if (n > 60) throw new Problem("The desktop runs, but its window does not answer on port " + p["DESKTOP_PORT"] + ". Try: " + p.Prefix + " restart"); Thread.Sleep(500); }
        box = Box;
        if (!Engine.Docker("exec", "-u", "abc", box, "test", "-w", "/workspace").Ok) Ui.Warn("The desktop cannot write to " + p["WORKSPACE"] + ". The reason is at the end of " + Path.Combine(Place.Home, "engine.log"));
        if (p.Native) Engine.Docker("exec", "-u", "abc", box, "sh", "-c", "mkdir -p /workspace/.windows && cp /etc/ssl/certs/ca-certificates.crt /workspace/.windows/certificates.pem");      // see SSL_CERT_FILE in Native.cs
        Ui.Say("Running.");
        string back = string.Join(" ", Engine.Docker("exec", box, "/usr/local/lib/cage/apps", "missing").Text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        string kept = Engine.Docker("exec", box, "sh", "-c", "cd /config; for d in Desktop Documents Downloads Pictures; do [ -L $d ] || printf \"$d \"; done").Text;
        if (kept != "") Ui.Warn("Not moved to the shared folder, so still inside the desktop: " + kept + "(the reason is in: " + p.Prefix + " logs)");
        if (p.Card && !HasCard) Ui.Warn("Your graphics card cannot be used right now, so the processor does its work. " + Engine.Get("card").Errors.Trim());
        if (back != "") Ui.Say("Your own apps are being put back in the background: " + back);
        if (!locked && !Unlocked) CheckGate(false);
    }
    static Output BringUp() {      // twice, as a restart that was cut off half way leaves containers behind that Docker first has to sort out
        Func<Output> up = () => Engine.Get("compose", p.Name, "up", "-d", "--no-build", "--wait", "--wait-timeout", "120"); var r = up(); return r.Ok ? r : up();
    }
    static bool WindowAnswers() {
        var r = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + p["DESKTOP_PORT"] + "/"); r.Proxy = null; r.Timeout = r.ReadWriteTimeout = 5000; r.KeepAlive = false;
        r.Headers["Authorization"] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("desktop:" + p["WINDOW_PASSWORD"]));
        try { using (var a = (HttpWebResponse)r.GetResponse()) return a.StatusCode == HttpStatusCode.OK; } catch (WebException) { return false; } catch (IOException) { return false; }
    }
    static void Stop(bool restful) {
        NeedSetup(); if (!Engine.IsUp) { if (restful) Ui.Say("Already stopped."); return; }
        QuitApps(); PushEnvironment(); Engine.Get("compose", p.Name, "stop");
        if (restful) { Engine.DownIfIdle(); Ui.Say("Stopped."); }
    }
    static int Inside(IEnumerable<string> words) {
        NeedSetup(); if (!Running) Start();
        return Engine.Here(new[] { "docker", "exec", "-e", "CAGE_DIR=" + folder, Console.IsInputRedirected || Console.IsOutputRedirected ? "-i" : "-it", "-e", "TERM=xterm-256color", "-e", "COLORTERM=truecolor", "-u", "abc", Box }.Concat(words).ToArray());
    }
    // ---------- the graphics card ----------
    // Programs in the cage reach it through /dev/dxg, WSL's door to Windows' graphics driver. It encodes the picture (NVENC) and draws
    // 3D pages (Mesa on Direct3D 12). Off until you ask for it: the card has an ID number, and the door is one more thing to attack.
    static bool HasCard { get { return Engine.Docker("inspect", "--format", "{{len .HostConfig.Devices}}", Box).Line == "1"; } }
    /// What it really does in there, one line each. `any`: at least one of the two.
    static List<string> CardWork(out bool any) {
        string box = Box, no = ""; int picture = 0; var said = new List<string>();
        for (int n = 0; n < 20 && picture == 0; n++) {      // the encoder looks for it once, when the desktop starts
            var log = Engine.Docker("logs", box); foreach (string l in (log.Text + "\n" + log.Errors).Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("[pixelflux] "))) {
                if (Regex.IsMatch(l, @" encodes .*\bH\.?264\b.* on nvenc")) picture = 1; else { var m = Regex.Match(l, @" No hardware encoder on .*?: (.*)"); if (m.Success) { picture = -1; no = m.Groups[1].Value; } }
            }
            if (picture == 0) Thread.Sleep(500);
        }
        var draw = Engine.Docker("exec", "-u", "abc", box, "timeout", "30", "/usr/local/lib/cage/graphics"); string why = draw.Errors.Trim(); if (why == "" || why.Contains("\n")) why = "it did not answer";
        said.Add(picture > 0 ? "It encodes the picture." : "The processor encodes the picture" + (no == "" ? "." : ": " + no + "."));
        said.Add(draw.Ok ? "It draws 3D pages: " + draw.Line : "The processor draws 3D pages: " + why + ".");
        any = picture > 0 || draw.Ok; return said;
    }
    static int Card(string what) {
        NeedSetup(); bool any;
        if (what == "off") {
            if (!p.Card) { Ui.Say("The cage does not use your graphics card."); return 0; }
            p["GPU"] = "off"; if (Running) { QuitApps(); Start(); } Ui.Say("Your graphics card is out of the cage's reach again."); return 0;
        }
        if (what == null) {
            if (!p.Card) Ui.Say("off: the processor encodes the picture and draws 3D pages. To let the cage use your NVIDIA card: " + p.Prefix + " gpu on");
            else if (!Running) Ui.Say("on"); else if (!HasCard) Ui.Say("on, but it cannot be used right now. " + Engine.Get("card").Errors.Trim());
            else { Ui.Say("on"); foreach (string l in CardWork(out any)) Ui.Say("  " + l); }
            return 0;
        }
        if (what != "on") throw new Problem("Usage: " + p.Prefix + " gpu [on | off]");
        Engine.Up(p); var ready = Engine.Get("card"); if (!ready.Ok) throw new Problem((ready.Errors + ready.Text).Trim());
        Ui.Say("Your NVIDIA card then encodes the picture and draws 3D pages. That is smoother, above all at 4K, and leaves the processor to Claude.");
        Ui.Say("What it costs:");
        Ui.Say("  Programs in the cage can read the card's ID number, which never changes, so it can tell that it is this PC.");
        Ui.Say("  Websites, Claude's too, can see its model.");
        Ui.Say("  Programs can reach one more part of Windows, its graphics driver. A fault in there could be a way out of the cage.");
        Ui.Say("The cage restarts for this, and what is open in it closes.");
        if (!Ui.Ask("Let the cage use your graphics card?")) { Ui.Say("Left off."); return 0; }
        var work = new List<string>(); string problem = null;
        try { p["GPU"] = "on"; if (Running) QuitApps(); Start(); if (!HasCard) problem = Engine.Get("card").Errors.Trim(); else { Ui.Step("Trying it..."); work = CardWork(out any); if (!any) problem = string.Join("\n", work); } }
        catch (Problem e) { problem = e.Message; }
        if (problem != null) { p["GPU"] = "off"; if (Running) QuitApps(); Start(); throw new Problem(problem + "\nYour graphics card does not work in the cage, so it is out of its reach again. Everything else works as before."); }
        foreach (string l in work) Ui.Say(l);
        Ui.Say("On. To take it away again: " + p.Prefix + " gpu off"); return 0;
    }

    // ---------- your files ----------
    // Direct.cs stands behind the folder /home/me in the cage and answers for your files: Claude works in the real ones, and never
    // gets to see what Windows and your apps keep about you next to them.
    static string FilesLog { get { return Path.Combine(p.Dir, "pc.log"); } }
    static string FilesWord { get { return p.Files ? "on: Claude works in your files, without what says who you are" : "off: Claude sees only the shared folder, and folders you connect"; } }
    /// The cage's Desktop, Documents, ... are yours now. An earlier version kept what was saved there in the shared folder.
    static void WhereItWent() {
        var old = new[] { "Desktop", "Documents", "Downloads", "Pictures" }.Where(d => { string f = Path.Combine(p["WORKSPACE"], d); return Directory.Exists(f) && Directory.EnumerateFileSystemEntries(f).Any(x => !Path.GetFileName(x).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)); }).ToList();
        if (p.Files && old.Count > 0) { Ui.Say(); Ui.Warn("The cage's Desktop, Documents, Downloads and Pictures are your own ones now. What was saved in them before is still here:"); foreach (string d in old) Ui.Warn("  " + Path.Combine(p["WORKSPACE"], d)); }
    }
    static int Pc(string what) {
        NeedSetup();
        if (what == "on" || what == "off") { p["PC_FILES"] = what; if (what == "off") Direct.Leave(p.FilesDir); Ui.Say(what == "on" ? "Claude works in your files from now on. Close and reopen the window." : "Claude sees only the shared folder, and folders you connect. Close and reopen the window."); return 0; }
        if (what != "serve") { Ui.Say(FilesWord); return 0; }      // serve: for the window, which talks to it
        string box = Box; if (box == "") return 1; Run.NoMark();
        return Direct.Run(p.FilesDir, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 1000, 1000, true, Engine.GiveFiles(box), FilesLog);
    }
    /// For Claude Code in a terminal: the folder you are in, and your files for as long as it runs, if no window brings them.
    static IDisposable BringFiles() {
        if (!p.Files) return null; string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), here = folder == "" ? Direct.Where(p.FilesDir, home, Environment.CurrentDirectory) : null; if (here != null) folder = here;
        Func<bool> there = () => Engine.Docker("exec", Box, "mountpoint", "-q", "/home/me").Ok; if (there()) return null;
        var i = Run.Info(Place.Command, "-p", p.Name, "pc", "serve"); i.CreateNoWindow = i.RedirectStandardInput = i.RedirectStandardOutput = i.RedirectStandardError = true; Run.NoMark();
        var x = Process.Start(i); var done = new ManualResetEvent(false); x.OutputDataReceived += (s, e) => { if (e.Data == null || e.Data.StartsWith("{\"mounted\"")) done.Set(); }; x.ErrorDataReceived += (s, e) => { }; x.BeginOutputReadLine(); x.BeginErrorReadLine();
        if (!done.WaitOne(8000) || x.HasExited && !there()) { Ui.Warn("Your files could not be reached; only the shared folder is there. See: " + p.Prefix + " logs"); if (folder.StartsWith("/home/me")) folder = ""; }
        return x;      // ends when we do: its input closes
    }
    static bool Status() {
        if (!p.Exists) { Ui.Say("not set up"); return false; }
        if (!Engine.IsUp) { Ui.Say("stopped"); return false; }
        string box = Box;
        if (box != "") { Ui.Say("running    profile " + p.Name + ", " + Engine.Docker("stats", "--no-stream", "--format", "{{.CPUPerc}} CPU, {{.MemUsage}}", box).Line); Ui.Say("internet   " + (Unlocked ? "open, through your VPN" : "LOCKED until every check has passed: " + p.Prefix + " check")); } else Ui.Say("stopped    profile " + p.Name);
        Ui.Say("proxy      " + p.ProxyFromHere + (ProxyWorks(p.ProxyFromHere, 5) ? ", working" : ", NOT ANSWERING"));
        Ui.Say("folder     " + p["WORKSPACE"]); Ui.Say("your files " + FilesWord); Ui.Say("native     " + p["NATIVE"] + (p["NATIVE_GPU"] == "on" ? ", with GPU" : "")); Ui.Say("graphics   " + (!p.Card ? "the processor" : box == "" || HasCard ? "your NVIDIA card" : "your NVIDIA card, but it cannot be used right now"));
        return box != "";
    }
    static void Open() {
        NeedSetup();
        if (File.Exists(Place.Window)) { Run.Apart(Place.Window, false, p.Name); return; }      // the app starts it, and shows how far it is
        if (!Running) Start();
        Process.Start(new ProcessStartInfo("msedge.exe", "--app=http://desktop:" + p["WINDOW_PASSWORD"] + "@127.0.0.1:" + p["DESKTOP_PORT"] + "/") { UseShellExecute = true });
    }
    static int Folders { get { string d = Path.Combine(p.Dir, "sync"); return Directory.Exists(d) ? Directory.GetDirectories(d).Count(x => !Path.GetFileName(x).StartsWith(".")) : 0; } }
    static void AppInfo() {
        NeedSetup();
        foreach (var x in new[] { "port=" + p["DESKTOP_PORT"], "password=" + p["WINDOW_PASSWORD"], "scale=" + p.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture), "folder=" + p["WORKSPACE"], "native=" + p["NATIVE"], "login=" + (LoginOn ? "on" : "off"), "microphone=" + p["MICROPHONE"], "wayland=" + (p["WAYLAND"] == "false" ? "false" : "true"), "files=" + (p.Files ? "on" : "off"), "gpu=" + (p.Card ? "on" : "off"), "sync=" + Folders, "vpn=" + p["VPN_NETS"] }) Ui.Say(x);
    }

    // ---------- settings ----------
    static void Config(string[] a) {
        NeedSetup();
        if (a.Length == 0) { foreach (string l in p.Show()) Ui.Say(l); Ui.Say(); Ui.Say("Change one with: " + p.Prefix + " config NAME VALUE (file: " + Path.Combine(p.Dir, "config") + ")"); return; }
        if (a.Length != 2) throw new Problem("Usage: " + p.Prefix + " config NAME VALUE   (\"\" for nothing)");
        string k = a[0].ToUpperInvariant(), v = a[1]; Action<bool, string> need = (ok, why) => { if (!ok) throw new Problem(why); };
        switch (k) {
            case "PROXY": SetProxy(v); break;
            case "SCALE": need(new[] { "1", "1.25", "1.5", "1.75", "2" }.Contains(v), "SCALE is 1, 1.25, 1.5, 1.75 or 2, like the display scale in Windows' settings"); p[k] = v; break;
            case "SMOOTH": need(v == "on" || v == "off", "SMOOTH is on, or off to use the older display system"); p["WAYLAND"] = v == "on" ? "true" : "false"; break;
            case "CAGE_TZ": if (v == "auto") { p["CLOCK"] = "auto"; Ui.Say("The clock now follows your VPN."); return; }
                need(Regex.IsMatch(v, @"^[A-Za-z0-9_+-]+(/[A-Za-z0-9_+-]+)*$"), "Write it like Europe/Berlin");
                Engine.Up(p); need(!ImagesReady() || Engine.Docker("run", "--rm", "--network", "none", "--entrypoint", "test", "goldcage-desktop", "-e", "/usr/share/zoneinfo/" + v).Ok, "Unknown time zone: " + v); p["CLOCK"] = "fixed"; p[k] = v; break;
            case "CAGE_LANG": need(Regex.IsMatch(v, @"^[a-z]{2}_[A-Z]{2}\.UTF-8$"), "Write it like en_US.UTF-8"); p[k] = v; break;
            case "MICROPHONE": need(v == "true" || v == "false", "MICROPHONE is true or false"); p[k] = v; if (File.Exists(Place.Window)) { Ui.Say("Close and reopen the window for this to take effect."); return; } break;
            case "WORKSPACE": string old = p[k]; p[k] = v; try { CheckWorkspace(); } catch (Problem) { p[k] = old; throw; }
                if (p[k] != old && p.Native) { string now = p[k]; p[k] = old; Native.Forget(p); p[k] = now; Native.Prepare(p); }
                if (p[k] != old) Ui.Say("Your files so far are still in " + old + ". Move them over in Explorer if you want them in the new folder."); break;
            case "HOST_PORTS": need(Regex.IsMatch(v, @"^(\d{1,5}(,\d{1,5})*)?$") && v.Split(',').Where(x => x != "").All(x => int.Parse(x) > 0 && int.Parse(x) < 65536), "Write ports like 11434 or 11434,5432 (or \"\" for none)"); p[k] = v;
                if (v != "") Ui.Warn("Programs in the cage can now reach port(s) " + v + " on your PC directly. Whatever listens there can see and answer them."); break;
            case "DESKTOP_PORT": case "GATEWAY_PORT": int n; need(int.TryParse(v, out n) && n > 0 && n < 65536, "That is not a port."); need(!Engine.Listening().Contains(n), "Port " + v + " is in use."); p[k] = v; break;
            case "MEM_LIMIT": need(Regex.IsMatch(v, "^(auto|[1-9][0-9]{0,4}[gm])$"), "MEM_LIMIT is auto, or a size like 12g"); p[k] = v; break;
            case "BOX_HOSTNAME": need(Regex.IsMatch(v, "^[A-Za-z0-9][A-Za-z0-9-]{0,62}$"), "Host names use letters, digits and -"); p[k] = v; break;
            case "DNS_SERVER": need(Regex.IsMatch(v, @"^\d+\.\d+\.\d+\.\d+$"), "Give the IP address of a DNS server that answers over HTTPS, such as 1.1.1.1 or 9.9.9.9"); p[k] = v; break;
            default: throw new Problem(k.StartsWith("NATIVE") || k == "GPU" || k == "DATA_VOLUME" || k == "WINDOW_PASSWORD" ? "Change that with its own command (see claudecage help), not here." : k.StartsWith("PROXY") ? "Use: " + p.Prefix + " config PROXY socks5://127.0.0.1:1080" : "No setting called " + k + ". Run: " + p.Prefix + " config");
        }
        if (Running) { QuitApps(); Start(); }
    }
    static int Memory { get { long kb; NativeMethods.GetPhysicallyInstalledSystemMemory(out kb); return (int)(kb >> 20); } }
    static string WslConfig { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wslconfig"); } }
    /// During setup, once: a PC with plenty of memory can give more of it than the half that WSL takes by itself.
    static void More() {
        if (p["MORE"] != "" || !Ui.Interactive || Ui.Yes || Memory < 16 || File.Exists(WslConfig) && Regex.IsMatch(File.ReadAllText(WslConfig), @"^\s*memory\s*=", RegexOptions.IgnoreCase | RegexOptions.Multiline)) return;
        p["MORE"] = "asked"; Tune();
    }
    static void Tune() {
        int gb = Memory, want = gb >= 16 ? gb * 3 / 4 : gb / 2 + 1; string f = WslConfig; var lines = File.Exists(f) ? File.ReadAllLines(f).ToList() : new List<string>();
        Ui.Say("WSL may use half of the memory unless told otherwise. This allows it " + want + " of " + gb + " GB, only taken when needed. The setting (memory in " + f + ") counts for all Linux systems in WSL, and those running now are shut down.");
        if (!Ui.Ask("Change it?")) return;
        if (File.Exists(f)) File.Copy(f, f + ".before-claude-cage", true);
        int section = lines.FindIndex(l => l.Trim().Equals("[wsl2]", StringComparison.OrdinalIgnoreCase)); if (section < 0) { lines.Add("[wsl2]"); section = lines.Count - 1; }
        int end = lines.FindIndex(section + 1, l => l.TrimStart().StartsWith("[")); if (end < 0) end = lines.Count;
        int at = lines.FindIndex(section, end - section, l => Regex.IsMatch(l, @"^\s*memory\s*=", RegexOptions.IgnoreCase));
        if (at >= 0) lines[at] = "memory=" + want + "GB"; else lines.Insert(section + 1, "memory=" + want + "GB");
        bool was = p.Exists && Running; if (was) QuitApps(); Engine.Down();
        File.WriteAllLines(f, lines); Run.Get(Run.Info(Run.System32("wsl.exe"), "--shutdown")); if (was) Start();
        Ui.Say("WSL can now use up to " + want + " GB.");
    }
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string LoginName { get { return "ClaudeCage-" + p.Name; } }
    static bool LoginOn { get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(LoginName) != null; } }
    static void Login(string what) {
        NeedSetup();
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) {
            if (what == "on") { k.SetValue(LoginName, "\"" + Place.Window + "\" --start " + p.Name); Ui.Say("It will start when you sign in."); }
            else if (what == "off") { k.DeleteValue(LoginName, false); Ui.Say("It will no longer start when you sign in."); }
            else throw new Problem("Usage: claudecage login on | off");
        }
    }

    // ---------- data ----------
    static void Backup(string file) {
        NeedSetup(); Engine.Up(p);
        file = Path.GetFullPath(file ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "claudecage-" + p.Name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".tar.gz"));
        if (File.Exists(file)) throw new Problem(file + " already exists.");
        bool was = Running; if (was) Stop(false); Output r;
        using (var f = File.Create(file)) r = Engine.Get(null, s => s.CopyTo(f), "docker", "run", "--rm", "--network", "none", "--entrypoint", "tar", "-v", p["DATA_VOLUME"] + ":/d:ro", "goldcage-desktop", "-C", "/d", "--exclude=./.XDG", "--exclude=./.cache", "--exclude=./ssl", "-czf", "-", ".");
        if (was) Start(); else Engine.DownIfIdle();
        if (!r.Ok || !Whole(file)) throw new Problem("The backup failed; do not rely on " + file + "\n" + r.Errors.Trim());
        Ui.Say("Saved " + file); Ui.Say("Desktop, Documents, Downloads and Pictures are not in it: they are on your PC already" + (p.Files ? "." : ", in " + p["WORKSPACE"] + ".")); Ui.Warn("It contains your logins. Keep it somewhere private.");
    }
    static bool Whole(string file) {
        try { using (var z = new GZipStream(File.OpenRead(file), CompressionMode.Decompress)) { var b = new byte[1 << 16]; long n = 0; int got; while ((got = z.Read(b, 0, b.Length)) > 0) n += got; return n >= 1024 && n % 512 == 0; } } catch (InvalidDataException) { return false; } catch (IOException) { return false; }
    }
    static void Restore(string file) {
        NeedSetup(); if (file == null || !File.Exists(file) || !Whole(file)) throw new Problem("Usage: claudecage restore FILE.tar.gz");
        Engine.Up(p); if (!ImagesReady()) Build();
        string fresh = "desktop_config_" + Files.Random(3), old = p["DATA_VOLUME"];
        if (!Engine.Docker("volume", "create", fresh).Ok || !Engine.Get(s => { using (var f = File.OpenRead(file)) f.CopyTo(s); }, null, "docker", "run", "-i", "--rm", "--network", "none", "--entrypoint", "tar", "-v", fresh + ":/d", "goldcage-desktop", "-C", "/d", "-xzpf", "-").Ok)
            throw new Problem("The restore failed. Nothing was changed.");
        if (Running) Stop(false);
        p["DATA_VOLUME"] = fresh; Start(); if (p.Native) NativeLink();
        Ui.Say("Restored. The data from before is still in the Docker volume " + old + "; delete it when you are sure: claudecage docker volume rm " + old);
    }

    // ---------- profiles, removing ----------
    static int Profiles(string[] a) {
        if (a.Length >= 2 && a[0] == "new") { p = new Profile(a[1]); if (p.Exists) throw new Problem("There already is a profile called " + a[1] + "."); Setup(a.Skip(2).ToArray()); return 0; }
        if (a.Length == 2 && a[0] == "rm") { p = new Profile(a[1]); NeedSetup(); Remove(); if (Engine.Installed) Engine.DownIfIdle(); return 0; }
        throw new Problem("Usage: claudecage profile new NAME | profile rm NAME");
    }
    static void Remove() {
        if (!Ui.Ask("Remove the profile " + p.Name + "? Its containers and settings go; you are asked about its logins next.")) return;
        Login("off"); Engine.Up(p); QuitApps(); PushEnvironment(); Engine.Get("compose", p.Name, "down");
        if (p["NATIVE_KEY"] != "") { NativeOff(); Engine.Get("compose", p.Name, "down"); }
        bool yes = Ui.Yes, kept = true; Ui.Yes = false;       // never by -y
        if (Ui.Ask("Also delete the logins, browser profile and history of the profile " + p.Name + " for good (volume " + p["DATA_VOLUME"] + ")?")) { if (Engine.Docker("volume", "rm", p["DATA_VOLUME"]).Ok) { Ui.Say("Deleted."); kept = false; } }
        if (kept) Ui.Say("Its logins are kept in the Docker volume " + p["DATA_VOLUME"] + ".");
        Ui.Yes = yes; string to = Path.Combine(Place.Home, "removed-" + p.Name + "-" + DateTime.Now.ToString("yyyyMMddHHmmss")), folder = p["WORKSPACE"];
        Directory.Move(p.Dir, to); Ui.Say("Settings moved to " + to + ". Your files in " + folder + " were not touched.");
    }
}
