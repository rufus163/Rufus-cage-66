# Claude's small features, tried with an app that is made like it: first without the wall, then behind it. Part of test.ps1
$folder = "$h\Documents"; $free = "$h\features.json"; $in = 'C:\Users\ClaudeGuard\features.json'; $theme = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
function Now($f) { try { Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $null } }
function Windows_ { @((New-Object -ComObject Shell.Application).Windows() | Where-Object { $_.LocationURL -match 'Documents' }).Count }
function Features($f, $what) {
    for ($i = 0; $i -lt 90 -and -not (Now $f).done; $i++) { Start-Sleep 1 }; $j = Now $f; foreach ($p in $j.PSObject.Properties) { "      $($p.Name): $($p.Value)" }; $r = @{ all = $j }
    foreach ($k in 0x11, 0x12, 0x10, 0x78) { [W.U]::keybd_event($k, 0, 0, [IntPtr]::Zero) }; foreach ($k in 0x78, 0x10, 0x12, 0x11) { [W.U]::keybd_event($k, 0, 2, [IntPtr]::Zero) }; Start-Sleep 2; $r.shortcut = (Now $f).shortcut
    $p = powercfg /requests | Out-String; $r.awake = $p -match '(?s)DISPLAY:.*electron\.exe'; "      powercfg: $((($p -split "`r?`n") -match 'electron|\[PROCESS\]') -join ' | ')"
    $was = (Get-ItemProperty $theme -ErrorAction SilentlyContinue).AppsUseLightTheme; $dark = (Now $f).dark; New-Item -Force $theme -ErrorAction SilentlyContinue | Out-Null; Set-ItemProperty $theme AppsUseLightTheme $(if ($dark) { 1 } else { 0 }) -Type DWord; for ($i = 0; $i -lt 8 -and (Now $f).dark -eq $dark; $i++) { Start-Sleep 1 }; $r.dark = (Now $f).dark -ne $dark; "      dark was $dark, now $((Now $f).dark) after $i s"; Set-ItemProperty $theme AppsUseLightTheme $(if ($null -eq $was) { 1 } else { $was }) -Type DWord
    $r.windows = Windows_; Picture "features-$what"; $r
}
if ($stage -eq 'free') {
'---- without the wall'; Remove-Item $free -ErrorAction SilentlyContinue; [Normal]::Run("cmd /c set FEATURES_WAIT=25&& set FEATURES_FOLDER=$folder&& set FEATURES_OUT=$free&& C:\electron\electron.exe C:\features", 'C:\', 0) | Out-Null; $o = @(Features $free 'free'); $a = $o[-1]; $o[0..($o.Count - 2)]
Get-Process electron -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq 'C:\electron\electron.exe' } | Stop-Process -Force -ErrorAction SilentlyContinue; (New-Object -ComObject Shell.Application).Windows() | Where-Object { $_.LocationURL -match 'Documents' } | ForEach-Object { $_.Quit() }
return }
'---- behind the wall'; $o = @(Features $in 'wall'); $b = $o[-1]; $o[0..($o.Count - 2)]; $f = $a.all; $g = $b.all
function Same($what, $free, $wall) { if ($free) { Expect $what $wall } else { "   not known: $what (does not work on this test PC without the wall either)" } }
Same 'the keyboard shortcut from anywhere' ($a.shortcut -gt 0) ($b.shortcut -gt 0); Same 'keeping the PC awake' $a.awake $b.awake; Same 'light and dark, changed while it runs' $a.dark $b.dark
foreach ($n in 'icon next to the clock', 'sign-in kept safe', 'clipboard', 'page from a local server', 'sound', 'graphics', 'Notification supported', 'voice, speaking', 'voice, listening') { Same "$n, as without the wall: $($g.$n)" ("$($f.$n)" -notmatch 'error|no answer|^0x0$|^$|False') ("$($g.$n)" -eq "$($f.$n)") }
Same "a screenshot: $($g.screenshot)" ($f.screenshot -match '^\d\d+ colours') ($g.screenshot -match '^\d\d+ colours'); Same "a notification: $($g.notified)" ($f.notified -eq 'shown') ($g.notified -eq 'shown'); Same "opening a folder in Explorer: $($g.'open a folder'), windows $($b.windows)" ($a.windows -gt 0) ($b.windows -gt 0)
Expect "the location stays closed: $($g.location)" ($g.location -notmatch 'FOUND')
'---- Claude Code and its programs'; Expect 'ssh reaches GitHub through the VPN, both kinds of it' (([regex]::Matches($got, 'git@github\.com: Permission denied|Hi .*successfully authenticated|Host key verification')).Count -ge 2 -and (Get-Content $log) -contains 'github.com 22'); Expect 'your sign-in to Git, kept by Windows, is there' ($got -match 'password=made-up-login'); Expect 'and no other password' ($got -notmatch 'made-up-other'); Expect 'a way for your VPN app in Git''s settings does no harm' ($got -match 'REMOTE [0-9a-f]{40}')
Expect 'the name localhost works in a program that asks Windows' ($got -match 'WINDOWS LOCALHOST 200')
'---- your sign-ins closed again'; Tell stop | Out-Null; Tell switch 'keys closed' | Out-Null; $null = Settle; Start-Sleep 4; "      kept: $((Get-ItemProperty 'HKLM:\SOFTWARE\Claude Guard' -ErrorAction SilentlyContinue).logins)"; Expect 'the copy is gone' (-not (Get-ItemProperty 'HKLM:\SOFTWARE\Claude Guard' -ErrorAction SilentlyContinue).logins); Tell switch 'keys open' | Out-Null; $null = Settle
