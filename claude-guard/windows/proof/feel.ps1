# What Claude's app asks Windows for: a notification, a folder in Explorer, a link. Part of proof.ps1 -Option feel
param([string]$What)
"as $(whoami /groups | Select-String 'Mandatory|INTERACTIVE|CONSOLE' | ForEach-Object { ($_ -split '\s{2,}')[0].Trim() })"
function Said($name, [scriptblock]$f) { try { $r = & $f; "${name}: done $r" } catch { "${name}: $($_.Exception.Message -replace '\s+', ' ')" } }
if ($What -eq 'toast') { & "$PSScriptRoot\toast.ps1"; "services: $((Get-Service WpnService, 'WpnUserService*' -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name) $($_.Status)" }) -join ', ')"; Start-Sleep 2 }
if ($What -eq 'folder') { Said 'explorer.exe with a folder' { & explorer.exe C:\cg\ran; Start-Sleep 6 }; "own explorer: $(@(Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" -ErrorAction SilentlyContinue).Count)" }
if ($What -eq 'select') { Add-Type -Namespace S -Name H -MemberDefinition '[DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr ILCreateFromPath(string p); [DllImport("shell32.dll")] public static extern int SHOpenFolderAndSelectItems(IntPtr f, uint n, IntPtr[] i, uint x); [DllImport("ole32.dll")] public static extern int CoInitialize(IntPtr p);'; Said 'the folder with a file marked in it' { [S.H]::CoInitialize([IntPtr]::Zero) | Out-Null; '{0:X}' -f [S.H]::SHOpenFolderAndSelectItems([S.H]::ILCreateFromPath('C:\cg\ran.cmd'), 0, $null, 0); Start-Sleep 6 } }
if ($What -eq 'shell') { Said 'the folder, opened as the app does' { Start-Process C:\cg\ran; Start-Sleep 6 } }
if ($What -eq 'link') { Said 'a link' { Start-Process 'http://127.0.0.1:1/'; Start-Sleep 5 } }
if ($What -eq 'reach') {
    # which programs of Windows answer, of all that are registered: found by asking each
    Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices; using System.Threading;
public static class C { [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid c, IntPtr o, int how, ref Guid i, out IntPtr p);
  public static int Ask(string id) { int rc = -1; var t = new Thread(() => { try { var c = new Guid(id); var i = new Guid("00000000-0000-0000-C000-000000000046"); IntPtr p; rc = CoCreateInstance(ref c, IntPtr.Zero, 4, ref i, out p); } catch (Exception) { } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.MTA); t.Start(); return t.Join(1500) ? rc : -2; } }
"@
    $app = @{}; $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Classes\CLSID'); $all = foreach ($n in $k.GetSubKeyNames()) { try { $c = $k.OpenSubKey($n); $a = $c.GetValue('AppID'); $s = $c.OpenSubKey('LocalServer32'); if ($a -or $s) { [pscustomobject]@{ Id = $n; App = "$a"; Name = "$($c.GetValue(''))" } } } catch { } }
    $t = [Diagnostics.Stopwatch]::StartNew(); $yes = @(); $asked = 0; $codes = @{}; foreach ($g in $all | Group-Object { if ($_.App) { $_.App } else { $_.Id } }) { if ($t.Elapsed.TotalSeconds -gt 70) { break }; foreach ($x in $g.Group | Select-Object -First 2) { $asked++; $rc = [C]::Ask($x.Id); $h = '{0:X8}' -f $rc; $codes[$h] = 1 + $codes[$h]; if ($rc -eq 0) { $s = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SOFTWARE\Classes\AppID\$($x.App)"); $yes += "$($x.Name) [$(if ($s) { $s.GetValue('LocalService') })] $($x.Id)" } } }
    "asked $asked of $(@($all).Count) in $([int]$t.Elapsed.TotalSeconds) s: $(($codes.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "$($_.Key) x$($_.Value)" }) -join ', ')"; "ANSWER ($($yes.Count)): $($yes -join ' | ')"
    Said 'WMI' { (Get-WmiObject Win32_OperatingSystem -ErrorAction Stop).Caption }; Said 'WMI starts a program' { ([wmiclass]'Win32_Process').Create('cmd /c exit').ReturnValue }; Said 'planned tasks' { $s = New-Object -ComObject Schedule.Service; $s.Connect(); $s.Connected }; Said 'downloads' { Import-Module BitsTransfer; @(Get-BitsTransfer -ErrorAction Stop).Count }; Said 'your Explorer' { @((New-Object -ComObject Shell.Application).Windows()).Count }
}
if ($What -eq 'dialog') {
    . "$PSScriptRoot\dialog.ps1"; Add-Type -AssemblyName System.Windows.Forms; $all = foreach ($i in 1..5) { $o = New-Object Windows.Forms.OpenFileDialog; $o.InitialDirectory = 'C:\cg\many'; $t = [Dlg]::Later('powershell', 15000); $from = Now; $o.ShowDialog() | Out-Null; $t.Join(); $g = [Dlg]::Got; if ($g[1]) { "$($g[0] - $from)/$($g[1] - $from)" } else { 'none' }; Start-Sleep -Milliseconds 700 }
    "DIALOG, ms until it is there / answers, five times: $($all -join '  ')"
}

if ($What -match '^verb') {
    Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Sh { [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Info { public int size, mask; public IntPtr w; public string verb, file, args, folder; public int show; public IntPtr app, list; public string kind; public IntPtr key; public int hot; public IntPtr icon, process; }
  [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref Info i); [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b); public static void Changed() { SHChangeNotify(0x8000000, 0, IntPtr.Zero, IntPtr.Zero); }
  public static int Open(string file, string verb) { var i = new Info { mask = 0x500, verb = verb == "" ? null : verb, file = file, show = 1 }; i.size = Marshal.SizeOf(typeof(Info)); return ShellExecuteEx(ref i) ? 0 : Marshal.GetLastWin32Error(); } }
"@
    $seen = 'C:\cg\ran\seen.txt'; function Set_($kinds, $words, $delegate) { foreach ($k in 'Directory', 'Drive', 'Folder') { Remove-Item "HKCU:\Software\Classes\$k" -Recurse -Force -ErrorAction SilentlyContinue }; foreach ($k in $kinds) { foreach ($v in $words) { $p = "HKCU:\Software\Classes\$k\shell\$v\command"; New-Item -Force $p | Out-Null; Set-ItemProperty $p '(default)' 'cmd /c echo %1>>C:\cg\ran\seen.txt'; if ($delegate) { New-ItemProperty $p DelegateExecute -Value '' | Out-Null } } }; [Sh]::Changed(); Start-Sleep -Milliseconds 500 }
    if ($What -eq 'verb') { foreach ($s in @(@('nothing set', @(), @(), $false), @('Directory: open', @('Directory'), @('open'), $true), @('Directory: open, explore', @('Directory'), @('open', 'explore'), $true), @('Folder: open, explore', @('Folder'), @('open', 'explore'), $true), @('both: open, explore', @('Directory', 'Folder'), @('open', 'explore'), $true), @('both, without the delegate', @('Directory', 'Folder'), @('open', 'explore'), $false))) {
        Set_ $s[1] $s[2] $s[3]; $r = foreach ($v in '', 'open', 'explore') { Remove-Item $seen -ErrorAction SilentlyContinue; $o = powershell -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath "verb-$v"; Start-Sleep -Milliseconds 700; "$(if ($v) { $v } else { 'none' }): $($o | Select-Object -Last 1)$(if (Test-Path $seen) { ', OURS' })" }; "WORDS $($s[0]): $($r -join ' | ')" } } else { "error $([Sh]::Open('C:\cg\many', $What.Substring(5)))" }
}
