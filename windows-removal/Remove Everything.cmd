@echo off
rem Removes Claude Cage, Claude Cage Native, Claude Guard and Claude Check from this PC, whichever versions they are, so that a new one
rem starts on a clean PC. Double-click it. It looks first and lists what it found, asks once, removes it, and then looks again.
rem Save the newest "Claude Guard.exe" in the same folder first: that one knows how to take back what older or broken ones left.
rem It is readable: below the line with === it is PowerShell, which is part of Windows. In a terminal, -y answers yes to its question.
setlocal DisableDelayedExpansion
title Remove Claude Cage, Claude Guard and Claude Check
set "REMOVE_ME=%~f0"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command "$t = [IO.File]::ReadAllText($env:REMOVE_ME); & ([scriptblock]::Create($t.Substring($t.LastIndexOf('# === PowerShell'))))" %*
set "RC=%ERRORLEVEL%"
rem the window with administrator rights closes by itself
if /i "%~1"=="-machine" exit /b %RC%
echo.
if not defined REMOVE_NOPAUSE pause
exit /b %RC%

# === PowerShell
[CmdletBinding(PositionalBinding = $false)] param([switch]$y, [string]$machine)
$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'; Set-Location $env:SystemRoot
$cage = "$env:LOCALAPPDATA\ClaudeCage"; $cageAll = "$env:ProgramFiles\Claude Cage"
$guard = "$env:ProgramFiles\Claude Guard"; $guardData = "$env:ProgramData\Claude Guard"; $guardKey = 'HKLM:\SOFTWARE\Claude Guard'
$guardList = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Claude Guard'; $guardLog = 'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\ClaudeGuard'
$guardMenu = "$([Environment]::GetFolderPath('CommonPrograms'))\Claude Guard.lnk"; $link = [IO.FileAttributes]::ReparsePoint

