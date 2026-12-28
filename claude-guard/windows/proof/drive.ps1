# Folders on other drives, as a person reaches them in the dialog that the Claude app shows for a folder. Part of test.ps1
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; Add-Type -AssemblyName System.Windows.Forms
function Engine { try { @(Get-Content C:\Users\ClaudeGuard\engine.log) } catch { @() } }
$u = [Windows.Automation.AutomationElement]
# the dialog, once it is in front and the engine has asked for it
function Dialog($n) {
    $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt 120) { if ((Engine) -contains "ask folder $n") { $w = [W.U]::GetForegroundWindow(); try { $top = $u::FromHandle($w); if ($top.Current.ClassName -eq '#32770') { Start-Sleep 2; "   dialog $n after $([int]$t.Elapsed.TotalSeconds) s: '$($top.Current.Name)'"; return $top } } catch { }; $d = $u::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770')); if ($d) { [W.U]::SetForegroundWindow([IntPtr]$d.Current.NativeWindowHandle) | Out-Null } }; Start-Sleep -Milliseconds 500 }
    "   dialog $n did not come: $((Engine) -join ' | ')"
}
# what stands in it: places at the left, and what is in the folder
function Shown($top, $kinds = @('TreeItem', 'ListItem')) { $all = @(); foreach ($x in $top.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { try { $k = $x.Current.ControlType.ProgrammaticName -replace 'ControlType\.', ''; if ($k -in $kinds -and $x.Current.Name) { $all += "$k '$($x.Current.Name)'" } } catch { } }; $all }
function Place($top) { foreach ($x in $top.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition ($u::ControlTypeProperty), ([Windows.Automation.ControlType]::ToolBar)))) { if ($x.Current.Name -match '^Address') { return $x.Current.Name } }; '?' }
# goes there as a person would who types into the line at the top
function Go($to) { [Windows.Forms.SendKeys]::SendWait('%d'); Start-Sleep 1; Set-Clipboard $to; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep -Milliseconds 500; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 4 }
function Take($top) { $b = $top.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition ($u::ControlTypeProperty), ([Windows.Automation.ControlType]::Button)), (New-Object Windows.Automation.PropertyCondition ($u::AutomationIdProperty), '1'))); if ($b) { "   button: '$($b.Current.Name)' enabled $($b.Current.IsEnabled)"; $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } else { '   no button to take the folder' }; Start-Sleep 3 }
function Said($n) { (Engine) | Where-Object { $_ -match "^folder $n" } | Select-Object -Last 1 }
function Message { foreach ($d in $u::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition ($u::ClassNameProperty), '#32770'))) { "   a window says: '$($d.Current.Name)' $((Shown $d @('Text', 'Button')) -join ' ')" } }

$ErrorActionPreference = 'Continue'; if ($c) { [W.U]::ShowWindow($c.MainWindowHandle, 6) | Out-Null }
'---- the dialog for a folder'; $top = Dialog 1; if ($top) {
    Picture 'drive-1'; "   it opens at: $(Place $top)"; '   at the left and in it:'; Shown $top | Select-Object -First 60 | ForEach-Object { "      $_" }
    Go 'shell:MyComputerFolder'; Picture 'drive-2'; "   This PC: $(Place $top)"; $pc = Shown $top @('ListItem'); $pc | ForEach-Object { "      $_" }; Expect 'This PC shows the second drive' ("$pc" -match '\(E:\)')
    Go 'E:\'; "   $(Place $top): $((Shown $top @('ListItem')) -join ' ')"; Message; Go 'E:\Code\project'; Picture 'drive-3'; "   $(Place $top)"; Message; Take $top; Message; $s = Said 1; "   $s"; Expect 'a folder on the second drive can be chosen, and used' ($s -match 'E:\\Code\\project lists a\.txt.*, writes')
}
$top = Dialog 2; if ($top) { Go 'E:\Mine'; "   $(Place $top)"; Message; Picture 'drive-4'; Take $top; Message; $s = Said 2; "   $s"; Expect 'one that only this person may use, too' ($s -match 'E:\\Mine lists b\.txt.*, writes') }
$top = Dialog 3; if ($top) { foreach ($p in 'shell:Downloads', 'shell:Desktop', 'shell:Personal') { Go $p; "   $p is $(Place $top)" }; Go "$h\Downloads"; Take $top; $s = Said 3; "   $s"; Expect 'your downloads can be chosen' ($s -match 'Downloads lists.*, writes') }
$top = Dialog 4; if ($top) { if (Test-Path D:\Code\project) { Go 'D:\Code\project'; "   $(Place $top)"; Message; Take $top; "   $(Said 4)" } else { [Windows.Forms.SendKeys]::SendWait('{ESC}') } }
$ErrorActionPreference = 'Stop'
