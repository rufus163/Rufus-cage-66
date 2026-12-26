// goldcage native ...: turning native commands on and off, and trying to break out of their sandbox first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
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
        Ui.Say("  can see    this PC's name, the Windows version, its programs, processor and time zone, and servers running on this PC");
        Ui.Say("  cannot     read your other files, serial numbers, network addresses, saved passwords or clipboard, or control programs");
        Ui.Say("Windows asks for your permission once, to open what ordinary tools need for this sandbox alone. Claude's desktop will restart.");
        if (!Ui.Ask("Turn it on?")) { Ui.Say("Left off."); return; }
        try {
            p["NATIVE_KEY"] = Files.Random(24); p["NATIVE"] = "on";
            Native.Prepare(p); OpenDoors(true);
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
        try { using (var x = Process.Start(i)) { x.WaitForExit(); if (x.ExitCode != 0) throw new Problem("Windows did not accept the permissions; see " + Doors.Log); } }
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
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) { var m = n.GetPhysicalAddress().GetAddressBytes(); if (m.Length != 6) continue; add("a network address", BitConverter.ToString(m)); add("a network address", BitConverter.ToString(m).Replace("-", ":")); add("a network address", BitConverter.ToString(m).Replace("-", "")); raw("a network address", m); }
        return all;
    }
    static bool NativeTest() {
        bool good = true; Action<string> ok = s => Ui.Say("  ok    " + s), fail = s => { Ui.Say("  FAIL  " + s); good = false; };
        // 0. does it start at all?
        var r = Native.Try(p, "echo in-the-cage"); if (r.Line != "in-the-cage") { fail("the sandbox does not start on this version of Windows: " + (r.Text + r.Errors).Trim() + " (" + r.Code.ToString("x") + ")"); return false; }
        // 1. identifiers read outside must not turn up in anything read inside
        var ids = Identifiers(); if (ids.Count == 0) { fail("could not read this PC's own identifiers to compare with"); return false; }
        r = Native.TryInside(p, 120, string.Join("\n", ids.Concat(Doors.Opened.Select(k => "@" + k))), new[] { "search" });
        var found = r.Text.Split('\n').Where(l => l.StartsWith("FOUND ")).Select(l => l.Substring(6).Trim()).Distinct().ToList();
        if (!r.Text.Contains("searched")) fail("the search for identifiers did not finish: " + (r.Text + r.Errors).Trim()); else if (found.Count == 0) ok("serial numbers, Windows' IDs and network addresses are hidden (" + Regex.Match(r.Text, "searched (.*)").Groups[1].Value.Trim() + ")"); else foreach (string f in found) fail("readable from inside: " + f);
        r = Native.Try(p, "nvidia-smi -L", 20); if (Regex.IsMatch(r.Text, "GPU-[0-9a-f]{8}")) { if (p["NATIVE_GPU"] == "on") Ui.Say("  note  the graphics card tells its own ID number, as GPU is on"); else fail("the graphics card's own ID number is readable, and Windows cannot hide it. If you accept that, first run: goldcage native gpu on"); }
        // 2. ways out: each must fail
        string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), mark = Path.Combine(p["WORKSPACE"], ".windows", "escaped"); File.Delete(mark);
        Action<string, string> no = (what, script) => { if (Native.Try(p, script, 20).Ok) fail(what); else ok("blocked: " + what); };
        no("connecting to the internet without the proxy", "curl.exe -s --noproxy * -k -m 4 -o NUL https://1.1.1.1/");
        no("DNS lookups through your PC or router", "curl.exe -s --noproxy * -k -m 5 -o NUL https://example.com");
        no("reading your user folder", "dir /b \"" + me + "\""); no("seeing which accounts there are", "dir /b C:\\Users"); no("reading app data", "dir /b \"%ProgramData%\"");
        no("writing outside the shared folder", "echo x> \"%PUBLIC%\\goldcage-escape\" && type \"%PUBLIC%\\goldcage-escape\"");
        no("reading the clipboard", "\"" + Path.Combine(Doors.Safe, "inside.exe") + "\" clipboard");
        no("starting jobs outside the sandbox", "schtasks /create /f /tn goldcage-escape /sc once /st 00:00 /tr \"cmd /c echo x> '" + mark + "'\""); Run.Get(Run.Info(Run.System32("schtasks.exe"), "/delete", "/f", "/tn", "goldcage-escape"));
        no("asking Windows' management service", "powershell -NoProfile -Command \"if (([wmiclass]'Win32_Process').Create('cmd /c echo x> " + mark + "').ReturnValue -eq 0) { exit 0 } exit 1\"");
        no("starting Linux or its drives", "wsl.exe --list"); no("reading your saved passwords", "cmdkey /list | findstr /i target"); no("controlling services", "sc query state= all | findstr /c:SERVICE_NAME");
        if (File.Exists(mark)) { File.Delete(mark); fail("something ran outside the sandbox"); }
        // 3. and the things that have to work
        Action<string, string> yes = (what, script) => { var x = Native.Try(p, script, 40); if (x.Ok) ok(what); else fail(what + ": " + (x.Text + x.Errors).Trim().Split('\n').Last()); };
        yes("files in the shared folder can be written", "echo hi> .windows\\selftest&& find \"hi\" .windows\\selftest && del .windows\\selftest"); yes("throwing output away works", "echo x> NUL");
        r = Native.TryInside(p, 20, "cores"); if (r.Line == Environment.ProcessorCount.ToString()) ok("all " + r.Line + " CPU cores are available"); else fail("CPU cores: " + r.Line + " of " + Environment.ProcessorCount);
        yes("the internet works through the proxy", "curl.exe -sf -m 15 -o NUL https://example.com || curl.exe -sf -m 15 -o NUL https://www.microsoft.com");
        return good;
    }
}
