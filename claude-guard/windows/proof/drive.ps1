# Folders on other drives, as a person reaches them in the dialog that the Claude app shows for a folder. Part of test.ps1
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; Add-Type -AssemblyName System.Windows.Forms
function Engine { @(Get-Content C:\Users\ClaudeGuard\engine.log -ErrorAction SilentlyContinue) }
$u = [Windows.Automation.AutomationElement]
# the dialog, once the engine has asked for it. Nothing but the dialog comes back
function Dialog($n, $log = { Engine }) {
    $is = New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'; $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt 120) {
        if ((& $log) -contains "ask folder $n") { foreach ($w in $u::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
            # other programs have such windows too: the test PC shows one of its own. And the dialog belongs to the engine's window, so it stands below that one
            try { if ((Get-Process -Id $w.Current.ProcessId).Name -ne 'electron') { continue }; $d = if ($w.Current.ClassName -eq '#32770') { $w } else { $w.FindFirst('Children', $is) } } catch { continue }
            if ($d) { [W.U]::SetForegroundWindow([IntPtr]$d.Current.NativeWindowHandle) | Out-Null; Write-Host "   dialog $n after $([int]$t.Elapsed.TotalSeconds) s: '$($d.Current.Name)'"; return $d } } }
        Start-Sleep -Milliseconds 500 }
    Write-Host "   dialog $n did not come: $((& $log) -join ' | ')"; $script:bad++; Write-Host "  FAIL  the dialog for folder $n comes"
}
# what stands in it: places at the left, and what is in the folder
function Shown($top, $kinds = @('TreeItem', 'ListItem')) { $all = @(); foreach ($x in $top.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { try { $k = $x.Current.ControlType.ProgrammaticName -replace 'ControlType\.', ''; if ($k -in $kinds -and $x.Current.Name) { $all += "$k '$($x.Current.Name)'" } } catch { } }; $all }
function Said($n) { (Engine) | Where-Object { $_ -match "^folder $n" } | Select-Object -Last 1 }
function Message { foreach ($d in $u::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'))) { "   a window says: '$($d.Current.Name)' $((Shown $d @('Text', 'Button')) -join ' ')" } }

$ErrorActionPreference = 'Continue'; if ($c) { [W.U]::ShowWindow($c.MainWindowHandle, 6) | Out-Null }
# types the folder into the line at the bottom, where a new dialog has its caret, and takes it with Enter: as a person would, and the dialog's buttons cannot be found otherwise
function Choose($top, $n, $path) {
    [W.U]::SetForegroundWindow([IntPtr]$top.Current.NativeWindowHandle) | Out-Null; Start-Sleep 1; Set-Clipboard $path; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep 1; Picture "drive-$n"; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 3
    if (-not (Said $n)) { [Windows.Forms.SendKeys]::SendWait('%s'); Start-Sleep 3 }; if (-not (Said $n)) { Picture "drive-$n-not"; Message }
}
function Away($n) { foreach ($i in 1..3) { if (-not (Said $n)) { [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 2 } } }
'---- the dialog for a folder, in a program that may see the screen as the Claude app may'; $top = Dialog 1; if ($top) {
    $id = $top.Current.ProcessId; "   it belongs to $((Get-Process -Id $id).Name) of $((Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Invoke-CimMethod -MethodName GetOwner).User)"; Start-Sleep 4; $in = @(Shown $top @('TreeItem', 'ListItem', 'Edit', 'Button')); "   in it: $($in.Count) things, such as $(($in | Select-Object -First 6) -join ', ')"
    Expect 'the dialog for a folder comes with what belongs in it. Whether it is drawn, the picture shows' ($in.Count -gt 5); Choose $top 1 'D:\Code\project'; $s = Said 1; "   $s"; Expect 'a folder on another drive can be chosen, and used' ($s -match 'D:\\Code\\project lists a\.txt.*, writes'); Away 1
}
$top = Dialog 2; if ($top) { Start-Sleep 3; Choose $top 2 'D:\Mine'; $s = Said 2; "   $s"; Expect 'one there that only this person may use, too' ($s -match 'D:\\Mine lists b\.txt.*, writes'); Away 2 }
$top = Dialog 3; if ($top) { Start-Sleep 3; Choose $top 3 "$h\Downloads"; $s = Said 3; "   $s"; Expect 'your downloads can be chosen' ($s -match 'Downloads lists.*, writes'); Away 3 }
$top = Dialog 4; if ($top) { Start-Sleep 3; Choose $top 4 'E:\Code\project'; $s = Said 4; "   $s"; Expect 'and a folder on a drive that was made as a virtual disk' ($s -match 'E:\\Code\\project lists a\.txt.*, writes'); Away 4 }
'---- the same dialog without the wall'; Remove-Item "$h\engine.log" -ErrorAction SilentlyContinue; $free = [Normal]::Run('C:\electron\electron.exe C:\electron\engine folder', 'C:\', 0); $top = Dialog 1 { @(Get-Content "$h\engine.log" -ErrorAction SilentlyContinue) }
if ($top) { Start-Sleep 4; Picture 'drive-5'; $in = @(Shown $top @('TreeItem', 'ListItem', 'Edit', 'Button')); Expect "there it comes as well, so the test proves something: $($in.Count) things in it" ($in.Count -gt 5) }; Get-CimInstance Win32_Process -Filter "Name='electron.exe'" | Where-Object { (Invoke-CimMethod -InputObject $_ -MethodName GetOwner -ErrorAction SilentlyContinue).User -ne 'ClaudeGuard' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
$ErrorActionPreference = 'Stop'
