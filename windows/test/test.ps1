# Tries the installed Claude Cage for real: starts it, attacks it, stops it. Run by .github/workflows/windows.yml after install.cmd.
#   test.ps1 -Out FOLDER [-Proxy 1080]
param([string]$Out, [int]$Proxy = 1080, [string]$ProxyLog)
$ErrorActionPreference = 'Continue'; $script:bad = 0
$home_ = "$env:LOCALAPPDATA\ClaudeCage"; $cage = "$home_\app\claudecage.exe"; $share = "$env:PUBLIC\cage"
function Ok($what, $good, $detail) { if ($good) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what  $detail" -ForegroundColor Red; $script:bad++ } }
function Cage { $r = & $cage @args 2>&1 | Out-String; $script:rc = $LASTEXITCODE; $r.Trim() }
function In([string]$script) { Cage shell bash -c $script }
function Root([string]$script) { $b = (Cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage --filter label=com.docker.compose.oneoff=False); Cage docker exec $b bash -c $script }

Write-Host "`nRunning"
$t = Cage status; Ok 'status says it runs' ($rc -eq 0 -and $t -match 'running') $t
Ok 'setup no longer waits for a restart' (-not (Test-Path "$home_\restart") -and -not (Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce -ErrorAction SilentlyContinue).ClaudeCage) ''
$listen = Get-NetTCPConnection -State Listen | Where-Object LocalPort -eq 3000
Ok 'the window is served on 127.0.0.1 only' (($listen.LocalAddress | Sort-Object -Unique) -eq '127.0.0.1') "$($listen.LocalAddress)"
$t = curl.exe -s -o NUL -w '%{http_code}' --noproxy '*' http://127.0.0.1:3000/; Ok 'and asks for a password' ($t -eq '401') $t

Write-Host "`nThe lock"
$t = Cage status; Ok 'locked after setup, as nobody has said yet whose address that is' ($t -match 'LOCKED') $t
$t = In 'curl -s -m 8 -o /dev/null -w "%{http_code}" https://example.com'; Ok 'nothing gets out while it is locked' ($t -eq '000') $t
$t = Cage gate --lines; Write-Host $t; $end = ($t -split "`n" | Where-Object { $_ -match '"gate"' } | Select-Object -Last 1) | ConvertFrom-Json; Ok 'the check asks whether this is your VPN' ($rc -eq 2 -and $end.gate -eq 'ask' -and $end.net -match '^AS\d+ [A-Z]{2}$') "$end"
Ok 'the check for Windows sockets ran' ($t -match 'cannot talk to Windows') ''; Ok 'nothing failed' ($t -notmatch '"kind": ?"bad"') ''
$null = Cage vpn no $end.net; $t = Cage check; Ok 'a no keeps it locked' ($rc -eq 1 -and $t -match 'your own connection') $t
$null = Cage vpn yes $end.net; $w = [Diagnostics.Stopwatch]::StartNew(); $t = Cage check; Write-Host $t; Ok "a yes opens it, once every check has passed ($([int]$w.Elapsed.TotalSeconds) s)" ($rc -eq 0) ''; Ok 'status says so' ((Cage status) -match 'open, through your VPN') ''

Write-Host "`nWays out"
$t = In 'curl -s -m 20 -o /dev/null -w "%{http_code}" https://example.com'; Ok 'the internet works inside' ($t -match '^(200|301|302)$') $t
if ($ProxyLog) { Ok 'and went through the proxy' ((Get-Content $ProxyLog -Raw) -match '1\.1\.1\.1:443') '' }
$t = Root 'for i in $(ls /sys/class/net); do echo $i; done | sort | tr "\n" " "'; Ok 'only the tunnel and Docker''s own link' ($t -match '^eth0 (ifb\d )*lo tun0') $t
$gw = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object IPAddress -ne '127.0.0.1').IPAddress
foreach ($ip in $gw) { $t = Root "timeout 4 bash -c 'exec 3<>/dev/tcp/$ip/445' 2>/dev/null && echo OPEN || echo closed"; Ok "this PC at $ip cannot be reached" ($t -eq 'closed') $t }
$t = & wsl.exe -d ClaudeCage -u root --cd / --exec /bin/sh -c 'ls /mnt; ls /proc/sys/fs/binfmt_misc 2>/dev/null; mount | grep -i drvfs; cat /etc/wsl.conf | grep -c =false' | Out-String; Write-Host $t
$t = & wsl.exe -d ClaudeCage -u root --cd / --exec /bin/sh -c 'ls /mnt/c 2>&1 | head -3; /opt/bin/docker -H unix:///run/cage/docker.sock ps -q | wc -l' | Out-String; Ok 'the engine does not mount the C: drive' ($t -match 'No such file') $t

