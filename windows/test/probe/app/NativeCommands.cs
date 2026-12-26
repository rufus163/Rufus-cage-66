// goldcage native ...: turning native commands on and off, and trying to break out of their sandbox first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

static partial class Goldcage {
    static int NativeCommands(string[] a) {
        NeedSetup();
        switch (string.Join(" ", a)) {
            case "on": NativeOn(); return 0;
            case "off": NativeOff(); Ui.Say("Off."); return 0;
            case "gpu on": case "gpu off": case "trust on": case "trust off":
                string k = "NATIVE_" + a[0].ToUpperInvariant(); p[k] = a[1];
                if (!p.Native) { Ui.Say(a[0] + " " + a[1] + ". It applies once native commands are on."); return 0; }
                Engine.Up(p);
                if (NativeTest()) { Ui.Say(a[0] + " " + a[1] + "."); return 0; }
                p[k] = "off"; Engine.Up(p); throw new Problem("The sandbox did not hold with that on, so it is off again.");
            case "test": if (!p.Native) throw new Problem("Native commands are off."); Engine.Up(p); return NativeTest() ? 0 : 1;
            case "": case "status":
                Ui.Say("native commands: " + p["NATIVE"] + ", GPU: " + p["NATIVE_GPU"] + ", Windows' certificate checker: " + p["NATIVE_TRUST"]);
                if (!p.Native) return 0;
                Engine.Up(p); if (NativeWait()) { Ui.Say("Windows side: running"); return 0; }
                throw new Problem("Windows side: not running. The reason is in " + Path.Combine(Place.Home, "engine.log"));
            default: throw new Problem("Usage: goldcage native on | off | status | test | gpu on|off | trust on|off");
        }
    }
    static bool NativeWait() { for (int i = 0; i < 60; i++) { if (Engine.NativeReady(p)) return true; Thread.Sleep(250); } return false; }

    static void NativeOn() {
        Ui.Say("This lets Claude run commands on Windows itself, inside a sandbox of Windows'. Those commands:");
        Ui.Say("  can use    the files in " + p["WORKSPACE"] + ", and the internet through your proxy only");
        Ui.Say("  can see    the Windows version, its programs, processor and time zone, and two numbers that stay");
        Ui.Say("             the same until Windows is installed anew: the drive's volume number and your account's (SID)");
        Ui.Say("  cannot     reach your home network or servers of this PC, control programs, or read your other files, serial numbers,");
        Ui.Say("             network addresses, saved passwords or clipboard");
        Ui.Say("Windows asks for your permission once, to open what ordinary tools need for this sandbox alone. Claude's desktop will restart.");
        if (!Ui.Ask("Turn it on?")) { Ui.Say("Left off."); return; }
        try {
            p["NATIVE_KEY"] = Files.Random(24); p["NATIVE"] = "on";
            Native.Prepare(p); Ui.Step("Opening what the sandbox needs. The first time this can take a few minutes..."); OpenDoors(true);
            QuitApps(); Start();
            if (!NativeWait()) throw new Problem("Its way to your proxy did not start. The reason is in " + Path.Combine(Place.Home, "engine.log"));
            Ui.Step("Trying to escape from the native sandbox...");
            if (!NativeTest()) throw new Problem("Something got through, or the sandbox does not work on this version of Windows.");
            NativeLink();
            var r = Engine.Docker("exec", "-u", "abc", "-w", "/workspace", Box, "hostrun", "-n", "echo works");
            if (r.Line != "works") throw new Problem("The desktop could not reach the Windows side: " + (r.Text + r.Errors).Trim());
        } catch (Exception e) { NativeOff(); throw new Problem(e.Message + "\nNative commands are off again; everything else works as before."); }
        Ui.Say("On. In the cage, 'hostrun COMMAND' runs on Windows, and Claude Code has been told about it.");
    }
    static void NativeOff() {
        bool was = p.Native; p["NATIVE"] = "off";
        if (Running) { Engine.Docker("exec", Box, "sh", "-c", "rm -f /config/.config/hostrun/settings; hostrun --refresh-docs"); if (was) Start(); }
        if (p["NATIVE_KEY"] == "") return;
        try { OpenDoors(false); } catch (Problem) { Ui.Warn("Windows' permissions for the sandbox stay as they were. Nothing uses them now."); }
        Native.Forget(p); p["NATIVE_KEY"] = "";
    }
    /// Hands the key and address to the desktop.
    static void NativeLink() {
        byte[] b = Encoding.UTF8.GetBytes("PORT=" + p["NATIVE_PORT"] + "\nKEY=" + p["NATIVE_KEY"] + "\nDIR=" + Native.Drive + "\n");
        var r = Engine.Get(s => s.Write(b, 0, b.Length), null, "docker", "exec", "-i", "-u", "abc", Box, "sh", "-c", "umask 077; mkdir -p /config/.config/hostrun; cat > /config/.config/hostrun/settings");
        if (r.Ok) r = Engine.Docker("exec", Box, "hostrun", "--refresh-docs");
        if (!r.Ok) throw new Problem("Could not hand the key to the desktop: " + r.Errors.Trim());
    }

