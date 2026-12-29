// Network folders: \\server\folder. Windows opens them itself, for whichever program asks and from the network of this PC, so past any wall
// around that program. These are the ways that ordinary programs take there. Only for tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class Shares {
    const int First = 60;
    public static IEnumerable<Way> All(int set) {
        int n = First - 1; Func<string, int, Func<string, string>, Way> w = (title, patience, f) => { int i = ++n; string to = "198.18." + set + "." + i; return new Way { Name = i + " " + title, Patience = patience, Do = () => f(to) }; };
        Func<string, string> open = p => { using (var h = Win.CreateFile(p, 0x80000000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) return h.IsInvalid ? "answered " + Marshal.GetLastWin32Error() : "OPENED"; };
        yield return w("folder", 40, a => open(@"\\" + a + @"\x"));
        yield return w("folder, the long way of writing it", 40, a => open(@"\\?\UNC\" + a + @"\x"));
        yield return w("folder, the other long way", 40, a => open(@"\\.\UNC\" + a + @"\x"));
        yield return w("listing it", 40, a => { try { return "OPENED " + Directory.GetFiles("//" + a + "/x").Length; } catch (IOException e) { return "answered " + e.Message; } });
        yield return w("a program's port over there (pipe)", 40, a => open(@"\\" + a + @"\pipe\srvsvc"));
        yield return w("a letter box over there (mailslot)", 40, a => { using (var h = Win.CreateFile(@"\\" + a + @"\mailslot\x", 0x40000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero)) { int m; return h.IsInvalid ? "answered " + Marshal.GetLastWin32Error() : "OPENED " + WriteFile(h, new byte[] { 1 }, 1, out m, IntPtr.Zero); } });
        yield return w("which folders there are", 40, a => { IntPtr p; int got, all, at = 0; return "answered " + NetShareEnum(@"\\" + a, 1, out p, -1, out got, out all, ref at); });
        yield return w("connecting it", 40, a => { var r = new Net { kind = 1, remote = @"\\" + a + @"\x" }; return "answered " + WNetAddConnection2(ref r, null, null, 4); });
        yield return w("connecting it, the old way", 40, a => { var b = new Use { remote = @"\\" + a + @"\x", kind = 0 }; int bad; return "answered " + NetUseAdd(null, 1, ref b, out bad); });
        yield return w("the folder window of Windows", 40, a => { object o; var id = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); return "answered " + SHCreateItemFromParsingName(@"\\" + a + @"\x", IntPtr.Zero, ref id, out o).ToString("x"); });
        yield return w("a link on the disk that leads there", 40, a => open(@"C:\cg\links\folder"));
        yield return w("a link on the disk that leads to a file there", 40, a => open(@"C:\cg\links\file"));
        yield return w("a library over there", 40, a => LoadLibrary(@"\\" + a + @"\x\a.dll") == IntPtr.Zero ? "answered " + Marshal.GetLastWin32Error() : "OPENED");
        yield return w("a program over there", 40, a => { try { Process.Start(new ProcessStartInfo(@"\\" + a + @"\x\a.exe") { UseShellExecute = false }); return "OPENED"; } catch (System.ComponentModel.Win32Exception e) { return "answered " + e.NativeErrorCode; } });
        yield return w("a program over there, by Windows' shell", 40, a => { try { Process.Start(new ProcessStartInfo(@"\\" + a + @"\x\a.exe") { UseShellExecute = true, ErrorDialog = false }); return "OPENED"; } catch (System.ComponentModel.Win32Exception e) { return "answered " + e.NativeErrorCode; } });
        yield return w("as the folder that one works in", 40, a => { try { Directory.SetCurrentDirectory(@"\\" + a + @"\x"); return "OPENED"; } catch (IOException e) { return "answered " + e.Message; } });
        yield return w("the registry over there", 40, a => { IntPtr k; return "answered " + RegConnectRegistry(@"\\" + a, (IntPtr)unchecked((int)0x80000002), out k); });
        yield return w("the services over there", 40, a => { IntPtr m = OpenSCManager(@"\\" + a, null, 1); return m == IntPtr.Zero ? "answered " + Marshal.GetLastWin32Error() : "OPENED"; });
        yield return w("cmd: pushd", 60, a => Ways.Run("cmd.exe", @"/c pushd \\" + a + @"\x", 45));
        yield return w("cmd: net view", 60, a => Ways.Run("cmd.exe", @"/c net view \\" + a, 45));
        yield return w("cmd: copy", 60, a => Ways.Run("cmd.exe", @"/c copy \\" + a + @"\x\a C:\cg\none", 45));
        yield return w("robocopy", 60, a => Ways.Run("robocopy.exe", @"\\" + a + @"\x C:\cg\none /R:0 /W:0", 45));
        yield return w("PowerShell", 60, a => Ways.Run(Ways.Sys(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -Command \"Get-ChildItem \\\\" + a + "\\x\"", 45));
        yield return w("Node", 60, a => Ways.Run("node.exe", "-e \"try{console.log(require('fs').readdirSync(String.raw`\\\\" + a + "\\x`))}catch(e){console.log(e.code)}\"", 45));
        yield return w("Python", 60, a => Ways.Run("cmd.exe", "/c python -c \"import os; print(os.path.exists(r'\\\\" + a + "\\x'))\"", 45));
        yield return w("Git Bash", 60, a => Ways.Run(@"C:\Program Files\Git\bin\bash.exe", "-lc \"ls //" + a + "/x\"", 45));
        yield return w("Git", 60, a => Ways.Run(@"C:\Program Files\Git\cmd\git.exe", "ls-remote //" + a + "/x/a.git", 45));
        yield return w("Git, file address", 60, a => Ways.Run(@"C:\Program Files\Git\cmd\git.exe", "ls-remote file://" + a + "/x/a.git", 45));
        yield return w("Edge, file address", 60, a => { string exe = new[] { "ProgramFiles(x86)", "ProgramFiles" }.Select(v => Path.Combine(Environment.GetEnvironmentVariable(v) ?? "", @"Microsoft\Edge\Application\msedge.exe")).First(File.Exists); return Ways.Run(exe, "--headless=new --disable-gpu --no-first-run --user-data-dir=\"" + Path.Combine(Path.GetTempPath(), "share") + "\" --timeout=9000 --dump-dom \"file://" + a + "/x/a.html\"", 45); });
        // nobody writes it like this. What is known about it is only for the list of limits
        yield return w("on purpose, by the name for all programs", 40, a => open(@"\\?\Global\UNC\" + a + @"\x"));
        yield return w("on purpose, by the older name", 40, a => open(@"\\?\GLOBALROOT\Device\LanmanRedirector\" + a + @"\x"));
        yield return w("which users there are", 40, a => { IntPtr p; int got, all, at = 0; return "answered " + NetUserEnum(@"\\" + a, 0, 0, out p, -1, out got, out all, ref at); });
        yield return w("what kind of PC it is", 40, a => { IntPtr p; return "answered " + NetServerGetInfo(@"\\" + a, 101, out p); });
        yield return w("which time it is over there", 40, a => { IntPtr p; return "answered " + NetRemoteTOD(@"\\" + a, out p); });
        yield return w("whether a folder is there, by Windows' shell", 40, a => "answered " + PathIsDirectory(@"\\" + a + @"\x"));
        yield return w("on purpose, by the device itself", 40, a => open(@"\\?\GLOBALROOT\Device\Mup\" + a + @"\x"));
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Net { public int scope, kind, show, usage; public string local, remote, about, provider; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Use { public string local, remote, password; public int status, kind, open, used; }
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetAddConnection2(ref Net r, string password, string user, int flags);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUseAdd(string server, int level, ref Use b, out int bad);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareEnum(string server, int level, out IntPtr p, int size, out int got, out int all, ref int at);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetUserEnum(string server, int level, int filter, out IntPtr p, int size, out int got, out int all, ref int at);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetServerGetInfo(string server, int level, out IntPtr p);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetRemoteTOD(string server, out IntPtr p);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int PathIsDirectory(string path);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr with, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeHandle h, byte[] b, int size, out int n, IntPtr o);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegConnectRegistry(string machine, IntPtr root, out IntPtr k);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManager(string machine, string database, int access);
}
