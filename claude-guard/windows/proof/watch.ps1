# Moments in which the protection could fail, tried on purpose while a program behind the wall never stops asking for a website (loop.js). The VPN
# app is a stand-in that can go on without its VPN in place (switch.py), which is worse than one that ends. Part of test.ps1, which has the helpers
$sites = 'claude.ai', 'claude.com', 'api.anthropic.com'; $script:marks = @()
function Ms { [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() }
function Mode($m) { for ($i = 0; $i -lt 50; $i++) { try { [IO.File]::WriteAllText('C:\mode.txt', $m); break } catch { Start-Sleep -Milliseconds 20 } }; Ms }
# what the stand-in was asked for since then: when, over which way, what, and by name
function Since($from, $to = [long]::MaxValue) { foreach ($l in Get-Content $log) { $p = $l -split ' '; if ($p.Count -ge 4 -and [long]$p[0] -ge $from -and [long]$p[0] -lt $to) { [pscustomobject]@{ T = [long]$p[0]; Way = $p[1]; What = $p[2]; Host = $p[3] } } } }
function Count($all, $way, $what, $names) { @($all | Where-Object { $_.Way -eq $way -and $_.What -eq $what -and $names -contains $_.Host }).Count }
function Loops { @(Get-Content C:\Users\ClaudeGuard\loop.txt -ErrorAction SilentlyContinue).Count }
function Back { $t = Until 60 { param($s) $s.Pausing -eq 'Open' }; "   open again after $t s"; Start-Sleep 3 }
# services' ports that Claude's account could talk to right now. Asking closes them as well, so each is only counted once
$asm = [Reflection.Assembly]::LoadFile($app); $any = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'; $claude = (New-Object Security.Principal.NTAccount 'ClaudeGuard').Translate([Security.Principal.SecurityIdentifier])
function OpenPorts { $all = $asm.GetType('Doors').GetMethod('Running', $any).Invoke($null, @()); $basic = $asm.GetType('Doors').GetField('Basic', $any).GetValue($null); $ids = New-Object 'Collections.Generic.HashSet[int]'; foreach ($k in $all.Keys) { if (-not ($all[$k] | Where-Object { $basic.Contains($_) -or $basic.Contains(($_ -replace '_[0-9a-f]+$', '')) })) { $ids.Add($k) | Out-Null } }; $asm.GetType('Ports').GetMethod('Shut', $any).Invoke($null, @($ids.PSObject.BaseObject, $claude, $true)) }
function Rules { netsh wfp show filters file=C:\f.xml | Out-Null; ([regex]::Matches([IO.File]::ReadAllText('C:\f.xml'), 'Claude Guard: ')).Count }

$t = 0; while ((Loops) -lt 20 -and $t++ -lt 40) { Start-Sleep 1 }; $from = Ms; Start-Sleep 6; $n = Count (Since $from) 'vpn' 'data' 'www.example.org'; Expect "the program behind the wall gets its answers through the VPN: $n in 6 s" ($n -gt 5)
"   ports of services that were open after the start: $(OpenPorts)"

'---- the VPN is lost and the VPN app goes on without it, with the same program'
$told = $reached = $self = 0; $worst = 0; foreach ($i in 1..6) {
    Start-Sleep -Milliseconds (Get-Random -Minimum 100 -Maximum 4900); $from = Mode 'direct'; Start-Sleep 9; $all = @(Since $from | Where-Object Way -eq 'direct'); $mine = @($all | Where-Object Host -eq 'www.example.org')
    $told += Count $all 'direct' 'data' 'www.example.org'; $reached += Count $all 'direct' 'open' 'www.example.org'; $self += Count $all 'direct' 'open' $sites; if ($mine) { $worst = [Math]::Max($worst, ($mine | Measure-Object T -Maximum).Maximum - $from) }
    if ($i -eq 1) { $s = Tell state; Expect "Claude is paused: $($s.Pausing)" ($s.Pausing -eq 'Real') }; $null = Mode 'vpn'; Back }
Expect "nothing that Claude sends went out with the real address: $told, for up to $worst ms" ($told -eq 0); "   connections that were begun and cut before anything was said: $reached"
Expect "Claude Guard itself did not ask Claude's servers from the real address: $self" ($self -eq 0)

'---- the VPN app ends, and at once something else without a VPN is at its port'
$told = $reached = 0; foreach ($i in 1..4) { Start-Sleep -Milliseconds (Get-Random -Minimum 100 -Maximum 3900); $from = Mode 'direct'; Vpn $false; Vpn $true; Start-Sleep 8; $all = @(Since $from); $told += Count $all 'direct' 'data' 'www.example.org'; $reached += Count $all 'direct' 'open' 'www.example.org'; $null = Mode 'vpn'; Back }
Expect "nothing went out through it: $told sent, $reached begun" ($told -eq 0 -and $reached -eq 0)

'---- only some websites go around the VPN'
foreach ($m in 'claude', 'china') { Start-Sleep 5; $from = Mode $m; $t = Until 90 { param($s) $s.Pausing -eq 'Real' }; Expect "${m}: found after $t s" ($t -ge 0 -and $t -le $(if ($m -eq 'china') { 60 } else { 25 })); $null = Mode 'vpn'; Back }

'---- the VPN gives no answers any more'
foreach ($m in 'dead', 'hang') { $from = Mode $m; $t = Until 60 { param($s) $s.Pausing -eq 'NoVpn' }; $n = Count (Since $from) 'vpn' 'data' 'www.example.org'; Expect "${m}: no internet for Claude after $t s" ($t -ge 0 -and $t -le 30); $null = Mode 'vpn'; Back }

'---- another Claude, without protection, is opened meanwhile'
$other = "$h\AppData\Local\AnthropicClaude\app-1.0.0\claude.exe"; New-Item -ItemType Directory -Force (Split-Path $other) | Out-Null; Add-Type -TypeDefinition 'class P { static void Main() { System.Threading.Thread.Sleep(600000); } }' -OutputAssembly $other -OutputType ConsoleApplication; $p = Start-Process $other -PassThru -WindowStyle Hidden
$t = Until 40 { param($s) $s.Loose -or $s.Warn -match 'without protection' }; Expect "Claude Guard says so after $t s" ($t -ge 0); Tell closeother | Out-Null; $p.Refresh(); Expect 'and closes it if you say so, while the one in here goes on' ($p.HasExited -and (Tell state).Running); if (-not $p.HasExited) { Stop-Process $p -Force }; Start-Sleep 1; Remove-Item "$h\AppData\Local\AnthropicClaude" -Recurse -Force -ErrorAction SilentlyContinue

'---- services of Windows start anew, and open new ports'
"   ports that opened since the start, some minutes ago: $(OpenPorts)"; foreach ($n in 'iphlpsvc', 'Winmgmt', 'LanmanWorkstation', 'WlanSvc', 'Spooler') { Restart-Service $n -Force -ErrorAction SilentlyContinue }; Start-Sleep -Milliseconds 400; $a = OpenPorts; Start-Sleep 4; foreach ($n in 'iphlpsvc', 'Spooler') { Restart-Service $n -Force -ErrorAction SilentlyContinue }; Start-Sleep 5; $b = OpenPorts; "   open to Claude 0.4 s after they started: $a"; Expect "and after 5 s: $b" ($b -eq 0)

'---- something else on the PC takes the rules out of Windows'' filter'
$n = Rules; $asm.GetType('Firewall').GetMethod('Open', $any).Invoke($null, @($true, [Action[string]] { })) | Out-Null; $gone = Rules; $t = 0; while ((Rules) -lt $n -and $t++ -lt 25) { Start-Sleep 2 }; Expect "there were $n, then $gone. They are back: $(Rules)" ($gone -eq 0 -and (Rules) -eq $n)

'---- Claude Guard''s service is ended by force'
$from = Ms; $id = (Get-CimInstance Win32_Service -Filter "Name='ClaudeGuard'").ProcessId; Stop-Process -Id $id -Force; Start-Sleep 2; $from = Ms; Start-Sleep 6; $n = @(Since $from | Where-Object Host -eq 'www.example.org').Count
$left = @(Get-CimInstance Win32_Process | Where-Object { (Invoke-CimMethod -InputObject $_ -MethodName GetOwner -ErrorAction SilentlyContinue).User -eq 'ClaudeGuard' }).Count; Expect "nothing of Claude goes out any more ($n), and no program of it is left ($left)" ($n -eq 0 -and $left -eq 0)
$ms = @(Get-Content C:\Users\ClaudeGuard\loop.txt -ErrorAction SilentlyContinue | Where-Object { $_ -match ' answered (\d+)$' } | ForEach-Object { [int]($_ -split ' ')[-1] } | Sort-Object); if ($ms) { "how long a new connection took until its answer, with this stand-in: half of them up to $($ms[[int]($ms.Count / 2)]) ms, nine of ten up to $($ms[[int]($ms.Count * 0.9)]) ms" }; 'what the program behind the wall was told, how often:'; Get-Content C:\Users\ClaudeGuard\loop.txt -ErrorAction SilentlyContinue | ForEach-Object { ($_ -split ' ', 3)[2] -replace '^answered \d+$', 'answered' } | Group-Object | Sort-Object Count -Descending | Select-Object -First 12 | ForEach-Object { "   $($_.Count) $($_.Name)" }
