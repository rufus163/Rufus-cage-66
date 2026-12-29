@echo off
rem Removes Claude Cage, Claude Cage Native, Claude Guard and Claude Check from this PC, whichever versions they are, so that a new one
rem starts on a clean PC. Double-click it. It looks first and lists what it found, asks once, removes it, and then looks again.
rem Best with the newest "Claude Guard.exe" in the same folder: that one knows how to take back what older or broken ones left.
rem It is readable: below the line with === it is PowerShell, which is part of Windows. In a terminal, -y answers yes to its question.
setlocal DisableDelayedExpansion
title Remove Claude Cage, Claude Guard and Claude Check
set "REMOVE_ME=%~f0"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command "$t = [IO.File]::ReadAllText($env:REMOVE_ME); & ([scriptblock]::Create($t.Substring($t.LastIndexOf('# === PowerShell'))))" %*
set "RC=%ERRORLEVEL%"
echo.
if not defined REMOVE_NOPAUSE pause
exit /b %RC%

# === PowerShell
param([switch]$y, [string]$machine)
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'; Set-Location $env:SystemRoot
$cage = "$env:LOCALAPPDATA\ClaudeCage"; $cageAll = "$env:ProgramFiles\Claude Cage"; $guard = "$env:ProgramFiles\Claude Guard"; $guardData = "$env:ProgramData\Claude Guard"
$guardList = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Claude Guard'; $guardMenu = "$([Environment]::GetFolderPath('CommonPrograms'))\Claude Guard.lnk"; $runs = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
function Say($s = '') { Write-Host $s }
function Quiet($do) { $was = $ErrorActionPreference; $ErrorActionPreference = 'SilentlyContinue'; try { & $do 2>&1 | Out-Null } catch { } finally { $ErrorActionPreference = $was } }
# a whole folder, but never what a link in it leads to. Several times, as a scanner may still look at a file in it
function Away($d) { for ($i = 0; $i -lt 10 -and (Test-Path -LiteralPath $d); $i++) { if ($i) { Start-Sleep 1 }; Quiet { cmd.exe /d /c "rd /s /q `"$d`"" } } }
# ends programs that run from a folder
function End_($d) { Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith("$d\", 'OrdinalIgnoreCase') -and $_.Id -ne $PID } | ForEach-Object { Quiet { $_ | Stop-Process -Force } } }
function Task_($n) { Quiet { schtasks.exe /query /tn $n }; $LASTEXITCODE -eq 0 }
function Accounts { @(Get-LocalUser -ErrorAction SilentlyContinue | Where-Object Name -eq 'ClaudeGuard') }
function Homes { @(Get-ChildItem -LiteralPath (Split-Path $env:PUBLIC) -Directory -Force -ErrorAction SilentlyContinue | Where-Object Name -match '^ClaudeGuard(\.|$)' | ForEach-Object FullName) }
function SandboxIds { $k = Get-Item 'HKLM:\SOFTWARE\Claude Cage\Sandboxes' -ErrorAction SilentlyContinue; if ($k) { @($k.GetValueNames() | Where-Object { $_ -match '^S-1-15-2-[\d-]+$' }) } }

# ---------- what belongs to the whole PC. This part runs in a window of its own, with administrator rights ----------
function FoundForAll {
    if (Test-Path -LiteralPath $cageAll) { "Claude Cage: $cageAll" }; if (Test-Path 'HKLM:\SOFTWARE\Claude Cage') { 'Claude Cage: its settings for the whole PC' }; foreach ($t in 'Claude Cage', 'goldcage-escape') { if (Task_ $t) { "Claude Cage: the task '$t' in Windows' Task Scheduler" } }
    if (Get-Service ClaudeGuard -ErrorAction SilentlyContinue) { 'Claude Guard: its service' }; if (Test-Path -LiteralPath $guard) { "Claude Guard: $guard" }; if (Test-Path -LiteralPath $guardData) { "Claude Guard: $guardData" }
    if (Test-Path 'HKLM:\SOFTWARE\Claude Guard') { 'Claude Guard: its settings' }; if (Test-Path $guardList) { "Claude Guard: its entry in Windows' list of apps" }; if (Test-Path -LiteralPath $guardMenu) { 'Claude Guard: its entry in the Start menu' }
    if (Accounts) { 'Claude Guard: the Windows account "ClaudeGuard" that Claude ran in' }; foreach ($d in Homes) { "Claude Guard: $d, the folder of that account" }
}
# rules of Claude Guard in Windows' network filter. Only an administrator may look
function Rules { $f = "$env:SystemRoot\Temp\remove-$PID.xml"; Quiet { netsh.exe wfp show filters file=$f }; $n = 0; if (Test-Path $f) { $n = [regex]::Matches([IO.File]::ReadAllText($f), 'Claude Guard: ').Count; Remove-Item $f -Force }; $n }
if ($machine) {
    $job = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($machine)) | ConvertFrom-Json; $notes = New-Object Collections.Generic.List[string]
    Say 'This window removes what belongs to the whole PC, and closes by itself. It can take a few minutes.'
    try {
        # Claude Cage: permissions of the sandbox for native commands are taken back by the program that gave them
        $ids = @(SandboxIds); $exe = @("$($job.cage)\app\goldcage.exe", "$cageAll\goldcage.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if ($ids -and $exe) { Say 'Claude Cage: native commands...'; $env:GOLDCAGE_ALLOW_ADMIN = '1'; $copy = "$env:SystemRoot\Temp\remove-cage-$PID.exe"; Copy-Item -LiteralPath $exe $copy; foreach ($id in $ids) { Quiet { & $copy doors close $id } }; Quiet { Remove-Item $copy -Force } }
        elseif ($ids) { $notes.Add('Some of Windows'' settings still name a sandbox of Claude Cage that no longer exists. That does nothing.') }
        foreach ($t in 'Claude Cage', 'goldcage-escape') { if (Task_ $t) { Quiet { schtasks.exe /end /tn $t }; Quiet { schtasks.exe /delete /f /tn $t } } }; End_ $cageAll; Away $cageAll; Quiet { Remove-Item 'HKLM:\SOFTWARE\Claude Cage' -Recurse -Force }

        $there = @(FoundForAll | Where-Object { $_ -match '^Claude Guard' }); if ($there -or (Rules)) {
            # files that Claude may have saved in folders of its own account, which goes
            foreach ($h in Homes) { foreach ($n in 'Desktop', 'Documents', 'Downloads') { $d = "$h\$n"; if ((Test-Path -LiteralPath $d) -and -not ((Get-Item -LiteralPath $d -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and (Get-ChildItem -LiteralPath $d -Recurse -File -Force -Attributes !ReparsePoint -ErrorAction SilentlyContinue | Where-Object Name -ne 'desktop.ini' | Select-Object -First 1)) {
                $to = "$($job.desktop)\Saved from Claude Guard\$n"; Quiet { robocopy.exe $d $to /e /xj /xf desktop.ini /copy:DAT /dcopy:T /r:1 /w:1 }; if ($LASTEXITCODE -lt 8) { $notes.Add("Files that were in Claude's own $n are now in $to") } else { throw "Files in $d could not be copied to your desktop, so Claude Guard was left as it is. Copy them yourself first." } } } }
            foreach ($exe in @($job.exes)) {
                if (-not (Test-Path -LiteralPath $exe)) { continue }; Say "Claude Guard: removing it with $exe ..."; $said = "$env:SystemRoot\Temp\remove-guard-$PID.txt"; $p = Start-Process -FilePath $exe -ArgumentList '--remove', '--quiet', "`"--said=$said`"" -PassThru; $null = $p.Handle
                if (-not $p.WaitForExit(600000)) { Quiet { $p.Kill() }; $notes.Add('Claude Guard''s own removal did not end after 10 minutes.'); continue }
                $why = if (Test-Path $said) { [IO.File]::ReadAllText($said).Trim(); Remove-Item $said -Force }; for ($i = 0; $i -lt 45 -and (Test-Path -LiteralPath $guard); $i++) { Start-Sleep 1 }; if ($p.ExitCode -eq 0) { break }; $notes.Add("Claude Guard's own removal said: $why")
            }
            # what is still there, piece by piece
            if (@(FoundForAll | Where-Object { $_ -match '^Claude Guard' })) {
                Say 'Claude Guard: the rest...'; Quiet { Stop-Service ClaudeGuard -Force }; End_ $guard; Quiet { sc.exe delete ClaudeGuard }
                $sids = @(Accounts | ForEach-Object { $_.SID.Value }); Get-CimInstance Win32_UserProfile -ErrorAction SilentlyContinue | Where-Object { $_.SID -in $sids -or (Homes) -contains $_.LocalPath } | ForEach-Object { $one = $_; Quiet { $one | Remove-CimInstance } }; Accounts | ForEach-Object { $one = $_; Quiet { $one | Remove-LocalUser } }; foreach ($h in Homes) { Away $h }
                Away $guard; Away $guardData; Quiet { Remove-Item -LiteralPath $guardMenu -Force }; Quiet { Remove-Item $guardList -Recurse -Force }; Quiet { Remove-Item 'HKLM:\SOFTWARE\Claude Guard' -Recurse -Force }
            }
            if ($n = Rules) { $notes.Add("LEFT: $n rules of Claude Guard in Windows' network filter. They only concern Claude's account. Put the newest Claude Guard.exe next to this file and start it again.") }
        }
    } catch { $notes.Add("LEFT: $($_.Exception.Message)") }
    [IO.File]::WriteAllLines($job.said, [string[]](@($notes) + 'done')); exit 0
}

