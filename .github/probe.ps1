param($Out)
$ErrorActionPreference = 'Continue'; New-Item -ItemType Directory -Force $Out | Out-Null; $home_ = "$env:LOCALAPPDATA\ClaudeCage"; $cage = "$home_\app\claudecage.exe"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing; $any = [Windows.Automation.AutomationElement]; $deep = [Windows.Automation.TreeScope]::Descendants
function Is($p, $v) { New-Object Windows.Automation.PropertyCondition $p, $v }
function Shot($name) { $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $i.Save("$Out\$name.jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $g.Dispose(); $i.Dispose() }
$box = & $cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage
& $cage docker exec -d -u abc $box bash -c 'export DISPLAY=:1 XAUTHORITY=/config/.XDG/Xauthority XDG_RUNTIME_DIR=/config/.XDG DBUS_SESSION_BUS_ADDRESS=unix:path=/config/.XDG/bus; . /usr/local/lib/cage/clean-env; exec xfce4-terminal --maximize'
foreach ($round in 1..3) {
  "`n===== round $round"; $w = [Diagnostics.Stopwatch]::StartNew(); $p = Start-Process "$home_\app\Claude Cage.exe" -PassThru; $last = ''; $pressed = 0; $quiet = 0
  while ($w.Elapsed.TotalSeconds -lt 75) {
    Start-Sleep -Milliseconds 250; $p.Refresh(); if ($p.HasExited) { 'it ended'; break }; if ($p.MainWindowHandle -eq 0) { continue }
    try { $top = $any::FromHandle($p.MainWindowHandle); $texts = @($top.FindAll($deep, (New-Object Windows.Automation.AndCondition (Is $any::ClassNameProperty 'TextBlock'), (Is $any::IsOffscreenProperty $false))) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -and $_ -notin 'Desktop', 'View', 'Help', 'Protected', 'Locked' }) } catch { continue }
    $now = ($texts | Select-Object -First 3) -join ' / '; if ($now -ne $last) { "{0,7} ms  {1}   (web views: {2})" -f $w.ElapsedMilliseconds, $now, @(Get-Process msedgewebview2 -ErrorAction SilentlyContinue).Count; $last = $now }
    if (-not $pressed) { $b = $top.FindFirst($deep, (New-Object Windows.Automation.AndCondition (Is $any::NameProperty 'Open Desktop'), (Is $any::IsOffscreenProperty $false), (Is $any::ControlTypeProperty ([Windows.Automation.ControlType]::Button)))); if ($b) { $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); $pressed = $w.ElapsedMilliseconds; "{0,7} ms  pressed" -f $pressed } }
    elseif ($now.Trim(' /') -eq '') { if (++$quiet -gt 8) { break } } else { $quiet = 0 }
  }
  "{0,7} ms  done" -f $w.ElapsedMilliseconds; Shot "round-$round"; $null = $p.CloseMainWindow(); if (-not $p.WaitForExit(9000)) { 'had to be stopped'; $p.Kill() }; Start-Sleep 2
}
"`nwindow.log"; Get-Content "$home_\window.log" -ErrorAction SilentlyContinue; "`nengine.log"; Get-Content "$home_\engine.log" -ErrorAction SilentlyContinue | Select-Object -Last 15
