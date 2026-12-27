param($Out)
$t = Get-Content .\windows\test\ui.ps1 -Raw -Encoding UTF8; $t = $t.Substring(0, $t.IndexOf('function NativeApp'))
$t += @'
Add-Type 'using System; using System.Text; using System.Runtime.InteropServices; public static class T { public delegate bool E(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, E e, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); public struct R { public int L, T, Ri, B; } [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  public static string Tree(IntPtr p) { var o = new StringBuilder("front " + GetForegroundWindow() + " main " + p + "\n"); EnumChildWindows(p, (h, l) => { var s = new StringBuilder(99); GetClassName(h, s, 99); R r; GetWindowRect(h, out r); o.AppendLine("  " + h + " " + s + " visible " + IsWindowVisible(h) + " " + r.L + "," + r.T + " " + (r.Ri - r.L) + "x" + (r.B - r.T) + " style " + GetWindowLong(h, -16).ToString("x")); return true; }, IntPtr.Zero); return o.ToString(); } }'

foreach ($mode in 0, 1, 2, 3, 4, 5, 6) {
  $env:CAGE_TRY = "$mode"; Set-Content "$D\gate" 'open' -NoNewline; Set-Content "$D\slow" '3' -NoNewline; Open 'Claude Cage'; $null = Soon { Shown 'Claude Cage is ready' } 40; Press 'Open Desktop'; $ok = Soon { Front; Painted } 7; Write-Host "MODE $mode painted $ok"
  $script:proc.Refresh(); Write-Host ([T]::Tree($script:proc.MainWindowHandle)); Shot "mode-$mode"; $null = $script:proc.CloseMainWindow(); if (-not $script:proc.WaitForExit(6000)) { $script:proc.Kill() }; Start-Sleep 1
}
Stop-Process $web.Id -Force; exit 0
'@
[IO.File]::WriteAllText("$PWD\windows\test\tmp.ps1", $t, (New-Object Text.UTF8Encoding $true)); .\windows\test\tmp.ps1 -Out $Out