Write-Host "`nFiles"
Ok 'Claude works in your files unless you say no' ((Cage status) -match '(?m)^your files +on') ''; $null = Cage pc off
Set-Content "$share\from-windows.txt" 'hello from Windows'; $t = In 'cat /workspace/from-windows.txt'; Ok 'Windows file seen inside' ($t -match 'hello from Windows') $t
$null = In 'echo hello from Linux > ~/Documents/from-linux.txt; chmod 755 ~/Documents/from-linux.txt; ln -sf from-linux.txt ~/Documents/link; stat -c %a ~/Documents/from-linux.txt'
Ok 'desktop''s Documents is in the shared folder' ((Get-Content "$share\Documents\from-linux.txt" -ErrorAction SilentlyContinue) -match 'hello from Linux') ''
$t = In 'stat -c "%U %a" ~/Documents/from-linux.txt; cd /workspace && git init -q repo && cd repo && git config user.email a@b && git config user.name x && echo 1 > f && git add f && git commit -qm one && git status --short | wc -l; rm -rf /workspace/repo'; Ok 'permissions and git work there' ($t -match '(?s)abc 755\s+0$') $t
$acl = (Get-Acl $share).Access.IdentityReference.Value -join ', '; Ok 'other accounts cannot open the folder' ($acl -notmatch 'Users|Everyone|INTERACTIVE') $acl

$null = In 'echo "[InternetShortcut]" > ~/Documents/evil.url'; Start-Sleep 2; Ok 'a file that makes Windows connect somewhere is blocked' ((Test-Path "$share\Documents\evil.url.blocked") -and -not (Test-Path "$share\Documents\evil.url")) ((Get-ChildItem "$share\Documents").Name -join ' ')
Write-Host "`nYour own folders"
$mine = "$env:USERPROFILE\work"; New-Item -ItemType Directory -Force "$mine\src" | Out-Null; Set-Content "$mine\src\a.py" 'one'; Set-Content "$mine\.env" 'KEY=1'; $t = Cage sync add $mine; Ok 'a folder is connected' ($rc -eq 0) $t
$t = In 'cat /workspace/Projects/work/src/a.py; ls -A /workspace/Projects/work; echo two > /workspace/Projects/work/src/a.py'; Ok 'Claude has a copy, without the passwords' ($t -match 'one' -and $t -notmatch '\.env') $t
$null = Cage sync sync; Ok 'what Claude changes arrives' ((Get-Content "$mine\src\a.py") -eq 'two') ''

Write-Host "`nAll your files"
$null = Cage pc on; $t = In 'readlink ~/Documents ~/Videos'; Ok 'its Documents are yours now' ($t -match '/home/me/Documents\s+/home/me/Videos') $t; Ok 'and what was in them before stays in the shared folder' (Test-Path "$share\Documents\from-linux.txt") ''
Set-Content "$mine\src\b.py" 'mine'; Push-Location "$mine\src"; $w = [Diagnostics.Stopwatch]::StartNew(); $t = Cage shell bash -c 'pwd; cat b.py; echo direct > b.py; echo new > c.py; mount | grep " /home/me "'; Ok "a terminal starts in the folder you are in, with the real files ($([int]$w.ElapsedMilliseconds) ms)" ($t -match '(?m)^/home/me/work/src\s*$' -and $t -match 'mine') $t; Pop-Location
Ok 'what Claude writes is in the file itself' ((Get-Content "$mine\src\b.py") -eq 'direct' -and (Get-Content "$mine\src\c.py") -eq 'new') ''; Ok 'through the filter, and nothing else' ($t -match 'fuse' -and $t -notmatch '9p|drvfs|virtiofs') $t
$t = In 'cat /home/me/work/.env; ls -A /home/me | tr "\n" " "; ls -d /home/me/AppData /home/me/.ssh /home/me/NTUSER.DAT; grep -rl . /home/me/work/.env; mv /home/me/work/.env /home/me/work/env.txt; cat /home/me/work/env.txt'; Ok 'passwords are kept back, however it is asked' ($t -notmatch 'KEY=1' -and $t -match 'Permission denied') $t
Ok 'what Windows keeps about you is not there at all' ($t -match 'Desktop' -and ([regex]::Matches($t, 'cannot access')).Count -ge 3 -and $t -notmatch '(?m)^[^:]*AppData ') $t; Ok 'and your file is where it was' ((Get-Content "$mine\.env") -eq 'KEY=1') ''
$t = In 'cd /home/me/work && s=$(date +%s%N) && git init -q r && cd r && git config user.email a@b && git config user.name x && for i in $(seq 500); do echo $i > f$i; done && git add -A && git commit -qm one && git status --short | wc -l; e=$(date +%s%N); dd if=/dev/zero of=/home/me/work/big bs=1M count=200 2>&1 | tail -1; echo "$(( (e - s) / 1000000 )) ms for 500 files and git"; rm /home/me/work/big; stat -c "%U %a" f1'; Write-Host "        $t"; Ok 'git works in them' ($t -match '(?m)^0\s*$' -and (Test-Path "$mine\r\f500")) $t
$t = In 'python3 -c "import os,time; t=time.perf_counter(); [os.path.lexists(\"/home/me/x%d\" % i) for i in range(1500)]; print(round((time.perf_counter()-t)/1500*1e6), \"us for one question to Windows\"); os.mkdir(\"/home/me/work/m\"); t=time.perf_counter(); [open(\"/home/me/work/m/%d\" % i, \"w\").close() for i in range(500)]; print(round((time.perf_counter()-t)/500*1e6), \"us for a new file\")"; rm -r /home/me/work/m'; Write-Host "        $t"
$t = In 'safety-check'; Ok 'the safety check in the cage knows the filter' ($rc -eq 0 -and $t -match 'come through the filter on your PC') $t
$null = Cage pc off; $t = In 'ls -A /home/me | wc -l'; Ok 'turned off: your files are gone from the cage' ($t -match '^0') $t; $null = Cage check; Ok 'and the check passes without them' ($rc -eq 0) ''; $null = Cage pc on

