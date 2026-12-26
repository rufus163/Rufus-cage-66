// The native commands without the engine: opens the doors, starts the host as the keeper does, tries to escape, then runs commands as hostrun does.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.IO.Pipes; using System.Linq; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Text; using System.Threading; using System.Threading.Tasks;
static class Harness {
    static object Call(string name, params object[] a) { return typeof(Goldcage).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, a); }
    static NativeHost host; static Profile p; static readonly Stopwatch clock = Stopwatch.StartNew();
    static void Say(string s) { lock (clock) { Console.WriteLine("[" + (clock.ElapsedMilliseconds / 1000.0).ToString("0.0") + "] " + s); Console.Out.Flush(); } }
    static int Main(string[] a) {
        if (a.Length > 0 && a[0] == "why") return Why(); if (a.Length > 0 && a[0] == "sid") { Console.WriteLine(new Sandbox("ClaudeCage." + Environment.GetEnvironmentVariable("CAGE_PROFILE")).Sid.Value); return 0; } if (a.Length > 0) return (int)Call("Main", new object[] { a });
        Console.OutputEncoding = new UTF8Encoding(false); string name = Environment.GetEnvironmentVariable("CAGE_PROFILE") ?? "default"; bool doors = name == "default"; p = new Profile(name); p["WORKSPACE"] = @"C:\Users\Public\cage-" + name; { var me = System.Security.Principal.WindowsIdentity.GetCurrent(); Console.WriteLine("as " + me.Name + ", administrator: " + new System.Security.Principal.WindowsPrincipal(me).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)); } Directory.CreateDirectory(p["WORKSPACE"]); p["GATEWAY_PORT"] = "3900"; p["NATIVE_PORT"] = "22022"; p["NATIVE_KEY"] = "key"; p["NATIVE"] = "on";
        File.WriteAllText(p["WORKSPACE"] + @"\a.js", "const c=require('child_process'),h=require('http');console.log(__filename,c.execSync('echo child').toString().trim(),require('os').cpus().length);const s=h.createServer((q,r)=>r.end('served')).listen(+process.argv[2]||0,'localhost',async()=>{if(!process.argv[2]){console.log(await(await fetch('http://localhost:'+s.address().port)).text());process.exit()}})");
        typeof(Goldcage).GetField("p", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).SetValue(null, p);
        Native.Prepare(p); if (!doors) Say("doors opened by an administrator"); else Say("doors: " + Doors.Do(new[] { "open", Native.Sid(p).Value }) + "\n" + string.Join("\n", File.ReadAllLines(Doors.Log).Where(l => l.Contains(":") && !l.StartsWith("C:"))));
        var up = new AnonymousPipeServerStream(PipeDirection.Out); var upr = new AnonymousPipeClientStream(PipeDirection.In, up.ClientSafePipeHandle); var down = new AnonymousPipeServerStream(PipeDirection.Out); var downr = new AnonymousPipeClientStream(PipeDirection.In, down.ClientSafePipeHandle);
        var engine = new Relay(up, downr) { Log = Say }; var gateway = new Relay(down, upr, true) { Log = Say, Where = port => port == 3900 ? new IPEndPoint(IPAddress.Loopback, 1080) : null }; engine.Run(); gateway.Run();
        host = new NativeHost(p, engine, Say); for (int i = 0; i < 300 && !host.Ready; i++) Thread.Sleep(100); Say("ready: " + host.Ready);
        using (var o = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable)) using (var x = Session.Start("\"" + Assembly.GetExecutingAssembly().Location + "\" why", o.ClientSafePipeHandle, o.ClientSafePipeHandle, o.ClientSafePipeHandle)) { o.DisposeLocalCopyOfClientHandle(); Say("why:\n" + new StreamReader(o).ReadToEnd()); }
        Say("test: " + Call("NativeTest"));
        if (doors) Diagnose();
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
    static void Diagnose() {
        foreach (string f in new[] { "names.py", "ntlm.ps1" }) File.Copy(Path.Combine("windows\\test\\probe", f), Path.Combine(p["WORKSPACE"], f), true);
        var had = Native.Capabilities; var sid = Native.Sid(p); Doors.Privilege("SeRestorePrivilege"); Doors.Privilege("SeBackupPrivilege");
        var keys = new[] { @"SOFTWARE\Policies\Microsoft\SystemCertificates", @"SOFTWARE\Microsoft\EnterpriseCertificates", @"SYSTEM\CurrentControlSet\Services\crypt32" };
        foreach (string k in keys) { Doors.Key(k, true, sid, true); One("key " + k, "words", "python", "-c", "import ssl;print(len(ssl.enum_certificates('CA')),len(ssl.enum_certificates('ROOT')))"); Doors.Key(k, true, sid, false); }
        foreach (string k in keys) Doors.Key(k, true, sid, true);
        foreach (string c in new[] { "", "lpacCryptoServices", "lpacIdentityServices", "lpacIdentityServices lpacCryptoServices" }) {
            Native.Capabilities = had.Concat(c.Split(' ').Where(x => x != "")).ToArray(); Tls("keys + " + c); One(c, "words", "python", "names.py"); One(c, "script", "whoami & whoami /user & whoami /groups | findstr /i \"mandatory S-1-5-21\" & net user & klist & hostname"); One(c, "words", "pwsh", "-NoProfile", "-File", "ntlm.ps1");
        }
        Native.Capabilities = had; One("", "words", "powershell", "-NoProfile", "-Command", "(Invoke-WebRequest -UseBasicParsing https://example.com).StatusCode; [Environment]::UserName"); One("", "script", "pip --version & pip download --no-deps -d w six 2>&1 | findstr /v Traceback");
    }
    static int Why() {
        p = new Profile(Environment.GetEnvironmentVariable("CAGE_PROFILE") ?? "default"); Session.Names("W:", p["WORKSPACE"]); var sid = Native.Sid(p); string place = @"\Sessions\" + Process.GetCurrentProcess().SessionId + @"\AppContainerNamedObjects\" + sid.Value; var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        Console.WriteLine(me.User + " " + string.Join(" ", me.Groups.Select(g => g.Value).Where(g => g.StartsWith("S-1-5-5")))); foreach (string s in new[] { "", @"\RPC Control" }) { Microsoft.Win32.SafeHandles.SafeFileHandle h; int rc = Doors.Directory_(place + s, 0x20000, out h); Console.WriteLine(s + " " + rc.ToString("x")); if (rc == 0) { int n; GetKernelObjectSecurity(h, 7, null, 0, out n); var b = new byte[n]; if (n > 0 && GetKernelObjectSecurity(h, 7, b, n, out n)) Console.WriteLine(new System.Security.AccessControl.RawSecurityDescriptor(b, 0).GetSddlForm(System.Security.AccessControl.AccessControlSections.All)); } }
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
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var c = new TcpClient(); c.Connect((IPEndPoint)l.LocalEndpoint); host.Handle(l.AcceptTcpClient()); l.Stop(); var s = c.GetStream();
            var b = Encoding.UTF8.GetBytes(string.Join("\0", new[] { "key", "W:\\", mode, "90", "20" }.Concat(words))); s.Write(new byte[] { (byte)'R', 0, 0, (byte)(b.Length >> 8), (byte)b.Length }, 0, 5); s.Write(b, 0, b.Length); s.Write(new byte[] { (byte)'E', 0, 0, 0, 0 }, 0, 5);
            var r = new BinaryReader(s); while (true) { char k = (char)r.ReadByte(); int n = r.ReadByte() << 24 | r.ReadByte() << 16 | r.ReadByte() << 8 | r.ReadByte(); var d = r.ReadBytes(n); if (k == 'C') { end = (d[0] << 24 | d[1] << 16 | d[2] << 8 | d[3]).ToString(); break; } if (k != 'S' && k != 'G') got.Append((k == 'O' ? "" : k + ":") + Encoding.UTF8.GetString(d)); }
        } catch (Exception e) { end = e.GetType().Name + " " + e.Message; }
        string said = string.Join("\n", got.ToString().Replace("\x1b", "^").Split('\n').Select(x => "    " + x.TrimEnd()).Where(x => x.Trim() != "").Take(75)); return "  > " + mode + " " + string.Join(" ", words).Substring(0, Math.Min(150, string.Join(" ", words).Length)) + "\n" + said + "\n    => " + end + "  (" + t.ElapsedMilliseconds + " ms)";
    }
}
