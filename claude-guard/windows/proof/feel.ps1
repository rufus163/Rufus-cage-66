# What Claude's app asks Windows for: a notification, a folder in Explorer, a link. Part of proof.ps1 -Option feel
param([string]$What)
"as $(whoami /groups | Select-String 'Mandatory|INTERACTIVE|CONSOLE' | ForEach-Object { ($_ -split '\s{2,}')[0].Trim() })"
function Said($name, [scriptblock]$f) { try { $r = & $f; "${name}: done $r" } catch { "${name}: $($_.Exception.Message -replace '\s+', ' ')" } }
if ($What -eq 'toast') { & "$PSScriptRoot\toast.ps1"; "services: $((Get-Service WpnService, 'WpnUserService*' -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name) $($_.Status)" }) -join ', ')"; Start-Sleep 2 }
if ($What -eq 'folder') { Said 'explorer.exe with a folder' { & explorer.exe C:\cg\ran; Start-Sleep 6 }; "own explorer: $(@(Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" -ErrorAction SilentlyContinue).Count)" }
if ($What -eq 'select') { Add-Type -Namespace S -Name H -MemberDefinition '[DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr ILCreateFromPath(string p); [DllImport("shell32.dll")] public static extern int SHOpenFolderAndSelectItems(IntPtr f, uint n, IntPtr[] i, uint x); [DllImport("ole32.dll")] public static extern int CoInitialize(IntPtr p);'; Said 'the folder with a file marked in it' { [S.H]::CoInitialize([IntPtr]::Zero) | Out-Null; '{0:X}' -f [S.H]::SHOpenFolderAndSelectItems([S.H]::ILCreateFromPath('C:\cg\ran.cmd'), 0, $null, 0); Start-Sleep 6 } }
if ($What -eq 'shell') { Said 'the folder, opened as the app does' { Start-Process C:\cg\ran; Start-Sleep 6 } }
if ($What -eq 'link') { Said 'a link' { Start-Process 'http://127.0.0.1:1/'; Start-Sleep 5 } }