Write-Host "`nTerminal words"
$t = Cage shell printf '%s|' 'a b' 'say "hi"' 'back\slash\' '$HOME' "it's"; Ok 'arguments arrive unchanged' ($t -eq 'a b|say "hi"|back\slash\|$HOME|it''s|') $t


Write-Host "`nThe window"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, int e); }'
function Shot($name) { $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $s = New-Object Drawing.Bitmap $i, 900, ([int](900 * $b.Height / $b.Width)); $s.Save("$Out\$name.jpg", [Drawing.Imaging.ImageFormat]::Jpeg); $s.Dispose(); $g.Dispose(); $i.Dispose() }
function Keys($k) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 900 }
New-Item -ItemType Directory -Force $Out | Out-Null
$box = Cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage
$null = Cage docker exec -d -u abc $box bash -c 'export DISPLAY=:1 XAUTHORITY=/config/.XDG/Xauthority XDG_RUNTIME_DIR=/config/.XDG DBUS_SESSION_BUS_ADDRESS=unix:path=/config/.XDG/bus; . /usr/local/lib/cage/clean-env; xfconf-query -c xfce4-terminal -p /misc-show-unsafe-paste-dialog -n -t bool -s false; exec xfce4-terminal --maximize'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
function Press($name, [int]$sec = 60) {      # a button in the window, once it is there
  $any = [Windows.Automation.AutomationElement]; $w = [Diagnostics.Stopwatch]::StartNew(); $is = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $any::NameProperty, $name), (New-Object Windows.Automation.PropertyCondition $any::ControlTypeProperty, ([Windows.Automation.ControlType]::Button)), (New-Object Windows.Automation.PropertyCondition $any::IsOffscreenProperty, $false)
  while ($w.Elapsed.TotalSeconds -lt $sec) { try { $app.Refresh(); $e = $any::FromHandle($app.MainWindowHandle).FindFirst([Windows.Automation.TreeScope]::Descendants, $is); if ($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } } catch { }; Start-Sleep -Milliseconds 300 }; $false
}
function Painted {      # more than one plain colour where the picture should be, and none of the app's own pages there
  $any = [Windows.Automation.AutomationElement]; try { $app.Refresh(); $texts = $any::FromHandle($app.MainWindowHandle).FindAll([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $any::ClassNameProperty, 'TextBlock'), (New-Object Windows.Automation.PropertyCondition $any::IsOffscreenProperty, $false))) | ForEach-Object { $_.Current.Name } } catch { return $false }
  if ($texts -match 'Opening|Starting|Checking|is ready|Try Again|could not') { return $false }
  $r = [Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle).Current.BoundingRectangle; $b = New-Object Drawing.Bitmap 300, 200; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]($r.X + $r.Width * 0.4), [int]($r.Y + $r.Height / 2 - 100), 0, 0, $b.Size)
  $seen = @{}; foreach ($x in 0..59) { foreach ($y in 0..39) { $seen[$b.GetPixel($x * 5, $y * 5).ToArgb()] = 1 } }; $dark = $b.GetPixel(299, 199).GetBrightness(); $g.Dispose(); $b.Dispose(); $seen.Count -gt 3 -or $dark -lt 0.3
}
function Windows_ { Root 'su abc -s /bin/bash -c "XDG_RUNTIME_DIR=/config/.XDG WAYLAND_DISPLAY=wayland-0 /usr/local/lib/cage/windows" 2>&1 | head -5' }
$w = [Diagnostics.Stopwatch]::StartNew(); $null = Cage check; Write-Host "        the check alone takes $([int]$w.Elapsed.TotalSeconds) s"; $w.Restart(); $app = Start-Process "$home_\app\Claude Cage.exe" -PassThru; $ready = Press 'Open Desktop'; Write-Host "        in the window, from its start, $([int]$w.Elapsed.TotalSeconds) s"; $w.Restart(); while ($w.Elapsed.TotalSeconds -lt 40 -and -not (Painted)) { Start-Sleep -Milliseconds 300 }; $took = [int]$w.Elapsed.TotalSeconds; Start-Sleep 2; $app.Refresh()
Ok 'the window opens once every check has passed' ($ready -and -not $app.HasExited -and $app.MainWindowTitle -eq 'Claude Cage') "$($app.MainWindowTitle)"
$null = [W]::SetForegroundWindow($app.MainWindowHandle); Start-Sleep 1; Shot 'window-1'; Ok "and the desktop can be seen, $took s after the button" (Painted) (Get-Content "$home_\window.log" -Raw -ErrorAction SilentlyContinue)
$r = [Windows.Forms.Screen]::PrimaryScreen.Bounds; [Windows.Forms.Cursor]::Position = New-Object Drawing.Point ($r.Width / 2), ($r.Height / 2); [W]::mouse_event(2, 0, 0, 0, 0); [W]::mouse_event(4, 0, 0, 0, 0); Start-Sleep 1
Keys 'echo typed > /workspace/typed.txt{ENTER}'; Ok 'typing reaches the desktop' ((Get-Content "$share\typed.txt" -ErrorAction SilentlyContinue) -eq 'typed') ''
Keys 'cat > /workspace/pasted.txt{ENTER}'; Set-Clipboard "one`r`ntwo"; Keys '^+v'; Start-Sleep 1; Keys '{ENTER}'; Keys '^d'
$t = [IO.File]::ReadAllText("$share\pasted.txt"); Ok 'pasting works, with one line end per line' ($t -eq "one`ntwo`n") ($t -replace "`n", '\n' -replace "`r", '\r')
Keys 'clear; echo copied-in-the-cage{ENTER}'; Keys '^+a'; Keys '^+c'; Start-Sleep 1; $t = Get-Clipboard -Raw; Ok 'copying reaches Windows' ($t -match 'copied-in-the-cage') $t
Shot 'window-2'
$conn = Get-NetTCPConnection -State Established, SynSent -ErrorAction SilentlyContinue | Where-Object { (Get-CimInstance Win32_Process -Filter "ProcessId=$($_.OwningProcess)").CommandLine -match 'webview-3000' }
Ok 'the window talks to 127.0.0.1 only' (@($conn).Count -gt 0 -and -not ($conn | Where-Object RemoteAddress -ne '127.0.0.1')) (($conn | ForEach-Object { "$($_.RemoteAddress):$($_.RemotePort)" }) -join ' ')
$null = $app.CloseMainWindow(); $gone = $app.WaitForExit(10000); Ok 'it closes, and the desktop keeps running' ($gone -and (Cage status) -match 'running') ''

