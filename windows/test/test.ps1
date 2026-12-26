# Tries the installed Claude Cage for real: starts it, attacks it, stops it. Run by .github/workflows/windows.yml after install.cmd.
#   test.ps1 -Out FOLDER [-Proxy 1080]
param([string]$Out, [int]$Proxy = 1080, [string]$ProxyLog)
$ErrorActionPreference = 'Continue'; $script:bad = 0
$home_ = "$env:LOCALAPPDATA\ClaudeCage"; $cage = "$home_\app\goldcage.exe"; $share = "$env:PUBLIC\cage"
function Ok($what, $good, $detail) { if ($good) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what  $detail" -ForegroundColor Red; $script:bad++ } }
function Cage { $r = & $cage @args 2>&1 | Out-String; $script:rc = $LASTEXITCODE; $r.Trim() }
function In([string]$script) { Cage shell bash -c $script }
function Root([string]$script) { $b = (Cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage); Cage docker exec $b bash -c $script }

Write-Host "`nRunning"
$t = Cage status; Ok 'status says it runs' ($rc -eq 0 -and $t -match 'running') $t
$listen = Get-NetTCPConnection -State Listen | Where-Object LocalPort -eq 3000
Ok 'the window is served on 127.0.0.1 only' (($listen.LocalAddress | Sort-Object -Unique) -eq '127.0.0.1') "$($listen.LocalAddress)"
$t = curl.exe -s -o NUL -w '%{http_code}' --noproxy '*' http://127.0.0.1:3000/; Ok 'and asks for a password' ($t -eq '401') $t

Write-Host "`nPrivacy check"
$t = Cage check; Write-Host $t; Ok 'box-check passes' ($rc -eq 0) ''
Ok 'the check for Windows sockets ran' ($t -match 'cannot talk to Windows') ''

Write-Host "`nWays out"
$t = In 'curl -s -m 20 -o /dev/null -w "%{http_code}" https://example.com'; Ok 'the internet works inside' ($t -match '^(200|301|302)$') $t
if ($ProxyLog) { Ok 'and went through the proxy' ((Get-Content $ProxyLog -Raw) -match '1\.1\.1\.1:443') '' }
$t = Root 'for i in $(ls /sys/class/net); do echo $i; done | sort | tr "\n" " "'; Ok 'only the tunnel and Docker''s own link' ($t -match '^eth0 (ifb\d )*lo tun0') $t
$gw = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object IPAddress -ne '127.0.0.1').IPAddress
foreach ($ip in $gw) { $t = Root "timeout 4 bash -c 'exec 3<>/dev/tcp/$ip/445' 2>/dev/null && echo OPEN || echo closed"; Ok "this PC at $ip cannot be reached" ($t -eq 'closed') $t }
$t = & wsl.exe -d ClaudeCage -u root --cd / --exec /bin/sh -c 'ls /mnt; ls /proc/sys/fs/binfmt_misc 2>/dev/null; mount | grep -i drvfs; cat /etc/wsl.conf | grep -c =false' | Out-String; Write-Host $t
$t = & wsl.exe -d ClaudeCage -u root --cd / --exec /bin/sh -c 'ls /mnt/c 2>&1 | head -3; /opt/bin/docker -H unix:///run/cage/docker.sock ps -q | wc -l' | Out-String; Ok 'the engine does not mount the C: drive' ($t -match 'No such file') $t

Write-Host "`nFiles"
Set-Content "$share\from-windows.txt" 'hello from Windows'; $t = In 'cat /workspace/from-windows.txt'; Ok 'Windows file seen inside' ($t -match 'hello from Windows') $t
$null = In 'echo hello from Linux > ~/Documents/from-linux.txt; chmod 755 ~/Documents/from-linux.txt; ln -sf from-linux.txt ~/Documents/link; stat -c %a ~/Documents/from-linux.txt'
Ok 'desktop''s Documents is in the shared folder' ((Get-Content "$share\Documents\from-linux.txt" -ErrorAction SilentlyContinue) -match 'hello from Linux') ''
$t = In 'stat -c "%U %a" ~/Documents/from-linux.txt; cd /workspace && git init -q repo && cd repo && git config user.email a@b && git config user.name x && echo 1 > f && git add f && git commit -qm one && git status --short | wc -l; rm -rf /workspace/repo'; Ok 'permissions and git work there' ($t -match '(?s)abc 755\s+0$') $t
$acl = (Get-Acl $share).Access.IdentityReference.Value -join ', '; Ok 'other accounts cannot open the folder' ($acl -notmatch 'Users|Everyone|INTERACTIVE') $acl

Write-Host "`nTerminal words"
$t = Cage shell printf '%s|' 'a b' 'say "hi"' 'back\slash\' '$HOME' "it's"; Ok 'arguments arrive unchanged' ($t -eq 'a b|say "hi"|back\slash\|$HOME|it''s|') $t


