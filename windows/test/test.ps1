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

Write-Host "`n$bad problem(s)"; exit $bad