function Say($s = '') { Write-Host $s }
function Quiet($do) { $was = $ErrorActionPreference; $ErrorActionPreference = 'SilentlyContinue'; try { & $do 2>&1 | Out-Null } catch { } finally { $ErrorActionPreference = $was } }
# deletes a whole folder, but never what a link in it leads to. Several times, as a scanner may still look at a file in it. The second way of writing the path is for very long ones
function Away($d) { for ($i = 0; $i -lt 10 -and (Test-Path -LiteralPath $d); $i++) { if ($i -gt 1) { Start-Sleep 1 }; $at = if ($i % 2) { "\\?\$d" } else { $d }; Quiet { cmd.exe /d /c "rd /s /q `"$at`"" } } }
# copies a folder, without what links in it lead to. True if all of it arrived
function Copied($from, $to) { $global:LASTEXITCODE = 16; Quiet { robocopy.exe $from $to /e /xj /xf desktop.ini /copy:DAT /dcopy:T /r:1 /w:1 }; $global:LASTEXITCODE -lt 8 }
# a name that is not taken yet, so that nothing saved earlier is written over
function Free($at) { $to = $at; for ($i = 2; Test-Path -LiteralPath $to; $i++) { $to = "$at ($i)" }; $to }
# ends programs that run from a folder
function End_($d) { Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith("$d\", 'OrdinalIgnoreCase') -and $_.Id -ne $PID } | ForEach-Object { $one = $_; Quiet { $one | Stop-Process -Force } } }
function Version_($f) { try { [version](Get-Item -LiteralPath $f).VersionInfo.FileVersion } catch { [version]'0.0' } }
function Short($f) { (Version_ $f).ToString(2) }
function Task_($n) { $global:LASTEXITCODE = 1; Quiet { schtasks.exe /query /tn $n }; $global:LASTEXITCODE -eq 0 }
function Accounts { @(Get-LocalUser -ErrorAction SilentlyContinue | Where-Object Name -eq 'ClaudeGuard') }
# since version 5 Claude can be on another drive, in a folder of this name with these three things in it. Where it is stands in the settings, and otherwise it is looked for
$parts = 'Claude', 'Claude Code', 'Account'
function Noted_ { $k = Get-ItemProperty $guardKey -ErrorAction SilentlyContinue; @(@($k.place, $k.moving, $k.from) + @("$($k.old)" -split "`n") | Where-Object { $_ -match '^[A-Za-z]:\\ClaudeGuard\d*$' }) }
function Places { @(@(Noted_) + @([IO.DriveInfo]::GetDrives() | Where-Object { $_.DriveType -eq 'Fixed' -and $_.IsReady } | ForEach-Object { Get-ChildItem -LiteralPath $_.Name -Directory -Force -Filter 'ClaudeGuard*' -ErrorAction SilentlyContinue } | Where-Object { $_.Name -match '^ClaudeGuard\d*$' -and -not ($_.Attributes -band $link) -and ((Test-Path "$($_.FullName)\Claude\*\app\claude.exe") -or (Test-Path "$($_.FullName)\Account\AppData")) } | ForEach-Object FullName) | Where-Object { Test-Path -LiteralPath $_ } | Sort-Object -Unique) }
function Homes { @(@(Get-ChildItem -LiteralPath (Split-Path $env:PUBLIC) -Directory -Force -ErrorAction SilentlyContinue | Where-Object Name -match '^ClaudeGuard(\.|$)' | ForEach-Object FullName) + @(Places | ForEach-Object { "$_\Account" } | Where-Object { Test-Path -LiteralPath $_ })) }
# Claude Guard notes what it changed in Windows, so that its own program can take it back. As long as there are such notes, or its account, nothing else may remove them
function Noted { (Test-Path $guardKey) -or [bool](Accounts) }

# ---------- what belongs to the whole PC. It is removed in a window of its own, with administrator rights ----------
function FoundForAll {
    if (Test-Path -LiteralPath $cageAll) { "Claude Cage: $cageAll" }
    if (Test-Path 'HKLM:\SOFTWARE\Claude Cage') { 'Claude Cage: its settings for the whole PC' }
    foreach ($t in 'Claude Cage', 'goldcage-escape') { if (Task_ $t) { "Claude Cage: the task '$t' in Windows' Task Scheduler" } }
    if (Get-Service ClaudeGuard -ErrorAction SilentlyContinue) { 'Claude Guard: its service' }
    foreach ($d in $guard, $guardData) { if (Test-Path -LiteralPath $d) { "Claude Guard: $d" } }
    if (Test-Path $guardKey) { 'Claude Guard: its settings' }
    if (Test-Path $guardList) { "Claude Guard: its entry in Windows' list of apps" }
    if (Test-Path -LiteralPath $guardMenu) { 'Claude Guard: its entry in the Start menu' }
    if (Test-Path $guardLog) { "Claude Guard: its name in Windows' event log" }
    if (Accounts) { 'Claude Guard: the Windows account "ClaudeGuard" that Claude ran in' }
    foreach ($d in Homes) { "Claude Guard: $d, the folder of that account" }
    foreach ($d in Places) { "Claude Guard: $d, where the Claude app is" }
}
# how many rules of Claude Guard are in Windows' network filter. Only an administrator may look
function Rules { $f = "$env:SystemRoot\Temp\remove-$PID.xml"; Quiet { netsh.exe wfp show filters file=$f }; $n = 0; if (Test-Path $f) { $n = [regex]::Matches([IO.File]::ReadAllText($f), 'Claude Guard: ').Count; Remove-Item $f -Force }; $n }

if ($machine) {
    $job = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($machine)) | ConvertFrom-Json; $notes = New-Object Collections.Generic.List[string]
    Say 'This window removes what belongs to the whole PC, and closes by itself. It can take a few minutes.'
    try {
        # Claude Cage. What Windows allowed the sandbox of its native commands is taken back by the program that asked for it
        End_ $job.cage; End_ $cageAll; $k = Get-Item 'HKLM:\SOFTWARE\Claude Cage\Sandboxes' -ErrorAction SilentlyContinue
        $ids = @(if ($k) { $k.GetValueNames() | Where-Object { $_ -match '^S-1-15-2-[\d-]+$' } }); $exe = "$($job.cage)\app\goldcage.exe", "$cageAll\goldcage.exe" | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if ($ids) {
            Say 'Claude Cage: taking back what native commands were allowed...'; $open = $ids.Count
            if ($exe) {
                $copy = "$env:SystemRoot\Temp\remove-cage-$PID.exe"; $env:GOLDCAGE_ALLOW_ADMIN = '1'; Quiet { Copy-Item -LiteralPath $exe $copy }
                foreach ($id in $ids) { foreach ($try in 1, 2) { $global:LASTEXITCODE = 1; Quiet { & $copy doors close $id }; if ($global:LASTEXITCODE -eq 0) { $open--; break } } }; Quiet { Remove-Item $copy -Force }
            }
            if ($open) { $notes.Add('Some of Windows'' settings still name a sandbox of Claude Cage. It no longer exists, so nothing can use that, and it does no harm.') }
        }
        foreach ($t in 'Claude Cage', 'goldcage-escape') { if (Task_ $t) { Quiet { schtasks.exe /end /tn $t }; Quiet { schtasks.exe /delete /f /tn $t } } }
        End_ $cageAll; Away $cageAll; Quiet { Remove-Item 'HKLM:\SOFTWARE\Claude Cage' -Recurse -Force }

        if (@(FoundForAll) -match '^Claude Guard' -or (Rules)) {
            # Claude in there ends first, so that nothing is written any more: its windows, then the service, which puts back what it changed while it ran
            $service = { $s = Get-Service ClaudeGuard -ErrorAction SilentlyContinue; $s -and $s.Status -ne 'Stopped' }
            Get-Process | Where-Object { $_.SessionId -ne 0 -and ($_.Name -like 'Claude Guard*' -or ($_.Path -and $_.Path.StartsWith("$guard\", 'OrdinalIgnoreCase'))) } | ForEach-Object { $one = $_; Quiet { $one | Stop-Process -Force } }
            if (& $service) { Say 'Claude Guard: stopping it...'; Quiet { sc.exe stop ClaudeGuard }; for ($i = 0; $i -lt 60 -and (& $service); $i++) { Start-Sleep 1 }; if (& $service) { End_ $guard } }
            $was = @(Noted_); foreach ($d in Places) { End_ $d }
            # files that ended up in the folder of Claude's own account, which goes: they are yours
            foreach ($h in Homes) {
                $to = Free "$($job.desktop)\Saved from Claude Guard"
                foreach ($x in Get-ChildItem -LiteralPath $h -Force -ErrorAction Stop) {
                    if (($x.Attributes -band $link) -or $x.Name -match '^(\.|ntuser)' -or $x.Name -in 'desktop.ini', 'AppData', 'node_modules', 'IntelGraphicsProfiles', 'MicrosoftEdgeBackups') { continue }
                    if (-not $x.PSIsContainer) { $null = New-Item -ItemType Directory -Force $to; Copy-Item -LiteralPath $x.FullName "$to\$($x.Name)" -ErrorAction Stop }
                    elseif (Get-ChildItem -LiteralPath $x.FullName -Recurse -File -Force -Attributes !ReparsePoint -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'desktop.ini' -and $_.Extension -notin '.lnk', '.url', '.search-ms', '.searchconnector-ms' } | Select-Object -First 1) {
                        if (-not (Copied $x.FullName "$to\$($x.Name)")) { throw "The files in $($x.FullName) could not be copied to your desktop, so Claude Guard was left as it is." }
                    }
                }
                # what was written for Claude Code in there, unless your own Claude Code has the very same
                foreach ($n in 'CLAUDE.md', 'skills', 'commands', 'agents', 'output-styles', 'rules') {
                    $d = "$h\.claude\$n"; if (-not (Test-Path -LiteralPath $d)) { continue }
                    foreach ($f in $(if (Test-Path -LiteralPath $d -PathType Container) { Get-ChildItem -LiteralPath $d -Recurse -File -Force -Attributes !ReparsePoint -ErrorAction Stop } else { Get-Item -LiteralPath $d -Force })) {
                        $rel = $f.FullName.Substring($h.Length); $own = "$($job.home)$rel"
                        if ((Test-Path -LiteralPath $own) -and (Get-FileHash -LiteralPath $own).Hash -eq (Get-FileHash -LiteralPath $f.FullName).Hash) { continue }
                        $null = New-Item -ItemType Directory -Force (Split-Path "$to$rel"); Copy-Item -LiteralPath $f.FullName "$to$rel" -ErrorAction Stop
                    }
                }
                if (Test-Path -LiteralPath $to) { $notes.Add("Files that were in the folder of Claude's own account are now in $to") }
            }
            # its own removal, by the newest program first
            $done = $false; $why = 'there is no program of it that could'
            foreach ($exe in @($job.exes) | Where-Object { $_ }) {
                if ($done -or -not (Test-Path -LiteralPath $exe)) { continue }
                Say "Claude Guard: removing it with $exe ..."; $said = "$env:SystemRoot\Temp\remove-guard-$PID.txt"
                try { $p = Start-Process -FilePath $exe -ArgumentList '--remove', '--quiet', "`"--said=$said`"" -PassThru -ErrorAction Stop; $null = $p.Handle } catch { $why = "$exe did not start: $($_.Exception.Message)"; continue }
                if (-not $p.WaitForExit(600000)) { Quiet { $p.Kill() }; $why = 'it did not end after 10 minutes'; continue }
                if ($p.ExitCode -eq 0) { $done = $true; for ($i = 0; $i -lt 45 -and (Test-Path -LiteralPath $guard); $i++) { Start-Sleep 1 } } elseif (Test-Path $said) { $why = [IO.File]::ReadAllText($said).Trim() } else { $why = "it ended with $($p.ExitCode)" }
                Quiet { Remove-Item $said -Force }
            }
            if ($done -or -not (Noted)) {
                # what is still there after that, or after an older removal that broke off
                Quiet { Stop-Service ClaudeGuard -Force }; End_ $guard; if (Get-Service ClaudeGuard -ErrorAction SilentlyContinue) { Quiet { sc.exe delete ClaudeGuard } }
                foreach ($h in Homes) {
                    $list = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList'; $of = @(Get-ChildItem $list -ErrorAction SilentlyContinue | Where-Object { $_.GetValue('ProfileImagePath') -eq $h })
                    foreach ($k in $of) { foreach ($n in "$($k.PSChildName)_Classes", $k.PSChildName) { Quiet { reg.exe unload "HKU\$n" } } }
                    Get-CimInstance Win32_UserProfile -ErrorAction SilentlyContinue | Where-Object LocalPath -eq $h | ForEach-Object { $one = $_; Quiet { $one | Remove-CimInstance } }; Away $h
                    if (-not (Test-Path -LiteralPath $h)) { foreach ($k in $of) { Quiet { Remove-Item -LiteralPath $k.PSPath -Recurse -Force } } }
                }
                foreach ($d in Places) { foreach ($n in $parts) { Away "$d\$n" }; if (-not (Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue)) { Away $d } }
                foreach ($d in $was) { if (-not (Test-Path "$($d.Substring(0, 2))\")) { $notes.Add("LEFT: drive $($d.Substring(0, 2)) is not there now. Connect or unlock it and start this file once more: it copies your files out of $d to your desktop, and then deletes that folder.") } }
                Away $guard; Away $guardData; Quiet { Remove-Item -LiteralPath $guardMenu -Force }; Quiet { Remove-Item $guardList -Recurse -Force }; Quiet { Remove-Item $guardLog -Recurse -Force }
                # its rules in Windows' network filter can only be removed by its program. The note makes the next start of this file look for them again
                if ($n = Rules) { if (-not (Test-Path $guardKey)) { Quiet { New-Item $guardKey -Force } }; $notes.Add("LEFT: $n rules of Claude Guard in Windows' network filter. They only concern the account that is gone. Save the newest Claude Guard.exe in the same folder as this file, and start this file again.") }
            } else { $notes.Add("LEFT: Claude Guard could not be removed: $why") }
        }
    } catch { $notes.Add("LEFT: $($_.Exception.Message)") }
    [IO.File]::WriteAllLines($job.said, [string[]](@($notes) + 'done')); exit 0
}

# ---------- what belongs to you ----------
Say 'Looking for Claude Cage, Claude Cage Native, Claude Guard and Claude Check...'
$me = [Security.Principal.WindowsIdentity]::GetCurrent(); $mine = $me.User.Value
# started as somebody else, it would look into the wrong folders
$who = @(Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$((Get-Process -Id $PID).SessionId)" -ErrorAction SilentlyContinue | Invoke-CimMethod -MethodName GetOwnerSid -ErrorAction SilentlyContinue | ForEach-Object Sid | Where-Object { $_ })
if ($who -and $who -notcontains $mine) { Say; Say 'Please start this file with a double click, in your own Windows account, and not as administrator. Nothing was changed.'; exit 1 }

$known = New-Object -ComObject Shell.Application; $downloads = $known.NameSpace('shell:Downloads').Self.Path; $desktop = [Environment]::GetFolderPath('DesktopDirectory'); $documents = [Environment]::GetFolderPath('MyDocuments'); $here = Split-Path $env:REMOVE_ME
$runs = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'; $linux = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss'; $wsl = "$env:USERPROFILE\.wslconfig"; $wslWas = "$wsl.before-claude-cage"
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -Namespace Remove -Name Native -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct FileOperation { public IntPtr Window; public uint Do; [MarshalAs(UnmanagedType.LPWStr)] public string From; [MarshalAs(UnmanagedType.LPWStr)] public string To; public ushort Flags; [MarshalAs(UnmanagedType.Bool)] public bool Aborted; public IntPtr Names; [MarshalAs(UnmanagedType.LPWStr)] public string Title; }
[DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] public static extern int SHFileOperation(ref FileOperation o);
[DllImport("userenv.dll", CharSet = CharSet.Unicode)] public static extern int DeleteAppContainerProfile(string name);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, string b, int how, int ms, out IntPtr r);
[DllImport("kernel32.dll")] public static extern bool GetPhysicallyInstalledSystemMemory(out long kb);
'@
# to the Recycle Bin, without a question. Only if something does not fit in there, Windows asks before it deletes it for good
function Recycle($x) { $o = New-Object Remove.Native+FileOperation; $o.Do = 3; $o.From = "$x`0"; $o.Flags = 0x4054; $null = [Remove.Native]::SHFileOperation([ref]$o) }
function Distros { @(Get-ChildItem $linux -ErrorAction SilentlyContinue | ForEach-Object { $_.GetValue('DistributionName') } | Where-Object { $_ }) }
function Paths { $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment'); if ($k) { "$($k.GetValue('Path', '', 'DoNotExpandEnvironmentNames'))"; $k.Close() } }
function OnPath($x) { $x -and [Environment]::ExpandEnvironmentVariables($x).TrimEnd('\') -eq "$cage\app" }
function Boxes { @(Get-ChildItem 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppContainer\Mappings' -ErrorAction SilentlyContinue | Where-Object { "$($_.GetValue('Moniker'))" -match '^claudecage\.' }) }
function Starts { $k = Get-Item $runs -ErrorAction SilentlyContinue; if ($k) { @($k.GetValueNames() | Where-Object { $_ -match '^ClaudeCage-' }) } }
# shortcuts in the Start menu and on your desktop that lead to one of the programs
function Shortcuts { $shell = New-Object -ComObject WScript.Shell; foreach ($d in [Environment]::GetFolderPath('Programs'), $desktop) { Get-ChildItem -LiteralPath $d -Filter *.lnk -File -ErrorAction SilentlyContinue | Where-Object { $t = $shell.CreateShortcut($_.FullName).TargetPath; $t -and ($t.StartsWith("$cage\", 'OrdinalIgnoreCase') -or $t.StartsWith("$guard\", 'OrdinalIgnoreCase')) } | ForEach-Object FullName } }
# the folders that Claude Cage shared with the PC: its own ones in C:\Users\Public, and others that you chose
function Shared {
    Get-ChildItem -LiteralPath $env:PUBLIC -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^cage(-[a-z0-9-]{1,40})?$' -and -not ($_.Attributes -band $link) } | ForEach-Object FullName
}
function Chosen {
    Get-ChildItem -Path "$cage\profiles\*\config", "$cage\removed-*\config" -File -ErrorAction SilentlyContinue | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 } | Where-Object { $_ -match '^WORKSPACE=(.+)' } | ForEach-Object { $_.Substring(10).TrimEnd('\') } |
        Where-Object { $_ -notmatch ('^' + [regex]::Escape($env:PUBLIC) + '\\cage(-[a-z0-9-]{1,40})?$') -and (Test-Path -LiteralPath $_) } | Sort-Object -Unique
}
# folders that a setup or an update of Claude Cage left behind
function Leftovers {
    Get-ChildItem -LiteralPath $env:LOCALAPPDATA -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^ClaudeCage-removing-' | ForEach-Object FullName
    Get-ChildItem -LiteralPath $env:TEMP -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^(ClaudeCage-\d+|claude-cage-[0-9a-f]{8}|cage-[0-9a-f]{32})$' | ForEach-Object FullName
}
# links like claude://, when they still lead to Claude Guard
function Scheme { "$((Get-ItemProperty 'HKCU:\Software\Classes\claude\shell\open\command' -ErrorAction SilentlyContinue).'(default)')" -match '\\Claude Guard[^\\]*\.exe"' }
# files that Claude made in your folders and that Claude Cage held back, as Windows could run them by itself: the .git folder of a project, for example. They are only in Claude Cage's own folder
function Held {
    foreach ($f in Get-ChildItem -Path "$cage\profiles\*\pc\held", "$cage\removed-*\pc\held" -File -ErrorAction SilentlyContinue) { foreach ($line in [IO.File]::ReadAllLines($f.FullName)) {
        $w = $line -split "`t"; if ($w.Count -lt 3 -or $w[2] -ne '1') { continue }; $rel = [regex]::Replace($w[0], '%([0-9A-F]{2})', { param($m) [string][char][Convert]::ToInt32($m.Groups[1].Value, 16) }) -replace '/', '\'
        if (Test-Path -LiteralPath "$($f.DirectoryName)\side\$rel") { [pscustomobject]@{ From = "$($f.DirectoryName)\side\$rel"; To = $rel -replace ':' } }
    } }
    # and folders with one of these names at the top of your user folder: Windows has its own there, so Claude's were only kept in Claude Cage
    foreach ($d in Get-Item -Path "$cage\profiles\*\pc\side", "$cage\removed-*\pc\side" -ErrorAction SilentlyContinue) { foreach ($n in 'Templates', 'Links', 'Contacts', 'Favorites', 'Searches', 'Recent', 'Tracing', 'Cookies', 'SendTo', 'NetHood', 'PrintHood', 'Start Menu', 'My Documents', 'Local Settings', 'Application Data', 'IntelGraphicsProfiles', 'MicrosoftEdgeBackups') {
        $x = "$($d.FullName)\$n"; if ((Test-Path -LiteralPath $x -PathType Leaf) -or (Get-ChildItem -LiteralPath $x -Recurse -File -Force -ErrorAction SilentlyContinue | Where-Object Name -ne 'desktop.ini' | Select-Object -First 1)) { [pscustomobject]@{ From = $x; To = $n } }
    } }
}
# the memory that Linux systems may use, if Claude Cage has set it: what the file has to be again. '' if it has to go, nothing if it is not Claude Cage's
function Memory {
    if (-not (Test-Path -LiteralPath $wsl)) { return }; $kb = [long]0; $null = [Remove.Native]::GetPhysicallyInstalledSystemMemory([ref]$kb); $gb = $kb -shr 20; $set = if ($gb -ge 16) { [Math]::Floor($gb * 3 / 4) } else { [Math]::Floor($gb / 2) + 1 }
    $now = [IO.File]::ReadAllLines($wsl); $at = [Array]::IndexOf($now, "memory=${set}GB"); if ($at -lt 0) { return }
    if (-not (Test-Path -LiteralPath $wslWas)) { if (("$now" -replace '\s') -ne "[wsl2]memory=${set}GB") { return }; if (@(Distros) -ne 'ClaudeCage') { $s = "${wsl}: it allows Linux systems $set GB of memory. You or Claude Cage set that, and your other Linux system uses it"; if (-not $stays.Contains($s)) { $stays.Add($s) } } else { '' }; return }
    $was = @([IO.File]::ReadAllLines($wslWas) | Where-Object { $_ -match '^\s*memory\s*=' -and $_ -ne "memory=${set}GB" } | Select-Object -First 1); $new = @($now[0..$at] | Select-Object -SkipLast 1) + $was + @($now | Select-Object -Skip ($at + 1)); if (("$new" -replace '\s') -eq '[wsl2]') { '' } else { $new -join "`r`n" }
}

# programs and downloads of this project in Downloads, on the desktop and in Documents. Known by what is in them, not only by their name
$source = '(windows/app/Goldcage\.cs|claude-guard/windows/build\.cmd|claude-check/windows/build\.cmd|macos/desktop/root/usr/local/lib/cage/windows)$'
$parts = '^(\.gitattributes|\.github|\.gitignore|LICENSE|README\.md|app|claude-check|claude-guard|compose[a-z.]*\.yaml|desktop|engine\.list|gateway|goldcage|install\.sh|macos|native|onlyvpn\.sh|windows|windows-removal|desktop\.ini)$'
function OfThis($zip) {      # a ZIP counts only if there is nothing else in it: not a backup of yours in which a copy of this project is one of many things
    $all = @($zip.Entries | ForEach-Object { $_.FullName -replace '\\', '/' }); if (-not $all -or $all -match '(^|/)\.git/') { return $false }
    $files = @($all | Where-Object { $_ -notmatch '/$' }); if ($files -match '(^|/)Claude (Guard|Check)\.exe$' -and -not ($files -notmatch '(^|/)(Claude (Guard|Check)\.exe|README[^/]*|LICENSE[^/]*)$')) { return $true }
    if (-not ($all -match "^$source") -and @($all | ForEach-Object { ($_ -split '/')[0] } | Sort-Object -Unique).Count -eq 1) { $all = @($all -replace '^[^/]+/' | Where-Object { $_ }) }
    [bool]($all -match "^$source") -and -not (@($all | ForEach-Object { ($_ -split '/')[0] }) -notmatch $parts)
}
$guards = New-Object Collections.Generic.List[string]; $stays = New-Object Collections.Generic.List[string]
function Fetched {
    $todo = New-Object Collections.Queue; foreach ($d in @($downloads, $desktop, $documents) | Where-Object { $_ } | Sort-Object -Unique) { $todo.Enqueue(@($d, 0)) }; $todo.Enqueue(@($here, 9))
    while ($todo.Count) {
        $d, $deep = $todo.Dequeue()
        foreach ($x in Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue) {
            if ($x.PSIsContainer) {
                # a folder of OneDrive has the mark of a link too, but is none
                if ($deep -gt 2 -or $x.Name -in 'node_modules', 'AppData', '.git' -or (($x.Attributes -band $link) -and $x.LinkType)) { continue }
                if ('windows\app\Goldcage.cs', 'claude-guard\windows\build.cmd', 'claude-check\windows\build.cmd', 'macos\desktop\root\usr\local\lib\cage\windows' | Where-Object { Test-Path -LiteralPath "$($x.FullName)\$_" }) {
                    if (Test-Path -LiteralPath "$($x.FullName)\.git") { $stays.Add("$($x.FullName): a working copy (Git) of this project. Delete it yourself if you do not need it") }
                    elseif ("$here\".StartsWith("$($x.FullName)\", 'OrdinalIgnoreCase')) { $stays.Add("$($x.FullName): the folder that this file is in. Delete it yourself afterwards") }
                    elseif (Get-ChildItem -LiteralPath $x.FullName -Force | Where-Object Name -notmatch $parts) { $stays.Add("$($x.FullName): a copy of this project is in it, next to other things. Delete that part yourself") }
                    else {
                        # Explorer unpacks a ZIP into a folder of its name, in which the folder of the same name is
                        $up = Split-Path $x.FullName; if ($deep -gt 0 -and (Split-Path $up -Leaf).StartsWith($x.Name, 'OrdinalIgnoreCase') -and -not (Get-ChildItem -LiteralPath $up -Force | Where-Object { $_.Name -notin $x.Name, 'desktop.ini' })) { $up } else { $x.FullName }
                    }
                } elseif ($deep -lt 2) { $todo.Enqueue(@($x.FullName, ($deep + 1))) }
            } elseif ($x.Extension -eq '.exe' -and $x.Name -match 'claude|guard|check') {
                if ($x.VersionInfo.ProductName -eq 'Claude Guard') { if (-not $guards.Contains($x.FullName)) { $guards.Add($x.FullName) } } elseif ($x.VersionInfo.ProductName -eq 'Claude Check') { $x.FullName }
            } elseif ($x.Extension -eq '.zip' -and $x.Name -match 'cage|claude' -and $x.Length -lt 200MB) { try { $z = [IO.Compression.ZipFile]::OpenRead($x.FullName); try { if (OfThis $z) { $x.FullName } } finally { $z.Dispose() } } catch { } }
        }
    }
}
function FoundForYou {
    if (Test-Path -LiteralPath $cage) { "Claude Cage: $cage, with both apps" }
    if ((Distros) -contains 'ClaudeCage') { 'Claude Cage: its Linux system in WSL, with everything in it' }
    if (@((Paths) -split ';' | Where-Object { OnPath $_ })) { 'Claude Cage: its command "claudecage"' }
    if (Starts) { 'Claude Cage: starting when you sign in' }
    if ((Get-ItemProperty "${runs}Once" -ErrorAction SilentlyContinue).ClaudeCage) { 'Claude Cage: a setup that waits for a restart' }
    if (Test-Path 'HKCU:\Software\Claude Cage') { 'Claude Cage: its settings' }
    if (Boxes) { 'Claude Cage: the sandbox for native commands' }
    if ((Test-Path -LiteralPath $wslWas) -or $null -ne (Memory)) { "Claude Cage: the memory it allowed Linux systems, in $wsl" }
    foreach ($d in Leftovers) { "Claude Cage: $d" }
    foreach ($f in Shortcuts) { "Shortcut: $f" }
    if ((Test-Path 'HKCU:\Software\Claude Guard') -or (Test-Path 'HKCU:\Software\Classes\AppUserModelId\ClaudeGuard') -or (Scheme)) { 'Claude Guard: your settings' }
    if (Test-Path 'HKCU:\Software\Claude Check') { 'Claude Check: its settings' }
}
function Sure($question) { if ($y) { return $true }; Write-Host "$question [y/N] " -NoNewline; "$([Console]::In.ReadLine())".Trim() -match '^(y|yes)$' }

$ok = $true; $forYou = @(FoundForYou); $forAll = @(FoundForAll); $shared = @(Shared); $chosen = @(Chosen); $fetched = @(Fetched | Sort-Object -Unique); $held = @(Held)
# the newest Claude Guard.exe removes older ones, and is for installing afterwards. The others go
$newest = @($guards | Where-Object { (Version_ $_) -ge [version]'4.1' } | Sort-Object { Version_ $_ }, { (Get-Item -LiteralPath $_).LastWriteTimeUtc }, { (Split-Path $_) -eq $here } | Select-Object -Last 1)
$bin = $shared + @($chosen | ForEach-Object { "$_\.windows" } | Where-Object { Test-Path -LiteralPath "$_\home\AppData" }) + $fetched + @($guards | Where-Object { $_ -notin $newest })
$hadCage = [bool]($forYou + $forAll -match '^Claude Cage'); $other = if ($newest) { 'other ' }; $places = 'in Downloads, on the desktop or in Documents'
function Staying { foreach ($x in $stays) { Say "  - $x" } }
if (-not $forYou -and -not $forAll -and -not $bin) { Say; Say "There is nothing of them on this PC: nothing is installed, and there is no ${other}download of them $places."; if ($stays) { Say 'Only this is there:'; Staying }; if ($newest) { Say "To start fresh, open $($newest[0])" }; exit 0 }

# which programs can remove Claude Guard: the installed one, and downloaded ones that are not older than that, as those would not know everything
$removers = @(); if (Noted) {
    $has = try { [version](Get-ItemProperty $guardList -ErrorAction Stop).DisplayVersion } catch { [version]'0.0' }
    $removers = @(@($guards) + "$guard\Claude Guard.exe" | Where-Object { (Test-Path -LiteralPath $_) -and ($_ -notin $guards -or (Version_ $_) -ge $has) } | Sort-Object { Version_ $_ }, { $_ -in $newest } -Descending)
    if (-not $removers) { Say; Say 'Parts of Claude Guard are on this PC, but not its program, and only that can take back what it changed in Windows.'; Say 'Save the newest "Claude Guard.exe" in the same folder as this file, then start this file again.'; Say 'Nothing was changed.'; exit 1 }
}

if ($forYou -or $forAll) { Say; Say 'This will be deleted for good:'; foreach ($x in $forYou + $forAll) { Say "  - $x" } }
if ((Test-Path -LiteralPath $cage) -or (Distros) -contains 'ClaudeCage') {
    Say; Say '  With Claude Cage go your sign-ins in its desktop, chats of Claude Code there, bookmarks, and files that you saved'; Say '  only inside it. Need something from there? Answer no, open Claude Cage and copy it out first.'
    $undo = @(Get-ChildItem -Path "$cage\profiles\*\pc\kept\*", "$cage\profiles\*\sync\*\old\*", "$cage\removed-*\pc\kept\*", "$cage\removed-*\sync\*\old\*" -Force -ErrorAction SilentlyContinue).Count
    if ($undo) { Say; Say "  It also keeps older versions of files of yours ($undo) that Claude changed or deleted, so that you can undo it. They go too."
        Say $(if (Test-Path -LiteralPath "$cage\app\goldcage.exe") { '  Want one back? Answer no, and get it in Claude Cage Native first, under My PC > What Claude Changed.' } else { "  Want one back? Answer no, and look in the folders called kept or old in $cage\profiles. The file log next to kept says which is which." }) }
    if ($held) { Say; Say "  What Claude made in your folders and Claude Cage held back ($($held.Count)), such as the .git folder of a project, is copied to your desktop first." }
}
$gone = @(Noted_ | Where-Object { -not (Test-Path "$($_.Substring(0, 2))\") }); if ($gone) { Say; Say "  Claude and what it keeps are in $($gone -join ', '), and that drive is not there now. Better answer no, and connect or unlock it first: only then can files of yours in there be copied to your desktop." }
if ((Accounts) -or (Homes)) { Say; Say '  With Claude Guard go Claude''s sign-in there, and what Claude and its tools keep only in their own account, such as'; Say '  the history of Claude Code. Your files, if some are in there, are copied to your desktop first.' }
if ($bin) { Say; Say 'This goes to the Recycle Bin, so you can still get it back:'; foreach ($x in $bin) { Say "  - $x$(if ($x -in $shared) { ', the folder that Claude Cage shared with your PC' } elseif ($x -in $guards) { ", version $(Short $x)" } elseif ($x -match '\\\.windows$') { ', where native commands of Claude Cage kept their settings' })" } }
Say; Say 'This stays:'; Say '  - your own files, as they are now'; Say '  - the ordinary Claude app, your browsers and your VPN app'
if ($newest) { Say "  - $($newest[0]), version $(Short $newest[0]), to install afterwards" }
foreach ($d in $chosen) { Say "  - ${d}: the folder you chose for sharing files with Claude Cage" }
foreach ($f in Get-ChildItem -LiteralPath $env:USERPROFILE -Filter 'claudecage-*.tar.gz' -File -ErrorAction SilentlyContinue) { Say "  - $($f.FullName): a backup you made. It has your sign-ins in it" }; Staying
if ($hadCage -and (Test-Path "$env:ProgramFiles\WSL\wsl.exe")) { Say '  - WSL, Windows'' own support for Linux, as other programs may need it' }
# folders that Claude Guard opened for Claude on a drive that is not plugged in now
$given = @(Get-ItemProperty $guardKey -ErrorAction SilentlyContinue | ForEach-Object { "$($_.given)`n$($_.folders)" -split "`n" } | Where-Object { $_ -match '^[a-z]:\\' -and -not (Test-Path -LiteralPath "$($_.Substring(0, 2))\") } | ForEach-Object { $_.Substring(0, 2) } | Sort-Object -Unique)
if ($given) { Say; Say "Claude could also use folders on drive $($given -join ', '), which is not plugged in now. If you still have it, better answer no and plug it"; Say 'in first. Otherwise a permission for the account that is gone stays on it, which does no harm.' }
Say; Say 'Close Claude first, if it is still at work.'
if ($forAll) { Say 'Windows will ask for your permission for "Windows Command Processor", as parts of this belong to the whole PC.' }
if ($removers -and $removers[0] -in $guards) { Say 'If Windows then shows a blue window about Claude Guard.exe, that is because it has no paid signature: More info > Run anyway.' }
Say; if (-not (Sure 'Remove all of this?')) { Say 'Nothing was changed.'; exit 1 }
Say; $notes = @(); $before = "$((Get-ItemProperty $guardKey -ErrorAction SilentlyContinue).scheme)"

# first what needs your permission. Without it, nothing is removed at all
if ($forAll) {
    Say 'Removing what belongs to the whole PC, in a window of its own...'; $said = "$env:TEMP\remove-$PID.txt"
    $job = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes((@{ cage = $cage; exes = @($removers); desktop = $desktop; home = $env:USERPROFILE; said = $said } | ConvertTo-Json -Compress)))
    try { $p = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList "/d /s /c `"`"$env:REMOVE_ME`" -machine $job`"" -Verb RunAs -PassThru -ErrorAction Stop; $p.WaitForExit() }
    catch { Say "Windows did not get your permission. ($($_.Exception.Message))"; Say 'Nothing was removed. Start this file again, and choose Yes when Windows asks.'; exit 1 }
    if (-not (Test-Path -LiteralPath $said)) { Say 'The window with administrator rights was closed before it was done. Start this file again.'; exit 1 }
    $notes = @(Get-Content -LiteralPath $said -Encoding UTF8 | Where-Object { $_ -ne 'done' }); Remove-Item -LiteralPath $said -Force
}

if ($hadCage) {
    Say 'Stopping and deleting Claude Cage...'; End_ $cage; $ok = $true; $held = @(Held)      # looked up again, as Claude may have gone on until now
    if ($held) {
        $to = Free "$desktop\Saved from Claude Cage"
        foreach ($x in $held) {
            $at = Free "$to\$($x.To)"; if (Test-Path -LiteralPath $x.From -PathType Container) { $there = Copied $x.From $at } else { $there = try { $null = New-Item -ItemType Directory -Force (Split-Path $at) -ErrorAction Stop; Copy-Item -LiteralPath $x.From $at -ErrorAction Stop; $true } catch { $false } }
            if (-not $there -and $ok) { $ok = $false; $notes += "LEFT: $($x.From) could not be copied to your desktop, so the folder and the Linux system of Claude Cage are still there. Copy it somewhere yourself and delete it there, then start this file again."; $bin = @($bin | Where-Object { $_ -notin $shared -and $_ -notlike '*\.windows' }) }
        }
        if ($ok) { $notes += "Files that Claude made and Claude Cage held back, such as the .git folder of a project, are now in $to" }
    }
}
if ($hadCage -and $ok) {
    if ((Distros) -contains 'ClaudeCage') {
        # without WSL itself, wsl.exe would only offer to install it
        if ((Test-Path "$env:ProgramFiles\WSL\wsl.exe") -or (Get-Service LxssManager -ErrorAction SilentlyContinue)) { Quiet { wsl.exe --terminate ClaudeCage }; Quiet { wsl.exe --unregister ClaudeCage } }
        # Windows still lists it, for example because WSL itself is gone: its files are in Claude Cage's folder, which goes
        Get-ChildItem $linux -ErrorAction SilentlyContinue | Where-Object { $_.GetValue('DistributionName') -eq 'ClaudeCage' -and "$($_.GetValue('BasePath'))" -replace '^\\\\\?\\' -like "$cage\*" } | ForEach-Object { $one = $_; Quiet { Remove-Item -LiteralPath $one.PSPath -Recurse -Force } }
    }
    $was = Paths; if (@($was -split ';' | Where-Object { OnPath $_ })) {
        $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment'); $k.SetValue('Path', (@($was -split ';' | Where-Object { $_ -and -not (OnPath $_) }) -join ';'), 'ExpandString'); $k.Close()
        $r = [IntPtr]::Zero; $null = [Remove.Native]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [IntPtr]::Zero, 'Environment', 2, 2000, [ref]$r)
    }
    foreach ($n in Starts) { Quiet { Remove-ItemProperty $runs $n } }; Quiet { Remove-ItemProperty "${runs}Once" ClaudeCage }; Quiet { Remove-Item 'HKCU:\Software\Claude Cage' -Recurse -Force }
    # what its sandbox was allowed to read: some of your settings, and the folder you chose
    foreach ($b in Boxes) {
        $sid = New-Object Security.Principal.SecurityIdentifier $b.PSChildName
        foreach ($n in '', 'Control Panel\International') { try { $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($n, 'ReadWriteSubTree', 'ChangePermissions, ReadPermissions'); $a = $k.GetAccessControl('Access'); if ($a.GetSecurityDescriptorSddlForm('Access').Contains($sid.Value)) { $a.PurgeAccessRules($sid); $k.SetAccessControl($a) }; $k.Close() } catch { } }
        foreach ($d in $chosen) { try { $a = [IO.Directory]::GetAccessControl($d, 'Access'); if ($a.GetSecurityDescriptorSddlForm('Access').Contains($sid.Value)) { $a.PurgeAccessRules($sid); [IO.Directory]::SetAccessControl($d, $a) } } catch { } }
        $null = [Remove.Native]::DeleteAppContainerProfile($b.GetValue('Moniker'))
    }
    Away $cage; foreach ($d in Leftovers) { Away $d }
    # the memory for Linux systems, as it was before
    $new = Memory; if ($new -eq '' -and $null -ne $new) { Recycle $wsl } elseif ($new) { if (($new -replace '\s|\[wsl2\]') -eq ([IO.File]::ReadAllText($wslWas) -replace '\s|\[wsl2\]')) { Copy-Item -LiteralPath $wslWas $wsl -Force } else { [IO.File]::WriteAllText($wsl, "$new`r`n") } }
    if (Test-Path -LiteralPath $wslWas) { Recycle $wslWas }
    Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' -ErrorAction SilentlyContinue | Where-Object { "$($_.GetValue('ExecutablePath'))" -match '\\ClaudeCage\\app\\' } | ForEach-Object { $one = $_; Quiet { Remove-Item -LiteralPath $one.PSPath -Recurse -Force } }
}
if (-not (Noted)) {
    foreach ($k in 'HKCU:\Software\Claude Guard', 'HKCU:\Software\Classes\AppUserModelId\ClaudeGuard', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\ClaudeGuard') { if (Test-Path $k) { Quiet { Remove-Item $k -Recurse -Force } } }
    # links like claude:// go back to whom they belonged before. Claude Guard does that itself, unless it was ended in the middle
    if (Scheme) {
        $claude = 'HKCU:\Software\Classes\claude'; $sid, $had = $before -split "`n", 2
        if ($sid -eq $mine -and $had -match '^was (?!.*\\Claude Guard[^\\]*\.exe)(?<it>.+)') { Quiet { Set-Item "$claude\shell\open\command" $Matches.it } } elseif ($sid -eq $mine -and $had -eq 'bare') { Quiet { Remove-Item "$claude\shell" -Recurse -Force } } else { Quiet { Remove-Item $claude -Recurse -Force } }
    }
}
if (Test-Path 'HKCU:\Software\Claude Check') { Quiet { Remove-Item 'HKCU:\Software\Claude Check' -Recurse -Force } }
foreach ($f in Shortcuts) { if ($ok -ne $false -and -not ((Noted) -and (Test-Path -LiteralPath "$guard\Claude Guard.exe"))) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } }
if ($bin) {
    Say 'Moving the rest to the Recycle Bin...'; Get-Process | Where-Object { $_.Path -and $_.Path -in $bin } | ForEach-Object { $one = $_; Quiet { $one | Stop-Process -Force; $one.WaitForExit(5000) } }
    foreach ($x in $bin) { if (Test-Path -LiteralPath $x) { Recycle $x } }
}

Say 'Looking again...'; for ($i = 0; $i -lt 20 -and -not ($notes -match '^LEFT: ') -and @(FoundForAll).Count + @(FoundForYou).Count; $i++) { Start-Sleep 1 }
$left = @(FoundForYou) + @(FoundForAll) + @($bin | Where-Object { Test-Path -LiteralPath $_ }); $reasons = @($notes -match '^LEFT: ' -replace '^LEFT: '); Say; foreach ($n in @($notes) -notmatch '^LEFT: ') { Say $n }
if ($left -or $reasons) {
    Say 'Not everything is gone yet:'; foreach ($x in $reasons + $left) { Say "  - $x" }
    Say 'Restart Windows (Restart, not Shut down), then start this file once more. If only a folder is left after that, delete it in Explorer.'; exit 1
}
Say "Done. Nothing of Claude Cage, Claude Cage Native, Claude Guard or Claude Check is installed any more, and there is no ${other}download of them $places."
if ($bin) { Say 'Look into the Recycle Bin before you empty it.' }; Say 'If one of them is pinned to the taskbar, right-click it there and unpin it.'; if ($newest) { Say "To start fresh, open $($newest[0])" }

# WSL is Windows' own support for Linux. Claude Cage's setup installs it if it is missing, but other programs may use it by now
if ($hadCage -and (Test-Path "$env:ProgramFiles\WSL\wsl.exe")) {
    $where = 'Settings > Apps > Installed apps, as "Windows Subsystem for Linux"'
    if (Distros) { }
    elseif ($y -or (Test-Path 'HKLM:\SOFTWARE\Docker Inc.')) { Say "WSL, Windows' own support for Linux, is still there. If nothing else needs it, you can remove it in $where." }
    else {
        Say; Say 'One thing is still there: WSL, Windows'' own support for Linux. Claude Cage needed it, and you have no other Linux system in it.'
        if (Sure 'Remove WSL too? If you are not sure, answer no: it does nothing by itself.') {
            try { $p = Start-Process wsl.exe -ArgumentList '--uninstall' -Verb RunAs -PassThru -Wait -ErrorAction Stop; for ($i = 0; $i -lt 10 -and (Test-Path "$env:ProgramFiles\WSL\wsl.exe"); $i++) { Start-Sleep 1 }; Say $(if (Test-Path "$env:ProgramFiles\WSL\wsl.exe") { "Windows kept it. You find it in $where." } else { 'WSL is gone too.' }) } catch { Say 'Windows did not get your permission, so WSL stays.' }
            if (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\vmcompute') { Say 'Windows'' feature "Virtual Machine Platform" stays on. Leave it on if you use Cowork in the Claude app, Docker or other virtual machines.' }
        }
    }
}
exit 0