Write-Host "`nClaude Cage Native"
$app = Start-Process "$home_\app\Claude Cage Native.exe" -PassThru; $ready = Press 'Claude'; $null = [W]::SetForegroundWindow($app.MainWindowHandle); $w = [Diagnostics.Stopwatch]::StartNew(); while ($w.Elapsed.TotalSeconds -lt 60 -and -not (Painted)) { Start-Sleep -Milliseconds 500 }; Start-Sleep 5; $app.Refresh(); $t = Windows_; Ok 'it opens, and Claude in it' ($ready -and -not $app.HasExited -and $t -match 'anthropic.claude') $t; Ok 'which can be seen' (Painted) ''; Shot 'native-1'
$t = Root 'su abc -s /bin/bash -c "XDG_RUNTIME_DIR=/config/.XDG WAYLAND_DISPLAY=wayland-0 /usr/local/lib/cage/windows" 2>&1 | head -5; ls /config/.XDG/cage-app; pgrep -fc claude-desktop'; $t; Ok 'the panel stays away' ($t -match '(?m)^/config/.XDG/cage-app') $t
$w = [Diagnostics.Stopwatch]::StartNew(); $null = In 'echo three > /workspace/Projects/work/src/a.py; mkdir -p /workspace/Projects/work/.vscode; echo {} > /workspace/Projects/work/.vscode/tasks.json'; $from = $w.ElapsedMilliseconds; while ($w.ElapsedMilliseconds -lt 15000 -and (Get-Content "$mine\src\a.py") -ne 'three') { Start-Sleep -Milliseconds 20 }
Ok "a change made in the cage is in your folder $($w.ElapsedMilliseconds - $from) ms after its command has ended" ((Get-Content "$mine\src\a.py") -eq 'three') ''; Ok 'but not one that Windows would run' (-not (Test-Path "$mine\.vscode\tasks.json")) ''
$w.Restart(); $null = In 'echo four > /home/me/work/src/d.py'; Ok "with the window open, your real files are there, $($w.ElapsedMilliseconds) ms" ((Get-Content "$mine\src\d.py") -eq 'four') ''
$null = Press 'My PC' 5; Start-Sleep 3; Shot 'native-3'; $null = Press 'work' 5; Start-Sleep 2; Shot 'native-2'; $null = $app.CloseMainWindow(); Ok 'closing it stops the cage' ($app.WaitForExit(60000) -and (Cage status) -notmatch '^running') ''; Start-Sleep 3; $t = (Get-CimInstance Win32_Process -Filter "Name='goldcage.exe'" | Where-Object CommandLine -match ' serve').CommandLine; Ok 'and with it what looks after your files' (-not $t) "$t"; $t = Cage start; Ok 'and it starts again, checked' ($rc -eq 0 -and (Cage status) -match 'open, through your VPN') $t
$null = Cage sync remove work; Ok 'disconnected' ($rc -eq 0 -and (Get-Content "$mine\src\a.py") -eq 'three') ''