Write-Host "`nThe window"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, int e); }'
function Shot($name) { $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $i.Save("$Out\$name.png"); $g.Dispose(); $i.Dispose() }
function Keys($k) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 900 }
New-Item -ItemType Directory -Force $Out | Out-Null
$box = Cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage
$null = Cage docker exec -d -u abc $box bash -c 'export DISPLAY=:1 XAUTHORITY=/config/.XDG/Xauthority XDG_RUNTIME_DIR=/config/.XDG DBUS_SESSION_BUS_ADDRESS=unix:path=/config/.XDG/bus; . /usr/local/lib/cage/clean-env; exec xfce4-terminal --maximize'
$app = Start-Process "$home_\app\Claude Cage.exe" -PassThru; Start-Sleep 25; $app.Refresh()
Ok 'the window is open' (-not $app.HasExited -and $app.MainWindowTitle -eq 'Claude Cage') "$($app.MainWindowTitle)"
$null = [W]::SetForegroundWindow($app.MainWindowHandle); Start-Sleep 1; Shot 'window-1'
$r = [Windows.Forms.Screen]::PrimaryScreen.Bounds; [Windows.Forms.Cursor]::Position = New-Object Drawing.Point ($r.Width / 2), ($r.Height / 2); [W]::mouse_event(2, 0, 0, 0, 0); [W]::mouse_event(4, 0, 0, 0, 0); Start-Sleep 1
Keys 'echo typed > /workspace/typed.txt{ENTER}'; Ok 'typing reaches the desktop' ((Get-Content "$share\typed.txt" -ErrorAction SilentlyContinue) -eq 'typed') ''
Keys 'cat > /workspace/pasted.txt{ENTER}'; Set-Clipboard "one`r`ntwo"; Keys '^+v'; Start-Sleep 1; Keys '{ENTER}'; Keys '^d'
$t = [IO.File]::ReadAllText("$share\pasted.txt"); Ok 'pasting works, with one line end per line' ($t -eq "one`ntwo`n") ($t -replace "`n", '\n' -replace "`r", '\r')
Keys 'clear; echo copied-in-the-cage{ENTER}'; Keys '^+a'; Keys '^+c'; Start-Sleep 1; $t = Get-Clipboard -Raw; Ok 'copying reaches Windows' ($t -match 'copied-in-the-cage') $t
Shot 'window-2'
$conn = Get-NetTCPConnection -State Established, SynSent -ErrorAction SilentlyContinue | Where-Object { (Get-CimInstance Win32_Process -Filter "ProcessId=$($_.OwningProcess)").CommandLine -match 'webview-3000' }
Ok 'the window talks to 127.0.0.1 only' (@($conn).Count -gt 0 -and -not ($conn | Where-Object RemoteAddress -ne '127.0.0.1')) (($conn | ForEach-Object { "$($_.RemoteAddress):$($_.RemotePort)" }) -join ' ')
$null = $app.CloseMainWindow(); $gone = $app.WaitForExit(10000); Ok 'it closes, and the desktop keeps running' ($gone -and (Cage status) -match 'running') ''

Write-Host "`nWhen things break"
$px = Get-CimInstance Win32_Process -Filter "Name='python.exe'" | Where-Object CommandLine -match 'proxy.py'
$px | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 1
$t = In 'curl -s -m 8 -o /dev/null -w "%{http_code}" https://example.com; curl -s -m 5 -o /dev/null -w " %{http_code}" --resolve example.org:443:93.184.215.14 https://example.org'; Ok 'proxy gone: nothing gets out' ($t -eq '000 000') $t
Start-Process python -ArgumentList "$PSScriptRoot\proxy.py $Proxy $ProxyLog" -WindowStyle Hidden; Start-Sleep 2
$t = In 'curl -s -m 30 -o /dev/null -w "%{http_code}" https://example.com'; Ok 'proxy back: online again by itself' ($t -match '^(200|30.)$') $t
Get-CimInstance Win32_Process -Filter "Name='goldcage.exe'" | Where-Object CommandLine -match ' keeper ' | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 25
$t = & wsl.exe --list --running | Out-String; Ok 'goldcage.exe killed: the engine stops too' ($t -notmatch 'ClaudeCage') $t
$t = Cage start; Ok 'and starts again' ($rc -eq 0) $t

Write-Host "`nData"
$null = In 'echo keep-me > ~/marker; sudo mkdir -p /opt/mine && echo keep-me-too | sudo tee /opt/mine/f >/dev/null'
$t = Cage backup "$Out\b.tar.gz"; Ok 'backup' ($rc -eq 0) $t
$null = In 'rm ~/marker'; $t = Cage restore "$Out\b.tar.gz"; Ok 'restore' ($rc -eq 0) $t; Remove-Item "$Out\b.tar.gz" -ErrorAction SilentlyContinue
$t = In 'cat ~/marker; for i in $(seq 30); do [ -e /opt/mine/f ] && break; sleep 1; done; cat /opt/mine/f'; Ok 'the home folder and files elsewhere are back' ($t -match 'keep-me\s+keep-me-too') $t
$t = Cage config SCALE 1.5; Ok 'changing a setting' ($rc -eq 0) $t
$t = Cage config HOST_PORTS 8123; $web = Start-Process python -ArgumentList '-m http.server 8123 --bind 127.0.0.1' -WindowStyle Hidden -PassThru; Start-Sleep 2
$t = In 'curl -s -m 5 -o /dev/null -w "%{http_code} " http://host.docker.internal:8123/; curl -s -m 5 -o /dev/null -w "%{http_code}" http://host.docker.internal:445/'; Ok 'HOST_PORTS opens that port and no other' ($t -match '^200 000$') $t
$t = Cage -y profile new second --proxy $Proxy; Ok 'a second profile' ($rc -eq 0) $t
$t = Cage -p second shell bash -c 'ls ~/marker /workspace/from-windows.txt 2>&1 | grep -c "No such"'; Ok 'which has none of the first one''s files' ($t -match '2$') $t
$null = Cage -y profile rm second; Ok 'is removed again' ((Cage profiles) -notmatch 'second') ''
$t = Cage stop; Ok 'stop' ($rc -eq 0 -and $t -match 'Stopped') $t
$t = & wsl.exe --list --running | Out-String; Ok 'and nothing keeps running' ($t -notmatch 'ClaudeCage') $t

Write-Host "`n$bad problem(s)"; exit $bad
