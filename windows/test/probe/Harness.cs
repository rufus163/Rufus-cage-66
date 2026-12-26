using System.Runtime.InteropServices;
// The native commands without the engine: opens the doors, starts the host as the keeper does, tries to escape, then runs commands as hostrun does.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.IO.Pipes; using System.Linq; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Text; using System.Threading; using System.Threading.Tasks;
static class Harness {
    static object Call(string name, params object[] a) { return typeof(Goldcage).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, a); }
    static NativeHost host; static Profile p; static readonly Stopwatch clock = Stopwatch.StartNew();
    static void Say(string s) { lock (clock) { Console.WriteLine("[" + (clock.ElapsedMilliseconds / 1000.0).ToString("0.0") + "] " + s); Console.Out.Flush(); } }
    static int Main(string[] a) {
        if (a.Length > 0 && a[0] == "mark") { foreach (var x in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName)) if (x.Id != Process.GetCurrentProcess().Id) MarkToken(x.Id); return 0; }
        if (a.Length > 0 && a[0] == "why") return Why(); if (a.Length > 0 && a[0] == "look") return LookIn(); if (a.Length > 0 && a[0] == "sid") { Console.WriteLine(new Sandbox("ClaudeCage." + Environment.GetEnvironmentVariable("CAGE_PROFILE")).Sid.Value); return 0; } if (a.Length > 0) return (int)Call("Main", new object[] { a });
        Console.OutputEncoding = new UTF8Encoding(false); string name = Environment.GetEnvironmentVariable("CAGE_PROFILE") ?? "default"; bool doors = name == "default"; p = new Profile(name); p["WORKSPACE"] = @"C:\Users\Public\cage-" + name; { var me = System.Security.Principal.WindowsIdentity.GetCurrent(); Console.WriteLine("as " + me.Name + ", administrator: " + new System.Security.Principal.WindowsPrincipal(me).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)); } Directory.CreateDirectory(p["WORKSPACE"]); p["GATEWAY_PORT"] = "3900"; p["NATIVE_PORT"] = "22022"; p["NATIVE_KEY"] = "key"; p["NATIVE"] = "on";
        File.WriteAllText(p["WORKSPACE"] + @"\a.js", "const c=require('child_process'),h=require('http');console.log(__filename,c.execSync('echo child').toString().trim(),require('os').cpus().length);const s=h.createServer((q,r)=>r.end('served')).listen(+process.argv[2]||0,'localhost',async()=>{if(!process.argv[2]){console.log(await(await fetch('http://localhost:'+s.address().port)).text());process.exit()}})");
        typeof(Goldcage).GetField("p", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).SetValue(null, p);
        Native.Prepare(p); if (!doors) Say("doors opened by an administrator"); else Say("doors: " + Doors.Do(new[] { "open", Native.Sid(p).Value }) + "\n" + string.Join("\n", File.ReadAllLines(Doors.Log).Where(l => l.Contains(":") && !l.StartsWith("C:"))));
        var up = new AnonymousPipeServerStream(PipeDirection.Out); var upr = new AnonymousPipeClientStream(PipeDirection.In, up.ClientSafePipeHandle); var down = new AnonymousPipeServerStream(PipeDirection.Out); var downr = new AnonymousPipeClientStream(PipeDirection.In, down.ClientSafePipeHandle);
        var engine = new Relay(up, downr) { Log = Say }; var gateway = new Relay(down, upr, true) { Log = Say, Where = port => port == 3900 ? new IPEndPoint(IPAddress.Loopback, 1080) : null }; engine.Run(); gateway.Run();
        host = new NativeHost(p, engine, Say); for (int i = 0; i < 300 && !host.Ready; i++) Thread.Sleep(100); Say("ready: " + host.Ready);
        using (var o = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable)) using (var x = Session.Start("\"" + Assembly.GetExecutingAssembly().Location + "\" why", o.ClientSafePipeHandle, o.ClientSafePipeHandle, o.ClientSafePipeHandle)) { o.DisposeLocalCopyOfClientHandle(); Say("why:\n" + new StreamReader(o).ReadToEnd()); }
        if (Environment.GetEnvironmentVariable("ONLY") != null) { Diagnose(); Environment.Exit(0); }
        if (doors) { Where(); Sniff(); }
        Say("test: " + Call("NativeTest")); if (doors) Say("multicast packets on the real network: " + multicast + ", heard in all: " + packets);
        string py = "import http.server as h,threading,urllib.request as u; s=h.HTTPServer(('localhost',0),h.SimpleHTTPRequestHandler); threading.Thread(target=s.serve_forever,daemon=True).start(); print(u.urlopen('http://localhost:%d/a.js' % s.server_port).status)";
        var all = new List<Task<string>>(); Action<string, string[]> go = (mode, w) => all.Add(Task.Factory.StartNew(() => Ask(mode, w), TaskCreationOptions.LongRunning));
        go("", new[] { "script", "echo a & echo b >&2 & exit 7" }); go("", new[] { "words", "node", "-p", "process.argv.slice(1).join('|')", "a b", "say \"hi\"", "back\\", "%PATH%", "x&y" }); go("", new[] { "words", "node", "a.js" }); go("", new[] { "words", "python", "-c", py });
        go("", new[] { "script", "mkdir p & cd p & (echo {\"name\":\"t\",\"version\":\"1.0.0\",\"scripts\":{\"test\":\"node -p 6*7\"}})>package.json & npm install --no-fund --no-audit is-odd && npm test" }); go("", new[] { "script", "git init -q g && cd g && git -c user.name=a -c user.email=b commit -q --allow-empty -m x && git log --oneline && git ls-remote https://github.com/octocat/Hello-World HEAD" });
        go("", new[] { "script", "dotnet new console -o cs --force && cd cs && dotnet run" }); go("", new[] { "words", "powershell", "-NoProfile", "-Command", "(Get-ChildItem a.js).Name; [Environment]::UserName + [Environment]::MachineName; (Invoke-WebRequest -UseBasicParsing https://example.com).StatusCode; $PSVersionTable.PSVersion.ToString(); exit 3" });
        go("", new[] { "words", "pwsh", "-NoProfile", "-Command", "(Get-ChildItem a.js).Name; (Invoke-WebRequest https://example.com).StatusCode; exit 4" }); go("tty", new[] { "script", "mode con & exit 5" }); go("", new[] { "script", "pip download --no-deps -d w six 2>&1 & curl -sI https://example.com" }); go("", new[] { "script", "set & whoami & hostname" });
        go("", new[] { "script", "netstat -an & arp -a & route print" }); go("", new[] { "script", "ipconfig /all" }); go("", new[] { "words", "java", "-version" });
        Task.WaitAll(all.ToArray(), 100000); foreach (var t in all) Console.WriteLine(t.IsCompleted ? t.Result : "(did not end)");
        if (doors) { host.Dispose(); Thread.Sleep(1500); using (var o = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable)) using (var x = Session.Start("\"" + Assembly.GetExecutingAssembly().Location + "\" why", o.ClientSafePipeHandle, o.ClientSafePipeHandle, o.ClientSafePipeHandle)) { o.DisposeLocalCopyOfClientHandle(); Say("after the host is gone:\n" + new StreamReader(o).ReadToEnd()); }
            host = new NativeHost(p, engine, Say); for (int i = 0; i < 100 && !host.Ready; i++) Thread.Sleep(100); Say("a new host, ready: " + host.Ready); Console.WriteLine(Ask("", new[] { "script", "echo again" })); }
        if (Environment.GetEnvironmentVariable("CLOSE") != null) { host.Dispose(); Say("close: " + Doors.Do(new[] { "close", Native.Sid(p).Value }) + "\n" + (File.Exists(Doors.Log) ? string.Join("\n", File.ReadAllLines(Doors.Log).Where(l => !l.StartsWith("C:"))) : "(gone)")); }
        Environment.Exit(0); return 0;
    }
    static readonly List<Tuple<DateTime, string>> times = new List<Tuple<DateTime, string>>();
    static void One(string note, params string[] w) { times.Add(Tuple.Create(DateTime.Now, note + " " + string.Join(" ", w))); string t = Ask("", w); lock (clock) Console.WriteLine((note == "" ? "" : "[" + note + "] ") + t); }
    static string Sh(string c) { var x = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + c) { UseShellExecute = false, RedirectStandardOutput = true }); string t = x.StandardOutput.ReadToEnd(); x.WaitForExit(); return t.Trim(); }
    static void Tls(string note) {
        One(note, "words", "python", "-c", "import ssl;print(len(ssl.enum_certificates('CA')),len(ssl.enum_certificates('ROOT')))");
        One(note, "script", "C:\\Windows\\System32\\curl.exe -s -o NUL -w \"%{http_code} %{errormsg}\" https://example.com & curl -s -o NUL -w \"%{http_code} %{errormsg}\" https://example.com & git -c http.sslBackend=schannel ls-remote https://github.com/octocat/Hello-World HEAD & git ls-remote https://github.com/octocat/Hello-World HEAD");
        One(note, "words", "pwsh", "-NoProfile", "-Command", "(Invoke-WebRequest https://example.com).StatusCode");
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string s, int rev, out IntPtr sd, IntPtr size);
    [DllImport("advapi32.dll")] static extern int RegSetKeySecurity(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, int what, IntPtr sd);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
    [DllImport("ntdll.dll")] static extern int NtSetInformationToken(IntPtr token, int what, IntPtr value, int size);
    [DllImport("ntdll.dll")] static extern int RtlAdjustPrivilege(int privilege, bool on, bool thread, out bool was);
    /// A mark in the program's own token, from SYSTEM.
    static void MarkToken(int pid) {
        bool was; Console.Write("tcb " + RtlAdjustPrivilege(7, true, false, out was).ToString("x") + " debug " + RtlAdjustPrivilege(20, true, false, out was).ToString("x")); IntPtr t; if (!OpenProcessToken(Process.GetProcessById(pid).Handle, 0x89, out t)) { Console.WriteLine(" open " + Marshal.GetLastWin32Error()); return; }
        string name = "CLAUDECAGE://BOX"; IntPtr a = Marshal.AllocHGlobal(256); for (int i = 0; i < 256; i++) Marshal.WriteByte(a, i, 0);
        Marshal.WriteInt16(a, 0, (short)(name.Length * 2)); Marshal.WriteInt16(a, 2, (short)(name.Length * 2 + 2)); Marshal.WriteIntPtr(a, 8, Marshal.StringToHGlobalUni(name)); Marshal.WriteInt16(a, 16, 2); Marshal.WriteInt32(a, 20, 0); Marshal.WriteInt32(a, 24, 1); Marshal.WriteIntPtr(a, 32, IntPtr.Add(a, 64)); Marshal.WriteInt64(a, 64, 1);
        IntPtr info = IntPtr.Add(a, 80); Marshal.WriteInt16(info, 0, 1); Marshal.WriteInt32(info, 4, 1); Marshal.WriteIntPtr(info, 8, a); IntPtr op = IntPtr.Add(a, 112); Marshal.WriteInt32(op, 4); IntPtr both = IntPtr.Add(a, 128); Marshal.WriteIntPtr(both, info); Marshal.WriteIntPtr(both, 8, op);
        Console.WriteLine(" mark " + pid + ": " + NtSetInformationToken(t, 39, both, 16).ToString("x"));
    }
    static void Lock(string name, string sddl) {
        using (var k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Claude Cage\Try\" + name)) k.SetValue("told", name);
        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Claude Cage\Try\" + name, Microsoft.Win32.RegistryKeyPermissionCheck.ReadWriteSubTree, System.Security.AccessControl.RegistryRights.ChangePermissions)) { IntPtr sd; if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out sd, IntPtr.Zero)) { Console.WriteLine(name + ": bad rule, " + Marshal.GetLastWin32Error()); return; } int rc = RegSetKeySecurity(k.Handle, 4, sd); if (rc != 0) Console.WriteLine(name + ": " + rc); }
    }
    static void Open(Microsoft.Win32.RegistryKey root, string path, System.Security.Principal.SecurityIdentifier who) {
        try { using (var k = root.OpenSubKey(path, Microsoft.Win32.RegistryKeyPermissionCheck.ReadWriteSubTree, System.Security.AccessControl.RegistryRights.ReadKey | System.Security.AccessControl.RegistryRights.ChangePermissions)) { if (k == null) { Console.WriteLine("none: " + path); return; }
            var a = k.GetAccessControl(System.Security.AccessControl.AccessControlSections.Access); a.AddAccessRule(new System.Security.AccessControl.RegistryAccessRule(who, System.Security.AccessControl.RegistryRights.ReadKey, System.Security.AccessControl.InheritanceFlags.ContainerInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow)); k.SetAccessControl(a); Console.WriteLine("opened " + path + ": " + string.Join(" ", k.GetSubKeyNames())); } } catch (Exception e) { Console.WriteLine(path + ": " + e.Message); }
    }
    static void Diagnose() {
        foreach (string f in new[] { "names.py", "certs.py" }) File.Copy(Path.Combine("windows\\test\\probe", f), Path.Combine(p["WORKSPACE"], f), true);
        var sid = Native.Sid(p); const string C = @"SOFTWARE\Microsoft\SystemCertificates"; Action<string> look = c => { One(c, "words", "python", "certs.py"); One(c, "words", "pwsh", "-NoProfile", "-Command", "(Invoke-WebRequest https://example.com).StatusCode"); };
        One("", "script", "\"C:\\Program Files\\Claude Cage\\inside.exe\" services & reg query HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters /v Hostname"); One("", "words", "python", "certs.py"); File.WriteAllText(Native.Extra, "lpacIdentityServices lpacCryptoServices"); look("both");
        foreach (string s in new[] { "trust", "TrustedPeople", "TrustedPublisher", "SmartCardRoot", "TrustedDevices", "ClientAuthIssuer", "FlightRoot", "TestSignRoot" }) Open(Microsoft.Win32.Registry.LocalMachine, C + "\\" + s, sid); look("machine's stores");
        foreach (string s in new[] { "Root", "CA", "trust", "Disallowed", "TrustedPeople", "TrustedPublisher", "SmartCardRoot" }) Open(Microsoft.Win32.Registry.CurrentUser, C + "\\" + s, sid); look("user's stores");
        foreach (string s in new[] { "" }) { Open(Microsoft.Win32.Registry.LocalMachine, C, sid); Open(Microsoft.Win32.Registry.CurrentUser, C, sid); Open(Microsoft.Win32.Registry.CurrentUser, @"Software\Policies\Microsoft\SystemCertificates", sid); } look("all stores");
        One("", "words", "powershell", "-NoProfile", "-Command", "(Invoke-WebRequest -UseBasicParsing https://example.com).StatusCode");
        One("", "script", "rmdir /s /q cs 2>NUL & mkdir cs && cd cs && dotnet new console --force >NUL && dotnet add package Humanizer.Core 2>&1 | findstr /i \"error info.*added PackageReference\"");
        File.WriteAllText(Native.Extra, "lpacIdentityServices"); look("identity only"); File.Delete(Native.Extra); look("none");
    }
    static int multicast, packets;
    static void Sniff() {
        var mine = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(x => x.Address).Where(x => x.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(x)).ToList();
        foreach (var m in mine) { var ear = new Socket(AddressFamily.InterNetwork, SocketType.Raw, ProtocolType.IP); try { ear.Bind(new IPEndPoint(m, 0)); ear.IOControl(IOControlCode.ReceiveAll, new byte[] { 1, 0, 0, 0 }, null); } catch (SocketException e) { Say("sniffing " + m + ": " + e.Message); continue; }
            new Thread(() => { var b = new byte[70000]; while (true) { int n; try { n = ear.Receive(b); } catch { continue; } packets++; if (n > 20 && b[16] == 239 && b[17] == 255 && b[9] == 17 && b[23] == 53) multicast++; } }) { IsBackground = true }.Start(); }
        using (var u = new UdpClient(new IPEndPoint(mine[0], 0))) u.Send(new byte[1], 1, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 53)); Thread.Sleep(500); Say("sniffing " + string.Join(" ", mine) + "; one of my own was heard: " + multicast); multicast = 0;
    }
    /// Where in the registry this PC's own numbers are, as an administrator sees it; then tries to read exactly those from inside.
    static void Where() {
        var ids = (List<string>)Call("Identifiers"); Console.WriteLine("numbers: " + string.Join(", ", ids.Select(x => x.Substring(0, x.LastIndexOf('='))))); var found = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase); int keys = 0; var t = Stopwatch.StartNew();
        var texts = ids.Where(x => x[0] != '*').Select(x => Tuple.Create(x.Substring(0, x.LastIndexOf('=')), x.Substring(x.LastIndexOf('=') + 1))).ToList(); texts.Add(Tuple.Create("name", Environment.MachineName)); var raw = ids.Where(x => x[0] == '*').Select(x => { string v = x.Substring(x.LastIndexOf('=') + 1); return Tuple.Create(x.Substring(1, x.LastIndexOf('=') - 1), Enumerable.Range(0, v.Length / 2).Select(i => Convert.ToByte(v.Substring(i * 2, 2), 16)).ToArray()); }).ToList();
        Action<string, string> text = (path, s) => { foreach (var x in texts) if (s.IndexOf(x.Item2, StringComparison.OrdinalIgnoreCase) >= 0) lock (found) found[path] = x.Item1; };
        Action<Microsoft.Win32.RegistryKey, string> walk = null; walk = (k, path) => { Interlocked.Increment(ref keys); text(path, path.Substring(path.LastIndexOf('\\') + 1));
            foreach (string n in k.GetValueNames()) { object v; try { v = k.GetValue(n, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames); } catch { continue; } var b = v as byte[]; if (b != null) { if (b.Length < 20000) { foreach (var r in raw) for (int i = 0; i + r.Item2.Length <= b.Length; i++) { int j = 0; while (j < r.Item2.Length && b[i + j] == r.Item2[j]) j++; if (j == r.Item2.Length) { lock (found) found[path] = r.Item1; break; } } text(path, Encoding.Unicode.GetString(b)); text(path, Encoding.ASCII.GetString(b)); } } else if (v != null) text(path, n + "=" + (v is string[] ? string.Join("|", (string[])v) : v.ToString())); }
            foreach (string n in k.GetSubKeyNames()) try { using (var below = k.OpenSubKey(n)) if (below != null) walk(below, path + "\\" + n); } catch { } };
        var tops = new List<string>(); foreach (string top in new[] { "SYSTEM", "HARDWARE", @"SOFTWARE\Microsoft", "SOFTWARE" }) using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(top)) tops.AddRange(k.GetSubKeyNames().Where(n => !(top == "SOFTWARE" && n == "Microsoft") && !n.StartsWith("ControlSet0")).Select(n => top + "\\" + n));
        Parallel.ForEach(tops, new ParallelOptions { MaxDegreeOfParallelism = 4 }, top => { try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(top)) walk(k, top); } catch { } });
        Say("looked at " + keys + " keys in " + t.ElapsedMilliseconds / 1000 + " s, " + found.Count + " have one"); File.WriteAllLines(p["WORKSPACE"] + @"\.windows\ids", ids.Concat(new[] { "name=" + Environment.MachineName }).Concat(found.Keys.Select(k => "@" + k)));
        foreach (var g in found.GroupBy(x => string.Join("\\", x.Key.Split('\\').Take(6)) + " : " + x.Value).Take(70)) Console.WriteLine("  has " + g.Key + " x" + g.Count());
        using (var o = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable)) using (var x = Session.Start("\"" + Assembly.GetExecutingAssembly().Location + "\" look", o.ClientSafePipeHandle, o.ClientSafePipeHandle, o.ClientSafePipeHandle)) { o.DisposeLocalCopyOfClientHandle(); Say("looked from inside:\n" + new StreamReader(o).ReadToEnd()); }
    }
    static int LookIn() { p = new Profile("default"); Session.Names("W:", p["WORKSPACE"]); var r = Native.TryInside(p, 100, File.ReadAllText(p["WORKSPACE"] + @"\.windows\ids"), new[] { "search" }); Console.WriteLine(string.Join("\n", (r.Text + r.Errors).Split('\n').Distinct().Take(60))); return 0; }
    static int Why() {
        p = new Profile(Environment.GetEnvironmentVariable("CAGE_PROFILE") ?? "default"); Session.Names("W:", p["WORKSPACE"]); var sid = Native.Sid(p); string place = @"\Sessions\" + Process.GetCurrentProcess().SessionId + @"\AppContainerNamedObjects\" + sid.Value; var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        Console.WriteLine(me.User + " " + string.Join(" ", me.Groups.Select(g => g.Value).Where(g => g.StartsWith("S-1-5-5")))); foreach (string s in new[] { "", @"\RPC Control" }) { Microsoft.Win32.SafeHandles.SafeFileHandle h; int rc = Doors.Directory_(place + s, 0x20000, out h); Console.WriteLine(s + " " + rc.ToString("x")); if (rc == 0) { int n; GetKernelObjectSecurity(h, 7, null, 0, out n); var b = new byte[n]; if (n > 0 && GetKernelObjectSecurity(h, 7, b, n, out n)) Console.WriteLine(new System.Security.AccessControl.RawSecurityDescriptor(b, 0).GetSddlForm(System.Security.AccessControl.AccessControlSections.All)); } }
        Console.WriteLine("folders: " + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + " | " + Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + " | " + Environment.GetEnvironmentVariable("USERPROFILE") + " | workspace " + p["WORKSPACE"] + " | " + p["GATEWAY_PORT"]);
        foreach (string s in new[] { "", @"\RPC Control" }) foreach (int access in new[] { 0xF000F, 0x20003, 0xF, 1, 2, 4, 8 }) { Microsoft.Win32.SafeHandles.SafeFileHandle h; int rc = Doors.Directory_(place + s, (uint)access, out h); if (rc != 0) Console.WriteLine("open " + s + " " + access.ToString("x") + ": " + rc.ToString("x")); }
        foreach (string s in new[] { @"\Local", @"\Global", @"\Session" }) foreach (int access in new[] { 0xF0001, 0x20000, 1 }) { Microsoft.Win32.SafeHandles.SafeFileHandle h; int rc; using (var o = new NtName(place + s)) rc = NtOpenSymbolicLinkObject(out h, access, o.At); Console.WriteLine("link " + s + " " + access.ToString("x") + ": " + rc.ToString("x")); }
        foreach (int way in new[] { 0 }) try { Sandbox.Without = way; var r = Native.Try(p, "echo in"); Console.WriteLine("without " + way + ": " + r.Code + " " + r.Text + r.Errors); } catch (Exception e) { Console.WriteLine("without " + way + ": " + e.Message); }
        return 0;
    }
    [System.Runtime.InteropServices.DllImport("ntdll.dll")] static extern int NtOpenSymbolicLinkObject(out Microsoft.Win32.SafeHandles.SafeFileHandle h, int access, IntPtr attributes);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)] static extern bool GetKernelObjectSecurity(System.Runtime.InteropServices.SafeHandle h, int what, byte[] sd, int n, out int need);
    static string Ask(string mode, string[] words) {
        var t = Stopwatch.StartNew(); var got = new StringBuilder(); string end = "?";
        try {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var c = new TcpClient(); c.Connect((IPEndPoint)l.LocalEndpoint); host.Handle(l.AcceptTcpClient()); l.Stop(); var s = c.GetStream(); s.ReadTimeout = 45000;
            var b = Encoding.UTF8.GetBytes(string.Join("\0", new[] { "key", "W:\\", mode, "90", "20" }.Concat(words))); s.Write(new byte[] { (byte)'R', 0, 0, (byte)(b.Length >> 8), (byte)b.Length }, 0, 5); s.Write(b, 0, b.Length); s.Write(new byte[] { (byte)'E', 0, 0, 0, 0 }, 0, 5);
            var r = new BinaryReader(s); while (true) { char k = (char)r.ReadByte(); int n = r.ReadByte() << 24 | r.ReadByte() << 16 | r.ReadByte() << 8 | r.ReadByte(); var d = r.ReadBytes(n); if (k == 'C') { end = (d[0] << 24 | d[1] << 16 | d[2] << 8 | d[3]).ToString(); break; } if (k != 'S' && k != 'G') got.Append((k == 'O' ? "" : k + ":") + Encoding.UTF8.GetString(d)); }
        } catch (Exception e) { end = e.GetType().Name + " " + e.Message; }
        string said = string.Join("\n", got.ToString().Replace("\x1b", "^").Split('\n').Select(x => "    " + x.TrimEnd()).Where(x => x.Trim() != "").Take(75)); return "  > " + mode + " " + string.Join(" ", words).Substring(0, Math.Min(150, string.Join(" ", words).Length)) + "\n" + said + "\n    => " + end + "  (" + t.ElapsedMilliseconds + " ms)";
    }
}
