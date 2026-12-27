// Claude Cage's own engine: a small Linux system in WSL 2 with Docker in it, kept apart from any other Linux you have there.
// It cannot see your drives, cannot start Windows programs, and has no network (see engine/engine).
//
// One hidden goldcage.exe, "the keeper", holds the pipe to it for as long as it runs. The others ask the keeper.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

static class Engine {
    const string Name = "ClaudeCage", Bridge = "10.213.0.1";
    static readonly string PipeName = "ClaudeCage-" + WindowsIdentity.GetCurrent().User.Value;
    static string Folder { get { return Path.Combine(Place.Home, "engine"); } }
    static string LogFile { get { return Path.Combine(Place.Home, "engine.log"); } }
    static string Payload { get { return Path.Combine(Place.Src, "payload"); } }

    // ---------- WSL ----------
    static readonly string Wsl = Run.System32("wsl.exe");
    /// A command inside. Its words travel as one safe word, because wsl.exe has its own ideas about quotes.
    static ProcessStartInfo Inside(params string[] words) {
        return Run.Info(Wsl, "-d", Name, "-u", "root", "--cd", "/", "--exec", "/opt/cage/engine", "do", Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\0", words))));
    }
    static ProcessStartInfo Shell(string script) { return Run.Info(Wsl, "-d", Name, "-u", "root", "--cd", "/", "--exec", "/bin/sh", "-c", script); }
    public static Output Get(params string[] words) { return Run.Get(Inside(words)); }
    public static Output Get(Action<Stream> input, Action<Stream> output, params string[] words) { return Run.Get(Inside(words), input, output); }
    public static int Here(params string[] words) { return Run.Here(Inside(words)); }
    public static ProcessStartInfo GiveFiles(string box) { return Inside("files", box); }      // see Direct.cs
    public static Output Docker(params string[] words) { return Get(new[] { "docker" }.Concat(words).ToArray()); }

    public static bool Installed {
        get {
            using (var all = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss")) {
                if (all == null) return false;
                foreach (string id in all.GetSubKeyNames()) using (var k = all.OpenSubKey(id)) if (k != null && Name.Equals(k.GetValue("DistributionName"))) return true;
            }
            return false;
        }
    }
    static Version WslVersion() {
        if (!File.Exists(Wsl)) return null;
        var r = Run.Get(Run.Info(Wsl, "--version")); var m = Regex.Match(r.Text, @"\d+(\.\d+){2,3}");
        return r.Ok && m.Success ? new Version(m.Value) : null;
    }
    /// WSL 2 runs its Linux in a virtual machine. That takes a part of Windows, Virtual Machine Platform, which WSL's setup turns on
    /// and which is there only after a restart. WSL itself looks for this service too.
    static bool Machines { get { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\vmcompute")) return k != null; } }
    static bool prepared;

    /// WSL itself is part of Windows, and the only thing here that needs an administrator, once.
    static void NeedWsl(Profile p) {
        var least = new Version(2, 3, 11); Version have = WslVersion();
        if (have != null && have >= least && Machines) return;
        if (Waiting) Restart(p);
        bool update = have != null && have < least;
        Prepare(update ? "Windows' Linux support (WSL " + have + ") is too old for this." : have == null ? "Windows' own Linux support (WSL 2) is not installed yet." : "Windows' own Linux support (WSL 2) is not complete yet: Virtual Machine Platform, the part of Windows it runs on, is missing.", update);
        have = WslVersion();
        if (have == null || have < least || !Machines) Restart(p);
    }
    /// Installs what is missing of WSL and turns on what it runs on. Does no harm when all of it is there.
    static void Prepare(string why, bool update = false) {
        Ui.Say(why);
        Ui.Say("Windows downloads it from Microsoft, over its normal connection, and asks for your permission.");
        if (!Ui.Ask(update ? "Update it now?" : "Install it now?")) throw new Problem("Claude Cage needs WSL 2. You can also install it yourself: open Terminal as administrator, run  wsl --install --no-distribution , restart, and start setup again.");
        var i = new ProcessStartInfo(Wsl, update ? "--update" : "--install --no-distribution") { UseShellExecute = true, Verb = "runas" }; int rc;
        try { using (var p = Process.Start(i)) { p.WaitForExit(); rc = p.ExitCode; } } catch (System.ComponentModel.Win32Exception) { throw new Problem("Windows was not allowed to install it. Start setup again when you are ready."); }
        if (rc != 0 && rc != 3010 && rc != 1641 && WslVersion() == null)       // the two mean: restart
            throw new Problem("Windows could not install WSL (code " + rc + "). To see why, open Terminal as administrator and run  wsl --install --no-distribution . When that has worked, restart Windows and start setup again.");
        prepared = true;
    }

    // Since when Windows has to restart. Its "Shut down" does not count: with fast startup, which is normal, it only hibernates.
    static string Asked { get { return Path.Combine(Place.Home, "restart"); } }
    static bool Waiting { get { return File.Exists(Asked) && File.GetLastWriteTimeUtc(Asked) > DateTime.UtcNow - TimeSpan.FromMilliseconds(NativeMethods.GetTickCount64()); } }
    const string Once = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    static void Restart(Profile p) {
        if (!Waiting) File.WriteAllText(Asked, "");
        using (var k = Registry.CurrentUser.CreateSubKey(Once)) k.SetValue("ClaudeCage", "cmd.exe /k \"\"" + Place.Command + "\"" + (p.Default ? "" : " -p " + p.Name) + " setup\"");
        throw new Problem("Windows has to restart before it can run Linux. Choose Restart, not Shut down, which often does not fully restart it.\nSetup goes on by itself after you sign in again. If it does not, open Terminal and run: " + p.Prefix + " setup");
    }
    static bool Hypervisor {
        get {
            try { using (var s = new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem")) foreach (ManagementBaseObject o in s.Get()) return true.Equals(o["HypervisorPresent"]); } catch (ManagementException) { }
            return false;
        }
    }
    /// Windows did not start the virtual machine. Finds out what helps, one thing after the other.
    static void NoMachine(Profile p, string why) {
        if (!Hypervisor && !NativeMethods.IsProcessorFeaturePresent(21))       // not allowed in the firmware either
            throw new Problem("This PC's processor is not allowed to run virtual machines. Turn on virtualization (Intel VT-x, or AMD-V / SVM) in its BIOS or UEFI settings, then start setup again.\n" + why);
        if (File.Exists(Asked) && !Waiting) {
            File.Delete(Asked);
            throw new Problem("Windows has restarted, but still cannot run Linux. Something may have turned that off when Windows starts. Open Terminal as administrator and run  bcdedit /set hypervisorlaunchtype auto , restart Windows, and start setup again.\n" + why);
        }
        if (!prepared && !Waiting) Prepare("Virtual Machine Platform, the part of Windows that WSL 2 runs on, is not ready.");
        Restart(p);
    }

    // ---------- parts, downloaded through your proxy and checked against engine.list ----------
    public static IEnumerable<string[]> Parts() {
        string chip = Place.Arm ? "arm64" : "amd64";
        return File.ReadAllLines(Path.Combine(Place.Src, "engine.list")).Where(l => l.StartsWith(chip + " ") || l.StartsWith("any ")).Select(l => l.Split(' '));
    }
    public static string Fetch(string part, Profile p) {
        string[] about = Parts().First(x => x[2] == part); string dir = Path.Combine(Place.Home, "downloads"), file = Path.Combine(dir, about[1]);
        if (File.Exists(file) && Files.Sum(file) == about[1]) return file;
        Directory.CreateDirectory(dir); Ui.Say("  " + part);
        // --ssl-no-revoke: Windows would ask certificate authorities around the proxy. The checksum decides anyway
        int rc = Run.Here(Run.Info(Run.System32("curl.exe"), "-fsSL", "--retry", "3", "--ssl-no-revoke", "--noproxy", "", "-x", p.ProxyFromHere, "-o", file + ".part", about[3]));
        if (rc != 0) throw new Problem("Could not download " + part + " through your proxy. Run setup again to retry.");
        if (Files.Sum(file + ".part") != about[1]) { File.Delete(file + ".part"); throw new Problem("The download of " + part + " is not the expected file, so it was not used."); }
        if (File.Exists(file)) File.Delete(file);
        File.Move(file + ".part", file); return file;
    }
    static readonly Dictionary<string, string> Unpack = new Dictionary<string, string> {
        { "python", "mkdir -p /opt && tar -xzf - -C /opt" },
        { "docker", "mkdir -p /opt/bin && tar -xzf - -C /opt/bin --strip-components 1" },
        { "docker-compose", "mkdir -p /opt/docker/cli-plugins && cd /opt/docker/cli-plugins && cat > new && chmod 755 new && mv new docker-compose" },
        { "docker-buildx", "mkdir -p /opt/docker/cli-plugins && cd /opt/docker/cli-plugins && cat > new && chmod 755 new && mv new docker-buildx" },
    };
    const string Conf = "# Sealed on purpose: no Windows drives, no Windows programs, no network settings from Windows\n[automount]\nenabled=false\nmountFsTab=false\n\n[interop]\nenabled=false\nappendWindowsPath=false\n\n[network]\ngenerateHosts=false\ngenerateResolvConf=false\nhostname=cage\n\n[boot]\nsystemd=false\n\n[user]\ndefault=root\n";

    static void Install(Profile p) {
        NeedWsl(p);
        Ui.Step("Setting up Claude Cage's own engine (about 210 MB)...");
        string system = Fetch("linux", p); foreach (string part in Unpack.Keys) Fetch(part, p);
        Directory.CreateDirectory(Folder);
        string tar = Path.Combine(Folder, "linux.tar");
        using (var t = File.Create(tar)) {
            using (var z = new GZipStream(File.OpenRead(system), CompressionMode.Decompress)) Files.CopyOpenEnded(z, t);
            Files.Entry(t, "etc/wsl.conf", Encoding.UTF8.GetBytes(Conf), 420); Files.End(t);    // in place before its very first start
        }
        var r = Run.Get(Run.Info(Wsl, "--import", Name, Path.Combine(Folder, "disk"), tar, "--version", "2"));
        File.Delete(tar);
        if (!r.Ok) {
            string why = (r.Text + r.Errors).Trim();
            // WSL prints the name of an error if it knows one, and its number if not
            if (Regex.IsMatch(why, "HCS_E_HYPERV_NOT_INSTALLED|HCS_E_SERVICE_NOT_AVAILABLE|WSL_E_VIRTUAL_MACHINE_PLATFORM_REQUIRED|0x80370102|0x80370114|0x8004032d", RegexOptions.IgnoreCase)) NoMachine(p, why);
            throw new Problem("Windows could not set up the engine's Linux:\n" + why);
        }
        File.Delete(Asked); using (var k = Registry.CurrentUser.CreateSubKey(Once)) k.DeleteValue("ClaudeCage", false);
        Equip(p);
    }
    /// Not only registered with Windows, but with everything in it: setup can be interrupted.
    public static bool Complete { get { return Installed && File.Exists(Fitted); } }
    static string Fitted { get { return Path.Combine(Folder, "engine.list"); } }
    static void Equip(Profile p) {      // also when a newer Claude Cage brings newer parts; the disk with your data stays
        foreach (var u in Unpack) {
            string file = Fetch(u.Key, p);
            var r = Run.Get(Shell(u.Value), s => { using (var f = File.OpenRead(file)) f.CopyTo(s); });
            if (!r.Ok) throw new Problem("Could not install " + u.Key + " in the engine: " + (r.Text + r.Errors).Trim());
        }
        Push(); File.Copy(Path.Combine(Place.Src, "engine.list"), Fitted, true);
        string downloads = Path.Combine(Place.Home, "downloads"); if (Directory.Exists(downloads)) Directory.Delete(downloads, true);
    }
    static string PayloadSum() {
        using (var m = new MemoryStream()) { Files.Pack(m, Payload); m.Position = 0; using (var h = System.Security.Cryptography.SHA256.Create()) return Files.Hex(h.ComputeHash(m)); }
    }
    static void Push() {                // engine/, gateway/, desktop/ and the compose files
        var r = Run.Get(Shell("rm -rf /opt/cage.new && mkdir -p /opt/cage.new && tar -xf - -C /opt/cage.new && rm -rf /opt/cage && mv /opt/cage.new /opt/cage"), s => { Files.Pack(s, Payload); Files.End(s); });
        if (!r.Ok) throw new Problem("Could not copy Claude Cage's files into the engine: " + (r.Text + r.Errors).Trim());
        File.WriteAllText(Path.Combine(Folder, "payload"), PayloadSum());
    }
    /// After an upgrade. Stops the engine if it needs new parts.
    public static void Renew(Profile p) {
        if (!Installed) return;
        bool parts = !File.Exists(Fitted) || File.ReadAllText(Fitted) != File.ReadAllText(Path.Combine(Place.Src, "engine.list"));
        string note = Path.Combine(Folder, "payload"); bool files = !File.Exists(note) || File.ReadAllText(note) != PayloadSum();
        if (!parts && !files) return;
        Down();
        if (parts) { Ui.Step("Renewing the engine..."); Equip(p); } else Push();
        Run.Get(Run.Info(Wsl, "--terminate", Name));
    }

    // ---------- asking the keeper ----------
    static string Ask(string what, int wait = 300) {
        try {
            using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut)) {
                c.Connect(wait);
                var w = new StreamWriter(c) { AutoFlush = true }; w.WriteLine(what);
                return new StreamReader(c).ReadLine();
            }
        } catch (TimeoutException) { return null; } catch (IOException) { return null; }
    }
    public static bool IsUp { get { string s = Ask("status"); return s != null && s.StartsWith("ready"); } }

    /// Starts it if needed and tells it about the settings as they are now. Returns the window ports another program has.
    /// `own`: Docker's own downloads have to go through this profile's proxy, so start over if they do not.
    public static List<int> Up(Profile p, bool own = false) {
        if (!Installed) Install(p);
        string s = Ask("sync");
        if (s != null && own && s.StartsWith("ready") && s.Split(' ')[1] != p.ProxyFromEngine) Stop();
        Process keeper = null; var clock = Stopwatch.StartNew();
        while ((s = Ask("sync")) == null || !s.StartsWith("ready")) {
            if (s == null && (keeper == null || keeper.HasExited)) {
                if (keeper != null) break;
                NeedWsl(p); Ui.Say("Starting the engine...");
                keeper = Run.Apart(Place.Command, true, "keeper", p.Name);
            }
            if (clock.Elapsed.TotalSeconds > 150) break;
            Thread.Sleep(200);
        }
        if (s == null || !s.StartsWith("ready")) throw new Problem("The engine did not start. Its log is " + LogFile + "\n" + Tail());
        return s.Split(' ').Skip(2).Select(int.Parse).ToList();
    }
    /// The way to the proxy for native commands is there.
    public static bool NativeReady(Profile p) { return Ask("native " + p["NATIVE_PORT"], 1000) == "native ready"; }
    static string Tail() { return File.Exists(LogFile) ? string.Join("\n", ReadShared(LogFile).Split('\n').Reverse().SkipWhile(l => l.Trim() == "").Take(8).Reverse()) : ""; }
    static string ReadShared(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return new StreamReader(s).ReadToEnd(); }
    static void Stop() { if (Ask("stop", 1000) == null) return; for (int n = 0; n < 400 && Ask("status", 50) != null; n++) Thread.Sleep(100); }
    /// When nothing runs any more, give the memory back.
    public static void DownIfIdle() { if (IsUp && Docker("ps", "-q").Line == "") Stop(); }
    public static void Down() { Stop(); if (Installed) Run.Get(Run.Info(Wsl, "--terminate", Name)); }
    public static void Remove() { Down(); if (Installed) { var r = Run.Get(Run.Info(Wsl, "--unregister", Name)); if (!r.Ok) throw new Problem("Windows could not remove the engine: " + (r.Text + r.Errors).Trim()); } }

    // ---------- the keeper ----------
    static string state = "starting";
    static Relay relay;
    static string own;

    public static int Keep(Profile first) {
        bool mine; using (new Mutex(true, "Local\\" + PipeName, out mine)) {
            if (!mine) return 0;
            using (var log = new StreamWriter(new FileStream(LogFile, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true }) {
                Action<string> note = s => { lock (log) log.WriteLine(DateTime.Now.ToString("HH:mm:ss ") + s); };
                try { return Keep(first, note); } catch (Exception e) { note(e.ToString()); return 1; }
            }
        }
    }
    static int Keep(Profile first, Action<string> note) {
        own = first.ProxyFromEngine; log = note;
        var i = Run.Info(Wsl, "-d", Name, "-u", "root", "--cd", "/", "--exec", "/opt/cage/engine", "boot");
        i.CreateNoWindow = true; i.RedirectStandardInput = i.RedirectStandardOutput = i.RedirectStandardError = true;
        i.StandardErrorEncoding = i.StandardOutputEncoding = Encoding.UTF8; Run.NoMark();
        using (var linux = Process.Start(i)) {
            linux.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) note(e.Data); }; linux.BeginErrorReadLine();
            relay = new Relay(linux.StandardInput.BaseStream, linux.StandardOutput.BaseStream) { Where = Where, Here = Here, Log = note, Ready = () => { state = "ready"; note("ready"); } };
            Task running = relay.Run();
            relay.Configure(Config()).Wait();
            new Thread(() => Answer(note)) { IsBackground = true }.Start();
            Speed.Full(Process.GetCurrentProcess()); Speed.Full(linux);
            running.Wait(); state = "stopping"; note("the engine has stopped");
            if (!linux.WaitForExit(20000)) linux.Kill();
        }
        Run.Get(Run.Info(Wsl, "--terminate", Name));
        return 0;
    }
    static void Answer(Action<string> note) {
        var only = new PipeSecurity(); only.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
        while (true) {
            try {
                using (var s = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, only)) {
                    s.WaitForConnection();
                    string what = new StreamReader(s).ReadLine(), answer = state;
                    if (what == "stop") relay.Stop().Wait();
                    else if (state == "ready") {
                        var taken = new List<int>();
                        if (what == "sync") { relay.Configure(Config()).Wait(); taken = relay.Serve(Profile.All().Select(p => p.Number("DESKTOP_PORT")).Where(x => x > 0).ToList()); }
                        answer = string.Join(" ", new[] { "ready", own }.Concat(taken.Select(x => x.ToString())));
                        NativeHost n; int port; if (what.StartsWith("native ") && int.TryParse(what.Substring(7), out port)) answer = natives.TryGetValue(port, out n) && n.Ready ? "native ready" : "no";
                    }
                    new StreamWriter(s) { AutoFlush = true }.WriteLine(answer); s.WaitForPipeDrain();
                }
            } catch (IOException) { Thread.Sleep(50); } catch (Exception e) { note(e.ToString()); Thread.Sleep(200); }
        }
    }
    /// The only answers to "where does this connection go?": your proxies, and ports of this PC that you opened yourself.
    static Dictionary<int, IPEndPoint> doors = new Dictionary<int, IPEndPoint>();
    static Dictionary<int, NativeHost> natives = new Dictionary<int, NativeHost>(); static Action<string> log;      // by port, see Native.cs
    static Action<System.Net.Sockets.TcpClient> Here(int port) { NativeHost n; return natives.TryGetValue(port, out n) ? n.Handle : (Action<System.Net.Sockets.TcpClient>)null; }
    static IPEndPoint Where(int port) { IPEndPoint there; doors.TryGetValue(port, out there); return there; }
    static string Config() {
        var open = new Dictionary<int, IPEndPoint>(); var all = Profile.All().ToList();
        foreach (var p in all) foreach (int port in p.HostPorts) open[port] = new IPEndPoint(IPAddress.Loopback, port);
        foreach (var p in all) if (p.Number("RELAY_PORT") > 0) open[p.Number("RELAY_PORT")] = new IPEndPoint(p.ProxyIsHere ? IPAddress.Loopback : IPAddress.Parse(p["PROXY_HOST"]), p.Number("PROXY_PORT"));
        doors = open; Guard.Watch(all.Select(p => p["WORKSPACE"]), log);
        var on = new Dictionary<int, NativeHost>(); var before = natives;
        foreach (var p in all) if (p.Native) {
            NativeHost n; if (!before.TryGetValue(p.Number("NATIVE_PORT"), out n) || n.Facts != NativeHost.About(p)) { if (n != null) n.Dispose(); n = new NativeHost(p, relay, log); }
            on[p.Number("NATIVE_PORT")] = n;
        }
        natives = on; foreach (var old in before) if (!on.ContainsKey(old.Key)) old.Value.Dispose();
        return "{\"listen\":[" + string.Join(",", open.Keys.Concat(on.Keys)) + "],\"shares\":{" + string.Join(",", all.Select(p => Json(p.Name) + ":" + Json(p["WORKSPACE"]))) + "},\"proxy\":" + Json(own) + "}";
    }
    static string Json(string s) { return "\"" + string.Concat(s.Select(c => c == '"' || c == '\\' ? "\\" + c : c < 32 || c > 126 ? "\\u" + ((int)c).ToString("x4") : c.ToString())) + "\""; }
    public static string FromEngine(string type, int port) { return (type == "http" ? "http" : "socks5") + "://" + Bridge + ":" + port; }

    public static HashSet<int> Listening() { return new HashSet<int>(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port)); }
}

static class NativeMethods {
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern bool IsProcessorFeaturePresent(int feature);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    public static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
}