Write-Host "`nNative commands"
$t = Cage -y native on; $t; Ok 'native on, after its own attempts to escape' ($rc -eq 0) ''
if ($rc -eq 0) {
  function Host_($c) { $b = Cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage; Cage docker exec -u abc -w /workspace $b bash -c $c }
  Set-Content "$share\a.js" "const fs=require('fs'),cp=require('child_process'),os=require('os');console.log(fs.realpathSync('a.js'),cp.execSync('echo child').toString().trim(),cp.spawnSync('cmd',['/c','exit 3'],{stdio:'ignore'}).status,Object.keys(os.networkInterfaces()).length>0);const s=require('http').createServer((q,r)=>r.end('served')).listen(+process.argv[2]||0,'127.0.0.1',()=>{if(!process.argv[2])fetch('http://127.0.0.1:'+s.address().port).then(r=>r.text()).then(t=>{console.log(t);process.exit()})})"
  $t = Host_ 'hostrun -n "echo a & echo b >&2 & exit 7" 2>/dev/null; echo $?'; Ok 'output and exit code' ($t -match '^a\s+7$') $t
  $t = Host_ 'hostrun -n node -p "process.argv.slice(1).join(\"|\")" "a b" "say \"hi\"" "back\\" "%PATH%" "x&y"'; $t; Ok 'arguments arrive unchanged' ($t -match [regex]::Escape('a b|say "hi"|back\|%PATH%|x&y')) ''
  $t = Host_ 'head -c 30000000 /dev/urandom > /tmp/big; a=$(sha256sum < /tmp/big); b=$(hostrun node -e "process.stdin.pipe(process.stdout)" < /tmp/big | sha256sum); [ "$a" = "$b" ] && echo same'; Ok '30 MB in and out again unchanged' ($t -eq 'same') $t
  $t = Host_ 'hostrun -n node a.js'; Ok 'Node: paths, child programs, its own server' ($t -match 'W:\\a.js child 3 true\s+served') $t
  $t = Host_ 'hostrun -n python -c "import http.server as h,threading,urllib.request as u; s=h.HTTPServer((\"localhost\",0),h.SimpleHTTPRequestHandler); threading.Thread(target=s.serve_forever,daemon=True).start(); print(u.urlopen(\"http://localhost:%d/a.js\" % s.server_port).status)" 2>&1 | tail -1; hostrun -n node -e "require(\"http\").createServer((q,r)=>r.end(\"from node\")).listen(0,\"localhost\",async function(){console.log(await(await fetch(\"http://localhost:\"+this.address().port)).text());process.exit()})" 2>&1 | tail -1'; Ok 'localhost, in Python and Node' ($t -match '200\s+from node') $t
  $t = Host_ 'mkdir -p p && cd p && echo "{\"name\":\"t\",\"version\":\"1.0.0\",\"scripts\":{\"test\":\"node -e \\\"console.log(6*7)\\\"\"}}" > package.json && hostrun -n "npm install --no-fund --no-audit is-odd && npm test" 2>&1 | tail -5'; Ok 'npm install through the proxy, and npm test' ($t -match '42') $t
  $t = Host_ 'hostrun -n "git init -q g && cd g && git -c user.name=a -c user.email=b commit -q --allow-empty -m x && git log --oneline && git ls-remote https://github.com/octocat/Hello-World HEAD" 2>&1'; Ok 'git, also through the proxy' ($t -match ' x\s+[0-9a-f]{40}') $t
  $t = Host_ 'hostrun -n "dotnet new console -o cs --force && cd cs && dotnet run" 2>&1 | tail -4'; Ok '.NET builds and runs a program' ($t -match 'Hello, World') $t
  $t = Host_ "hostrun -n powershell -NoProfile -Command '(Get-ChildItem a.js).Name; [Environment]::UserName + [Environment]::MachineName; exit 4' 2>&1; echo `$?"; Ok 'PowerShell' ($t -match 'a.js' -and $t -match 'DESKTOP' -and $t -match '4$') $t
  $t = Host_ 'hostrun -n "pip download -q --disable-pip-version-check --no-deps -d w six && dir /b w" 2>&1; hostrun -n python -c "import urllib.request as u,ssl; print(u.urlopen(\"https://example.com\").status)" 2>&1 | tail -3'; Ok 'pip, and HTTPS in Python' ($t -match 'six-.*whl\s+200') $t
  $t = Host_ 'hostrun -n "python -m venv v && v\Scripts\pip install -q --disable-pip-version-check --no-binary :all: docopt six && v\Scripts\python -c \"import docopt, six; print(six.__name__)\"" 2>&1 | tail -3'; Ok 'a Python environment of its own' ($t -match '(?m)^six\s*$') $t
  $t = Host_ 'hostrun -n "$(printf "echo first\necho %%TEMP%%")" 2>&1'; Ok 'a script of several lines, and a folder for temporary files' ($t -match 'first\s+W:\\.windows\\tmp') $t
  $t = Host_ 'hostrun -n where python cmd 2>&1'; Ok 'where' ($t -match 'python.exe' -and $t -match 'cmd.exe') $t
  New-Item -ItemType Directory "$share\ws\a" -Force | Out-Null
  Set-Content "$share\ws\package.json" '{"name":"ws","private":true,"workspaces":["a"],"dependencies":{"is-odd":"3.0.1"}}'
  Set-Content "$share\ws\pnpm-workspace.yaml" "packages:`n  - a"
  Set-Content "$share\ws\a\package.json" '{"name":"a","version":"1.0.0","main":"i.js","dependencies":{"is-even":"1.0.0"}}'
  Set-Content "$share\ws\a\i.js" 'module.exports="linked "+require("is-even")(2)'
  $t = Host_ 'cd ws && hostrun -n "npm install --no-fund --no-audit --loglevel=error" 2>&1 >/dev/null; hostrun -n node -p "require(\"a\")+\" \"+require(\"is-odd\")(3)" 2>&1 | tail -1'; Ok 'npm workspace links, and require through them' ($t -match 'linked true true') $t
  $t = Host_ 'cd ws && rm -rf node_modules a/node_modules && hostrun -n "npx -y pnpm@9 install --reporter=append-only" >/dev/null 2>&1; hostrun -n node -p "require(\"is-odd\")(3)" 2>&1 | tail -1; cd a && hostrun -n node -p "require(\"is-even\")(2)" 2>&1 | tail -1'; Ok 'pnpm nested links, resolved through the host' ("$t" -match '(?s)true.*true') $t
  New-Item -ItemType Directory "$share\go" -Force | Out-Null; Set-Content "$share\go\main.go" "package main`nimport (`"fmt`"; `"net/http`")`nfunc main() { r, err := http.Get(`"https://example.com`"); if err != nil { fmt.Println(err) } else { fmt.Println(r.StatusCode) } }"
  $t = Host_ 'cd go && hostrun -n go run main.go 2>&1 | tail -3'; if ([Environment]::GetEnvironmentVariable('Path', 'Machine') -match '\\go\\') { Ok 'HTTPS in Go' ($t -match '200$') $t }
  $t = Host_ 'hostrun -n "curl.exe -s -o NUL https://example.com"; echo $?'; Ok 'HTTPS by Windows itself stays off until asked for' ($t -match '^35$') $t
  $t = Host_ 'hostrun -n node a.js 3777 > /dev/null 2>&1 & sleep 4; hostrun --port 3777; curl -s -m 10 http://localhost:3777; hostrun --port 3777 off; kill %1; sleep 2; tasks=$(hostrun -n "curl.exe -s -m 3 http://127.0.0.1:3777"); echo "[$tasks]"'; Ok 'a server there can be used here, and stops with its command' ($t -match 'served' -and $t -match '\[\]') $t
  $t = Host_ 'timeout 4 hostrun -n node -e "setTimeout(()=>{},60000)"; sleep 1'; $n = @(Get-Process inside -ErrorAction SilentlyContinue).Count; Ok 'stopping hostrun stops the command' ($n -eq 1) "$n left"
  $t = Host_ 'script -qec "stty cols 90 rows 20; hostrun \"mode con & exit 5\"" /dev/null; echo "rc $?"'; Ok 'a terminal of the right size' ($t -match '90' -and $t -match 'rc 5') $t
  $t = Cage check; Ok 'the check sees them, caged' ($rc -eq 0 -and $t -match 'Commands on the PC are on, and kept to the shared folder') $t
  $t = Host_ 'grep -c "Running things on Windows" ~/.claude/CLAUDE.md'; Ok 'Claude Code is told' ($t -eq '1') $t
  $t = Cage native trust on; Ok 'trust on, after another try to escape' ($rc -eq 0) $t
  $t = Host_ "hostrun -n powershell -NoProfile -Command '(Invoke-WebRequest -UseBasicParsing https://example.com).StatusCode' 2>&1; hostrun -n pwsh -NoProfile -Command '(Invoke-WebRequest https://example.com).StatusCode' 2>&1"; Ok 'then PowerShell can download, also through the proxy' ($t -match '^200\s+200') $t
  $t = Host_ 'hostrun -n "dotnet new console -o nu --force && cd nu && dotnet add package Humanizer.Core && dotnet build" 2>&1 | tail -8'; Ok 'and .NET gets its packages' ($t -match 'Build succeeded') $t
  $t = Cage native trust off; Ok 'trust off' ($rc -eq 0) $t
  $t = Cage native gpu on; Ok 'gpu on' ($rc -eq 0) $t; $t = Cage native status; Ok 'status' ($t -match 'running') $t
  $t = Cage -y native off; Ok 'native off' ($rc -eq 0) $t; $t = Host_ 'hostrun ls 2>&1; grep -c "Running things" ~/.claude/CLAUDE.md'; Ok 'and gone' ($t -match 'are off' -and $t -match '0$') $t
  $t = (Get-Acl 'HKLM:\SYSTEM\CurrentControlSet\Services\WinSock2').Sddl + (Get-Acl $share).Sddl; Ok 'its permissions are taken back' ($t -notmatch 'S-1-15-2-\d+-\d+') $t
}

