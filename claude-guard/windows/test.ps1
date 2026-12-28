# Uses the finished program as a person would, on a real Windows: only for test machines, as it changes the PC it runs on.
#   window   what the window looks like, with made-up PCs
#   refuse   no VPN, and one that lets out with the real address: Claude is not started
#   use      set up, look, confirm the VPN, start Claude, change the address, lose the VPN, remove: with a picture or a look from outside each time
#   signin   presses "Get started" in Claude, and hands a sign-in link back to it
param([string]$Exe, [string]$Out, [string]$Part)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; $here = $PSScriptRoot; New-Item -ItemType Directory -Force $Out | Out-Null; $env:PYTHONUTF8 = '1'; $script:bad = 0
function Expect($what, $yes) { if ($yes) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, IntPtr e); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, int[] r); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);'
function Picture($name) { $r = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $r.Width, $r.Height; $g = [Drawing.Graphics]::FromImage($b); try { $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $s = New-Object Drawing.Bitmap $b, 1280, ([int](1280 * $r.Height / $r.Width)); $s.Save("$Out\$name.jpg", [Drawing.Imaging.ImageFormat]::Jpeg) } catch { "no picture: $_" } }
Get-Process | Where-Object { $_.MainWindowHandle -ne 0 -and $_.ProcessName -match 'Terminal|hosted|SystemProperties' } | ForEach-Object { [W.U]::ShowWindow($_.MainWindowHandle, 6) | Out-Null }

if ($Part -eq 'window') {
    foreach ($d in 'setup', 'first --open', 'ready', 'ready --dark --open', 'red', 'busy', 'running', 'paused --dark', 'offline') { $p = Start-Process $Exe -ArgumentList "--demo=$d" -PassThru; for ($i = 0; $i -lt 40 -and $p.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 500; $p.Refresh() }; Start-Sleep 2; $p.Refresh(); Expect "the window opens ($d)" ($p.MainWindowHandle -ne 0); $r = New-Object int[] 4; [W.U]::GetWindowRect($p.MainWindowHandle, $r) | Out-Null; $b = New-Object Drawing.Bitmap ($r[2] - $r[0]), ($r[3] - $r[1]); [Drawing.Graphics]::FromImage($b).CopyFromScreen($r[0], $r[1], 0, 0, $b.Size); $b.Save("$Out\$($d -replace '\W+', '-').jpg", [Drawing.Imaging.ImageFormat]::Jpeg); Stop-Process $p -Force }
    exit $script:bad
}

