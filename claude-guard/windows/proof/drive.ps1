# Folders on other drives, as a person reaches them in the dialog that the Claude app shows for a folder. Part of test.ps1
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; Add-Type -AssemblyName System.Windows.Forms; . "$here\proof\dialog.ps1"
function Engine { @(Get-Content C:\Users\ClaudeGuard\engine.log -ErrorAction SilentlyContinue) }
$u = [Windows.Automation.AutomationElement]
# the dialog, once the engine has asked for it. Nothing but the dialog comes back
function Dialog($n, $log = { Engine }) {
    $is = New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'; $there = $null; $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt 120) {
        if ((& $log) -contains "ask folder $n") { if (-not $there) { $from = Now; $there = [Dlg]::Wait(@('electron'), 15000); $at = (& $log) | Where-Object { $_ -match "^asked $n " } | Select-Object -Last 1; $asked = [long]("$at 0 0" -split ' ')[2]; if ($there[1] -and $there[0] - $from -lt 30) { Write-Host "   dialog $n was there when it was looked for, $($there[0] - $asked) ms after the app asked" } elseif ($there[1]) { Write-Host "   dialog $n there $($there[0] - $asked) ms after the app asked, answers after $($there[1] - $asked) ms" } else { Write-Host "   dialog $n not there 15 s after the app asked ($($there -join ' '))" } }; foreach ($w in $u::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
            # other programs have such windows too: the test PC shows one of its own. And the dialog belongs to the engine's window, so it stands below that one
            try { if ((Get-Process -Id $w.Current.ProcessId).Name -ne 'electron') { continue }; $d = if ($w.Current.ClassName -eq '#32770') { $w } else { $w.FindFirst('Children', $is) } } catch { continue }
            if ($d) { [W.U]::SetForegroundWindow([IntPtr]$d.Current.NativeWindowHandle) | Out-Null; $ms = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); $at = (& $log) | Where-Object { $_ -match "^asked $n " } | Select-Object -Last 1; Write-Host "   dialog $n after $([int]$t.Elapsed.TotalSeconds) s, $($ms - [long]("$at 0" -split ' ')[2]) ms after the app asked: '$($d.Current.Name)'"; return $d } } }
        if ($t.Elapsed.TotalSeconds -gt 40 -and $script:dumped -ne $n) { $script:dumped = $n; $cdb = "C:\Program Files (x86)\Windows Kits\10\Debuggers\$(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' })\cdb.exe"; New-Item -ItemType Directory -Force C:\dumps | Out-Null
            foreach ($p in Get-CimInstance Win32_Process -Filter "Name='electron.exe'" | Where-Object { $_.CommandLine -notmatch '--type=' }) { Write-Host "   written down: $($p.ProcessId), started $($p.CreationDate), $($p.CommandLine)"; & $cdb -pv -p $p.ProcessId -c ".dump /o /m C:\dumps\drive-$n-$($p.ProcessId).dmp; q" | Out-Null }; Picture "drive-hang-$n" }
        Start-Sleep -Milliseconds 100 }
    Write-Host "   dialog $n did not come: $((& $log) -join ' | ')"; $script:bad++; Write-Host "  FAIL  the dialog for folder $n comes"
}
# what stands in it: places at the left, and what is in the folder
function Shown($top, $kinds = @('TreeItem', 'ListItem')) { $all = @(); foreach ($x in $top.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { try { $k = $x.Current.ControlType.ProgrammaticName -replace 'ControlType\.', ''; if ($k -in $kinds -and $x.Current.Name) { $all += "$k '$($x.Current.Name)'" } } catch { } }; $all }
function Said($n) { (Engine) | Where-Object { $_ -match "^folder $n" } | Select-Object -Last 1 }
function Message { foreach ($d in $u::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'))) { "   a window says: '$($d.Current.Name)' $((Shown $d @('Text', 'Button')) -join ' ')" } }

$ErrorActionPreference = 'Continue'; if ($c) { [W.U]::ShowWindow($c.MainWindowHandle, 6) | Out-Null }
# types the folder into the line at the bottom, where a new dialog has its caret. Enter leads into that folder, and the button takes it: pressed with the mouse, as a person would
Add-Type -Namespace W -Name D -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr dialog, int id); [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);'
function Choose($top, $n, $path) {
    $w = [IntPtr]$top.Current.NativeWindowHandle; [W.U]::SetForegroundWindow($w) | Out-Null; Start-Sleep 1; Set-Clipboard $path; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 3; Picture "drive-$n"
    Press $w $n
}
function Press($w, $n) {
    if (-not (Said $n)) { $b = [W.D]::GetDlgItem($w, 1); $r = New-Object int[] 4; if ($b -ne [IntPtr]::Zero -and [W.U]::GetWindowRect($b, $r)) { [W.U]::SetCursorPos([int](($r[0] + $r[2]) / 2), [int](($r[1] + $r[3]) / 2)) | Out-Null; Start-Sleep -Milliseconds 400; [W.U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [W.U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 3 } else { '   the button to take the folder was not found' } }
    if (-not (Said $n)) { '   the mouse did not do it: the button is pressed by a message'; [W.D]::PostMessage($w, 0x111, [IntPtr]1, [IntPtr]::Zero) | Out-Null; Start-Sleep 3 }
    if (-not (Said $n)) { Picture "drive-$n-not"; Message }
}
function Away($n) { foreach ($i in 1..3) { if (-not (Said $n)) { [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 2 } } }
# the dialog for a file first, as the first one of all takes longest. Each is closed again
function Picks($label, $log) { [Dlg]::Any = $false; foreach ($n in 1..3) { for ($i = 0; $i -lt 600 -and -not ($at = (& $log) | Where-Object { $_ -match "^pick $n " } | Select-Object -Last 1); $i++) { Start-Sleep -Milliseconds 100 }; if (-not $at) { "   it did not ask for file $n"; return }; Timed @('electron') "$label, file $n" ([long]($at -split ' ')[2]); [Dlg]::Cancel(@('electron')); Start-Sleep -Milliseconds 800 } }
'---- the dialog for a file, as for attaching one'; Picks 'behind the wall' { Engine }
'---- the dialog for a folder, in a program that may see the screen as the Claude app may'; $top = Dialog 1; if ($top) {
    $id = $top.Current.ProcessId; "   it belongs to $((Get-Process -Id $id).Name) of $((Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Invoke-CimMethod -MethodName GetOwner).User)"; Start-Sleep 4; $in = @(Shown $top @('TreeItem', 'ListItem', 'Edit', 'Button')); "   in it: $($in.Count) things, such as $(($in | Select-Object -First 6) -join ', ')"
    Expect 'the dialog for a folder comes with what belongs in it. Whether it is drawn, the picture shows' ($in.Count -gt 5); Choose $top 1 'D:\Code\project'; $s = Said 1; "   $s"; Expect 'a folder on another drive can be chosen, and used' ($s -match 'D:\\Code\\project lists a\.txt.*, writes'); Away 1
}
$top = Dialog 2; if ($top) { Start-Sleep 3; Choose $top 2 'D:\Mine'; $s = Said 2; "   $s"; Expect 'one there that only this person may use, too' ($s -match 'D:\\Mine lists b\.txt.*, writes'); Away 2 }
$top = Dialog 3; if ($top) { Start-Sleep 3; Choose $top 3 "$h\Downloads"; $s = Said 3; "   $s"; Expect 'your downloads can be chosen' ($s -match 'Downloads lists.*, writes'); Away 3 }
$top = Dialog 4; if ($top) { Start-Sleep 3; Choose $top 4 'E:\Code\project'; $s = Said 4; "   $s"; Expect 'and a folder on a drive that was made as a virtual disk' ($s -match 'E:\\Code\\project lists .*a\.txt.*, writes'); Away 4 }
$top = Dialog 5; if ($top) { Start-Sleep 3
    # as with the mouse: into the folder above, and then a double click on one in it
    Set-Clipboard $h; [W.U]::SetForegroundWindow([IntPtr]$top.Current.NativeWindowHandle) | Out-Null; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 3; $was_ = @(Shown $top @('ListItem')); $x = $top.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), 'UIItem'), (New-Object Windows.Automation.PropertyCondition ($u::NameProperty), '.cargo')))
    if ($x) { $r = $x.Current.BoundingRectangle; [W.U]::SetCursorPos([int]($r.X + 40), [int]($r.Y + $r.Height / 2)) | Out-Null; Start-Sleep -Milliseconds 400; foreach ($i in 1, 2) { [W.U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [W.U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60 }; Start-Sleep 3; $is_ = @(Shown $top @('ListItem')); Picture 'drive-double'; "   before: $($was_ -join ', ')"; "   after: $($is_ -join ', ')"; Expect 'a double click on a folder goes into it, in the dialog' (($was_ -match "'\.cargo'") -and -not ($is_ -match "'\.cargo'") -and -not (Said 5)) } else { "   the folder was not found in the dialog: $($was_ -join ', ')" }
    Press ([IntPtr]$top.Current.NativeWindowHandle) 5; $s = Said 5; "   $s"; Expect 'and the button takes the folder one is in' ($s -match '\\\.cargo lists .*, writes'); Away 5 }
'---- the same dialogs without the wall'; Remove-Item "$h\engine.log" -ErrorAction SilentlyContinue; [Normal]::Run('C:\electron\electron.exe C:\electron\engine pick', 'C:\', 0) | Out-Null; Picks 'without' { @(Get-Content "$h\engine.log" -ErrorAction SilentlyContinue) }; Start-Sleep 3; Remove-Item "$h\engine.log" -ErrorAction SilentlyContinue; $free = [Normal]::Run('C:\electron\electron.exe C:\electron\engine folder', 'C:\', 0); $top = Dialog 1 { @(Get-Content "$h\engine.log" -ErrorAction SilentlyContinue) }
if ($top) { Start-Sleep 4; Picture 'drive-5'; $in = @(Shown $top @('TreeItem', 'ListItem', 'Edit', 'Button')); Expect "there it comes as well, so the test proves something: $($in.Count) things in it" ($in.Count -gt 5) }; Get-CimInstance Win32_Process -Filter "Name='electron.exe'" | Where-Object { (Invoke-CimMethod -InputObject $_ -MethodName GetOwner -ErrorAction SilentlyContinue).User -ne 'ClaudeGuard' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
'---- what a dialog waited for'; Waited
$ErrorActionPreference = 'Stop'