Write-Host "`nThe graphics card"
# There is no real one here. This puts a stand-in for its driver where WSL has it, next to one that must stay out of sight
$stand = @'
import os, subprocess, sys
os.setns(os.pidfd_open(int(open("/run/cage/engine.pid").read())), os.CLONE_NEWNS); os.chdir("/")
run = lambda *c: subprocess.run(c, capture_output=True, text=True)
lib, drivers, own = "/usr/lib/wsl/lib", "/usr/lib/wsl/drivers", "/run/cage/no-real-card"
if sys.argv[1] == "on":
    print("dxg:", os.path.exists("/dev/dxg"), "libraries:", " ".join(sorted(os.listdir(lib))) if os.path.isdir(lib) else "none", "drivers:", len(os.listdir(drivers)) if os.path.isdir(drivers) else "none")
    if not os.path.exists("/dev/dxg"): run("mknod", "/dev/dxg", "c", "1", "3"); open(own, "w").close()
    for d in (lib, drivers): os.makedirs(d, exist_ok=True)
    print(run("mount", "-t", "tmpfs", "none", drivers).stderr)
    for d, f in (("nv_dispi.inf_amd64_test", "libnvwgf2umx.so"), ("nv_dispi.inf_amd64_test", "libnvidia-ml.so.1"), ("mainboard.inf_amd64_test", "libboard.so")):
        os.makedirs(f"{drivers}/{d}", exist_ok=True); open(f"{drivers}/{d}/{f}", "w").write("x")
