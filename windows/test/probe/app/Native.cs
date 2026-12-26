// Native commands: what `hostrun` in the desktop asks for runs on Windows itself, in a sandbox (see Sandbox.cs).
//
//   hostrun in the desktop ──► the gateway ──► the pipe ──► the keeper ──► the host (this file) ──► inside.exe run, in the sandbox
//   a command's internet ──► inside.exe net, in the same sandbox ──► the host ──► the keeper ──► the gateway ──► your proxy
//
// Nothing listens on this PC for it. The host is one more goldcage.exe, in a logon session of its own (see Session in Sandbox.cs).
// It only ever starts inside.exe, whatever the desktop asks for.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

class Native {
    // ---------- what the sandbox is made of ----------
    public const string Drive = "W:";                      // the shared folder, as programs in the sandbox see it
    const string Home = @"W:\.windows\home", Temp = @"W:\.windows\tmp";
    static string Name(Profile p) { return "ClaudeCage." + p.Name; }

    /// The shared folder may be used by the sandbox of this profile, and by no other sandbox.
    public static void Prepare(Profile p) {
        string own = Path.Combine(p["WORKSPACE"], ".windows"); foreach (string d in new[] { @"home\AppData\Roaming", @"home\AppData\Local", "tmp" }) Directory.CreateDirectory(Path.Combine(own, d));
        var sid = Sid(p); var acl = Directory.GetAccessControl(p["WORKSPACE"], AccessControlSections.Access); acl.PurgeAccessRules(sid);
        acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.Modify | FileSystemRights.DeleteSubdirectoriesAndFiles, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); Directory.SetAccessControl(p["WORKSPACE"], acl);
        Mine(sid, true);
        using (var k = Registry.CurrentUser.CreateSubKey(OwnSettings(p))) { var mine = k.GetAccessControl(AccessControlSections.Access); mine.AddAccessRule(new RegistryAccessRule(sid, RegistryRights.FullControl, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow)); k.SetAccessControl(mine); }
    }
    /// Of your own settings: only that there are some, and how you write dates and numbers. Without the first, many programs do not start.
    static void Mine(System.Security.Principal.SecurityIdentifier sid, bool open) {
        foreach (string name in new[] { "", @"Control Panel\International" }) using (var k = Registry.CurrentUser.OpenSubKey(name, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions | RegistryRights.ReadPermissions)) {
            var acl = k.GetAccessControl(AccessControlSections.Access); acl.PurgeAccessRules(sid);
            if (open) acl.AddAccessRule(new RegistryAccessRule(sid, RegistryRights.ReadKey, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow)); k.SetAccessControl(acl);
        }
    }
    /// And settings of its own, which programs get to see instead of yours if they ask through .NET (see Shims.cs).
    static string OwnSettings(Profile p) { return @"Software\Claude Cage\Sandboxes\" + p.Name; }
    /// Takes all of that back.
    public static void Forget(Profile p) {
        var sid = Sid(p);
        if (Directory.Exists(p["WORKSPACE"])) { var acl = Directory.GetAccessControl(p["WORKSPACE"], AccessControlSections.Access); acl.PurgeAccessRules(sid); Directory.SetAccessControl(p["WORKSPACE"], acl); }
        Mine(sid, false); Registry.CurrentUser.DeleteSubKeyTree(OwnSettings(p), false);
        Sandbox.Forget(Name(p));
    }

    static Dictionary<string, string> Surroundings(Profile p) {
        var e = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment")) foreach (string n in k.GetValueNames()) {
            string v = k.GetValue(n).ToString(); if (n.Equals("USERNAME", StringComparison.OrdinalIgnoreCase) || n.Equals("Path", StringComparison.OrdinalIgnoreCase)) continue;
            if (v.IndexOf(me, StringComparison.OrdinalIgnoreCase) < 0) e[n] = v;
        }
        foreach (string n in "SystemRoot SystemDrive ProgramData ALLUSERSPROFILE ProgramFiles ProgramFiles(x86) ProgramW6432 CommonProgramFiles CommonProgramFiles(x86) CommonProgramW6432".Split(' ')) { string v = Environment.GetEnvironmentVariable(n); if (v != null) e[n] = v; }
        string path = (string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "Path", "");
        e["PATH"] = Path.Combine(Doors.Safe, "bin") + ";" + string.Join(";", new[] { @"bin", @".local\bin", @"AppData\Roaming\npm", @".cargo\bin", @".dotnet\tools", @"go\bin" }.Select(d => Path.Combine(Home, d)).Concat(path.Split(';').Where(d => d != "" && d.IndexOf(me, StringComparison.OrdinalIgnoreCase) < 0)));
        e["USERPROFILE"] = e["HOME"] = Home; e["HOMEDRIVE"] = Drive; e["HOMEPATH"] = Home.Substring(2); e["USERNAME"] = "user"; e["COMPUTERNAME"] = e["USERDOMAIN"] = e["_CLUSTER_NETWORK_NAME_"] = "DESKTOP";     // the last is what Windows itself answers with when asked
        e["APPDATA"] = Path.Combine(Home, @"AppData\Roaming"); e["LOCALAPPDATA"] = Path.Combine(Home, @"AppData\Local"); e["TEMP"] = e["TMP"] = Temp;
        e["npm_config_prefix"] = Path.Combine(Home, @"AppData\Roaming\npm"); e["npm_config_cache"] = Path.Combine(Home, @"AppData\Local\npm-cache");
        string port = p["GATEWAY_PORT"], proxy = "http://127.0.0.1:" + port;
        foreach (string n in new[] { "HTTP_PROXY", "HTTPS_PROXY" }) e[n] = proxy;
        e["ALL_PROXY"] = "socks5h://127.0.0.1:" + port; e["NO_PROXY"] = "localhost,127.0.0.1,::1";
        string shims = Path.Combine(Doors.Safe, "shims"); e["PYTHONPATH"] = shims;       // what "localhost" is, which Windows does not tell these programs
        e["JAVA_TOOL_OPTIONS"] = "\"-Djdk.net.hosts.file=" + Path.Combine(shims, "hosts") + "\" -Djava.net.preferIPv4Stack=true -Dhttp.proxyHost=127.0.0.1 -Dhttp.proxyPort=" + port + " -Dhttps.proxyHost=127.0.0.1 -Dhttps.proxyPort=" + port;
        e["JDK_JAVA_OPTIONS"] = "\"-Djava.security.properties=" + Path.Combine(shims, "java.security").Replace('\\', '/') + "\"";     // read from Java 9 on, as the names in it are
        e["NODE_OPTIONS"] = "--require=\"" + Path.Combine(shims, "node-shim.cjs").Replace('\\', '/') + "\""; e["NODE_USE_ENV_PROXY"] = "1"; e["DOTNET_STARTUP_HOOKS"] = Path.Combine(Doors.Safe, "dotnet-shim.dll"); e["CLAUDE_CAGE_USER"] = OwnSettings(p); e["CLAUDE_CAGE_LINKS"] = p["NATIVE_PORT"];
        e["GIT_CONFIG_COUNT"] = "1"; e["GIT_CONFIG_KEY_0"] = "http.sslBackend"; e["GIT_CONFIG_VALUE_0"] = "openssl";       // it brings its own list of certificates, as Windows' needs more than the sandbox may do
        if (File.Exists(Path.Combine(p["WORKSPACE"], ".windows", "certificates.pem"))) e["SSL_CERT_FILE"] = @"W:\.windows\certificates.pem";      // the desktop's list, for the same reason: Python and others with an OpenSSL
        string modules; e.TryGetValue("PSModulePath", out modules); e["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules") + ";" + modules;      // Windows' own first: PowerShell stops looking at the first folder it may not read
        e["PYTHONUTF8"] = "1"; e["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"; e["DOTNET_NOLOGO"] = "1"; e["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = e["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false"; e["POWERSHELL_TELEMETRY_OPTOUT"] = "1"; e["MSBUILDDISABLENODEREUSE"] = "1";
        if (p["NATIVE_GPU"] != "on") e["CUDA_VISIBLE_DEVICES"] = e["HIP_VISIBLE_DEVICES"] = "-1";
        return e;
    }
    public const string Extra = @"C:\Users\Public\cage-extra.txt"; static string[] More() { var w = File.Exists(Extra) ? File.ReadAllText(Extra).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : new string[0]; return w.Where(x => x != "plain").ToArray(); }
    static string[] Rights(Profile p) { return Capabilities.Concat(More()).Concat(p["NATIVE_TRUST"] == "on" ? new[] { "lpacIdentityServices" } : new string[0]).ToArray(); }
    /// PowerShell does not start without the first, nor .NET 11 without the second, and without the third Windows allows not even
    /// 127.0.0.1. There is nothing else on its network, see Network.cs.
    public static string[] Capabilities = { "lpacInstrumentation", "lpacCom", "privateNetworkClientServer" };

    static Started Launch(Sandbox box, Profile p, SafeHandle[] stdio, IntPtr console, params string[] words) {
        Network.Mine(box.Sid); Session.Marked(box.Sid);        // in this order: with the mark, Windows does not tell which network it is
        for (int left = 3; ; left--) {
            var net = Network.Mine(box.Sid);
            try { return box.Start(Run.Quote(new[] { Path.Combine(Doors.Safe, "inside.exe") }.Concat(words)), Environment.SystemDirectory, Surroundings(p), stdio, console, true, net, Rights(p)); }
            catch (System.ComponentModel.Win32Exception e) { if (left == 0 || e.NativeErrorCode != 5) throw; Network.Next(net); }
        }
    }

    public static System.Security.Principal.SecurityIdentifier Sid(Profile p) { return new Sandbox(Name(p)).Sid; }
    /// Runs something in the sandbox from here, to see what happens. Only in a session that has the sandbox's names. `TryInside` starts inside.exe itself with these words.
    public static Output Try(Profile p, string script, int seconds = 15) { return TryInside(p, seconds, "run", Convert.ToBase64String(Encoding.UTF8.GetBytes(Drive + "\\\0script\0" + script))); }
    public static Output TryInside(Profile p, int seconds, params string[] words) { return TryInside(p, seconds, "", words); }
    public static Output TryInside(Profile p, int seconds, string input, string[] words) {
        var r = new Output();
        using (var i = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable)) using (var o = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable)) using (var x = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
        using (var c = Launch(new Sandbox(Name(p)), p, new SafeHandle[] { i.ClientSafePipeHandle, o.ClientSafePipeHandle, x.ClientSafePipeHandle }, IntPtr.Zero, words)) {
            i.DisposeLocalCopyOfClientHandle(); o.DisposeLocalCopyOfClientHandle(); x.DisposeLocalCopyOfClientHandle(); var typed = Encoding.UTF8.GetBytes(input); try { i.Write(typed, 0, typed.Length); } catch (IOException) { } i.Close();
            var text = System.Threading.Tasks.Task.Run(() => new StreamReader(o, Encoding.UTF8).ReadToEnd()); var errors = System.Threading.Tasks.Task.Run(() => new StreamReader(x, Encoding.UTF8).ReadToEnd());
            bool ended = c.Wait(seconds * 1000); int code = ended ? c.Code : -1; if (ended) System.Threading.Tasks.Task.WaitAll(new System.Threading.Tasks.Task[] { text, errors }, 500);
            c.Kill(); r.Text = text.Result; r.Errors = errors.Result; r.Code = code;
        }
        return r;
    }

    // ---------- the host: goldcage.exe native-host, one for each profile that has native commands on ----------
    readonly Profile p; readonly Relay keeper; readonly Action<string> log; readonly int way, links; readonly Sandbox box; volatile Relay through; Started net; volatile bool over;

    Native(Profile profile, Relay toKeeper, Action<string> log) { p = profile; keeper = toKeeper; this.log = log; way = p.Number("GATEWAY_PORT"); links = p.Number("NATIVE_PORT"); box = new Sandbox(Name(p)); }
    /// Its input and output are a pipe to the keeper, and it ends with that.
    public static int Host(Profile p) {
        var keeper = new Relay(Console.OpenStandardOutput(), Console.OpenStandardInput(), true); Console.SetOut(TextWriter.Null); Console.SetError(TextWriter.Null);
        Action<string> log = text => keeper.SayLog(text); AppDomain.CurrentDomain.UnhandledException += (s, e) => { keeper.SayLog(e.ExceptionObject.ToString()).Wait(2000); Environment.Exit(1); };
        try {
            Session.Names(Drive, p["WORKSPACE"]); var n = new Native(p, keeper, log); keeper.Here = port => port == p.Number("NATIVE_PORT") ? n.Handle : (Action<TcpClient>)null;
            var running = keeper.Run(); new Thread(n.Net) { IsBackground = true }.Start(); running.Wait(); n.over = true; var last = n.net; if (last != null) last.Kill(); return 0;
        } catch (Exception e) { keeper.SayLog(e.ToString()).Wait(2000); return 1; }
    }

    void Net() {        // inside.exe net, started again should it ever end
        for (int pause = 1; !over; pause = Math.Min(60, pause * 2)) {
            try {
                Doors.Again();          // what does not outlast a restart, should it not be there
                using (var to = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable)) using (var from = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
                using (net = Launch(box, p, new SafeHandle[] { to.ClientSafePipeHandle, from.ClientSafePipeHandle, from.ClientSafePipeHandle }, IntPtr.Zero, "net", way.ToString(), links.ToString())) {
                    to.DisposeLocalCopyOfClientHandle(); from.DisposeLocalCopyOfClientHandle();
                    var r = new Relay(to, from) { Here = port => port == way ? c => keeper.Connect(c, way) : port == links ? Link : (Action<TcpClient>)null, Log = log };
                    r.Ready = () => { through = r; pause = 1; keeper.SayReady(); };
                    r.Run().Wait(); through = null; net.Kill();
                }
            } catch (Problem e) { if (pause > 4) log(e.Message); } catch (Exception e) { log(e.ToString()); }
            if (!over) Thread.Sleep(pause * 1000);
        }
    }

    // ---------- links to folders ----------
    /// Windows lets no program in a sandbox make one, and npm, pnpm and Yarn need them. So this makes it, out of an empty folder that is
    /// already there, if both ends are in the shared folder. It can lead nowhere but to W:, a drive that only the sandbox has.
    void Link(TcpClient c) {
        new Thread(() => {
            try { using (c) { var s = c.GetStream(); s.ReadTimeout = 15000; byte[] data; char kind = Receive(s, out data); string text = Encoding.UTF8.GetString(data); var ask = text.Split('\0'); var b = Encoding.UTF8.GetBytes(kind == 'L' ? (ask.Length == 2 ? Link(ask[0], ask[1]) : "?") : kind == 'K' ? Resolve(text) : "?"); s.Write(b, 0, b.Length); } }
            catch (IOException) { } catch (ObjectDisposedException) { } catch (Exception e) { log(e.ToString()); }
        }) { IsBackground = true }.Start();
    }
    static string Link(string at, string to) {
        const string no = "links can only be made between folders of the shared folder";
        foreach (string x in new[] { at, to }) if (x.Length > 3500 || !System.Text.RegularExpressions.Regex.IsMatch(x, @"^[Ww]:\\([^\\:/*?""<>|\x00-\x1f]*[^\\:/*?""<>|\x00-\x1f. ](\\|\z))*\z")) return no;       // without . and .. in it
        using (var top = CreateFile(Drive + "\\", 0, 7, IntPtr.Zero, 3, 0x2000000, IntPtr.Zero)) using (var h = CreateFile(@"\\?\" + at, 0x40000000, 7, IntPtr.Zero, 3, 0x2200000, IntPtr.Zero)) {
            if (top.IsInvalid || h.IsInvalid) return new System.ComponentModel.Win32Exception().Message;
            string root = Real(top), here = Real(h); if (root == "" || !here.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return no;       // whatever the names lead to by now, this is the folder that is changed
            byte[] name = Encoding.Unicode.GetBytes(@"\??\" + to), shown = Encoding.Unicode.GetBytes(to); var m = new MemoryStream(); var w = new BinaryWriter(m); int n;
            w.Write(0xA0000003); w.Write((ushort)(8 + name.Length + 2 + shown.Length + 2)); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)name.Length); w.Write((ushort)(name.Length + 2)); w.Write((ushort)shown.Length); w.Write(name); w.Write((ushort)0); w.Write(shown); w.Write((ushort)0);
            return DeviceIoControl(h, 0x900A4, m.ToArray(), (int)m.Length, IntPtr.Zero, 0, out n, IntPtr.Zero) ? "ok" : new System.ComponentModel.Win32Exception().Message;
        }
    }
    /// Where a name in the shared folder really leads, past links, as a W: path. The host may read reparse points; the sandbox may not. Only
    /// names inside the shared folder are answered, so nothing of the rest of the disk is revealed.
    static string Resolve(string path) {
        if (path.Length > 3500 || !System.Text.RegularExpressions.Regex.IsMatch(path, @"^[Ww]:\\[^\x00-\x1f]*$")) return "";
        using (var top = CreateFile(Drive + "\\", 0, 7, IntPtr.Zero, 3, 0x2000000, IntPtr.Zero)) using (var h = CreateFile(@"\\?\" + path, 0, 7, IntPtr.Zero, 3, 0x2000000, IntPtr.Zero)) {
            if (top.IsInvalid || h.IsInvalid) return "";
            string root = Real(top), here = Real(h); if (root == "" || here == "" || !(here.Equals(root, StringComparison.OrdinalIgnoreCase) || here.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))) return "";
            return "W:" + here.Substring(root.Length);
        }
    }
    static string Real(SafeFileHandle h) { var b = new StringBuilder(32768); return GetFinalPathNameByHandle(h, b, b.Capacity, 2) == 0 ? "" : b.ToString().TrimEnd('\\'); }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr security, int how, int flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, int n, int flags);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int n, IntPtr output, int size, out int got, IntPtr overlapped);

    // ---------- answering hostrun: frames of a letter, a length and that many bytes ----------
    static void Send(NetworkStream s, char kind, byte[] data, int n) {
        var f = new byte[5 + n]; f[0] = (byte)kind; f[1] = (byte)(n >> 24); f[2] = (byte)(n >> 16); f[3] = (byte)(n >> 8); f[4] = (byte)n;
        if (n > 0) Buffer.BlockCopy(data, 0, f, 5, n);
        lock (s) s.Write(f, 0, f.Length);
    }
    static byte[] Number(uint n) { return new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }; }
    static byte[] Fill(NetworkStream s, int n) { var b = new byte[n]; int have = 0; while (have < n) { int got = s.Read(b, have, n - have); if (got == 0) throw new EndOfStreamException(); have += got; } return b; }
    static char Receive(NetworkStream s, out byte[] data) {
        var h = Fill(s, 5); int n = h[1] << 24 | h[2] << 16 | h[3] << 8 | h[4]; if (n < 0 || n > 1 << 20) throw new InvalidDataException("not from hostrun");
        data = Fill(s, n); return (char)h[0];
    }
    static bool Same(string a, string b) { int d = a.Length ^ b.Length; for (int i = 0; i < a.Length && i < b.Length; i++) d |= a[i] ^ b[i]; return d == 0 && b.Length > 0; }

    public void Handle(TcpClient c) {
        new Thread(() => {
            bool mine = true;
            try {
                c.NoDelay = true; var s = c.GetStream(); s.ReadTimeout = 15000; byte[] data; char kind = Receive(s, out data); s.ReadTimeout = Timeout.Infinite;
                var ask = Encoding.UTF8.GetString(data).Split('\0'); int port;
                if (!Same(ask[0], p["NATIVE_KEY"])) { Tell(s, "Windows does not know this desktop. On Windows, run: goldcage native on"); return; }
                if (through == null) { Tell(s, "native commands are still starting. If this stays so, run on Windows: goldcage native status"); return; }      // so nothing runs before inside.exe has checked the sandbox's network
                if (kind == 'P' && ask.Length == 2 && int.TryParse(ask[1], out port) && port > 0 && port < 65536) { var r = through; if (r != null) { Send(s, 'S', null, 0); mine = false; r.Connect(c, port); } }
                else if (kind == 'R' && ask.Length >= 7) Command(s, ask);
            } catch (IOException) { } catch (ObjectDisposedException) { } catch (Exception e) { log(e.ToString()); } finally { if (mine) c.Close(); }
        }) { IsBackground = true }.Start();
    }
    static void Tell(NetworkStream s, string text) { var b = Encoding.UTF8.GetBytes(text); Send(s, 'M', b, b.Length); }

    void Command(NetworkStream s, string[] ask) {
        string request = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\0", new[] { ask[1] }.Concat(ask.Skip(5)))));
        if (request.Length > 31000) { Tell(s, "that command is too long for Windows. Put it in a file and run that."); return; }
        bool terminal = ask[2] == "tty"; SafeHandle[] far = null; Stream input, output, errors = null; var screen = IntPtr.Zero; Started command;
        if (terminal) {
            SafeFileHandle inFar, inNear, outNear, outFar; short w, h; if (!short.TryParse(ask[3], out w) || !short.TryParse(ask[4], out h)) { w = 120; h = 30; }
            if (!CreatePipe(out inFar, out inNear, IntPtr.Zero, 0) || !CreatePipe(out outNear, out outFar, IntPtr.Zero, 0)) throw new System.ComponentModel.Win32Exception();
            int rc = CreatePseudoConsole(Size(w, h), inFar, outFar, 0, out screen); inFar.Dispose(); outFar.Dispose(); if (rc != 0) throw new System.ComponentModel.Win32Exception(rc);
            input = new FileStream(inNear, FileAccess.Write); output = new FileStream(outNear, FileAccess.Read);
        } else {
            var i = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable); var o = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable); var x = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
            far = new SafeHandle[] { i.ClientSafePipeHandle, o.ClientSafePipeHandle, x.ClientSafePipeHandle }; input = i; output = o; errors = x;
        }
        try { command = Launch(box, p, far, screen, "run", request); } catch (Exception e) { log(e.ToString()); Tell(s, "Windows could not start it: " + e.Message); return; } finally { if (far != null) foreach (var h in far) h.Dispose(); }
        using (command) using (input) using (output) using (errors) {
            Send(s, 'S', null, 0);
            var pumps = new[] { Pump(s, 'O', output), Pump(s, 'X', errors) }.Where(t => t != null).ToArray();
            var typed = new System.Collections.Concurrent.BlockingCollection<byte[]>();
            new Thread(() => {      // what is typed or piped in; hostrun never sends more than 1 MB ahead
                try { foreach (var b in typed.GetConsumingEnumerable()) { if (b.Length == 0) { if (!terminal) input.Close(); continue; } input.Write(b, 0, b.Length); input.Flush(); Send(s, 'G', Number((uint)b.Length), 4); } }
                catch (IOException) { } catch (ObjectDisposedException) { }
            }) { IsBackground = true }.Start();
            new Thread(() => {
                try {
                    while (true) {
                        byte[] data; char kind = Receive(s, out data);
                        if (kind == 'I') typed.Add(data); else if (kind == 'E') typed.Add(new byte[0]);
                        else if (kind == 'W' && data.Length == 4 && terminal) lock (typed) { if (screen != IntPtr.Zero) ResizePseudoConsole(screen, Size((short)(data[0] << 8 | data[1]), (short)(data[2] << 8 | data[3]))); }
                    }
                } catch (Exception) { command.Kill(); typed.CompleteAdding(); }      // hostrun is gone: stop it rather than leave it running unseen
            }) { IsBackground = true }.Start();
            command.Wait(-1); uint code = (uint)command.Code;
            foreach (var t in pumps) t.Join(300);
            command.Kill();         // what it left running ends with it
            if (terminal) lock (typed) { ClosePseudoConsole(screen); screen = IntPtr.Zero; }
            foreach (var t in pumps) t.Join();
            Send(s, 'C', Number(code), 4);
        }
    }
    static Thread Pump(NetworkStream to, char kind, Stream from) {
        if (from == null) return null;
        var t = new Thread(() => { var b = new byte[1 << 15]; int n; try { while ((n = from.Read(b, 0, b.Length)) > 0) Send(to, kind, b, n); } catch (IOException) { } catch (ObjectDisposedException) { } }) { IsBackground = true };
        t.Start(); return t;
    }

    static int Size(short w, short h) { return Math.Max((short)1, h) << 16 | (ushort)Math.Max((short)1, w); }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr security, int size);
    [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(int size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);
    [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(IntPtr console, int size);
    [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr console);
}

/// In the keeper: the way to a profile's host, which is started again should it ever end.
class NativeHost : IDisposable {
    readonly Profile p; readonly Relay engine; readonly Action<string> log; volatile Relay pipe; Started host; volatile bool over;
    public readonly string Facts; public volatile bool Ready;
    public static string About(Profile p) { return string.Join("|", new[] { "WORKSPACE", "GATEWAY_PORT", "NATIVE_PORT", "NATIVE_KEY", "NATIVE_GPU", "NATIVE_TRUST" }.Select(k => p[k])); }

    public NativeHost(Profile profile, Relay engine, Action<string> log) { p = profile; this.engine = engine; this.log = s => log("native commands of " + p.Name + ": " + s); Facts = About(p); new Thread(Keep) { IsBackground = true }.Start(); }
    public void Handle(TcpClient c) { var r = pipe; if (r == null) c.Close(); else r.Connect(c, p.Number("NATIVE_PORT")); }
    public void Dispose() { over = true; var h = host; if (h != null) h.Kill(); }

    void Keep() {
        int way = p.Number("GATEWAY_PORT");
        for (int pause = 2; !over; pause = Math.Min(60, pause * 2)) {
            try {
                using (var to = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable)) using (var from = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable))
                using (host = Session.Start(Run.Quote(new[] { System.Reflection.Assembly.GetExecutingAssembly().Location, "-p", p.Name, "native-host" }), to.ClientSafePipeHandle, from.ClientSafePipeHandle, from.ClientSafePipeHandle)) {
                    to.DisposeLocalCopyOfClientHandle(); from.DisposeLocalCopyOfClientHandle();
                    var r = new Relay(to, from) { Here = port => port == way ? c => engine.Connect(c, way) : (Action<TcpClient>)null, Log = log, Ready = () => { Ready = true; pause = 1; } };
                    pipe = r; r.Run().Wait(); pipe = null; Ready = false; host.Kill();
                }
            } catch (Exception e) { log(e.ToString()); }
            if (!over) Thread.Sleep(pause * 1000);
        }
    }
}
