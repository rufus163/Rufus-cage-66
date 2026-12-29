// Puts Claude Guard on this PC, and takes it off again without a trace. Both need administrator rights, once: the service does.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;

static class Setup {
    public static readonly string Place = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Claude Guard"), Exe = Path.Combine(Place, "Claude Guard.exe");
    const string Listed = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Claude Guard"; static string Menu { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Claude Guard.lnk"); } }
    /// The version that is set up here, or null
    public static string Here { get { using (var k = Registry.LocalMachine.OpenSubKey(Listed)) return k == null || !File.Exists(Exe) ? null : k.GetValue("DisplayVersion") as string; } }
    public static bool Placed { get { return string.Equals(Program.Exe, Exe, StringComparison.OrdinalIgnoreCase); } }
    static bool Admin { get { using (var me = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); } }
    /// Asks Windows for administrator rights and does it. Null: done; otherwise what went wrong
    public static string Ask(bool on, string drive = null) {
        string said = Path.Combine(Path.GetTempPath(), "claude-guard-" + Guid.NewGuid().ToString("N") + ".txt"); try { using (var p = Process.Start(new ProcessStartInfo(on || !File.Exists(Exe) ? Program.Exe : Exe, (on ? "--setup" + (drive == null ? "" : " --place=" + drive) : "--remove") + " \"--said=" + said + "\"") { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); Also = p.ExitCode == 0 && File.Exists(said) ? File.ReadAllText(said).Trim() : ""; if (p.ExitCode == 0) return null; return File.Exists(said) ? File.ReadAllText(said).Trim() : "it ended with " + p.ExitCode; } }
        catch (System.ComponentModel.Win32Exception e) { return e.NativeErrorCode == 1223 ? "Windows did not get your permission." : e.Message; } finally { try { File.Delete(said); } catch (IOException) { } }
    }
    /// What else is to be said, though it went well
    public static string Also = "";
    public static int Run(bool on) {
        try { if (!Admin) { if (Program.Option("--asked") != null) throw new InvalidOperationException("This needs administrator rights."); using (var p = Process.Start(new ProcessStartInfo(Program.Exe, (on ? "--setup" + (Program.Option("--place") == null ? "" : " --place=" + Program.Option("--place")) : "--remove") + " --asked") { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); return p.ExitCode; } } if (on) Put(); else { if (Program.Option("--quiet") == null && Program.Option("--said") == null && !Sure()) return 2; Take(); if (Also != "") { Console.WriteLine(Also); Tell(Also); } } return 0; }
        catch (Exception e) { Console.WriteLine(e.Message); Tell(e.Message); return 1; }
    }
    /// To the window that asked for it, or, if it was Windows' own list of apps, in a message
    static void Tell(string s) { string to = Program.Option("--said"); if (!string.IsNullOrEmpty(to)) File.WriteAllText(to, s); else if (Program.Option("--remove") != null && Program.Option("--quiet") == null) System.Windows.MessageBox.Show(s, "Claude Guard"); }
    static bool Sure() { return System.Windows.MessageBox.Show("Remove Claude Guard from this PC?\n\nThe account that Claude runs in goes with it, so Claude's sign-in here and chats that it keeps only on this PC are gone. Your own files stay as they are. Your own Claude app, if you have one, is not touched.", "Claude Guard", System.Windows.MessageBoxButton.OKCancel) == System.Windows.MessageBoxResult.OK; }

    static void Put() {
        if (Environment.OSVersion.Version.Build < 19041 || !Environment.Is64BitOperatingSystem) throw new PlatformNotSupportedException("Claude Guard needs Windows 11, or Windows 10 of 2020 or later."); string drive = Program.Option("--place"); Stop(); if (!string.IsNullOrEmpty(drive)) Store.Want(drive);
        Directory.CreateDirectory(Place); if (!Placed) for (int i = 0; ; i++) try { File.Copy(Program.Exe, Exe, true); break; } catch (IOException) { if (i > 20) throw; foreach (var p in Process.GetProcessesByName("Claude Guard").Where(p => p.Id != Process.GetCurrentProcess().Id && Same(p))) try { p.Kill(); } catch (Exception) { } Thread.Sleep(300); }
        IntPtr m = OpenSCManager(null, null, 0xF003F); Win.Check(m != IntPtr.Zero, "services"); try {
            string line = "\"" + Exe + "\" --service"; IntPtr s = OpenService(m, Service.Id, 0xF01FF); if (s != IntPtr.Zero) Win.Check(ChangeServiceConfig(s, 0x10, 3, 1, line, null, IntPtr.Zero, null, null, null, "Claude Guard"), "service"); else { s = CreateService(m, Service.Id, "Claude Guard", 0xF01FF, 0x10, 3, 1, line, null, IntPtr.Zero, null, null, null); Win.Check(s != IntPtr.Zero, "service"); }
            // whoever sits at this PC may start it; everything else is for administrators
            try { var about = new Text { text = Marshal.StringToHGlobalUni("Keeps the Claude app behind your VPN and away from your real address. Runs only while Claude Guard or Claude is open.") }; ChangeServiceConfig2(s, 1, ref about); Marshal.FreeHGlobal(about.text); var sd = new RawSecurityDescriptor("D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPLOCRRC;;;IU)"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); Win.Check(SetServiceObjectSecurity(s, 4, b), "who may start the service"); } finally { CloseServiceHandle(s); }
        } finally { CloseServiceHandle(m); }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); var link = shell.CreateShortcut(Menu); link.TargetPath = Exe; link.WorkingDirectory = Place; link.Description = "Opens Claude behind your VPN"; link.Save();
        using (var k = Registry.LocalMachine.CreateSubKey(Listed)) { k.SetValue("DisplayName", "Claude Guard"); k.SetValue("DisplayVersion", Program.Version); k.SetValue("DisplayIcon", Exe); k.SetValue("Publisher", "Claude Guard (not made by Anthropic)"); k.SetValue("InstallLocation", Place); k.SetValue("UninstallString", "\"" + Exe + "\" --remove"); k.SetValue("QuietUninstallString", "\"" + Exe + "\" --remove --quiet"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); }
        Console.WriteLine("Claude Guard " + Program.Version + " is set up.");
    }
    static bool Same(Process p) { try { return string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }

    /// All of it: this version and any older one. Each step by itself, so that one that fails does not keep the others from being done
    static void Take() {
        var problems = new List<string>(); Action<string, Action> step = (what, f) => { var t = Stopwatch.StartNew(); try { f(); } catch (Exception e) { problems.Add(what + " (" + e.Message + ")"); } if (t.ElapsedMilliseconds > 2000) Console.WriteLine(what + ": " + t.ElapsedMilliseconds / 1000 + " s"); };
        step("the service", Stop); var stores = Store.All(); string place = Store.Place; foreach (var p in Process.GetProcessesByName("Claude Guard").Where(p => p.Id != Process.GetCurrentProcess().Id && Same(p))) try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
        // Windows' own rights are needed to take back what was refused to the account
        step("something of the account that Claude ran in", () => { var v = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value); using (var sys = Win.System_()) for (int i = 0; ; i++) using (var p = Win.With(sys, "\"" + Program.Exe + "\" --clean", Environment.SystemDirectory, v)) { bool ended = p.Wait(150000); if (ended && p.Code == 0) break; if (i == 2) throw new InvalidOperationException(ended ? "" + p.Code : "it does not end"); Thread.Sleep(2000); } });
        try { string said = Path.Combine(Program.Data, "clean.txt"); if (File.Exists(said)) Console.WriteLine(File.ReadAllText(said).Trim()); } catch (Exception) { }
        // with an administrator's rights over files that are closed to everybody but the account
        if (problems.Count == 0) { step("rights", () => Win.Privilege("SeBackupPrivilege", "SeRestorePrivilege"));
            foreach (string s in stores) { string root = s; bool there; try { there = new DriveInfo(root.Substring(0, 2)).IsReady; } catch (IOException) { there = false; } if (!there || root == place && !Directory.Exists(root)) Also = "The folder " + root + " is not there now, because its drive is not connected or locked, or has another letter. It has the Claude app in it, Claude's sign-in, and in its folder Account whatever Claude saved there for you. Look at that when the drive is back, then delete it."; else step(root, () => { if (!Store.Remove(root)) throw new IOException("something in it is still in use"); }); }
        }
        // it stays in the list of apps, so that this can be done again
        if (problems.Count > 0) throw new InvalidOperationException("Not removed yet: " + string.Join(", ", problems.Distinct()) + ". Restart Windows, then remove Claude Guard once more.");
        step("the service", () => { IntPtr m = OpenSCManager(null, null, 0xF003F); Win.Check(m != IntPtr.Zero, "services"); IntPtr s = OpenService(m, Service.Id, 0xF01FF); if (s != IntPtr.Zero) { bool gone = DeleteService(s); CloseServiceHandle(s); CloseServiceHandle(m); if (!gone) throw new InvalidOperationException("Windows keeps it"); } else CloseServiceHandle(m); });
        step("its entry in the Start menu", () => File.Delete(Menu)); step("its entry in Windows' list of apps", () => Registry.LocalMachine.DeleteSubKeyTree(Listed, false));
        step("the link that hands a sign-in back", Scheme.Off); step("its settings", () => { Registry.LocalMachine.DeleteSubKeyTree(Kept.Key, false); Registry.CurrentUser.DeleteSubKeyTree(@"Software\Claude Guard", false); Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\AppUserModelId\ClaudeGuard", false); Registry.CurrentUser.DeleteSubKeyTree(@"Software\Claude Check", false); });
        Action<string> away = d => { for (int i = 0; Directory.Exists(d); i++) try { Directory.Delete(d, true); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException) || i > 20) throw; Thread.Sleep(500); } }; step(Program.Data, () => away(Program.Data)); step("the downloaded Claude", () => away(Path.Combine(Place, "Claude")));
        // a program cannot delete itself while it runs: Windows' command line does it a moment later
        step(Place, () => { if (Placed) Process.Start(new ProcessStartInfo("cmd.exe", "/d /c for /l %i in (1,1,900) do (if exist \"" + Place + "\" (ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + Place + "\"))") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }); else away(Place); });
        if (problems.Count > 0) throw new InvalidOperationException("Not removed: " + string.Join(", ", problems.Distinct())); Console.WriteLine("Claude Guard is gone from this PC.");
    }

    /// Waits for the service to put everything back. One that hangs is ended; what it leaves is put back by --clean, or at its next start
    static void Stop() {
        using (var s = Find()) { if (s == null || s.Status == ServiceControllerStatus.Stopped) return; if (s.Status != ServiceControllerStatus.StopPending) try { s.Stop(); } catch (InvalidOperationException) { } try { s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(45)); } catch (System.ServiceProcess.TimeoutException) { try { Process.EnterDebugMode(); } catch (Exception) { } foreach (var p in Process.GetProcessesByName("Claude Guard").Where(p => p.SessionId == 0 && Same(p))) p.Kill(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); } } Thread.Sleep(300);
    }
    static ServiceController Find() { return ServiceController.GetServices().FirstOrDefault(s => s.ServiceName == Service.Id); }
    /// Starts the service if it does not run. Null: it runs; otherwise what went wrong
    public static string Wake() { try { using (var s = Find()) { if (s == null) return "Claude Guard is not set up on this PC."; if (s.Status == ServiceControllerStatus.StopPending) s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); if (s.Status == ServiceControllerStatus.Stopped) s.Start(); s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20)); return null; } } catch (Exception e) { return (e.InnerException ?? e).Message; } }

    /// The number of the process that the service runs in, or 0. An ordinary program may ask this too
    public static int Runs() {
        IntPtr m = OpenSCManager(null, null, 1); if (m == IntPtr.Zero) return 0; try { IntPtr s = OpenService(m, Service.Id, 4); if (s == IntPtr.Zero) return 0; try { var b = new byte[36]; int n; return QueryServiceStatusEx(s, 0, b, b.Length, out n) ? BitConverter.ToInt32(b, 28) : 0; } finally { CloseServiceHandle(s); } } finally { CloseServiceHandle(m); }
    }
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatusEx(IntPtr s, int what, byte[] b, int size, out int needed);

    [StructLayout(LayoutKind.Sequential)] struct Text { public IntPtr text; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManager(string machine, string database, int access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenService(IntPtr m, string name, int access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateService(IntPtr m, string name, string title, int access, int kind, int start, int error, string line, string group, IntPtr tag, string needs, string account, string password);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ChangeServiceConfig(IntPtr s, int kind, int start, int error, string line, string group, IntPtr tag, string needs, string account, string password, string title);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ChangeServiceConfig2(IntPtr s, int what, ref Text text);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetServiceObjectSecurity(IntPtr s, int what, byte[] sd);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool DeleteService(IntPtr s);
    [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
}