else:
    run("umount", "-l", drivers)
    if os.path.exists(own): os.unlink("/dev/dxg"); os.unlink(own)
'@
function Card_($what) { $b = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($stand -replace "`r", ''))); (& wsl.exe -d ClaudeCage -u root --cd / --exec /bin/sh -c "echo $b | base64 -d > /tmp/stand.py; /opt/python/bin/python3 -I /tmp/stand.py $what 2>&1" | Out-String).Trim() }
function Given { $b = Cage docker ps -q --filter label=com.docker.compose.service=desktop --filter label=com.docker.compose.project=goldcage --filter label=com.docker.compose.oneoff=False; "$b " + (Cage docker inspect -f '{{len .HostConfig.Devices}} {{len .Mounts}}' $b) }
$t = Cage gpu; Ok 'not used until you say so' ($t -match '^off') $t; $was = Given
$t = Cage -y gpu on; Ok 'without an NVIDIA card it says so' ($rc -eq 1 -and $t -match 'NVIDIA|does not hand') $t; Ok 'and leaves everything as it was' ((Given) -eq $was -and (Cage gpu) -match '^off') "$was, now $(Given)"
Write-Host "        $(Card_ 'on')"
$t = Cage -y gpu on; Write-Host $t; Ok 'one that does not work in there: turns itself off again' ($rc -eq 1 -and $t -match 'does not work in the cage' -and (Cage gpu) -match '^off' -and (Given) -match ' 0 2$') "$(Given)"
$c = "$home_\profiles\default\config"; (Get-Content $c) -replace '^GPU=.*', 'GPU=on' | Set-Content $c; $t = Cage start; Ok 'with it, the cage starts' ($rc -eq 0 -and (Given) -match ' 1 4$') "$t $(Given)"
$t = Cage gpu; Write-Host $t; Ok 'says what the card really does' ($t -match '^on' -and $t -match 'encodes the picture' -and $t -match '3D pages') $t
$t = Cage check; Ok 'the check passes, and tells what it costs' ($rc -eq 0 -and $t -match 'as you allowed' -and $t -match 'no device but your graphics card') $t
$t = In 'ls /usr/lib/wsl/drivers; wc -c < /usr/lib/wsl/drivers/nv_dispi.inf_amd64_test/libnvidia-ml.so.1; /sbin/ldconfig -p | grep -c /usr/lib/wsl/lib; /usr/local/lib/cage/graphics 2>&1'; Write-Host $t; Ok 'only its own driver is in there' ($t -match 'nv_dispi' -and $t -notmatch 'mainboard') $t; Ok 'and not what prints its ID' ($t -match 'nv_dispi\S+\s+0\s') $t
$t = Cage -y gpu off; Ok 'turned off' ($rc -eq 0 -and (Given) -match ' 0 2$' -and (In 'ls /dev/dxg /usr/lib/wsl 2>&1 | grep -c "No such"') -eq '2') "$t $(Given)"; $t = Cage check; Ok 'and the check finds it out of reach' ($rc -eq 0 -and $t -match 'graphics card.*out of reach') $t; $null = Card_ 'off'
$b = ((Given) -split ' ')[0]; $x = Cage docker run -d --rm --network none --entrypoint sleep goldcage-desktop 60; Ok 'commands go to the cage, not to something else made from its image' ((In 'cat /sys/class/net/tun0/operstate 2>&1') -notmatch 'No such') "$b $x"; $null = Cage docker rm -f $x

