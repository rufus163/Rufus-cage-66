# The second measurement, after zone.ps1: browsers, and the programs that did not understand TZ=America/Los_Angeles or did not look at it. Only for test machines
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'; $here = $PSScriptRoot; $env:PYTHONUTF8 = '1'
Set-TimeZone -Id 'Singapore Standard Time'; Set-Culture en-US; Set-WinHomeLocation -GeoId 244; $l = New-WinUserLanguageList en-US; $l.Add('de-US'); Set-WinUserLanguageList $l -Force 3>$null; "Windows $([Environment]::OSVersion.Version) $env:PROCESSOR_ARCHITECTURE, zone $((Get-TimeZone).Id), region $((Get-WinHomeLocation).HomeLocation)"
$out = 'C:\hear.txt'; $h = Start-Process node -ArgumentList "`"$here\zone\hear.js`" 8898 $out" -WindowStyle Hidden -PassThru; Start-Sleep 1
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"; $chrome = "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"; $fox = "$env:ProgramFiles\Mozilla Firefox\firefox.exe"
function Web($name, $exe, $arguments, $tz) {
    if (-not (Test-Path $exe)) { "  ${name}: not on this PC"; return }; Remove-Item $out -ErrorAction SilentlyContinue; $dir = "C:\web$([Guid]::NewGuid().ToString('N'))"; New-Item -ItemType Directory $dir | Out-Null; $env:TZ = $tz
    $a = if ($exe -like '*firefox*') { @('-no-remote', '-profile', $dir, 'http://127.0.0.1:8898/?x') } else { @("--user-data-dir=$dir", '--no-first-run', '--no-default-browser-check') + $arguments + 'http://127.0.0.1:8898/?x' }
    $p = Start-Process $exe -ArgumentList $a -PassThru; for ($i = 0; $i -lt 40 -and -not (Test-Path $out); $i++) { Start-Sleep -Milliseconds 500 }; "  ${name}: $(if (Test-Path $out) { (Get-Content $out -Encoding UTF8 | Select-Object -First 1) } else { 'nothing' })"
    taskkill /pid $p.Id /t /f 2>&1 | Out-Null; $env:TZ = $null
}
'==== browsers, in a real window'
Web 'Edge as it is' $edge @() $null; Web 'Edge, TZ' $edge @() 'America/Los_Angeles'; Web 'Edge, switch' $edge @('--time-zone-for-testing=America/Los_Angeles') $null; Web 'Edge, TZ and switch' $edge @('--time-zone-for-testing=America/Los_Angeles') 'America/Los_Angeles'
Web 'Chrome, TZ' $chrome @() 'America/Los_Angeles'; Web 'Chrome, switch' $chrome @('--time-zone-for-testing=America/Los_Angeles') $null; Web 'Firefox as it is' $fox @() $null; Web 'Firefox, TZ' $fox @() 'America/Los_Angeles'
Stop-Process $h -Force
'==== programs that need the other way to write it'
Set-Content C:\env.sh 'case "$TZ" in America/Los_Angeles) export TZ=PST8PDT;; esac'; $git = 'C:\Program Files\Git'; New-Item -ItemType Directory -Force C:\repo | Out-Null; & "$git\cmd\git.exe" -C C:\repo init -q
Set-Content C:\z.js "const d=new Date(),o=Intl.DateTimeFormat().resolvedOptions();console.log(o.timeZone,-d.getTimezoneOffset()/60)"; Set-Content C:\pre.js "if (process.env.TZ === 'PST8PDT') process.env.TZ = 'America/Los_Angeles';"
Set-Content C:\z.py "import time,datetime`nprint(time.tzname, -time.timezone/3600, datetime.datetime.now().astimezone().utcoffset(), datetime.datetime(2026,7,1,12).astimezone().utcoffset())"
New-Item -ItemType Directory -Force C:\site | Out-Null; Set-Content C:\site\sitecustomize.py "import os`nif os.environ.get('TZ') == 'America/Los_Angeles':`n    os.environ['TZ'] = 'PST8PDT'`n    import ctypes, sys`n    ctypes.CDLL('ucrtbase')._tzset()"
$env:TZ = 'America/Los_Angeles'; $env:BASH_ENV = 'C:/env.sh'; $env:NODE_OPTIONS = '--require C:/pre.js'; $env:PYTHONPATH = 'C:\site'
"  bash -c date: $(& "$git\bin\bash.exe" -c 'date "+%z %Z"; git -C /c/repo -c user.name=A -c user.email=a@example.com var GIT_COMMITTER_IDENT; ls -l --time-style=full-iso /c/env.sh | cut -c30-; node C:/z.js; python C:/z.py' 2>&1)"
"  bash -lc date: $(& "$git\bin\bash.exe" -lc 'date "+%z %Z"' 2>&1)"; "  Python alone: $(python C:\z.py 2>&1)"; "  Node alone: $(node C:\z.js 2>&1)"
'==== Java'
Set-Content C:\J.java 'public class J { public static void main(String[] a) { System.out.println(java.util.TimeZone.getDefault().getID()); } }'
$java = if ($env:JAVA_HOME) { "$env:JAVA_HOME\bin\java.exe" }; if ($java -and (Test-Path $java)) { $env:JDK_JAVA_OPTIONS = '-Duser.timezone=America/Los_Angeles'; "  JDK_JAVA_OPTIONS: $(& $java C:\J.java 2>&1)"; $env:JDK_JAVA_OPTIONS = $null; $env:JAVA_TOOL_OPTIONS = '-Duser.timezone=America/Los_Angeles'; "  JAVA_TOOL_OPTIONS: $(& $java C:\J.java 2>&1)"; $env:JAVA_TOOL_OPTIONS = $null }
'==== what tells the place without being asked for it'
"  a file's time: cmd $((cmd /c 'dir C:\env.sh' | Select-String 'env.sh').Line.Trim()), Node $(node -e "console.log(require('fs').statSync('C:/env.sh').mtime.toString())")"
"  the PC's own list of changes of the zone: $((Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-Kernel-General'; Id = 22, 24 } -MaxEvents 2 -ErrorAction SilentlyContinue | Measure-Object).Count) entries"
exit 0
