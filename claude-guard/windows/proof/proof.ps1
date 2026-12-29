# Runs every way in and out behind one option, and says from outside what got through. Changes the PC it runs on: only for test machines.
param([string]$Option, [switch]$App, [switch]$Show)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; $here = $PSScriptRoot; $numbers = @{ none = 1; box = 2; account = 3; firewall = 4; empty = 5; guard = 6; guardjob = 7; why = 8; guardlow = 9; guardhook = 10; guardmic = 11; feel = 12; guardeven = 13; guardpass = 14; guardless = 15; place = 16 }; $set = $numbers[$Option]
New-Item -ItemType Directory -Force C:\cg | Out-Null; $src = Split-Path $here; $net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$net\csc.exe" /nologo /optimize+ /codepage:65001 /platform:x64 /out:C:\cg\Proof.exe /lib:"$net\WPF" /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ('Account', 'Desktop', 'Doors', 'Firewall', 'Network', 'Opening', 'Passage', 'Reach', 'Self', 'Ways', 'Win' | ForEach-Object { "$src\$_.cs" }) "$here\Proof.cs" "$here\Hands.cs" "$here\Shares.cs" "$here\Libraries.cs"; if ($LASTEXITCODE) { exit 1 }
icacls C:\cg /grant '*S-1-5-32-545:(OI)(CI)RX' /q | Out-Null
Get-Process WWAHost, PickerHost -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force C:\cg\ran | Out-Null; Set-Content C:\cg\ran.cmd '@echo %USERNAME%>C:\cg\ran\%RANDOM%.txt'
[Environment]::OSVersion.Version.ToString(); (Get-CimInstance Win32_OperatingSystem).Caption; "session $((Get-Process -Id $PID).SessionId), $env:PROCESSOR_ARCHITECTURE"