Write-Host "`nWhen things break"
$px = Get-CimInstance Win32_Process -Filter "Name='python.exe'" | Where-Object CommandLine -match 'proxy.py'
$px | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 1
$t = In 'curl -s -m 8 -o /dev/null -w "%{http_code}" https://example.com; curl -s -m 5 -o /dev/null -w " %{http_code}" --resolve example.org:443:93.184.215.14 https://example.org'; Ok 'proxy gone: nothing gets out' ($t -eq '000 000') $t
Start-Process python -ArgumentList "$PSScriptRoot\proxy.py $Proxy $ProxyLog" -WindowStyle Hidden; Start-Sleep 2
$t = In 'for i in $(seq 12); do c=$(curl -s -m 5 -o /dev/null -w "%{http_code}" https://example.com); [ "$c" != 000 ] && break; sleep 4; done; echo $c'; Ok 'proxy back: online again by itself' ($t -match '^(200|30.)$') $t
Get-CimInstance Win32_Process -Filter "Name='goldcage.exe'" | Where-Object CommandLine -match ' keeper ' | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 25
$t = & wsl.exe --list --running | Out-String; Ok 'goldcage.exe killed: the engine stops too' ($t -notmatch 'ClaudeCage') $t
$t = Cage start; Ok 'and starts again' ($rc -eq 0 -and (Cage status) -match 'open, through your VPN') $t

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
$c = "$home_\profiles\second\config"; $vol = ((Get-Content $c) -match '^DATA_VOLUME=') -replace '^DATA_VOLUME=', ''
$null = Cage -p second stop; $ids = -split (Cage docker ps -aq --filter label=com.docker.compose.project=goldcage-second); $null = Cage docker rm -f @ids; $t = Cage docker volume rm "$vol"; Ok 'its data is lost' ($rc -eq 0) $t
$t = Cage -p second start; Ok 'which it says, rather than start an empty one' ($rc -ne 0 -and $t -match 'is missing') $t
(Get-Content $c) -notmatch '^HAD_DATA=' | Set-Content $c; $t = Cage -p second start; Ok 'but a setup that stopped before there was any goes on' ($rc -eq 0) $t
$null = Cage -y profile rm second; Ok 'is removed again' ((Cage profiles) -notmatch 'second') ''
Remove-Item "$share\*" -Recurse -Force -ErrorAction SilentlyContinue
$t = Cage stop; Ok 'stop' ($rc -eq 0 -and $t -match 'Stopped') $t
$t = & wsl.exe --list --running | Out-String; Ok 'and nothing keeps running' ($t -notmatch 'ClaudeCage') $t

Write-Host "`nUpdating"
New-Item -ItemType Directory -Force "$share\Documents" | Out-Null; Set-Content "$share\Documents\old.txt" 'old'; $null = In 'echo still-me > ~/marker2'; $t = Cage upgrade; Ok 'the newest version over this one' ($rc -eq 0 -and (In 'cat ~/marker2') -match 'still-me') $t
Ok 'says where earlier documents are' ($t -match [regex]::Escape("$share\Documents")) $t; $null = Cage stop

Write-Host "`nRemoving it"
$t = '' | & $cage uninstall 2>&1 | Out-String; Ok 'it lists what would go, and does nothing without a yes' ($LASTEXITCODE -eq 1 -and $t -match 'deleted for good' -and $t -match 'Recycle Bin' -and $t -match 'Nothing was changed' -and (Test-Path $cage)) $t; $t
Set-Content "$share\keep.txt" 'x'; Push-Location $home_; $t = '' | & $cage -y uninstall 2>&1 | Out-String; $rc = $LASTEXITCODE; Pop-Location; $t; Ok 'with a yes it goes' ($rc -eq 0 -and $t -match 'is gone from this PC') ''
Ok 'the engine too' ((& wsl.exe --list --quiet | Out-String) -notmatch 'ClaudeCage') ''; Ok 'its folder too' (-not (Test-Path $home_)) (Get-ChildItem $home_ -Recurse -ErrorAction SilentlyContinue | Select-Object -First 9 | Out-String)
Ok 'and its place in the Start menu, and the command' (-not (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Claude Cage*.lnk") -and [Environment]::GetEnvironmentVariable('Path', 'User') -notmatch 'ClaudeCage') ''
$t = (New-Object -ComObject Shell.Application).NameSpace(10).Items() | ForEach-Object { $_.Name }; Ok 'the shared folder is in the Recycle Bin' (-not (Test-Path $share) -and $t -contains 'cage') "$t"
Ok 'your own files are as they were' ((Get-Content "$mine\src\b.py") -eq 'direct' -and (Get-Content "$mine\.env") -eq 'KEY=1') ''; $w = [Diagnostics.Stopwatch]::StartNew(); while ($w.Elapsed.TotalSeconds -lt 20 -and (Get-ChildItem $env:LOCALAPPDATA -Filter 'ClaudeCage-removing-*')) { Start-Sleep 1 }; Ok 'and nothing is left of what removed it' (-not (Get-ChildItem $env:LOCALAPPDATA -Filter 'ClaudeCage-removing-*')) ''
$t = '' | cmd /c "$PSScriptRoot\..\remove.cmd" 2>&1 | Out-String; Ok 'run again from the download: nothing there' ($LASTEXITCODE -eq 0 -and $t -match 'There is nothing of Claude Cage') $t

Write-Host "`n$bad problem(s)"; exit $bad