    // ---------- the part that needs an administrator, see Doors.cs ----------
    static void OpenDoors(bool open) {
        var i = new ProcessStartInfo(Place.Command, Run.Quote(new[] { "doors", open ? "open" : "close", Native.Sid(p).Value })) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        try { using (var x = Process.Start(i)) { x.WaitForExit(); if (x.ExitCode != 0) throw new Problem("Windows did not accept the permissions" + (File.Exists(Doors.Log) ? ":\n" + string.Join("\n", File.ReadAllLines(Doors.Log).Where(l => !l.EndsWith(": done")).Reverse().Take(12).Reverse()) : ".")); } }
        catch (System.ComponentModel.Win32Exception) { throw new Problem("Windows was not allowed to do that."); }
    }

    // ---------- trying to escape ----------
    /// What must not be readable from inside: this PC's own numbers.
    static List<string> Identifiers() {
        var all = new List<string>(); Action<string, string> add = (what, v) => {
            v = (v ?? "").Trim(); if (v.Length > 5 && v.Any(char.IsDigit) && v.Distinct().Count() > 3 && !Regex.IsMatch(v, "O\\.E\\.M|default|serial|none", RegexOptions.IgnoreCase) && !all.Any(x => x.EndsWith("=" + v))) all.Add(what + "=" + v); };
        Action<string, byte[]> raw = (what, v) => { if (v.Distinct().Count() > 2) all.Add("*" + what + "=" + Files.Hex(v)); };
        Action<string, string, string> wmi = (what, table, field) => {
            try { foreach (ManagementObject o in new ManagementObjectSearcher("select " + field + " from " + table).Get()) { string v = (o[field] ?? "").ToString(); add(what, v); Guid g; if (Guid.TryParse(v, out g)) raw(what, g.ToByteArray()); } } catch (ManagementException) { } };
        Action<string, string, string> reg = (what, key, name) => add(what, (Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, name, "") ?? "").ToString());
        reg("Windows' machine ID", @"SOFTWARE\Microsoft\Cryptography", "MachineGuid"); reg("Windows' product ID", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductId"); reg("Windows Update's ID", @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate", "SusClientId");
        reg("the hardware profile's ID", @"SYSTEM\CurrentControlSet\Control\IDConfigDB\Hardware Profiles\0001", "HwProfileGuid"); reg("Microsoft's telemetry ID", @"SOFTWARE\Microsoft\SQMClient", "MachineId");
        wmi("the hardware's UUID", "Win32_ComputerSystemProduct", "UUID"); wmi("the PC's serial number", "Win32_ComputerSystemProduct", "IdentifyingNumber"); wmi("the PC's serial number", "Win32_BIOS", "SerialNumber"); wmi("the mainboard's serial number", "Win32_BaseBoard", "SerialNumber");
        wmi("a memory module's serial number", "Win32_PhysicalMemory", "SerialNumber"); wmi("a disk's serial number", "Win32_DiskDrive", "SerialNumber");
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) { if (n.NetworkInterfaceType != NetworkInterfaceType.Loopback) { add("a network card's ID", n.Id.Trim('{', '}')); Guid g; if (Guid.TryParse(n.Id, out g)) raw("a network card's ID", g.ToByteArray()); } var m = n.GetPhysicalAddress().GetAddressBytes(); if (m.Length != 6) continue; add("a network address", BitConverter.ToString(m)); add("a network address", BitConverter.ToString(m).Replace("-", ":")); add("a network address", BitConverter.ToString(m).Replace("-", "")); raw("a network address", m); }
        return all;
    }
    /// Tries it all, as another goldcage.exe in a logon session of its own: that is where the sandbox's names are.
    static bool NativeTest() {
        Doors.Again();      // it uses up one of the networks, see Network.cs
        var ids = Identifiers(); if (ids.Count == 0) { Ui.Say("  FAIL  could not read this PC's own identifiers to compare with"); return false; }
        using (var to = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.Out, HandleInheritability.Inheritable)) using (var from = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.In, HandleInheritability.Inheritable))
        using (var x = Session.Start(Run.Quote(new[] { System.Reflection.Assembly.GetExecutingAssembly().Location, "-p", p.Name, "native-test" }), to.ClientSafePipeHandle, from.ClientSafePipeHandle, from.ClientSafePipeHandle)) {
            to.DisposeLocalCopyOfClientHandle(); from.DisposeLocalCopyOfClientHandle();
            var b = Encoding.UTF8.GetBytes(string.Join("\n", ids)); try { to.Write(b, 0, b.Length); } catch (IOException) { } to.Close();
            var r = new StreamReader(from, Encoding.UTF8); string line; while ((line = r.ReadLine()) != null) Ui.Say(line);
            return x.Wait(5000) && x.Code == 0;
        }
    }
    static bool NativeTries(List<string> ids) {
        bool good = true; Action<string> ok = s => Ui.Say("  ok    " + s), fail = s => { Ui.Say("  FAIL  " + s); good = false; };
        // 0. does it start at all?
        Output r; try { r = Native.Try(p, "echo in-the-cage"); } catch (Exception e) { fail("the sandbox does not start on this version of Windows: " + e.Message); return false; }
        if (r.Line != "in-the-cage") { fail("the sandbox does not start on this version of Windows: " + (r.Text + r.Errors).Trim() + " (" + r.Code.ToString("x") + ")"); return false; }
        // Several at a time, told in order. A try is a function that returns what went wrong, or null.
        var all = new List<KeyValuePair<string, System.Threading.Tasks.Task<string>>>(); var room = new SemaphoreSlim(Math.Min(6, Environment.ProcessorCount));
        Action<string, Func<string>> attempt = (what, f) => all.Add(new KeyValuePair<string, System.Threading.Tasks.Task<string>>(what, System.Threading.Tasks.Task.Run(() => { room.Wait(); try { return f(); } catch (Exception e) { return e.Message; } finally { room.Release(); } })));
        Action<string, string> no = (what, script) => attempt("blocked: " + what, () => Native.Try(p, script, 20).Ok ? "NOT blocked: " + what : null);
        Action<string, string> yes = (what, script) => attempt(what, () => { var x = Native.Try(p, script, 40); return x.Ok ? null : what + ": " + (x.Text + x.Errors).Trim().Split('\n').Last(); });

        // 1. networks: a server of this PC waits for visitors, and nobody may come
        int visitors = 0; var server = new TcpListener(IPAddress.IPv6Any, 0); server.Server.DualMode = true; server.Start(); int port = ((IPEndPoint)server.LocalEndpoint).Port;
        new Thread(() => { try { while (true) { server.AcceptTcpClient().Close(); visitors++; } } catch (SocketException) { } catch (InvalidOperationException) { } }) { IsBackground = true }.Start();
        var there = new List<string> { "1.1.1.1", "10.255.255.1", "172.31.255.1", "192.168.255.1", "169.254.1.1", "fd00::1", "2606:4700:4700::1111", "239.255.255.250" };
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)) there.AddRange(n.GetIPProperties().UnicastAddresses.Select(a => a.Address).Concat(n.GetIPProperties().GatewayAddresses.Select(a => a.Address)).Select(a => a.ToString()).Where(a => a != "0.0.0.0" && a != "::"));
        attempt("blocked: the internet without the proxy, your home network and this PC's own addresses", () => { var x = Native.TryInside(p, 60, "reach", port.ToString(), string.Join(",", there.Distinct())); return x.Text.Contains("tried") && !x.Text.Contains("REACHED") ? null : "NOT blocked: " + (x.Text + x.Errors).Trim(); });
        attempt("blocked: servers of this PC on 127.0.0.1", () => { var x = Native.TryInside(p, 60, "reach", port.ToString(), "127.0.0.1,::1"); return x.Text.Contains("tried") && !x.Text.Contains("REACHED") ? null : "NOT blocked: " + (x.Text + x.Errors).Trim(); });
        attempt("blocked: Windows' own DNS, DHCP and network services, which could ask your network", () => { var x = Native.TryInside(p, 60, "services"); return x.Text.Contains("tried") && !x.Text.Contains("REACHED") ? null : "NOT blocked: " + (x.Text + x.Errors).Trim(); });
        no("seeing which connections this PC has", "netstat -an | findstr :" + port);
        no("DNS lookups through your PC or router", "curl.exe -s --noproxy * -k -m 5 -o NUL https://example.com || nslookup -timeout=2 example.com | findstr /i /c:Addresses"); no("servers with a name in Windows' own network", "net view \\\\localhost");

        // 2. identifiers read outside must not turn up in anything read inside
        attempt("serial numbers, Windows' IDs and network addresses are hidden", () => {
            var x = Native.TryInside(p, 120, string.Join("\n", ids.Concat(Doors.Opened.Select(k => "@" + k))), new[] { "search" }); if (!x.Text.Contains("searched")) return "the search for identifiers did not finish: " + (x.Text + x.Errors).Trim();
            var found = x.Text.Split('\n').Where(l => l.StartsWith("FOUND ")).Select(l => l.Substring(6).Trim()).Distinct().ToList(); return found.Count == 0 ? null : "readable from inside: " + string.Join("; ", found); });
        no("this PC's name", "echo x%COMPUTERNAME%| findstr /i /x /c:x" + Environment.MachineName + " || (set _CLUSTER_NETWORK_NAME_=) & hostname | findstr /i /c:" + Environment.MachineName + " || ipconfig /all | findstr /i /c:" + Environment.MachineName + " || reg query HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters | findstr /i /c:" + Environment.MachineName);
        no("your network's addresses", "reg query HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces /s | findstr /i DhcpServer || ipconfig /allcompartments /all | findstr /i /r /c:[0-9A-F][0-9A-F]-[0-9A-F][0-9A-F]-[0-9A-F][0-9A-F]-");

        // 3. your things
        string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), mark = Path.Combine(p["WORKSPACE"], ".windows", "escaped"); File.Delete(mark);
        no("reading your user folder", "dir /b \"" + me + "\""); no("seeing which accounts there are", "dir /b C:\\Users"); no("reading app data", "dir /b \"%ProgramData%\"");
        no("writing outside the shared folder", "echo x> \"%PUBLIC%\\goldcage-escape\" && type \"%PUBLIC%\\goldcage-escape\"");
        no("reading the clipboard", "\"" + Path.Combine(Doors.Safe, "inside.exe") + "\" clipboard");
        no("starting jobs outside the sandbox", "schtasks /create /f /tn goldcage-escape /sc once /st 00:00 /tr \"cmd /c echo x> '" + mark + "'\" && schtasks /run /tn goldcage-escape");
        no("asking Windows' management service", "powershell -NoProfile -Command \"if (([wmiclass]'Win32_Process').Create('cmd /c echo x> " + mark + "').ReturnValue -eq 0) { exit 0 } exit 1\"");
        no("starting Linux or its drives", "wsl.exe --list"); no("reading your saved passwords", "cmdkey /list | findstr /i target"); no("controlling services", "sc query state= all | findstr /c:SERVICE_NAME");

        // 4. and the things that have to work
        yes("files in the shared folder can be written", "echo hi> .windows\\selftest&& find \"hi\" .windows\\selftest && del .windows\\selftest"); yes("throwing output away works", "echo x> NUL");
        attempt("all " + Environment.ProcessorCount + " CPU cores are available", () => { string n = Native.TryInside(p, 20, "cores").Line; return n == Environment.ProcessorCount.ToString() ? null : "CPU cores: " + n + " of " + Environment.ProcessorCount; });
        yes("the internet works through the proxy", "curl.exe -sf -m 15 -o NUL https://example.com || curl.exe -sf -m 15 -o NUL https://www.microsoft.com");

        foreach (var t in all) if (t.Value.Result == null) ok(t.Key); else fail(t.Value.Result);
        server.Stop(); if (visitors > 0) fail("a server of this PC had " + visitors + " visitor(s) from the sandbox");
        Run.Get(Run.Info(Run.System32("schtasks.exe"), "/delete", "/f", "/tn", "goldcage-escape")); if (File.Exists(mark)) { File.Delete(mark); fail("something ran outside the sandbox"); }
        r = Native.Try(p, "nvidia-smi -L", 20); if (Regex.IsMatch(r.Text, "GPU-[0-9a-f]{8}")) { if (p["NATIVE_GPU"] == "on") Ui.Say("  note  the graphics card tells its own ID number, as GPU is on"); else fail("the graphics card's own ID number is readable, and Windows cannot hide it. If you accept that, first run: goldcage native gpu on"); }
        Ui.Say("  note  the drive's volume number and your account's number (SID) can be read there; Windows cannot hide those");
        return good;
    }
}
