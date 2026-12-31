# A program outside of the wall while v2rayN runs with TUN, as Blender and Roblox Studio would. Everything here is a test PC; the "VPN" is a second xray on it
param([string]$Part, [string]$Out)
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'; $here = $PSScriptRoot; New-Item -ItemType Directory -Force $Out, C:\apps | Out-Null; Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Picture($n) { $b = New-Object Drawing.Bitmap 1280, 960; [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$Out\$n.jpg", [Drawing.Imaging.ImageFormat]::Jpeg) }
function Latest($repo, $like) { $r = gh api "repos/$repo/releases/latest" | ConvertFrom-Json; Write-Host "   $repo $($r.tag_name): $(($r.assets.name) -join ', ')"; ($r.assets | Where-Object name -Match $like | Select-Object -First 1).browser_download_url }
$route = Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Sort-Object RouteMetric | Select-Object -First 1; $card = $route.InterfaceIndex; $real = (Get-NetIPAddress -InterfaceIndex $card -AddressFamily IPv4).IPAddress; $n = (Get-NetAdapter -InterfaceIndex $card).Name
# an IPv6 address and a way out for it, as at home: made up, and nothing answers there
netsh interface ipv6 add address "$n" 2001:db8:10:20:1a2b:3c4d:5e6f:7081/64 store=active | Out-Null; netsh interface ipv6 add neighbors "$n" fe80::1234 02-00-5e-10-00-fe store=active | Out-Null; netsh interface ipv6 add route ::/0 "$n" fe80::1234 store=active | Out-Null
if ($Part -eq 'tun') {
    $z = Latest '2dust/v2rayN' 'windows-64-SelfContained\.zip$|windows-64\.zip$'; curl.exe -sSL -o C:\apps\v.zip $z; Expand-Archive C:\apps\v.zip C:\apps\v; $exe = (Get-ChildItem C:\apps\v -Recurse -Filter v2rayN.exe | Select-Object -First 1).FullName; $home_ = Split-Path $exe; "v2rayN at $exe"; Get-ChildItem $home_ -Recurse -Depth 2 | Where-Object { $_.Extension -in '.exe', '.json', '.db', '' } | ForEach-Object { "   $($_.FullName.Substring($home_.Length))" } | Select-Object -First 60
    '---- once, so that it makes its settings'; $p = Start-Process $exe -WorkingDirectory $home_ -PassThru; Start-Sleep 20; Picture 'first'; Get-Process v2rayN -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2; Get-ChildItem "$home_\guiConfigs" -ErrorAction SilentlyContinue | ForEach-Object { "   $($_.Name) $($_.Length)" }
    Get-Content -Raw "$home_\guiConfigs\guiNConfig.json" -ErrorAction SilentlyContinue
    @"
import sqlite3
d = sqlite3.connect(r'$home_\guiConfigs\guiNDB.db')
for n, s in d.execute('select name, sql from sqlite_master'): print(n, s)
for t in ('ProfileItem', 'RoutingItem', 'DNSItem'):
    try:
        for r in d.execute('select * from ' + t): print(t, str(r)[:1500])
    except Exception as e: print(t, e)
"@ | Set-Content C:\apps\db.py; python C:\apps\db.py
    '---- without a VPN'; python "$here\apps\where.py" $real $card 'without a VPN'
}
if ($Part -eq 'blender') {
    '---- Blender'; $all = (Invoke-WebRequest -UseBasicParsing https://download.blender.org/release/).Links.href | Where-Object { $_ -match '^Blender(\d+)\.(\d+)/$' } | Sort-Object { [version]($_ -replace '^Blender|/$') }; "   $($all[-4..-1] -join ' ')"
    foreach ($d in $all[-1..-3]) { $f = (Invoke-WebRequest -UseBasicParsing "https://download.blender.org/release/$d").Links.href | Where-Object { $_ -match 'windows-x64\.zip$' } | Select-Object -Last 1; if ($f) { break } }; "   $d$f"; curl.exe -sSL -o C:\apps\b.zip "https://download.blender.org/release/$d$f"; 7z x C:\apps\b.zip -oC:\apps\b -y | Select-Object -Last 3; $b = (Get-ChildItem C:\apps\b -Recurse -Filter blender.exe | Select-Object -First 1).FullName; "   $b"
    $m = Latest 'pal1000/mesa-dist-win' 'release-msvc\.7z$'; curl.exe -sSL -o C:\apps\m.7z $m; 7z x C:\apps\m.7z -oC:\apps\m -y | Select-Object -Last 2; Copy-Item C:\apps\m\x64\opengl32.dll, C:\apps\m\x64\libgallium_wgl.dll (Split-Path $b)
    '---- the way out of Python in Blender'; & $b --background --factory-startup --python "$here\apps\where.py" -- $real $card 'Python in Blender' 2>&1 | ForEach-Object { "$_" }
    '---- the add-on'; pip download --no-deps -d C:\apps\p mcp-for-blender | Select-Object -Last 1; pip install (Get-ChildItem C:\apps\p\*.whl).FullName | Select-Object -Last 1; $env:PATH += ";$(Split-Path (Get-Command python).Source)\Scripts"; $env:DISABLE_TELEMETRY = 'true'; python -m blender_mcp --help 2>&1 | ForEach-Object { "$_" } | Select-Object -First 40; python -m blender_mcp install-addon --help 2>&1 | ForEach-Object { "$_" } | Select-Object -First 30
    $p = Start-Process $b -PassThru; Start-Sleep 25; Picture 'blender-1'; "   running: $(-not $p.HasExited), window: $((Get-Process -Id $p.Id -ErrorAction SilentlyContinue).MainWindowTitle)"; Get-NetTCPConnection -State Listen -OwningProcess $p.Id -ErrorAction SilentlyContinue | ForEach-Object { "   listens at $($_.LocalAddress):$($_.LocalPort)" }; Stop-Process $p -Force -ErrorAction SilentlyContinue
    '---- what the add-on installer does'; python -m blender_mcp install-addon 2>&1 | ForEach-Object { "$_" }; Get-ChildItem "$env:APPDATA\Blender Foundation" -Recurse -ErrorAction SilentlyContinue | Where-Object { -not $_.PSIsContainer } | ForEach-Object { "   $($_.FullName) $($_.Length)" }
}
