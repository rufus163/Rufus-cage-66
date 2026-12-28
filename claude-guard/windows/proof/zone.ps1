# Which programs follow which setting: the PC is set to Singapore, and each kind of program is asked where it is. First as it is, then with each way to tell it
# "Los Angeles, United States" that only counts for that program and not for the whole PC. Changes the PC it runs on: only for test machines
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'; $here = $PSScriptRoot; $env:PYTHONUTF8 = '1'; $env:PYTHONIOENCODING = 'utf-8'; $arm = $env:PROCESSOR_ARCHITECTURE -eq 'ARM64'; $cpu = if ($arm) { 'arm64' } else { 'x64' }
Set-TimeZone -Id 'Singapore Standard Time'; Set-Culture en-SG; Set-WinHomeLocation -GeoId 215; $l = New-WinUserLanguageList en-SG; $l.Add('de-CH'); $l.Add('zh-Hans-SG'); Set-WinUserLanguageList $l -Force; Set-WinSystemLocale en-SG; "Windows $([Environment]::OSVersion.Version) $env:PROCESSOR_ARCHITECTURE, set to $((Get-TimeZone).Id), $((Get-WinHomeLocation).HomeLocation), $((Get-WinUserLanguageList).LanguageTag -join ' ')"
curl.exe -sSL -o C:\electron.zip "https://github.com/electron/electron/releases/download/v45.8.2/electron-v45.8.2-win32-$cpu.zip"; Expand-Archive C:\electron.zip C:\electron; Copy-Item "$here\zone" C:\zone -Recurse
$net = 'Framework64', 'Framework' | ForEach-Object { "$env:WINDIR\Microsoft.NET\$_\v4.0.30319\csc.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1; & $net /nologo /platform:x64 /out:C:\zone\win.exe C:\zone\win.cs
New-Item -ItemType Directory -Force C:\bun | Out-Null; $kind = if ($arm) { 'aarch64' } else { 'x64' }; $v = (npm view "@oven/bun-windows-$kind" version 2>$null | Select-Object -Last 1); if ($v) { npm pack "@oven/bun-windows-$kind@$v" --pack-destination C:\bun 2>&1 | Select-Object -Last 1; tar -xf (Get-ChildItem C:\bun\*.tgz | Select-Object -First 1).FullName -C C:\bun }; $bun = (Get-ChildItem C:\bun -Recurse -Filter bun.exe | Select-Object -First 1).FullName
$from = 'https://downloads.claude.ai/claude-code-releases'; $cc = (curl.exe -sS "$from/latest").Trim(); curl.exe -sS -o C:\cc.exe "$from/$cc/win32-$cpu/claude.exe"; "Claude Code $cc, Bun $v at $bun"
$git = 'C:\Program Files\Git'; New-Item -ItemType Directory -Force C:\repo | Out-Null; & "$git\cmd\git.exe" -C C:\repo init -q; Set-Content C:\go.go "package main`nimport (`"fmt`"; `"time`")`nfunc main() { fmt.Println(time.Now().Format(`"-0700 MST`"), time.Local) }"; if (Get-Command go -ErrorAction SilentlyContinue) { go build -o C:\go.exe C:\go.go }
Set-Content C:\z.js "const d=new Date(),o=Intl.DateTimeFormat().resolvedOptions();console.log(o.timeZone,-d.getTimezoneOffset()/60,o.locale,d.toLocaleString())"; Set-Content C:\z.py "import time,datetime,locale`nprint(time.tzname, -time.timezone/3600, datetime.datetime.now().astimezone().utcoffset(), locale.getlocale())"
Set-Content C:\J.java 'public class J { public static void main(String[] a) { System.out.println(java.util.TimeZone.getDefault().getID() + " " + java.util.Locale.getDefault()); } }'
function Short($s) { (("$s" -replace '\s+', ' ').Trim()); }
function One($name, $do) { $o = try { Short (& $do 2>&1 | Out-String) } catch { "error $_" }; "  ${name}: $($o.Substring(0, [Math]::Min(420, $o.Length)))" }
function Page($f, $o) { if ($o -is [string]) { "  ${f}: $o" } else { "  ${f}: $($o.zone) $($o.offset), $($o.locale), $($o.text), $($o.languages)" } }
function All($what, $switches = @(), $more = $true) {
    "==== $what"
    $env:ZONE_OUT = "C:\zone\out.json"; Remove-Item $env:ZONE_OUT -ErrorAction SilentlyContinue; $p = Start-Process C:\electron\electron.exe -ArgumentList (@('C:\zone') + $switches) -PassThru; if (-not $p.WaitForExit(40000)) { $p.Kill() }
    if (Test-Path $env:ZONE_OUT) { $j = Get-Content $env:ZONE_OUT -Raw -Encoding UTF8 | ConvertFrom-Json; if ($j.error) { "  Electron: $($j.error)" } else { Page 'Electron, the program' $j.main; Page 'Electron, a page' $j.page; Page 'Electron, a worker of a page' $j.worker; Page 'Electron, a helper' $j.helper; "  Electron, languages: $($j.app.locale), country $($j.app.country), system $($j.app.system), preferred $($j.app.preferred)" } } else { '  Electron: nothing' }
    if (-not $more) { return }
    One 'Edge, a page' { $o = & "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" --headless=new --disable-gpu --no-first-run --user-data-dir=C:\edge$([Guid]::NewGuid().ToString('N')) $switches --dump-dom file:///C:/zone/page.html 2>$null | Out-String; [regex]::Match($o, 'ZONE [^<]*').Value }
    One 'Node' { node C:\z.js }; if ($bun) { One 'Bun, which Claude Code is made with' { & $bun C:\z.js } }; One 'Python' { python C:\z.py }
    One 'PowerShell 5' { powershell -NoProfile -Command '"$((Get-TimeZone).Id), $(Get-Date -Format zzz), $((Get-Culture).Name), $((Get-UICulture).Name), $((Get-WinHomeLocation).HomeLocation), $((Get-WinSystemLocale).Name)"' }; if (Get-Command pwsh -ErrorAction SilentlyContinue) { One 'PowerShell 7' { pwsh -NoProfile -Command '"$((Get-TimeZone).Id), $(Get-Date -Format zzz), $((Get-Culture).Name)"' } }
    One 'tzutil' { tzutil /g }; One 'systeminfo' { (systeminfo /fo csv | ConvertFrom-Csv | ForEach-Object { $_.'Time Zone', $_.'System Locale', $_.'Input Locale' }) -join ' | ' }; One 'cmd' { cmd /c 'echo %DATE% %TIME%' }; One 'Git, in a commit' { & "$git\cmd\git.exe" -C C:\repo -c user.name=A -c user.email=a@example.com var GIT_COMMITTER_IDENT }; One "Git's bash" { & "$git\bin\bash.exe" -c 'date "+%z %Z %c"' }
    if (Test-Path C:\go.exe) { One 'a program in Go' { C:\go.exe } }; $java = if ($env:JAVA_HOME) { "$env:JAVA_HOME\bin\java.exe" }; if ($java -and (Test-Path $java)) { One 'Java' { & $java C:\J.java } }
    'Windows itself:'; C:\zone\win.exe
}
# what Claude Code tells its server by itself
function Code($what) {
    Set-Content C:\model.log ''; Set-Content C:\steps.json '[]'; $m = Start-Process python -ArgumentList "`"$here\model.py`" 8899 C:\model.log C:\steps.json C:\all.txt" -WindowStyle Hidden -PassThru; Start-Sleep 2; Remove-Item C:\all.txt -ErrorAction SilentlyContinue; $env:ANTHROPIC_BASE_URL = 'http://127.0.0.1:8899'; $env:ANTHROPIC_API_KEY = 'sk-ant-made-up-00000000000000000000'; Push-Location C:\repo
    $null = & C:\cc.exe -p 'hello' 2>&1 | Out-String; Pop-Location; Stop-Process $m -Force -ErrorAction SilentlyContinue; $t = if (Test-Path C:\all.txt) { [IO.File]::ReadAllText('C:\all.txt') } else { '' }; "  Claude Code ($what): " + $t.Length + ' letters sent; ' + (([regex]::Matches($t, '(?i)[^"\\]{0,40}(today.{0,3}s date|current date|date is|time ?zone|Singapore|Los_Angeles|GMT[+-]\d+|[+-]08:?00|en-SG|en-US)[^"\\]{0,60}') | ForEach-Object Value | Select-Object -Unique -First 12) -join ' | '); $env:ANTHROPIC_BASE_URL = $env:ANTHROPIC_API_KEY = $null
}
"now it is $([DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm')) UTC"
All 'as this PC is set: Singapore'; Code 'as it is'
$env:TZ = 'America/Los_Angeles'; All 'TZ=America/Los_Angeles'; Code 'TZ=America/Los_Angeles'
$env:TZ = 'PST8PDT'; All 'TZ=PST8PDT'; $env:TZ = $null
All 'the switch --time-zone-for-testing=America/Los_Angeles' @('--time-zone-for-testing=America/Los_Angeles') $false
All 'the switch --lang=en-US' @('--lang=en-US') $false
'---- now the settings of this account only: region United States, the same languages with the region changed'
$i = 'HKCU:\Control Panel\International'; reg export 'HKCU\Control Panel\International' C:\intl.reg /y | Out-Null; Get-Content C:\intl.reg | Select-Object -First 80
Set-Culture en-US; Set-WinHomeLocation -GeoId 244; $l = New-WinUserLanguageList en-US; $l.Add('de-US'); $l.Add('zh-Hans-US'); try { Set-WinUserLanguageList $l -Force } catch { "languages: $_" }; "   languages now: $((Get-WinUserLanguageList).LanguageTag -join ' ')"
$env:TZ = 'America/Los_Angeles'; All 'TZ=America/Los_Angeles and this account set to the United States'; Code 'both'
reg export 'HKCU\Control Panel\International' C:\intl.reg /y | Out-Null; Get-Content C:\intl.reg | Select-Object -First 80; exit 0
