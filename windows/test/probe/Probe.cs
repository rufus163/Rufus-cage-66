// What does an AppContainer really hide? Temporary: used to design the native commands.
using System; using System.Collections.Generic; using System.IO; using System.IO.Pipes; using System.Linq; using System.Net; using System.Net.NetworkInformation; using System.Net.Sockets; using System.Runtime.InteropServices; using System.Security.AccessControl; using System.Text; using System.Threading.Tasks; using Microsoft.Win32;
static class P {
  [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(uint p, uint id, byte[] b, int n);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool GetVolumeInformation(string root, StringBuilder n, int nn, out uint serial, out int a, out int b, StringBuilder f, int ff);
  static void Try(string what, Func<object> f) { string r; try { r = (f() ?? "null").ToString(); } catch (Exception e) { r = "x " + e.GetType().Name + ": " + e.Message.Split('\n')[0]; } Console.WriteLine("    " + what + ": " + (r.Length > 150 ? r.Substring(0, 150) : r)); }
  static int Inside() {
    Try("SMBIOS bytes", () => { var b = new byte[65536]; return GetSystemFirmwareTable(0x52534D42, 0, b, b.Length); });
    Try("MachineGuid", () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", "none"));
    Try("BIOS key", () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName", "none"));
    Try("ProductId", () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductId", "none"));
    Try("RegisteredOwner", () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "RegisteredOwner", "none"));
    Try("HwProfileGuid", () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\IDConfigDB\Hardware Profiles\0001", "HwProfileGuid", "none"));
    Try("SQM id", () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\SQMClient", "MachineId", "none"));
    Try("MACs", () => string.Join(" ", NetworkInterface.GetAllNetworkInterfaces().Select(n => n.Name + "=" + n.GetPhysicalAddress())));
    Try("volume serial", () => { uint s; int a, b; return GetVolumeInformation(@"C:\", null, 0, out s, out a, out b, null, 0) ? s.ToString("x") : "x " + Marshal.GetLastWin32Error(); });
    Try("user/pc", () => Environment.UserName + " / " + Environment.MachineName);
    Try("list C:\\Users", () => string.Join(" ", Directory.GetFileSystemEntries(@"C:\Users")));
    Try("attributes of C:\\Users", () => File.GetAttributes(@"C:\Users")); Try("attributes of C:\\Users\\Public", () => File.GetAttributes(@"C:\Users\Public")); Try("attributes of C:\\", () => File.GetAttributes(@"C:\"));
    Try("home", () => string.Join(" ", Directory.GetFileSystemEntries(Environment.GetEnvironmentVariable("REALHOME")).Take(3)));
    Try("ProgramData", () => string.Join(" ", Directory.GetFileSystemEntries(@"C:\ProgramData").Take(3)));
    Try("write shared", () => { File.WriteAllText("w.txt", "x"); return File.ReadAllText("w.txt"); });
    Try("processes", () => System.Diagnostics.Process.GetProcesses().Length);
    Try("internet", () => { var c = new TcpClient(); return c.ConnectAsync("1.1.1.1", 443).Wait(4000); });
    Try("proxy 1080 outside", () => { var c = new TcpClient(); return c.ConnectAsync("127.0.0.1", 1080).Wait(4000); });
    Try("own loopback", () => { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; var a = l.AcceptTcpClientAsync(); var c = new TcpClient(); bool ok = c.ConnectAsync("127.0.0.1", port).Wait(4000); return ok && a.Wait(1000); });
    Try("pipe", () => { using (var c = new NamedPipeClientStream(".", "cageprobe", PipeDirection.InOut)) { c.Connect(2000); return new StreamReader(c).ReadLine(); } });
    return 0; }
  static int Main(string[] a) {
    if (a.Length > 0 && a[0] == "in") return Inside();
    string share = @"C:\Users\Public\cageprobe"; Directory.CreateDirectory(share); var box = new Sandbox("ClaudeCage.probe"); Console.WriteLine(box.Sid);
    var acl = Directory.GetAccessControl(share); acl.AddAccessRule(new FileSystemAccessRule(box.Sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); Directory.SetAccessControl(share, acl);
    File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, share + @"\probe.exe", true);
    Task.Run(() => { while (true) { var sec = new PipeSecurity(); sec.AddAccessRule(new PipeAccessRule(box.Sid, PipeAccessRights.ReadWrite, AccessControlType.Allow)); sec.AddAccessRule(new PipeAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow)); using (var s = new NamedPipeServerStream("cageprobe", PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, sec)) { s.WaitForConnection(); var w = new StreamWriter(s) { AutoFlush = true }; w.WriteLine("pipe works"); s.WaitForPipeDrain(); } } });
    string home = share + @"\home"; Directory.CreateDirectory(home + @"\AppData\Local\Temp"); Directory.CreateDirectory(home + @"\AppData\Roaming"); File.WriteAllText(share + @"\a.js", "const fs=require('fs');console.log(fs.realpathSync('w.txt'),require('os').hostname(),require('child_process').execSync('echo child').toString().trim())"); File.WriteAllText(share + @"\go.py", "import os,subprocess,tempfile,multiprocessing;print(os.path.realpath('w.txt'),subprocess.check_output('echo sub',shell=True),tempfile.mkdtemp())");
    var env = new Dictionary<string, string>(); foreach (var k in "SystemRoot SystemDrive windir ComSpec PATHEXT PROCESSOR_ARCHITECTURE NUMBER_OF_PROCESSORS ProgramFiles ProgramData Path ProgramFiles(x86) CommonProgramFiles".Split(' ')) env[k] = Environment.GetEnvironmentVariable(k) ?? "";
    env["USERPROFILE"] = env["HOME"] = home; env["APPDATA"] = home + @"\AppData\Roaming"; env["LOCALAPPDATA"] = home + @"\AppData\Local"; env["TEMP"] = env["TMP"] = home + @"\AppData\Local\Temp"; env["REALHOME"] = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    var cmds = new[] { share + @"\probe.exe in", "cmd.exe /d /c \"whoami & vol c: & echo hi>t.txt & type t.txt & dir /b\"", "node a.js", "cmd.exe /d /c \"npm --version\"", "python go.py", "git --version", "cmd.exe /d /c \"git init -q r && cd r && git -c user.name=a -c user.email=b commit --allow-empty -m x && git log --oneline\"", "\"C:\\Program Files\\Git\\bin\\bash.exe\" -c \"echo bash $((1+1)); ls | head -2\"",
      "powershell.exe -NoProfile -Command \"'ps ' + (1+1); (Get-CimInstance Win32_BIOS).SerialNumber; Get-Clipboard\"", "pwsh.exe -NoProfile -Command \"'pwsh ' + (1+1)\"", "dotnet --version", "go version", "cargo --version", "java -version", "schtasks /create /tn cageprobe /tr calc /sc once /st 00:00 /f", "getmac", "ipconfig /all", "reg query HKLM\\SOFTWARE\\Microsoft\\Cryptography /v MachineGuid", "curl.exe -sS -m 5 https://example.com -o NUL", "wsl.exe --list", "cmd.exe /c start calc", "tasklist /fi \"imagename eq csrss.exe\"" };
    foreach (var mode in new[] { "store app", "bare", "bare+registry", "bare+registry+com+crypto+more" }) {
      Console.WriteLine("\n######## " + mode);
      var can = mode == "bare+registry" ? new[] { "registryRead" } : mode.EndsWith("more") ? new[] { "registryRead", "lpacCom", "lpacCryptoServices", "lpacAppExperience", "lpacInstrumentation", "lpacIdentityServices" } : new string[0];
      foreach (var c in cmds) {
        string outf = share + @"\out.txt"; Console.WriteLine("  > " + c);
        try { using (var f = new FileStream(outf, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)) using (var nul = new FileStream(share + @"\empty", FileMode.OpenOrCreate)) {
            using (var p = box.Start(c, share, env, new[] { nul.SafeFileHandle, f.SafeFileHandle, f.SafeFileHandle }, IntPtr.Zero, mode != "store app", can)) { bool done = p.Wait(20000); if (!done) p.Kill(); string code = done ? p.Code.ToString("x") : "timeout"; p.Kill();
              f.Position = 0; var t = new StreamReader(f).ReadToEnd().Trim(); foreach (var l in t.Split('\n').Take(c.EndsWith(" in") ? 30 : 6)) Console.WriteLine((c.EndsWith(" in") ? "" : "    ") + l.TrimEnd()); Console.WriteLine("    exit " + code); } } }
        catch (Exception e) { Console.WriteLine("    could not start: " + e.Message); }
      } }
    return 0; } }
