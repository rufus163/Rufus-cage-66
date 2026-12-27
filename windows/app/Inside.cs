// inside.exe: Claude Cage's own program within the sandbox around native commands (see Native.cs). It has no more rights than
// the commands it starts, so nothing it is asked to do can lead out.
//   inside net PORT      the way to your proxy, as a proxy on 127.0.0.1:PORT; and back in, to servers started by commands
//   inside run REQUEST   one command from the desktop
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class Inside {
    [DllImport("kernel32.dll")] static extern bool SetConsoleOutputCP(uint page);
    [DllImport("kernel32.dll")] static extern bool SetConsoleCP(uint page);

    static int Main(string[] a) {
        if (AppDomain.CurrentDomain.FriendlyName.Equals("where.exe", StringComparison.OrdinalIgnoreCase)) return Where(a);
        if (a.Length == 3 && a[0] == "net") return Net(a.Skip(1).Select(int.Parse).ToArray());
        if (a.Length == 2 && a[0] == "run") return Command(Encoding.UTF8.GetString(Convert.FromBase64String(a[1])).Split('\0'));
        if (a.Length == 3 && a[0] == "link") return Link(a[1], a[2]); if (a.Length == 2 && a[0] == "resolve") return Resolve(a[1]);
        // the rest is for trying to escape, see NativeCommands.cs
        if (a.Length == 1 && a[0] == "search") return Search(Console.In.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        if (a.Length == 1 && a[0] == "clipboard") { if (!OpenClipboard(IntPtr.Zero)) return 1; bool some = EnumClipboardFormats(0) != 0; CloseClipboard(); return some ? 0 : 1; }
        if (a.Length == 3 && a[0] == "reach") { foreach (string to in a[2].Split(',')) Reach(to, int.Parse(a[1])); Console.WriteLine("tried"); return 0; }
        if (a.Length == 1 && a[0] == "services") { foreach (string s in new[] { "DNSResolver", "dhcpcsvc", "dhcpcsvc6", "nlaapi" }) { int rc = Answers(s); if (rc != Refused && rc != Missing) Console.WriteLine("REACHED " + s + ": " + rc.ToString("x")); } Console.WriteLine("tried"); return 0; }
        if (a.Length == 1 && a[0] == "cores") { Console.WriteLine(Environment.ProcessorCount); return 0; }
        return 2;
    }
    /// Tries to reach an address in two ways. Windows itself has to refuse, at once: an address that only does not answer is not blocked.
    static void Reach(string to, int port) {
        var a = IPAddress.Parse(to); bool here = IPAddress.IsLoopback(a);
        foreach (int p in new[] { port, 80, 53 }) {
            var r = Connect(a, p); if (r != SocketError.AccessDenied && r != SocketError.NetworkUnreachable && r != SocketError.HostUnreachable && r != SocketError.AddressNotAvailable && !(here && r != SocketError.Success)) Console.WriteLine("REACHED " + to + " port " + p + ": " + r);
        }
        if (here) return;
        // what is meant for everyone at once (multicast) can always be sent; what matters is that it leaves by nothing but 127.0.0.1
        using (var s = new Socket(a.AddressFamily, SocketType.Dgram, ProtocolType.Udp)) try { s.Connect(a, 53); s.Send(new byte[1]); if (!IPAddress.IsLoopback(((IPEndPoint)s.LocalEndPoint).Address)) Console.WriteLine("REACHED " + to + " by UDP"); } catch (SocketException e) { if (e.SocketErrorCode != SocketError.AccessDenied && e.SocketErrorCode != SocketError.NetworkUnreachable && e.SocketErrorCode != SocketError.HostUnreachable && e.SocketErrorCode != SocketError.AddressNotAvailable) Console.WriteLine("REACHED " + to + " by UDP: " + e.SocketErrorCode); }
    }
    static SocketError Connect(IPAddress to, int port) {
        using (var s = new Socket(to.AddressFamily, SocketType.Stream, ProtocolType.Tcp)) try { var t = s.BeginConnect(to, port, null, null); if (!t.AsyncWaitHandle.WaitOne(1500)) return SocketError.TimedOut; s.EndConnect(t); return SocketError.Success; } catch (SocketException e) { return e.SocketErrorCode; }
    }
    /// This is the network of the sandbox's own (see Network.cs), and Windows' DNS service does not answer here (see Ports.cs): it would
    /// put questions to the real one.
    static bool Walled() { return GetCurrentThreadCompartmentId() > 1 && Answers("DNSResolver") == Refused; }
    const int Refused = unchecked((int)0xC0000022), Missing = unchecked((int)0xC0000034);
    static int Answers(string port) {
        string name = @"\RPC Control\" + port; IntPtr text = Marshal.StringToHGlobalUni(name), about = Marshal.AllocHGlobal(16), h; Marshal.WriteInt64(about, 0); Marshal.WriteInt16(about, (short)(name.Length * 2)); Marshal.WriteInt16(about, 2, (short)(name.Length * 2 + 2)); Marshal.WriteIntPtr(about, 8, text);
        var message = new byte[1024]; message[2] = 40; int length = 1024; long wait = -20000000; int rc = NtAlpcConnectPort(out h, about, IntPtr.Zero, IntPtr.Zero, 0x20000, IntPtr.Zero, message, ref length, IntPtr.Zero, IntPtr.Zero, ref wait);
        if (rc == 0) NtClose(h); Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(about); return rc;
    }
    [DllImport("iphlpapi.dll")] static extern int GetCurrentThreadCompartmentId();
    [DllImport("ntdll.dll")] static extern int NtAlpcConnectPort(out IntPtr h, IntPtr name, IntPtr attributes, IntPtr port, int flags, IntPtr who, byte[] message, ref int length, IntPtr a, IntPtr b, ref long wait);
    [DllImport("ntdll.dll")] static extern int NtClose(IntPtr h);

    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] static extern int EnumClipboardFormats(int after);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(uint provider, uint table, byte[] b, int size);

    // ---------- looks for this PC's own numbers in everything that can be read here ----------
    static readonly List<KeyValuePair<string, string>> texts = new List<KeyValuePair<string, string>>(); static readonly List<KeyValuePair<string, byte[]>> numbers = new List<KeyValuePair<string, byte[]>>();
    static int keys;
    static int Search(string[] list) {
        foreach (string l in list.Where(x => x[0] != '@')) {
            int at = l.LastIndexOf('='); string what = l.Substring(0, at), v = l.Substring(at + 1);
            if (what[0] == '*') numbers.Add(new KeyValuePair<string, byte[]>(what.Substring(1), Enumerable.Range(0, v.Length / 2).Select(i => Convert.ToByte(v.Substring(i * 2, 2), 16)).ToArray())); else texts.Add(new KeyValuePair<string, string>(what, v));
        }
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser, Registry.Users, Registry.ClassesRoot, Registry.CurrentConfig }) try { Walk(root, root.Name); } catch (Exception) { }
        foreach (string top in new[] { @"SOFTWARE", @"SOFTWARE\Microsoft", @"SOFTWARE\Microsoft\Cryptography", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", @"SOFTWARE\Microsoft\SQMClient", @"SYSTEM", @"SYSTEM\HardwareConfig", @"SYSTEM\MountedDevices", @"SYSTEM\CurrentControlSet\Services\mssmbios\Data", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", @"SYSTEM\CurrentControlSet\Enum", @"SYSTEM\CurrentControlSet\Control\Class", @"HARDWARE\DESCRIPTION\System" }.Concat(list.Where(x => x[0] == '@').Select(x => x.Substring(1))))        // tried one by one, as the way down from the top may be closed
            try { using (var k = Registry.LocalMachine.OpenSubKey(top)) if (k != null) Walk(k, top); } catch (Exception) { }
        foreach (uint table in new uint[] { 0x52534D42, 0x41435049, 0x4649524D }) { var b = new byte[1 << 17]; int n = GetSystemFirmwareTable(table, 0, b, b.Length); if (n > 0 && n <= b.Length) Look("the firmware's tables", b.Take(n).ToArray()); }
        try { foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()) Look("the list of network cards", n.GetPhysicalAddress().GetAddressBytes()); } catch (System.Net.NetworkInformation.NetworkInformationException) { }
        foreach (string tool in new[] { "ipconfig /all", "getmac /v", "arp -a", "route print", "systeminfo", "wmic csproduct get uuid", "vol c:", "driverquery /si", "powershell -NoProfile -Command \"Get-CimInstance Win32_ComputerSystemProduct; Get-WmiObject Win32_BIOS; Get-PhysicalDisk | fl *; Get-NetAdapter | fl *\"" })
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/d /s /c \"" + tool + " 2>&1\"") { UseShellExecute = false, RedirectStandardOutput = true })) { var t = p.StandardOutput.ReadToEndAsync(); if (!p.WaitForExit(20000)) p.Kill(); else if (t.Wait(1000)) Look(tool.Split(' ')[0], t.Result); }
        Console.WriteLine("searched " + keys + " registry keys and what Windows' own tools tell"); return 0;
    }
    static void Found(string what, string where) { Console.WriteLine("FOUND " + what + ", in " + where); }
    static void Look(string where, string s) { foreach (var t in texts) if (s.IndexOf(t.Value, StringComparison.OrdinalIgnoreCase) >= 0) Found(t.Key, where); }
    static void Look(string where, byte[] b) {
        foreach (var n in numbers) for (int i = 0; i + n.Value.Length <= b.Length; i++) { int j = 0; while (j < n.Value.Length && b[i + j] == n.Value[j]) j++; if (j == n.Value.Length) { Found(n.Key, where); break; } }
        Look(where, Encoding.Unicode.GetString(b)); Look(where, Encoding.ASCII.GetString(b));
    }
    static void Walk(RegistryKey k, string path) {
        keys++; Look(path, path);
        foreach (string n in k.GetValueNames()) { object v; try { v = k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames); } catch (IOException) { continue; } var b = v as byte[]; if (b != null) Look(path, b); else if (v != null) Look(path, v is string[] ? string.Join("|", (string[])v) : v.ToString()); }
        foreach (string n in k.GetSubKeyNames()) try { using (var below = k.OpenSubKey(n)) if (below != null) Walk(below, path + "\\" + n); } catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (IOException) { }
    }

    static int Net(int[] ports) {       // the way out, and the one that Link below asks
        var relay = new Relay(Console.OpenStandardOutput(), Console.OpenStandardInput(), true) { Where = p => new IPEndPoint(IPAddress.Loopback, p) };
        var running = relay.Run();
        if (!Walled()) { relay.SayLog("these commands could see your network, so they do not run. Put that right with: claudecage native on").Wait(); return 1; }
        if (relay.Serve(ports).Count > 0) { relay.SayLog("port " + string.Join(" or ", ports) + " is used by another program; choose another with: claudecage config GATEWAY_PORT").Wait(); return 1; }
        relay.SayReady().Wait(); while (!running.Wait(20000)) if (!Walled()) { relay.SayLog("a service of Windows started again and answers the sandbox; closing that").Wait(); return 1; } return 0;
    }

    /// A link to a folder. Windows refuses to let a sandbox make one, so goldcage.exe does, see Link in Native.cs. Here for programs that cannot wait for an answer, see node-shim.cjs.
    static int Link(string at, string to) {
        try { string said = AskHost('L', at + "\0" + to); if (said == "ok") return 0; Console.Error.WriteLine(said); } catch (Exception e) { Console.Error.WriteLine(e.Message); }
        return 1;
    }
    /// Prints where a name in the shared folder really leads, past links, or nothing. The host answers; the sandbox may not read a link itself.
    static int Resolve(string path) {
        try { string said = AskHost('K', path); if (said != "") { Console.Out.Write(said); return 0; } } catch (Exception) { }
        return 1;
    }
    static string AskHost(char kind, string payload) {
        using (var c = new TcpClient("127.0.0.1", int.Parse(Environment.GetEnvironmentVariable("CLAUDE_CAGE_LINKS") ?? "0"))) {
            var s = c.GetStream(); var b = Encoding.UTF8.GetBytes(payload); s.Write(new[] { (byte)kind, (byte)(b.Length >> 24), (byte)(b.Length >> 16), (byte)(b.Length >> 8), (byte)b.Length }, 0, 5); s.Write(b, 0, b.Length);
            return new StreamReader(s, Encoding.UTF8).ReadToEnd();
        }
    }

    static int Fail(string what) { Console.Error.WriteLine("hostrun: " + what); return 125; }

    static int Command(string[] ask) {      // folder, "script" or "words", then those
        SetConsoleOutputCP(65001); SetConsoleCP(65001);         // text is UTF-8 on the other side
        if (!Walled()) return Fail("the sandbox is not closed at the moment, so nothing runs in it. If this stays so, on Windows: claudecage native on");
        Console.CancelKeyPress += (s, e) => e.Cancel = true;    // Ctrl-C is for the command
        Folders();
        try { Directory.SetCurrentDirectory(ask[0]); } catch (Exception e) { return Fail(ask[0] + ": " + e.Message); }
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe = cmd, line, temporary = null; var words = ask.Skip(2).ToArray();
        if (ask[1] == "script") {
            line = words[0];
            if (line.Contains("\n") || line.Length > 7000) {    // more than cmd takes on its command line
                temporary = Path.Combine(Path.GetTempPath(), "hostrun-" + Guid.NewGuid().ToString("N") + ".cmd");
                File.WriteAllText(temporary, "@echo off\r\n" + Regex.Replace(line, "\r?\n", "\r\n") + "\r\n", new UTF8Encoding(false)); line = "\"" + temporary + "\"";
            }
            line = "/d /s /c \"" + line + "\"";
        } else {
            string found = Find(words[0]);
            if (found != null && Regex.IsMatch(found, @"\.(exe|com)$", RegexOptions.IgnoreCase)) { exe = found; line = Quote(words.Skip(1)); }
            else {      // .cmd and .bat files, and words such as dir. A batch file takes its words apart once more
                bool twice = found != null;
                line = "/d /s /c \"" + string.Join(" ", new[] { Escape(found ?? words[0]) }.Concat(words.Skip(1).Select(w => { string q = Escape("\"" + Slashes(w) + "\""); return twice ? Escape(q) : q; }))) + "\"";
            }
        }
        try { using (var p = Process.Start(new ProcessStartInfo(exe, line) { UseShellExecute = false })) { p.WaitForExit(); return p.ExitCode; } }
        catch (System.ComponentModel.Win32Exception e) { return Fail(exe + ": " + e.Message); }
        finally { if (temporary != null) try { File.Delete(temporary); } catch (IOException) { } }
    }
    /// Windows tells the first program in a sandbox other folders for temporary files and settings than it was given, and nobody has made those.
    static void Folders() {
        string home = Environment.GetEnvironmentVariable("USERPROFILE"); if (string.IsNullOrEmpty(home)) return; string temp = Path.GetFullPath(Path.Combine(home, @"..\tmp"));
        foreach (string n in new[] { "TEMP", "TMP" }) Environment.SetEnvironmentVariable(n, temp); Environment.SetEnvironmentVariable("LOCALAPPDATA", Path.Combine(home, @"AppData\Local"));
        try { Directory.CreateDirectory(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    static string Find(string name) {
        var ends = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';').Where(e => Regex.IsMatch(e, @"^\.(com|exe|bat|cmd)$", RegexOptions.IgnoreCase)).ToList();
        var names = ends.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase) ? new[] { name } : ends.Select(e => name + e.ToLowerInvariant()).ToArray();
        var folders = name.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 ? new[] { "" } : new[] { "" }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(d => d != "")).ToArray();
        foreach (string d in folders) foreach (string n in names) try { string f = Path.GetFullPath(Path.Combine(d, n)); if (File.Exists(f)) return f; } catch (ArgumentException) { } catch (NotSupportedException) { }
        return null;
    }
    /// Windows' own `where` wants to list C:\ first, and finds nothing if it may not.
    static int Where(string[] a) {
        bool quiet = a.Length > 0 && a[0].Equals("/q", StringComparison.OrdinalIgnoreCase), any = false; var names = a.Skip(quiet ? 1 : 0).ToArray();
        if (names.Length == 0 || names.Any(n => n.StartsWith("/") || n.Contains(":")))
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "where.exe"), Quote(a)) { UseShellExecute = false })) { p.WaitForExit(); return p.ExitCode; }
        var folders = new[] { "." }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(d => d.Trim() != "")).ToArray(); var ends = new[] { "" }.Concat((Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").ToLowerInvariant().Split(';')).ToArray();
        foreach (string name in names) {
            var found = new List<string>();
            foreach (string d in folders) foreach (string e in ends) try {
                string here = Path.GetFullPath(d.Trim()), n = name + e;
                found.AddRange(n.IndexOfAny(new[] { '*', '?' }) >= 0 ? Directory.GetFiles(here, n) : File.Exists(Path.Combine(here, n)) ? new[] { Path.Combine(here, n) } : new string[0]);
            } catch (ArgumentException) { } catch (NotSupportedException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            any |= found.Count > 0; if (quiet) continue;
            foreach (string f in found.Distinct(StringComparer.OrdinalIgnoreCase)) Console.WriteLine(f); if (found.Count == 0) Console.Error.WriteLine("INFO: Could not find files for the given pattern(s).");
        }
        return any ? 0 : 1;
    }
    static string Slashes(string a) { return Regex.Replace(Regex.Replace(a, @"(\\*)""", "$1$1\\\""), @"(\\+)$", "$1$1"); }
    static string Quote(IEnumerable<string> args) { return string.Join(" ", args.Select(a => a.Length > 0 && a.IndexOfAny(" \t\n\v\"".ToCharArray()) < 0 ? a : "\"" + Slashes(a) + "\"")); }
    static string Escape(string s) { return Regex.Replace(s, "[()\\[\\]%!^\"`<>&|;, *?]", "^$0"); }
}
