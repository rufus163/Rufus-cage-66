# Folders on other drives, as a person reaches them in the dialog that the Claude app shows for a folder. Part of test.ps1
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; Add-Type -AssemblyName System.Windows.Forms
function Engine { @(Get-Content C:\Users\ClaudeGuard\engine.log -ErrorAction SilentlyContinue) }
$u = [Windows.Automation.AutomationElement]
# the dialog, once the engine has asked for it. Nothing but the dialog comes back
function Dialog($n, $log = { Engine }) {
    $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt 120) { if ((& $log) -contains "ask folder $n") { $w = [W.U]::GetForegroundWindow(); try { $top = $u::FromHandle($w); if ($top.Current.ClassName -eq '#32770') { Write-Host "   dialog $n after $([int]$t.Elapsed.TotalSeconds) s: '$($top.Current.Name)'"; return $top } } catch { }; $d = $u::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770')); if ($d) { [W.U]::SetForegroundWindow([IntPtr]$d.Current.NativeWindowHandle) | Out-Null } }; Start-Sleep -Milliseconds 500 }
    Write-Host "   dialog $n did not come: $((& $log) -join ' | ')"
}
# how long until the dialog has its button to take a folder, which comes with everything else in it. -1: not in that time
function Button($top) { try { foreach ($x in $top.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition ($u::NameProperty), 'Select Folder'))) { $o = $null; if ($x.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$o)) { return $x } } } catch { } }
function Ready($top, $seconds) { $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt $seconds) { if (Button $top) { return [Math]::Round($t.Elapsed.TotalSeconds, 1) }; Start-Sleep -Milliseconds 400 }; -1 }
# what the threads of a program wait for that have to do with the dialog
$cdb = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\Debuggers\*\cdb.exe', 'C:\Program Files\Windows Kits\10\Debuggers\*\cdb.exe' -ErrorAction SilentlyContinue | Where-Object { $_.Directory.Name -eq $(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }) } | Select-Object -First 1
function Stacks($id) {
    if (-not $cdb) { '      no debugger on this PC'; return }; $env:_NT_SYMBOL_PATH = 'srv*C:\sym*https://msdl.microsoft.com/download/symbols'
    $all = (& $cdb.FullName -pv -p $id -c '~*kn 70; q' 2>&1 | Out-String) -split '(?m)^(?=[\s.#]*\d+\s+Id: )'
    foreach ($x in $all) { if ($x -match 'comdlg32|explorerframe|windows_storage|shell32!|SHCORE!|DUI70|dui70') { $x -split "`r?`n" | Where-Object { $_ -match 'Id: |!' } | Select-Object -First 60 | ForEach-Object { '      ' + ($_ -replace '^(\s*[0-9a-f]+) [0-9a-f`]+ [0-9a-f`]+\s+', '$1 ').Trim() } } }
}
# what stands in it: places at the left, and what is in the folder
function Shown($top, $kinds = @('TreeItem', 'ListItem')) { $all = @(); foreach ($x in $top.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { try { $k = $x.Current.ControlType.ProgrammaticName -replace 'ControlType\.', ''; if ($k -in $kinds -and $x.Current.Name) { $all += "$k '$($x.Current.Name)'" } } catch { } }; $all }
function Place($top) { foreach ($x in $top.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition ($u::ControlTypeProperty), ([Windows.Automation.ControlType]::ToolBar)))) { if ($x.Current.Name -match '^Address') { return $x.Current.Name } }; '?' }
# goes there as a person would who types into the line at the top
function Go($to) { [Windows.Forms.SendKeys]::SendWait('%d'); Start-Sleep 1; Set-Clipboard $to; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep -Milliseconds 500; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 4 }
function Take($top) { $b = Button $top; if ($b) { "   button: '$($b.Current.Name)' enabled $($b.Current.IsEnabled)"; $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } else { '   no button to take the folder' }; Start-Sleep 3 }
function Said($n) { (Engine) | Where-Object { $_ -match "^folder $n" } | Select-Object -Last 1 }
function Message { foreach ($d in $u::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'))) { "   a window says: '$($d.Current.Name)' $((Shown $d @('Text', 'Button')) -join ' ')" } }

$ErrorActionPreference = 'Continue'; if ($c) { [W.U]::ShowWindow($c.MainWindowHandle, 6) | Out-Null }
# types the folder into the line at the bottom and takes it, which is the surest way for a test. A new dialog has its caret in that line
function Choose($top, $path) {
    [W.U]::SetForegroundWindow([IntPtr]$top.Current.NativeWindowHandle) | Out-Null; Start-Sleep -Milliseconds 600; $e = $null
    try { foreach ($x in $top.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition ($u::ControlTypeProperty), ([Windows.Automation.ControlType]::Edit)))) { if ($x.Current.Name -match '^Folder') { $e = $x } } } catch { }
    if ($e) { try { $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($path) } catch { "   could not put it into the line: $_"; $e = $null } }
    if (-not $e) { '   typed with the keyboard'; Set-Clipboard $path; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep -Milliseconds 600 }
    Start-Sleep 1; Take $top
}
function Away { foreach ($i in 1..3) { if ($u::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'))) { [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1 } } }
'---- the dialog for a folder, in a program that may see the screen as the Claude app may'; $top = Dialog 1; if ($top) {
    $id = $top.Current.ProcessId; "   it belongs to $((Get-Process -Id $id).Name) of $((Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Invoke-CimMethod -MethodName GetOwner).User)"; $t = Ready $top 60; Start-Sleep 2; Picture 'drive-1'
    if ($t -lt 0) { '   what it waits for:'; Stacks $id }; Expect "the dialog for a folder comes with all that is in it ($t s). Whether it is drawn, the picture shows" ($t -ge 0)
    '   in it:'; Shown $top @('TreeItem', 'ListItem', 'Edit', 'Button') | Select-Object -First 40 | ForEach-Object { "      $_" }
    Choose $top 'D:\Code\project'; Message; $s = Said 1; "   $s"; Expect 'a folder on another drive can be chosen, and used' ($s -match 'D:\\Code\\project lists a\.txt.*, writes'); Away
}
$top = Dialog 2; if ($top) { "   ready after $(Ready $top 60) s"; Choose $top 'D:\Mine'; Message; Picture 'drive-3'; $s = Said 2; "   $s"; Expect 'one there that only this person may use, too' ($s -match 'D:\\Mine lists b\.txt.*, writes'); Away }
$top = Dialog 3; if ($top) { "   ready after $(Ready $top 60) s"; Choose $top "$h\Downloads"; Message; $s = Said 3; "   $s"; Expect 'your downloads can be chosen' ($s -match 'Downloads lists.*, writes'); Away }
$top = Dialog 4; if ($top) { "   ready after $(Ready $top 60) s"; Choose $top 'E:\Code\project'; Message; Picture 'drive-4'; $s = Said 4; "   $s"; Expect 'and a folder on a drive that was made as a virtual disk' ($s -match 'E:\\Code\\project lists a\.txt.*, writes')
    if ($s -notmatch '^folder 4') { Go 'shell:MyComputerFolder'; Picture 'drive-2'; $pc = Shown $top @('ListItem'); "   This PC: $($pc -join ' ')" }; Away }
'---- the same dialog without the wall'; Remove-Item "$h\engine.log" -ErrorAction SilentlyContinue; $free = [Normal]::Run('C:\electron\electron.exe C:\electron\engine folder', 'C:\', 0); $top = Dialog 1 { @(Get-Content "$h\engine.log" -ErrorAction SilentlyContinue) }
if ($top) { $t = Ready $top 60; Start-Sleep 2; Picture 'drive-5'; Expect "there it comes with all that is in it, so the test proves something ($t s)" ($t -ge 0) }; Get-CimInstance Win32_Process -Filter "Name='electron.exe'" | Where-Object { (Invoke-CimMethod -InputObject $_ -MethodName GetOwner -ErrorAction SilentlyContinue).User -ne 'ClaudeGuard' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
$ErrorActionPreference = 'Stop'
