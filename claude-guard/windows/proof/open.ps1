# Which ways to a drive Windows lets this account take: places.txt has one in each line. Part of test.ps1
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Opens {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string n, uint access, int share, IntPtr s, int how, int flags, IntPtr t);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(IntPtr h, byte[] to, int size, out int got, IntPtr o);
    [DllImport("ntdll.dll")] static extern int RtlGetLastNtStatus();
    // 0: nothing but the name; 80: what kind of thing it is; 100001: what is in it. And of a drive itself, whether its first block can be read, past all files
    // (only whether: nothing of it is printed)
    public static string Try(string path) {
        string all = ""; foreach (uint access in new uint[] { 0, 0x80, 0x100001 }) { IntPtr h = CreateFile(path, access, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero); int e = Marshal.GetLastWin32Error(), s = RtlGetLastNtStatus(); if (h == (IntPtr)(-1)) all += " " + access.ToString("x") + ":no(" + e + "," + s.ToString("x") + ")"; else { string read = ""; if (access == 0x100001 && path.StartsWith("\\\\.\\")) { var b = new byte[4096]; int got; read = ReadFile(h, b, 4096, out got, IntPtr.Zero) ? ",read" : ",unread(" + Marshal.GetLastWin32Error() + ")"; } CloseHandle(h); all += " " + access.ToString("x") + ":yes" + read; } }
        return all;
    }
}
'@
foreach ($p in Get-Content "$PSScriptRoot\places.txt") { "OPEN $p $([Opens]::Try($p))" }