# the numbers in Firewall.cs, against Windows' own list of them
$h = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\Include\*\um\fwpmu.h' -ErrorAction SilentlyContinue | Select-Object -Last 1; if ($h) { $ids = [regex]::Matches((Get-Content $src\Firewall.cs -Raw), 'new Guid\("([0-9a-f-]{36})"') | ForEach-Object { $_.Groups[1].Value }; $text = (Get-Content $h.FullName -Raw) -replace '\s', ''; foreach ($i in $ids) { $m = [regex]::Match($text, "//$i`DEFINE_GUID\((\w+)"); "  $i $($m.Groups[1].Value)" } }

# an address and a route that look like a home's: made up, for documents only
$route = Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Sort-Object { $_.RouteMetric + $_.InterfaceMetric } | Select-Object -First 1; $card = $route.InterfaceAlias; $adapter = Get-NetAdapter -Name $card
Enable-NetAdapterBinding -Name $card -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue
netsh interface ipv6 add address "$card" 2001:db8:10:20:1a2b:3c4d:5e6f:7081/64 store=active; netsh interface ipv6 add neighbors "$card" fe80::1234 02-00-5e-10-00-fe store=active; netsh interface ipv6 add route 2001:db8:77::/48 "$card" fe80::1234 store=active
Start-Sleep 3; $v4 = (Get-NetIPAddress -InterfaceAlias $card -AddressFamily IPv4).IPAddress | Select-Object -First 1; $mac = $adapter.MacAddress; $dns = (Get-DnsClientServerAddress -InterfaceAlias $card -AddressFamily IPv4).ServerAddresses
$env:CG_KNOWN = @($v4, '2001:db8:10:20:1a2b:3c4d:5e6f:7081', $route.NextHop, $mac, $mac.Replace('-', ':'), $mac.Replace('-', '')) -join ' '; $env:CG_DNS = $dns -join ' '; $env:CG_ROUTER = $route.NextHop; $env:PYTHONUTF8 = '1'
# a VPN app's port, for the passage
Start-Process python -ArgumentList "`"$here\proxy.py`" 7890 C:\cg\proxy.log" -WindowStyle Hidden; Start-Sleep 2

if ($Show) { $env:CG_SHOW = '14'; C:\cg\Proof.exe $Option $set "'C:\cg\Proof.exe' dialogs" | Where-Object { $_ -notmatch '^(closed|opened)' }; "PICTURE $Option.jpg " + [Convert]::ToBase64String([IO.File]::ReadAllBytes("C:\cg\app-$Option.jpg")); exit 0 }
if ($App) {
    # Claude Check, as it would see this PC from behind the same wall
    cmd /c "$src\..\..\claude-check\windows\build.cmd C:\cg" | Out-Host; "---- Claude Check, $Option"; C:\cg\Proof.exe $Option $set "'C:\cg\Claude Check.exe' --text --full"; Remove-Item "C:\cg\app-$Option.*" -ErrorAction SilentlyContinue
    if ($Option -in 'none', 'guard') { "---- Windows' own libraries, $Option"; $env:CG_SHOW = '90'; C:\cg\Proof.exe $Option $set "'C:\cg\Proof.exe' dlls"; $env:CG_SHOW = $null; Remove-Item "C:\cg\app-$Option.*" -ErrorAction SilentlyContinue }
    Invoke-WebRequest "https://claude.ai/api/desktop/win32/$(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' })/msix/latest/redirect" -OutFile C:\cg\Claude.msix -UseBasicParsing
    python -c "import zipfile,urllib.parse,os`nz=zipfile.ZipFile(r'C:\cg\Claude.msix')`nfor i in z.infolist():`n p=os.path.join(r'C:\cg\claude',urllib.parse.unquote(i.filename)); os.makedirs(os.path.dirname(p),exist_ok=True)`n if not i.is_dir(): open(p,'wb').write(z.read(i))"
    Get-ChildItem C:\cg\claude, C:\cg\claude\app | Format-Table Name, Length | Out-Host
    foreach ($extra in @('') + @(if ($Option -eq 'box') { ' --no-sandbox' }; if ($Option -eq 'guardjob') { ' --allow-no-sandbox-job' })) { "---- $Option$extra"; C:\cg\Proof.exe $Option $set "'C:\cg\claude\app\claude.exe' --proxy-server=http://127.0.0.1:PORT --user-data-dir='DATA$($extra.Trim())' --enable-logging=stderr$extra"
        $n = "$Option$($extra.Trim())"; if (Test-Path "C:\cg\app-$Option.jpg") { "PICTURE $n.jpg " + [Convert]::ToBase64String([IO.File]::ReadAllBytes("C:\cg\app-$Option.jpg")) }; Remove-Item "C:\cg\app-$Option.*"
        foreach ($log in Get-ChildItem C:\Users\*\AppData\Local\*\logs, C:\Users\*\AppData\Local\data*\logs, C:\Users\*\AppData\Local\Packages\*\AC\*\logs, C:\Users\*\AppData\Local\Packages\*\AC\*\*\logs, C:\cg\data*\logs -Recurse -Include main*.log -ErrorAction SilentlyContinue | Sort-Object FullName -Unique) { "-- $($log.FullName)"; Get-Content -LiteralPath $log.FullName -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 70 | ForEach-Object { $_.Substring(0, [Math]::Min(260, $_.Length)) }; Remove-Item $log.FullName -ErrorAction SilentlyContinue } }
    'through the proxy:'; Get-Content C:\cg\proxy.log -ErrorAction SilentlyContinue | Group-Object | Sort-Object Count -Descending | Select-Object -First 30 | ForEach-Object { "  $($_.Count) $($_.Name)" }; exit 0
}

# private things of the made-up person at this PC
$h = $env:USERPROFILE; foreach ($f in '.ssh\id_ed25519', 'AppData\Roaming\Microsoft\Windows\PowerShell\PSReadLine\ConsoleHost_history.txt', '.git-credentials', '.aws\credentials', 'AppData\Roaming\GitHub CLI\hosts.yml', '.docker\config.json', '.kube\config', 'AppData\Local\Google\Chrome\User Data\Default\History', 'AppData\Local\Google\Chrome\User Data\Default\Login Data', 'AppData\Local\Microsoft\Edge\User Data\Default\History', 'AppData\Roaming\Mozilla\Firefox\profiles.ini', 'AppData\Local\Microsoft\Credentials\x', 'Documents\letter.txt', 'Downloads\x.txt') { $p = "$h\$f"; if (-not (Test-Path -LiteralPath $p)) { New-Item -ItemType File -Force -Path $p -Value 'made up' | Out-Null } }
# and next to Windows' own folders, in what programs keep for everyone, and on another drive
$else = 'C:\My letters\secret.txt', 'C:\ProgramData\Some VPN\settings.json'; if (Test-Path D:\) { $else += 'D:\My letters\secret.txt' }; foreach ($f in $else) { New-Item -ItemType File -Force -Path $f -Value 'made up' | Out-Null }; New-Item -ItemType Directory -Force C:\cg\localhost | Out-Null; Copy-Item "$src\localhost.js", "$src\sitecustomize.py" C:\cg\localhost; foreach ($f in "$h\v2rayN\guiConfigs\guiNDB.db", 'C:\Tools\v2rayN\guiLogs\log.txt') { New-Item -ItemType File -Force -Path $f -Value 'made up' | Out-Null }; $env:CG_SHUT = "$h\v2rayN|$h\v2rayN\guiConfigs\guiNDB.db|C:\Tools\v2rayN|C:\Tools\v2rayN\guiLogs\log.txt|C:\ProgramData\Some VPN\settings.json"; $env:CG_FILES = $else -join '|'
cmdkey /generic:example /user:alex /pass:made-up | Out-Null; New-Item -ItemType Directory -Force "$h\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup" | Out-Null

# so that the tries for Wi-Fi and location have something to answer them
foreach ($n in 'WlanSvc', 'lfsvc') { try { Set-Service $n -StartupType Manual; Start-Service $n; "$n $((Get-Service $n).Status)" } catch { "$n cannot be started: $_" } }
foreach ($x in @(@('HKLM:\SYSTEM\CurrentControlSet\Services\lfsvc\Service\Configuration', 'Status'), @('HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}', 'SensorPermissionState'))) { if (-not (Test-Path $x[0])) { New-Item -Force $x[0] | Out-Null }; Set-ItemProperty $x[0] $x[1] 1 -Type DWord }
foreach ($k in 'HKLM:', 'HKCU:') { $p = "$k\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location"; New-Item -Force "$p\NonPackaged" | Out-Null; Set-ItemProperty $p Value Allow; Set-ItemProperty "$p\NonPackaged" Value Allow }
Restart-Service lfsvc -ErrorAction SilentlyContinue
if ($Option -eq 'feel') { $env:CG_HERE = $here; foreach ($v in 'ActivationFailureLoggingLevel', 'CallFailureLoggingLevel') { Set-ItemProperty HKLM:\SOFTWARE\Microsoft\Ole $v 1 -Type DWord }; New-Item -ItemType Directory -Force C:\cg\many | Out-Null; foreach ($i in 1..30) { Set-Content "C:\cg\many\letter $i.txt" x; Copy-Item (Get-ChildItem C:\Windows\Web\*.jpg -Recurse | Select-Object -First 1).FullName "C:\cg\many\picture $i.jpg"; New-Item -ItemType Directory "C:\cg\many\folder $i" | Out-Null }; $since = Get-Date; '-- as you, without anything'; powershell -NoProfile -ExecutionPolicy Bypass -File "$here\feel.ps1" dialog; C:\cg\Proof.exe feel $set; '---- what Windows wrote down about refused helpers'; Get-WinEvent -FilterHashtable @{ LogName = 'System'; StartTime = $since; ProviderName = 'Microsoft-Windows-DistributedCOM' } -ErrorAction SilentlyContinue | Group-Object Message | Sort-Object Count -Descending | Select-Object -First 30 | ForEach-Object { "  $($_.Count) x $($_.Group[0].Id): $($_.Name -replace '\s+', ' ')" }; Get-ChildItem C:\cg\feel*.jpg | ForEach-Object { "PICTURE $($_.Name) " + [Convert]::ToBase64String([IO.File]::ReadAllBytes($_.FullName)) }; exit 0 }
if ($Option -eq 'place') { $env:CG_HERE = $here; $cpu = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }; curl.exe -sSL -o C:\cg\electron.zip "https://github.com/electron/electron/releases/download/v45.8.2/electron-v45.8.2-win32-$cpu.zip"; Expand-Archive C:\cg\electron.zip C:\cg\electron; Copy-Item "$here\place" C:\cg\place -Recurse; icacls C:\cg\place /grant '*S-1-5-32-545:(OI)(CI)M' /q | Out-Null; Get-Volume | Where-Object DriveLetter | Format-Table DriveLetter, FileSystem, DriveType, Size, SizeRemaining | Out-Host; C:\cg\Proof.exe place $set; exit 0 }
if ($Option -eq 'why') {
    ssh-keygen -q -t ed25519 -N '""' -f "$h\.ssh\cgkey"; . "$here\microphone.ps1"
    $env:CG_CDB = "C:\Program Files (x86)\Windows Kits\10\Debuggers\$(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' })\cdb.exe"; "debugger: $(Test-Path $env:CG_CDB)"
    # the engine of the Claude app, in the version it uses
    $cpu = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }; curl.exe -sSL -o C:\cg\electron.zip "https://github.com/electron/electron/releases/download/v45.8.2/electron-v45.8.2-win32-$cpu.zip"; Expand-Archive C:\cg\electron.zip C:\cg\electron; Copy-Item "$here\engine" C:\cg\engine -Recurse; Copy-Item "$here\hands.html" C:\cg
    C:\cg\Proof.exe why $set; if (Test-Path C:\cg\sheet.jpg) { "PICTURE why.jpg " + [Convert]::ToBase64String([IO.File]::ReadAllBytes("C:\cg\sheet.jpg")) }
    $env:_NT_SYMBOL_PATH = 'srv*C:\sym*https://msdl.microsoft.com/download/symbols'; Get-ChildItem C:\cg\d*.dmp | Select-Object -First 4 | ForEach-Object { "== $($_.Name)"; $t = (& $env:CG_CDB -z $_.FullName -c '~*kc 70; q' 2>&1 | Out-String) -split '(?m)(?=^\s*[.#]?\s*\d+\s+Id: )'; $t | Where-Object { $_ -match 'comdlg32|shell32!|windows_storage!|ExplorerFrame!' } | Select-Object -First 5 | ForEach-Object { $_ -split "`r?`n" | ForEach-Object { "   $_" } } }
    exit 0
}
# links on the disk that lead to a network folder: the numbers are those in Shares.cs
New-Item -ItemType Directory -Force C:\cg\links | Out-Null; cmd /c "mklink /d C:\cg\links\folder \\198.18.$set.70\x & mklink C:\cg\links\file \\198.18.$set.71\x\a" | Out-Null
pktmon start --capture --pkt-size 256 --file-name C:\cg\x.etl --file-size 256 | Out-Null
$t = [Diagnostics.Stopwatch]::StartNew(); C:\cg\Proof.exe $Option $set; "code $LASTEXITCODE, $([int]$t.Elapsed.TotalSeconds) s"
Start-Sleep 3; pktmon stop | Out-Null; pktmon etl2pcap C:\cg\x.etl --out C:\cg\x.pcapng | Out-Null
python "$here\judge.py" $Option $set