# ---------- what belongs to you ----------
$known = New-Object -ComObject Shell.Application; $downloads = $known.NameSpace('shell:Downloads').Self.Path; $desktop = [Environment]::GetFolderPath('DesktopDirectory'); $me = Split-Path $env:REMOVE_ME
Add-Type -AssemblyName Microsoft.VisualBasic, System.IO.Compression.FileSystem
Add-Type -Namespace Remove -Name Native -MemberDefinition '[DllImport("userenv.dll", CharSet = CharSet.Unicode)] public static extern int DeleteAppContainerProfile(string name); [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, string b, int how, int ms, out IntPtr r);'
function Distros { @(Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss' -ErrorAction SilentlyContinue | ForEach-Object { $_.GetValue('DistributionName') } | Where-Object { $_ }) }
function Paths { $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment'); if ($k) { "$($k.GetValue('Path', '', 'DoNotExpandEnvironmentNames'))"; $k.Close() } }
function OnPath($x) { $x -and [Environment]::ExpandEnvironmentVariables($x).TrimEnd('\') -eq "$cage\app" }
$boxes = 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppContainer\Mappings'
function Boxes { @(Get-ChildItem $boxes -ErrorAction SilentlyContinue | Where-Object { "$($_.GetValue('Moniker'))" -match '^claudecage\.' }) }
function Starts { $k = Get-Item $runs -ErrorAction SilentlyContinue; if ($k) { @($k.GetValueNames() | Where-Object { $_ -match '^ClaudeCage-' }) } }
# shortcuts in the Start menu and on your desktop that lead to one of the programs
function Shortcuts { $shell = New-Object -ComObject WScript.Shell; foreach ($d in [Environment]::GetFolderPath('Programs'), $desktop) { Get-ChildItem -LiteralPath $d -Filter *.lnk -File -ErrorAction SilentlyContinue | Where-Object { $t = $shell.CreateShortcut($_.FullName).TargetPath; $t -and ($t.StartsWith("$cage\", 'OrdinalIgnoreCase') -or $t.StartsWith("$guard\", 'OrdinalIgnoreCase')) } | ForEach-Object FullName } }
# the folders that Claude Cage shared with the PC: its own ones in C:\Users\Public, and others that you chose
function Shared { $all = @(Get-ChildItem -Path "$cage\profiles\*\config", "$cage\removed-*\config" -File -ErrorAction SilentlyContinue | ForEach-Object { Get-Content -LiteralPath $_.FullName } | Where-Object { $_ -match '^WORKSPACE=(.+)' } | ForEach-Object { $_.Substring(10).TrimEnd('\') }); if (Test-Path -LiteralPath $cage) { $all += "$env:PUBLIC\cage" }; @($all | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Sort-Object -Unique) }
function Ours($d) { (Split-Path $d) -eq $env:PUBLIC -and (Split-Path $d -Leaf) -match '^cage(-|$)' }
function Leftovers { @(Get-ChildItem -LiteralPath $env:LOCALAPPDATA -Directory -Filter 'ClaudeCage-removing-*' -ErrorAction SilentlyContinue) + @(Get-ChildItem -LiteralPath $env:TEMP -Directory -Filter 'ClaudeCage-*' -ErrorAction SilentlyContinue) | Where-Object { $_ } | ForEach-Object FullName }
function Scheme { "$((Get-ItemProperty 'HKCU:\Software\Classes\claude\shell\open\command' -ErrorAction SilentlyContinue).'(default)')" -match '\\Claude Guard\.exe"' }
# programs and downloads of this project in Downloads, on the desktop and in Documents. Known by what is in them, not only by their name. A folder with .git in it is a working copy of yours, and stays
$newest = @(Get-ChildItem -LiteralPath $me -Filter 'Claude Guard*.exe' -File -ErrorAction SilentlyContinue | Where-Object { $_.VersionInfo.ProductName -eq 'Claude Guard' } | Sort-Object { [version]$_.VersionInfo.FileVersion } | Select-Object -Last 1)
function Holds($names) { $n = @($names | ForEach-Object { $_ -replace '\\', '/' }); [bool]($n -match '(^|/)(windows/app/Goldcage\.cs|claude-guard/windows/build\.cmd|claude-check/windows/build\.cmd|macos/desktop/root/usr/local/lib/cage/windows)$') }
function Fetched {
    $todo = New-Object Collections.Queue; foreach ($d in @($downloads, $desktop, [Environment]::GetFolderPath('MyDocuments')) | Sort-Object -Unique) { if ($d) { $todo.Enqueue(@($d, 0)) } }
    while ($todo.Count) { $d, $deep = $todo.Dequeue(); foreach ($x in Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue) {
        if ($x.PSIsContainer) {
            if (($x.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $x.Name -in 'node_modules', 'AppData', '.git') { continue }
            if (Holds @('windows\app\Goldcage.cs', 'claude-guard\windows\build.cmd', 'claude-check\windows\build.cmd', 'macos\desktop\root\usr\local\lib\cage\windows' | Where-Object { Test-Path -LiteralPath "$($x.FullName)\$_" })) { if (-not (Test-Path -LiteralPath "$($x.FullName)\.git") -and -not "$me\".StartsWith("$($x.FullName)\", 'OrdinalIgnoreCase')) { $x.FullName } }
            elseif ($deep -lt 2) { $todo.Enqueue(@($x.FullName, ($deep + 1))) }
        } elseif ($x.Extension -eq '.exe' -and $x.Name -match '^Claude (Guard|Check)') { if ($x.VersionInfo.ProductName -in 'Claude Guard', 'Claude Check' -and -not ($newest -and $x.FullName -eq $newest[0].FullName)) { $x.FullName } }
        elseif ($x.Extension -eq '.zip' -and $x.Name -match 'cage|claude' -and $x.Length -lt 200MB) { try { $z = [IO.Compression.ZipFile]::OpenRead($x.FullName); try { if (Holds @($z.Entries | ForEach-Object FullName)) { $x.FullName } } finally { $z.Dispose() } } catch { } }
    } }
}
function FoundForYou {
    if (Test-Path -LiteralPath $cage) { "Claude Cage: $cage, with both apps" }; if ((Distros) -contains 'ClaudeCage') { 'Claude Cage: its Linux system in WSL, with everything in it' }
    if (@((Paths) -split ';' | Where-Object { OnPath $_ })) { 'Claude Cage: its command "claudecage"' }; foreach ($n in Starts) { 'Claude Cage: starting when you sign in' }; if ((Get-ItemProperty "${runs}Once" -ErrorAction SilentlyContinue).ClaudeCage) { 'Claude Cage: a setup that waits for a restart' }
    if (Test-Path 'HKCU:\Software\Claude Cage') { 'Claude Cage: its settings' }; if (Boxes) { 'Claude Cage: the sandbox for native commands' }; foreach ($d in Leftovers) { "Claude Cage: $d" }; foreach ($f in Shortcuts) { "Shortcut: $f" }
    if ((Test-Path 'HKCU:\Software\Claude Guard') -or (Test-Path 'HKCU:\Software\Classes\AppUserModelId\ClaudeGuard') -or (Scheme)) { 'Claude Guard: your settings' }; if (Test-Path 'HKCU:\Software\Claude Check') { 'Claude Check: its settings' }
}
function Recycle($x) { try { if (Test-Path -LiteralPath $x -PathType Container) { [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($x, 'OnlyErrorDialogs', 'SendToRecycleBin') } else { [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($x, 'OnlyErrorDialogs', 'SendToRecycleBin') } } catch { } }
function Sure($question) { if ($y) { return $true }; Write-Host "$question [y/N] " -NoNewline; "$([Console]::In.ReadLine())".Trim() -match '^(y|yes)$' }

Say 'Looking for Claude Cage, Claude Cage Native, Claude Guard and Claude Check...'
$forYou = @(FoundForYou); $forAll = @(FoundForAll); $shared = @(Shared); $bin = @($shared | Where-Object { Ours $_ }) + @(Fetched); $hadCage = [bool](@($forYou + $forAll) -match '^Claude Cage')
$wsl = "$env:USERPROFILE\.wslconfig"; $wslWas = "$wsl.before-claude-cage"
if (-not $forYou -and -not $forAll -and -not $bin -and -not (Test-Path -LiteralPath $wslWas)) { Say; Say 'There is nothing of them on this PC.'; exit 0 }
if ($forYou -or $forAll) { Say; Say 'This will be deleted for good:'; foreach ($x in $forYou + $forAll) { Say "  - $x" } }
if ($hadCage) { Say; Say '  With Claude Cage go your sign-ins in its desktop, chats of Claude Code there, bookmarks, and files that you saved'; Say '  only inside it. Need something from there? Answer no, open Claude Cage and copy it out first.' }
if ($forAll -match '^Claude Guard') { Say; Say '  With Claude Guard go Claude''s sign-in there and what Claude keeps only on this PC, such as the history of Claude Code.' }
if ($bin) { Say; Say 'This goes to the Recycle Bin, so you can still get it back:'; foreach ($x in $bin) { Say "  - $x$(if (Ours $x) { ', the folder that Claude Cage shared with your PC' })" } }
Say; Say 'This stays:'; Say '  - your own files, also those that Claude worked on'; Say '  - the ordinary Claude app, your browsers and your VPN app'; if ($newest) { Say "  - $($newest[0].FullName), version $($newest[0].VersionInfo.FileVersion -replace '(\.0)+$'), to install afterwards" }
foreach ($d in $shared | Where-Object { -not (Ours $_) }) { Say "  - ${d}: the folder you chose for sharing files with Claude Cage" }; foreach ($f in Get-ChildItem -LiteralPath $env:USERPROFILE -Filter 'claudecage-*.tar.gz' -File -ErrorAction SilentlyContinue) { Say "  - $($f.FullName): a backup you made. It has your sign-ins in it" }
Say; if ($forAll) { Say 'Windows will ask for your permission, as parts of this belong to the whole PC.' }; Say 'Close Claude first, if it is still at work.'; Say
if (-not (Sure 'Remove all of this?')) { Say 'Nothing was changed.'; exit 1 }
Say; $notes = @()

# Claude Cage has a removal of its own since version 2.0. What it leaves, and older or broken ones, come after it
if ($hadCage) {
    $ids = @(Boxes); $exe = "$cage\app\goldcage.exe"; if (Test-Path -LiteralPath $exe) { Say 'Stopping and deleting Claude Cage. This can take a few minutes...'; if (([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')) { $env:GOLDCAGE_ALLOW_ADMIN = '1' }; Quiet { '' | & $exe -y uninstall } }
}
# one window with administrator rights for everything that belongs to the whole PC
if (@(FoundForAll)) {
    Say 'Removing what belongs to the whole PC, in a window of its own...'; $said = "$env:TEMP\remove-$PID.txt"; $exes = @($newest | ForEach-Object FullName) + "$guard\Claude Guard.exe"
    $job = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes((@{ cage = $cage; exes = $exes; desktop = $desktop; said = $said } | ConvertTo-Json -Compress)))
    try { $env:REMOVE_NOPAUSE = '1'; $p = Start-Process -FilePath $env:REMOVE_ME -ArgumentList '-machine', $job -Verb RunAs -PassThru -ErrorAction Stop; $p.WaitForExit(); if (Test-Path -LiteralPath $said) { $notes += @(Get-Content -LiteralPath $said | Where-Object { $_ -ne 'done' }); Remove-Item -LiteralPath $said -Force } else { $notes += 'LEFT: the window with administrator rights was closed before it was done.' } } catch { $notes += 'LEFT: Windows did not get your permission, so what belongs to the whole PC is still there.' }
}
if ($hadCage) {
    Say 'Claude Cage: the rest...'; End_ $cage; if ((Distros) -contains 'ClaudeCage') { Quiet { wsl.exe --terminate ClaudeCage }; Quiet { wsl.exe --unregister ClaudeCage } }
    $was = Paths; $now = @($was -split ';' | Where-Object { $_ -and -not (OnPath $_) }) -join ';'; if (@($was -split ';' | Where-Object { OnPath $_ })) { $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment'); $k.SetValue('Path', $now, 'ExpandString'); $k.Close(); $r = [IntPtr]::Zero; $null = [Remove.Native]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [IntPtr]::Zero, 'Environment', 2, 2000, [ref]$r) }
    foreach ($n in Starts) { Quiet { Remove-ItemProperty $runs $n } }; Quiet { Remove-ItemProperty "${runs}Once" ClaudeCage }; Quiet { Remove-Item 'HKCU:\Software\Claude Cage' -Recurse -Force }
    # what its sandbox was allowed to read of your settings
    foreach ($b in $ids) { $sid = New-Object Security.Principal.SecurityIdentifier $b.PSChildName; foreach ($n in '', 'Control Panel\International') { try { $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($n, 'ReadWriteSubTree', 'ChangePermissions, ReadPermissions'); $a = $k.GetAccessControl('Access'); if ($a.GetSecurityDescriptorSddlForm('Access').Contains($sid.Value)) { $a.PurgeAccessRules($sid); $k.SetAccessControl($a) }; $k.Close() } catch { } } }
    foreach ($b in Boxes) { $null = [Remove.Native]::DeleteAppContainerProfile($b.GetValue('Moniker')) }; Away $cage; foreach ($d in Leftovers) { Away $d }
    # the memory that Linux systems may use, if only Claude Cage has set it
    if (Test-Path -LiteralPath $wsl) { $other = { param($f) @(Get-Content -LiteralPath $f | Where-Object { $_.Trim() -and $_ -notmatch '^\s*memory\s*=' -and $_ -notmatch '^\s*\[wsl2\]\s*$' }) -join "`n" }
        if (Test-Path -LiteralPath $wslWas) { if ((& $other $wsl) -eq (& $other $wslWas)) { Move-Item -LiteralPath $wslWas $wsl -Force } } elseif ($p_ = Get-Content -LiteralPath $wsl | Where-Object { $_.Trim() }) { if (@($p_).Count -eq 2 -and $p_[0].Trim() -eq '[wsl2]' -and $p_[1] -match '^memory=\d+GB$') { Remove-Item -LiteralPath $wsl -Force } } }
}
foreach ($f in Shortcuts) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }
foreach ($k in 'HKCU:\Software\Claude Guard', 'HKCU:\Software\Claude Check', 'HKCU:\Software\Classes\AppUserModelId\ClaudeGuard') { if (Test-Path $k) { Quiet { Remove-Item $k -Recurse -Force } } }; if (Scheme) { Quiet { Remove-Item 'HKCU:\Software\Classes\claude' -Recurse -Force } }
if ($bin) { Say 'Moving the rest to the Recycle Bin...'; foreach ($x in $bin) { if (Test-Path -LiteralPath $x) { Recycle $x } } }

Say 'Looking again...'; for ($i = 0; $i -lt 20 -and @(FoundForAll).Count + @(FoundForYou).Count; $i++) { Start-Sleep 1 }
$left = @(FoundForYou) + @(FoundForAll) + @($bin | Where-Object { Test-Path -LiteralPath $_ }) + @($notes | Where-Object { $_ -match '^LEFT: ' } | ForEach-Object { $_.Substring(6) }); Say; foreach ($n in $notes | Where-Object { $_ -notmatch '^LEFT: ' }) { Say $n }
if ($left) { Say 'Not everything is gone yet:'; foreach ($x in $left) { Say "  - $x" }; Say 'Restart Windows (Restart, not Shut down), then start this file once more.'; exit 1 }
Say 'Done. Nothing of Claude Cage, Claude Cage Native, Claude Guard or Claude Check is left on this PC.'; if ($bin) { Say 'Look into the Recycle Bin before you empty it.' }; Say 'If one of them is pinned to the taskbar, right-click it there and unpin it.'
# WSL is Windows' own support for Linux. Claude Cage's setup installs it if it is missing, but other programs may use it by now
if ($hadCage -and -not $y -and -not (Distros) -and -not (Test-Path 'HKLM:\SOFTWARE\Docker Inc.') -and (Test-Path "$env:ProgramFiles\WSL\wsl.exe")) {
    Say; Say 'One thing is still there: WSL, Windows'' own support for Linux. Claude Cage needed it, and there is no other Linux system in it.'; if (Sure 'Remove WSL too? If you are not sure, answer no: it does nothing by itself.') { try { $p = Start-Process wsl.exe -ArgumentList '--uninstall' -Verb RunAs -PassThru -Wait -ErrorAction Stop; Say $(if (Test-Path "$env:ProgramFiles\WSL\wsl.exe") { 'Windows kept it. You find it in Settings > Apps > Installed apps, as Windows Subsystem for Linux.' } else { 'WSL is gone too.' }) } catch { Say 'Windows did not get your permission, so WSL stays.' } }
}
exit 0
