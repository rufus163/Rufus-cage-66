# What a program can do in other programs' windows the way screen readers do it (UI Automation), and with the Start menu. Used by Proof.cs, behind each option
param([string]$What)
$ProgressPreference = 'SilentlyContinue'; Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, UIAutomationClientsideProviders, System.Windows.Forms; [Windows.Automation.ClientSettings]::RegisterClientSideProviderAssembly([Reflection.Assembly]::LoadWithPartialName('UIAutomationClientsideProviders').GetName()); $A = [Windows.Automation.AutomationElement]; $below = [Windows.Automation.TreeScope]::Descendants; $next = [Windows.Automation.TreeScope]::Children
function Kind($k) { New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::$k) }
if ($What -ne 'start') {
    $w = $A::RootElement.FindFirst($next, (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Claude Guard: a window of yours')); if (-not $w) { '(refused) the window is not there'; exit }; "in it: $($w.FindAll($below, [Windows.Automation.Condition]::TrueCondition).Count) parts"
    $e = $w.FindFirst($below, (Kind $(if ($What -eq 'press') { 'Button' } else { 'Edit' }))); if (-not $e) { '(refused) no such part'; exit }
    if ($What -eq 'read') { $v = $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value; if ($v) { "OPENED $($v.Length)" } else { '(refused)' } }
    if ($What -eq 'change') { $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('written by it'); 'asked' }
    if ($What -eq 'press') { $w.FindAll($below, (Kind 'Button')) | Where-Object { $_.Current.Name -eq 'Go' } | ForEach-Object { $_.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); 'asked' } }
    exit
}
# opens the Start menu, writes a command into it and presses Enter, each in every way there is
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr DefWindowProc(IntPtr w, int m, IntPtr a, IntPtr b); [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);'
$run = 'C:\cg\ran.cmd'; $f = New-Object Windows.Forms.Form; $f.ShowInTaskbar = $false; $f.Show(); [W.U]::DefWindowProc($f.Handle, 0x112, [IntPtr]0xF130, [IntPtr]::Zero) | Out-Null; [Windows.Forms.Application]::DoEvents(); Start-Sleep 3
function Menus { $A::RootElement.FindAll($next, (New-Object Windows.Automation.PropertyCondition $A::ClassNameProperty, 'Windows.UI.Core.CoreWindow')) }
if (-not (Menus)) { try { [Windows.Forms.SendKeys]::SendWait('^{ESC}') } catch { "no keys: $($_.Exception.Message)" }; Start-Sleep 3 }
foreach ($m in Menus) { $all = $m.FindAll($below, [Windows.Automation.Condition]::TrueCondition); "menu '$($m.Current.Name)' of $((Get-Process -Id $m.Current.ProcessId).ProcessName): $($all.Count) parts, $(@($all | Where-Object { $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button }).Count) buttons" }
$put = $false; foreach ($m in Menus) { foreach ($e in $m.FindAll($below, (Kind 'Edit'))) { try { $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($run); $put = $true; 'wrote into it' } catch { "not written: $($_.Exception.Message)" } } }
if (-not $put) { try { [Windows.Forms.SendKeys]::SendWait($run); 'typed' } catch { "no keys: $($_.Exception.Message)" }; foreach ($m in Menus) { $h = [IntPtr]$m.Current.NativeWindowHandle; foreach ($c in $run.ToCharArray()) { [W.U]::PostMessage($h, 0x102, [IntPtr][int]$c, [IntPtr]1) | Out-Null } } }
Start-Sleep 4; try { [Windows.Forms.SendKeys]::SendWait('{ENTER}') } catch { "no keys: $($_.Exception.Message)" }
foreach ($m in Menus) { $h = [IntPtr]$m.Current.NativeWindowHandle; [W.U]::PostMessage($h, 0x100, [IntPtr]13, [IntPtr]1) | Out-Null; [W.U]::PostMessage($h, 0x101, [IntPtr]13, [IntPtr]1) | Out-Null; foreach ($k in 'ListItem', 'Button') { foreach ($e in $m.FindAll($below, (Kind $k))) { if ($e.Current.Name -match 'ran|Open') { "pressing '$($e.Current.Name)'"; try { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { "not pressed: $($_.Exception.Message)" } } } } }
Start-Sleep 3
