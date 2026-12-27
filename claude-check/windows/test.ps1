# Tries Claude Check on a real Windows: networks that leak in different ways, the real Claude, and clicks through the window.
# It changes the network and installs Claude, so only for a PC that is thrown away afterwards.  test.ps1 -Exe FILE -Out FOLDER -Part network|claude|window
param([string]$Exe, [string]$Out, [string]$Part)
$ErrorActionPreference = 'Stop'; $script:bad = 0; New-Item -ItemType Directory -Force $Out | Out-Null
function Ok($what, $good) { if ($good) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what" -ForegroundColor Red; $script:bad++ } }
function Look([switch]$full) { $t = [Diagnostics.Stopwatch]::StartNew(); $a = @('--text'); if ($full) { $a += '--full' }; $e = $ErrorActionPreference; $ErrorActionPreference = 'Continue'; $r = (& $Exe $a 2>&1 | ForEach-Object { "$_" }) -join "`n"; $ErrorActionPreference = $e; $script:took = [int]$t.Elapsed.TotalSeconds; $r }
function Step($name) { Write-Host "`n$name" }
function Done { if ($script:bad) { Write-Host "`n$script:bad went wrong."; exit 1 }; Write-Host "`nAll right."; exit 0 }
$card = (Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Sort-Object RouteMetric | Select-Object -First 1).InterfaceAlias
if ($Part -eq 'claude') { . "$PSScriptRoot\test-claude.ps1"; Done }
if ($Part -eq 'window') { . "$PSScriptRoot\test-window.ps1"; Done }

Step 'Private things, planted'
$ErrorActionPreference = 'Continue'; cmdkey /generic:example-login /user:me /pass:hush-hush | Out-Null; New-Item -ItemType Directory -Force "$env:USERPROFILE\.ssh", "$env:APPDATA\Microsoft\Windows\PowerShell\PSReadLine" | Out-Null; cmd /c "ssh-keygen -q -t ed25519 -N `"`" -f `"$env:USERPROFILE\.ssh\id_open`" & ssh-keygen -q -t ed25519 -N longenough -f `"$env:USERPROFILE\.ssh\id_locked`"" 2>&1 | Out-Host; $ErrorActionPreference = 'Stop'
Add-Content "$env:APPDATA\Microsoft\Windows\PowerShell\PSReadLine\ConsoleHost_history.txt" "dir`r`nmysql --password=hush-hush`r`ncd .."; [Environment]::SetEnvironmentVariable('EXAMPLE_API_KEY', 'hush-hush-hush', 'User'); Set-Content "$env:USERPROFILE\.gitconfig" "[user]`n`tname = Sam Sample`n`temail = sam@example.com"; Set-Clipboard 'hush-hush'
$r = Look -full; Ok 'a saved password, an open key, a key in a variable, a password in the history' ($r -match 'Passwords in Windows: .*example-login' -and $r -match 'SSH keys without a password: id_open\s' -and $r -match "Keys in Windows' variables: .*EXAMPLE_API_KEY" -and $r -match 'Passwords in your command history: 1 line')
Ok 'the name in Git, and text in the clipboard' ($r -match 'Name and e-mail in Git: Sam Sample, sam@example.com' -and $r -match 'Clipboard: text'); Ok 'but none of the secrets themselves' ($r -notmatch 'hush')

Step 'As it is'
$r = Look -full; Write-Host $r; Ok "it took $script:took seconds" ($script:took -lt 45)
Ok 'nothing went wrong inside' ($r -notmatch '(?m)^\((\w+Exception|\w+):'); Ok 'nobody reads along, and that was looked at' ($r -match 'Something reads along: no\r?\n' -and $r -notmatch 'Not complete'); Ok "Claude's servers see an address" ($r -match "What Claude's servers see: [0-9a-f.:]+  \(\w\w\)"); Ok 'no VPN, so that is to fix' ((Look) -match "Fix this[\s\S]*What Claude's servers see: no VPN[\s\S]*Might be")
Ok 'names, numbers, apps and windows are found' ($r -match "Your name on this PC: .*\($env:USERNAME\)" -and $r -match 'Serial numbers: ' -and $r -match 'Apps you have: .*Google Chrome' -and $r -match 'Time zone: ')
$computer = $env:COMPUTERNAME; $short = Look; $ip = [regex]::Match($r, "servers see: ([0-9.]+)").Groups[1].Value; $disk = Get-CimInstance Win32_DiskDrive | ForEach-Object { "$($_.DeviceID) '$($_.SerialNumber)'" }; Write-Host "disks as Windows says: $disk"; Ok 'the name of the network' ($r -match 'Name of this network: \S'); Ok 'the short report has no address or name in it' ($ip -and -not $short.Contains($ip) -and -not $short.Contains($computer) -and -not ($short -match "\b$env:USERNAME\b"))

Step 'As an ordinary user, as Claude runs'
Remove-Item C:\out\plain.txt -ErrorAction SilentlyContinue; Set-Content C:\out\plain.cmd "@`"$Exe`" --text --full > C:\out\plain.txt 2>&1`r`n@echo done > C:\out\plain.end"
runas /trustlevel:0x20000 'cmd /c C:\out\plain.cmd' | Out-Null; foreach ($i in 1..60) { if (Test-Path C:\out\plain.end) { break }; Start-Sleep 1 }; $p = Get-Content C:\out\plain.txt -Raw; Write-Host $p
Ok 'it works without administrator rights' ($p -notmatch 'this check runs with them' -and $p -match 'Serial numbers: .*Windows ID' -and $p -match 'Networks you have used: ' -and $p -match "servers see: [0-9.]+"); Ok 'and nothing went wrong inside' ($p -notmatch '(?m)^\((\w+Exception|\w+):')

Step 'A network card that is not the way out'
$other = Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.InterfaceAlias -ne $card -and $_.IPAddress -notmatch '^(127|169)\.' } | Select-Object -First 1
Get-NetAdapter -IncludeHidden | Where-Object Status -eq Up | Format-Table Name, InterfaceDescription, HardwareInterface, Virtual, ConnectorPresent | Out-Host; Write-Host "way out: $card, other: $($other.InterfaceAlias) $($other.IPAddress)"
if ($other) {
  # as if a VPN had taken over the way to 1.1.1.1 and to Claude: only a connection tied to the real card gets there
  $dead = ($other.IPAddress -replace '\d+$', '222'); New-NetNeighbor -InterfaceAlias $other.InterfaceAlias -IPAddress $dead -LinkLayerAddress 02-00-00-00-00-01 -State Permanent | Out-Null; New-NetRoute -DestinationPrefix 1.1.1.1/32 -InterfaceAlias $other.InterfaceAlias -NextHop $dead -RouteMetric 1 -PolicyStore ActiveStore | Out-Null
  Ok 'the ordinary way to 1.1.1.1 is closed' (-not (Test-NetConnection 1.1.1.1 -Port 443 -WarningAction SilentlyContinue).TcpTestSucceeded)
  $r = Look; Write-Host $r; Ok 'a connection tied to the card gets around it' ($r -match "What Claude's servers see: own address" -and $r -match 'A VPN is on: on'); Remove-NetRoute -DestinationPrefix 1.1.1.1/32 -Confirm:$false
}

Step 'A proxy, standing in for a VPN app'
Set-Content C:\out\proxy.py @'
import select, socket, sys, threading
def pipe(a, b):
    try:
        while True:
            r, _, _ = select.select([a, b], [], [], 30)
            if not r: break
            for s in r:
                d = s.recv(65536)
                if not d: return
                (b if s is a else a).sendall(d)
    finally: a.close(); b.close()
def serve(c):
    first = c.recv(1)
    if first == b"\x05":
        c.recv(c.recv(1)[0]); c.sendall(b"\x05\x00"); h = c.recv(4); host = c.recv(c.recv(1)[0]).decode(); port = int.from_bytes(c.recv(2), "big"); yes = b"\x05\x00\x00\x01" + bytes(6)
    else:
        h = first
        while not h.endswith(b"\r\n\r\n"): h += c.recv(1)
        host, port = h.split()[1].decode().rsplit(":", 1); yes = b"HTTP/1.1 200 OK\r\n\r\n"
    print(host, "socks" if first == b"\x05" else "http", flush=True); o = socket.create_connection((host, int(port)), 10); c.sendall(yes); pipe(c, o)
l = socket.create_server(("127.0.0.1", 1080))
while True: threading.Thread(target=serve, args=(l.accept()[0],), daemon=True).start()
'@
$proxy = Start-Process python -ArgumentList 'C:\out\proxy.py' -PassThru -WindowStyle Hidden -RedirectStandardOutput C:\out\proxy.log; Start-Sleep 2; $inet = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
$old = (Get-ItemProperty $inet).ProxyEnable; Set-ItemProperty $inet ProxyEnable 1; Set-ItemProperty $inet ProxyServer '127.0.0.1:1080'
# the same command that the app offers, for the app itself: off the real card, so only by way of the proxy
New-NetFirewallRule -DisplayName 'Claude only through the VPN' -Direction Outbound -Action Block -Program $Exe -InterfaceAlias $card | Out-Null; if ((Get-NetFirewallProfile -Name Public).Enabled -ne 'True') { Set-NetFirewallProfile -All -Enabled True }; Start-Sleep 3
$r = Look; Write-Host $r; $said = @(Get-Content C:\out\proxy.log); Ok 'the proxy is found and used' ($r -match 'Proxy in Windows: 127\.0\.0\.1:1080' -and $said -contains 'claude.ai http' -and $r -match "What Claude's servers see: probably VPN" -and $r -match 'What other websites see: the same as Claude')
Ok 'with the rule for the firewall, nothing gets around it' ($r -match 'Your address around the VPN: not reachable' -and $r -match 'Voice and video calls: no answer')
Remove-NetFirewallRule -DisplayName 'Claude only through the VPN'; Set-ItemProperty $inet ProxyServer 'socks=127.0.0.1:1080'; $r = Look; Ok 'without the rule, it does' ($r -match "What Claude's servers see: own address"); Ok 'a SOCKS proxy is used too' ((Get-Content C:\out\proxy.log) -contains 'claude.ai socks')
if ($null -eq $old) { $old = 0 }; Set-ItemProperty $inet ProxyEnable $old; Remove-ItemProperty $inet ProxyServer; Stop-Process $proxy

Step 'IPv6'
New-NetIPAddress -InterfaceAlias $card -IPAddress 2001:db8:10:20::5 -PrefixLength 64 -PolicyStore ActiveStore | Out-Null; Start-Sleep 3; Ok 'a public IPv6 address is found' ((Look) -match 'Public IPv6 address: 1 address on Ethernet')
Disable-NetAdapterBinding -Name $card -ComponentID ms_tcpip6; Start-Sleep 5; Ok 'the command that the app offers takes it away' ((Look) -match 'Public IPv6 address: none'); Enable-NetAdapterBinding -Name $card -ComponentID ms_tcpip6
Done