# ---------- a home, a person and a VPN app, all made up ----------
$route = Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Sort-Object { $_.RouteMetric + $_.InterfaceMetric } | Select-Object -First 1; $card = $route.InterfaceAlias; Enable-NetAdapterBinding -Name $card -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue
netsh interface ipv6 add address "$card" 2001:db8:10:20:1a2b:3c4d:5e6f:7081/64 store=active | Out-Null
$h = $env:USERPROFILE; foreach ($f in '.ssh\id_ed25519', 'AppData\Roaming\Microsoft\Windows\PowerShell\PSReadLine\ConsoleHost_history.txt', '.git-credentials', '.aws\credentials', 'AppData\Local\Google\Chrome\User Data\Default\History', 'Documents\letter.txt', 'Projects\novel\one.txt') { if (-not (Test-Path -LiteralPath "$h\$f")) { New-Item -ItemType File -Force -Path "$h\$f" -Value 'made up' | Out-Null } }
New-Item -ItemType File -Force 'C:\My letters\secret.txt' -Value 'made up' | Out-Null; New-Item -ItemType File -Force 'C:\Work\shared\a.txt' -Value 'made up' | Out-Null; New-Item -ItemType File -Force 'C:\Work\mine\b.txt' -Value 'made up' | Out-Null
$log = 'C:\proxy.log'; function Vpn($on) { if ($on) { $script:vpn = Start-Process python -ArgumentList "`"$here\proof\proxy.py`" 7890 $log" -WindowStyle Hidden -PassThru; Start-Sleep 2 } else { Get-CimInstance Win32_Process -Filter "Name like 'python%'" | Where-Object CommandLine -match 'proxy\.py' | ForEach-Object { Stop-Process $_.ProcessId -Force } } }
$app = 'C:\Program Files\Claude Guard\Claude Guard.exe'
function Tell($do, $what) { $a = @("--do=$do"); if ($what) { $a += "--what=$what" }; $n = [IO.Path]::GetTempFileName(); Start-Process $app -ArgumentList ($a | ForEach-Object { "`"$_`"" }) -Wait -RedirectStandardOutput $n; $t = [IO.File]::ReadAllText($n); Remove-Item $n; try { $t | ConvertFrom-Json } catch { "answered: $t" } }
function Settle($seconds = 280) { $t = [Diagnostics.Stopwatch]::StartNew(); do { Start-Sleep -Milliseconds 700; $s = Tell state } while (($s.Busy -or -not $s.Checked) -and $t.Elapsed.TotalSeconds -lt $seconds); Add-Member -InputObject $s Took ([int]$t.Elapsed.TotalSeconds); $s }
function Until($seconds, $what) { $t = [Diagnostics.Stopwatch]::StartNew(); do { Start-Sleep -Milliseconds 400; $s = Tell state; if (& $what $s) { return [int]$t.Elapsed.TotalSeconds } } while ($t.Elapsed.TotalSeconds -lt $seconds); -1 }
function Rows($s) { foreach ($r in $s.Rows | Sort-Object Level) { "        $(('RED   ', 'orange', 'green ')[$r.Level]) $($r.Group): $($r.Title): $($r.Short)" } }
function Red($s) { ($s.Rows | Where-Object Level -eq 0 | ForEach-Object Title) -join '; ' }
function Log { '---- errors that Windows wrote down'; Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2 } -MaxEvents 5 -ErrorAction SilentlyContinue | Where-Object Message -match 'Claude' | ForEach-Object { '   ' + ($_.Message -replace '\s+', ' ').Substring(0, [Math]::Min(600, ($_.Message -replace '\s+', ' ').Length)) }; '---- what the service wrote down'; $f = 'C:\ProgramData\Claude Guard\log.txt'; if (Test-Path $f) { Get-Content $f | ForEach-Object { '   ' + $_.Substring(0, [Math]::Min(500, $_.Length)) } } }
# everything of Windows that the guard touches, to compare before and after
function Touched {
    foreach ($k in 'SYSTEM\CurrentControlSet\Services\Tcpip\Parameters', 'SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces', 'SYSTEM\CurrentControlSet\Services\Dnscache\Parameters', 'SYSTEM\CurrentControlSet\Control\Nsi', 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList') { "$k " + (Get-Acl "HKLM:\$k").Sddl }
    $o = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Ole'; 'MachineLaunchRestriction ' + [Convert]::ToBase64String($o.MachineLaunchRestriction); 'MachineAccessRestriction ' + [Convert]::ToBase64String($o.MachineAccessRestriction)
    foreach ($d in 'C:\', 'C:\My letters', 'C:\Work', 'C:\Work\mine', 'C:\Work\shared', 'C:\Users\Public', 'C:\Windows\System32\drivers\etc', 'C:\ProgramData\Git', "$h", "$h\Projects", "$h\Projects\novel") { if (Test-Path -LiteralPath $d) { "$d " + (Get-Acl -LiteralPath $d).Sddl } }
    'accounts ' + ((Get-LocalUser).Name -join ' '); 'users ' + ((Get-ChildItem C:\Users -Force).Name -join ' '); 'service ' + [bool](Get-Service ClaudeGuard -ErrorAction SilentlyContinue); 'profiles ' + (Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList').Count
    netsh wfp show filters file=C:\f.xml | Out-Null; 'rules ' + ([regex]::Matches([IO.File]::ReadAllText('C:\f.xml'), 'Claude Guard').Count)
}
$before = Touched; $before | Where-Object { $_ -match '^(accounts|users|service|rules)' }

'---- set up'; $p = Start-Process $Exe -ArgumentList '--setup' -Wait -PassThru; Expect 'it sets itself up' ($p.ExitCode -eq 0 -and (Test-Path $app)); $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
if ($Part -eq 'refuse') {
    '---- without a VPN'; Tell check | Out-Null; $s = Settle; Rows $s; "took $($s.Took) s"; Expect 'red: no VPN, and no Claude is fetched' ((Red $s) -match 'Your VPN' -and -not $s.Good -and -not $s.Version); Tell start | Out-Null; $s = Settle; Expect 'it does not start Claude' (-not $s.Running -and -not (Get-Process claude -ErrorAction SilentlyContinue))
    '---- with a "VPN" that lets out with the real address'; Vpn $true; Tell check | Out-Null; $s = Settle; Rows $s; "took $($s.Took) s"; Expect 'red: the real address' ((Red $s) -match "What Claude's servers would see"); Tell start | Out-Null; $s = Settle; Expect 'it does not start Claude' (-not $s.Running)
}
if ($Part -ne 'refuse') {
# from here on Claude Guard cannot find out this PC's address on the internet, so that of the made-up VPN counts as another one
New-NetFirewallRule -DisplayName test -Direction Outbound -Program $app -Action Block -RemoteAddress '1.0.0.0-126.255.255.255', '128.0.0.0-203.0.112.255', '203.0.114.0-223.255.255.255' | Out-Null; Vpn $true
Tell check | Out-Null; $s = Settle; if ($Part -eq 'use') { Rows $s }; Expect 'red: an address that is not confirmed' ((Red $s) -match 'have not confirmed' -and -not $s.Good)
foreach ($a in $s.New) { Tell confirm ($a -split ' ')[0] | Out-Null }; $s = Settle; '---- after confirming it'; Rows $s; "took $($s.Took) s, Claude $($s.Version)"; Expect 'all green, and Claude is there' ($s.Good -and $s.Version)
if (-not $s.Good) { Log; exit 1 }
$old = @(Get-Content $log).Count; function Asked { Get-Content $log | Select-Object -Skip $old }; Tell start | Out-Null; $t = Until 90 { param($s) $s.Running }; Expect "Claude starts ($t s)" ($t -ge 0); Start-Sleep 22; $c = Get-Process claude -ErrorAction SilentlyContinue; $w = $c | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1; Expect "its window is there: $($w.MainWindowTitle)" ([bool]$w)
$who = Get-CimInstance Win32_Process -Filter "Name='claude.exe'" | ForEach-Object { (Invoke-CimMethod -InputObject $_ -MethodName GetOwner).User } | Sort-Object -Unique; Expect "it runs in an account of its own: $who" ("$who" -eq 'ClaudeGuard'); Picture 'claude'
'asked for, through the VPN:'; Asked | Group-Object | Sort-Object Count -Descending | Select-Object -First 12 | ForEach-Object { "   $($_.Count) $($_.Name)" }

if ($Part -eq 'use') {
    $g = Start-Process $app -PassThru; Start-Sleep 5; Picture 'window-running'
    '---- the address changes to one that is not confirmed'; $a = $s.Confirmed; foreach ($x in $a) { Tell forget $x | Out-Null }; $t = Until 20 { param($s) $s.Pausing -eq 'New' }; Start-Sleep 3; $s = Tell state; Expect "Claude is paused after $t s" ($t -ge 0 -and $s.Pause)
    $w.Refresh(); Expect 'its window does not answer' (-not $w.Responding); $c = Get-Process claude; $still = $c | ForEach-Object { $_.Refresh(); $_.TotalProcessorTime.TotalMilliseconds }; Start-Sleep 4; $c | ForEach-Object Refresh; $now = $c | ForEach-Object { $_.TotalProcessorTime.TotalMilliseconds }; Expect "its programs stand still ($($c.Count))" ((($now | Measure-Object -Sum).Sum - ($still | Measure-Object -Sum).Sum) -eq 0); $n = (Get-Content $log).Count; Start-Sleep 5; $asked = (Get-Content $log | Select-Object -Skip $n | Where-Object { $_ -notmatch 'claude\.ai|api\.anthropic|claude\.com|checkip|ipip' }); Expect 'and nothing of it goes out' (-not $asked); Picture 'window-paused'
    foreach ($x in $a) { Tell confirm $x | Out-Null }; $t = Until 20 { param($s) $s.Pausing -eq 'Open' }; Expect "confirmed: it goes on after $t s" ($t -ge 0); Start-Sleep 2; $w.Refresh(); Expect 'and its window answers again' $w.Responding
    '---- the VPN drops'; Vpn $false; $t = Until 25 { param($s) $s.Pausing -eq 'NoVpn' }; Expect "no internet for Claude after $t s" ($t -ge 0); Start-Sleep 2; Picture 'window-offline'; Vpn $true; $t = Until 25 { param($s) $s.Pausing -eq 'Open' }; Expect "it is back after $t s" ($t -ge 0)
    '---- a folder'; $r = Tell folder "$h\.ssh"; Expect "keys cannot be given away: $($r.error)" ([bool]$r.error); $r = Tell folder $h; Expect "nor your whole folder: $($r.error)" ([bool]$r.error); $r = Tell folder 'C:\Windows'; Expect 'nor Windows' ([bool]$r.error); foreach ($d in "$h\Projects\novel", 'C:\Work\shared') { $t = [Diagnostics.Stopwatch]::StartNew(); $r = Tell folder $d; Expect "given after $([int]$t.Elapsed.TotalSeconds) s: $(Split-Path $d -Leaf)" (-not $r.error -and $r.Folders -contains $d) }
    '---- look again while Claude is open'; Tell check | Out-Null; $s = Settle; Rows $s; "took $($s.Took) s"; Expect 'still green' $s.Good
    Tell nofolder "$h\Projects\novel" | Out-Null; Tell stop | Out-Null; Start-Sleep 2; Expect 'closed: no program of Claude is left' (-not (Get-Process claude -ErrorAction SilentlyContinue)); Stop-Process $g -Force -ErrorAction SilentlyContinue
}
if ($Part -eq 'signin') {
    $r = New-Object int[] 4; [W.U]::SetForegroundWindow($w.MainWindowHandle) | Out-Null; [W.U]::GetWindowRect($w.MainWindowHandle, $r) | Out-Null; [W.U]::SetCursorPos([int](($r[0] + $r[2]) / 2), [int]($r[1] + ($r[3] - $r[1]) * 0.875)) | Out-Null; Start-Sleep 1; [W.U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [W.U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 14; Picture 'signin-1'
    Get-Process | Where-Object { $_.MainWindowHandle -ne 0 } | ForEach-Object { "window: $($_.ProcessName): $($_.MainWindowTitle)" }; 'started by it:'; Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" | Select-Object -First 3 | ForEach-Object { '   ' + $(if ($_.CommandLine) { $_.CommandLine.Substring(0, [Math]::Min(300, $_.CommandLine.Length)) }) + ' as ' + (Invoke-CimMethod -InputObject $_ -MethodName GetOwner).User }
    # and the browser that Claude opens for "Continue with Google": it has to be behind the wall as well
    [W.U]::SetCursorPos([int](($r[0] + $r[2]) / 2), [int]($r[1] + ($r[3] - $r[1]) * 0.338)) | Out-Null; Start-Sleep 1; [W.U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); [W.U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 18; Picture 'signin-2'; Get-Process | Where-Object { $_.MainWindowHandle -ne 0 } | ForEach-Object { "window: $($_.ProcessName): $($_.MainWindowTitle)" }; Get-CimInstance Win32_Process -Filter "Name='msedge.exe' or Name='chrome.exe' or Name='firefox.exe'" | Select-Object -First 3 | ForEach-Object { '   ' + $(if ($_.CommandLine) { $_.CommandLine.Substring(0, [Math]::Min(200, $_.CommandLine.Length)) }) + ' as ' + (Invoke-CimMethod -InputObject $_ -MethodName GetOwner).User }
    'asked for since:'; Asked | Group-Object | Sort-Object Count -Descending | Select-Object -First 25 | ForEach-Object { "   $($_.Count) $($_.Name)" }
}
}
'---- remove'; Log; $t = [Diagnostics.Stopwatch]::StartNew(); $p = Start-Process $app -ArgumentList '--remove', '--quiet' -Wait -PassThru -RedirectStandardOutput "$Out\removed.txt"; Get-Content "$Out\removed.txt"; Expect "it removes itself after $([int]$t.Elapsed.TotalSeconds) s ($($p.ExitCode))" ($p.ExitCode -eq 0); $t = 0; while ((Test-Path 'C:\Program Files\Claude Guard') -and $t++ -lt 30) { Start-Sleep 1 }; Expect "its folder is gone after $t s" (-not (Test-Path 'C:\Program Files\Claude Guard')); if ($p.ExitCode) { Log }; Expect 'its data is gone' (-not (Test-Path 'C:\ProgramData\Claude Guard') -and -not (Test-Path 'HKLM:\SOFTWARE\Claude Guard') -and -not (Test-Path 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Claude Guard.lnk'))
# a folder that was given and taken back says now that its permissions come from above, which they do
$same = { $_ -replace '(novel|shared) (.*D:)AI', '$1 $2' }; $before = $before | ForEach-Object $same; $after = Touched | ForEach-Object $same; $diff = Compare-Object $before $after; Expect 'Windows is as it was before' (-not $diff); $diff | ForEach-Object { "      $($_.SideIndicator) " + $_.InputObject.Substring(0, [Math]::Min(700, $_.InputObject.Length)) }
"$script:bad wrong"; exit $script:bad
