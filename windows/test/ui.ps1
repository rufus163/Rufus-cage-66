# Clicks through both apps against Fake.cs, with a picture at every step. Compiles them just as setup does.
#   ui.ps1 -Out FOLDER
param([string]$Out = "$env:TEMP\ui", [string]$Only = '')
$ErrorActionPreference = 'Stop'; $script:bad = 0; $here = $PSScriptRoot; $src = "$here\..\app"; $app = "$env:TEMP\ui-app\app"; $env:FAKE = $D = "$env:TEMP\fake-cage"; $env:FILES_TEST = "$here\files_test.py"; $env:PYTHONUTF8 = '1'
Remove-Item -Recurse -Force "$env:TEMP\ui-app", $D -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $app, $Out, "$app\..\profiles\default", "$D\shared\Downloads", "$app\runtimes\win-x64\native", "$app\runtimes\win-arm64\native" | Out-Null
$net = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory(); if ($net -notmatch 'v4\.0\.30319') { $net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\" }; $csc = "${net}csc.exe"

Write-Host "`nBuilding"
$url = (Get-Content "$here\..\engine.list" | Where-Object { $_ -match ' webview2 ' }).Split(' ')[-1]; $zip = "$env:TEMP\webview2.zip"; if (-not (Test-Path $zip)) { Invoke-WebRequest $url -OutFile $zip -UseBasicParsing }
Remove-Item -Recurse -Force "$env:TEMP\webview2" -ErrorAction SilentlyContinue; Expand-Archive $zip "$env:TEMP\webview2"; $w = "$env:TEMP\webview2"
Copy-Item "$w\lib\net462\Microsoft.Web.WebView2.Core.dll", "$w\lib\net462\Microsoft.Web.WebView2.Wpf.dll" $app; foreach ($a in 'x64', 'arm64') { Copy-Item "$w\runtimes\win-$a\native\WebView2Loader.dll" "$app\runtimes\win-$a\native\" }
$parts = 'Window', 'Home', 'Look', 'Alone', 'Rules', 'Disk' | ForEach-Object { "$src\$_.cs" }; $refs = 'System.Windows.Forms', 'System.Drawing', 'System.Web.Extensions', 'System.IO.Compression', 'System.IO.Compression.FileSystem', 'Microsoft.VisualBasic', 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml' | ForEach-Object { "/r:$_.dll" }
foreach ($x in @('Claude Cage', 'DESKTOP', 'cage.ico'), @('Claude Cage Native', 'NATIVE', 'native.ico')) {
  & $csc /nologo /optimize+ /target:winexe /codepage:65001 /platform:anycpu "/out:$app\$($x[0]).exe" "/define:$($x[1])" "/win32icon:$src\$($x[2])" "/win32manifest:$src\window.manifest" "/resource:$src\page.js,page.js" "/lib:${net}WPF" $refs "/r:$app\Microsoft.Web.WebView2.Core.dll" "/r:$app\Microsoft.Web.WebView2.Wpf.dll" $parts; if ($LASTEXITCODE) { throw "$($x[0]) does not compile" }
  Copy-Item "$src\window.config" "$app\$($x[0]).exe.config"
}
& $csc /nologo /optimize+ /codepage:65001 "/out:$app\goldcage.exe" "$here\Fake.cs" "$src\Sync.cs" "$src\Direct.cs" "$src\Rules.cs" "$src\Photos.cs" "$src\Disk.cs" "$src\Reach.cs"; if ($LASTEXITCODE) { throw 'The stand-in does not compile' }

$server = @'
import base64, http.server, os, sys, time
page = open(sys.argv[1], "rb").read()
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(s):
        if s.path.startswith("/sent"): open(os.path.join(os.environ["FAKE"], "sent"), "a").write(s.path[6:] + "\n"); s.send_response(204); s.end_headers(); return
        if s.headers.get("User-Agent") and s.headers.get("Authorization") != "Basic " + base64.b64encode(b"desktop:x").decode(): s.send_response(401); s.send_header("WWW-Authenticate", 'Basic realm="cage"'); s.send_header("Content-Length", "0"); s.end_headers(); return      # as the real one
        slow = os.path.join(os.environ["FAKE"], "slow")
        if s.path == "/" and s.headers.get("User-Agent") and os.path.exists(slow): time.sleep(float(open(slow).read()))      # the app itself asks without a name
        s.send_response(200); s.send_header("Content-Type", "text/html"); s.end_headers(); s.wfile.write(page)
    def log_message(s, *a): pass
http.server.ThreadingHTTPServer(("127.0.0.1", 3900), H).serve_forever()
'@
Set-Content "$env:TEMP\ui-server.py" $server; $web = Start-Process python -ArgumentList "`"$env:TEMP\ui-server.py`"", "`"$here\..\..\macos\test\page.html`"" -PassThru -WindowStyle Hidden

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing, WindowsBase
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, int e); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n); public static string Front() { var s = new System.Text.StringBuilder(99); GetClassName(GetForegroundWindow(), s, 99); return s.ToString(); } }'
$Any = [Windows.Automation.AutomationElement]; $Tree = [Windows.Automation.TreeScope]; $Sort = [Windows.Automation.ControlType]
function Ok($what, $good) { if ($good) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what" -ForegroundColor Red; $script:bad++; Shot "fail-$script:bad" } }
function Shot($name) { $b = [Windows.Forms.SystemInformation]::VirtualScreen; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $e = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'; $p = New-Object Drawing.Imaging.EncoderParameters 1; $p.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), ([long]70); $i.Save("$Out\$name.jpg", $e, $p); $g.Dispose(); $i.Dispose() }
function Soon([scriptblock]$test, [int]$sec = 12) { $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt $sec) { try { if (& $test) { return $true } } catch { }; Start-Sleep -Milliseconds 200 }; $false }
function Tops { $c = New-Object Windows.Automation.PropertyCondition $Any::ProcessIdProperty, $script:proc.Id; $Any::RootElement.FindAll($Tree::Children, $c) }
function All($type) { foreach ($w in Tops) { $c = New-Object Windows.Automation.PropertyCondition $Any::ControlTypeProperty, $type; foreach ($e in $w.FindAll($Tree::Descendants, $c)) { if (-not $e.Current.IsOffscreen) { $e } } } }
function Shown($text) { [bool](All $Sort::Text | Where-Object { $_.Current.Name -like "*$text*" } | Select-Object -First 1) }
function Button($name) { foreach ($t in $Sort::Button, $Sort::RadioButton) { $e = All $t | Where-Object { $_.Current.Name -like "$name*" } | Select-Object -First 1; if ($e) { return $e } } }
function Press($name) { $null = Soon { Button $name } 6; $e = Button $name; if (-not $e) { Write-Host "  (no button $name)"; return }; $p = $null; if ($e.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke() } else { $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }; Start-Sleep -Milliseconds 400 }
function Menu($top, $item) { $m = All $Sort::MenuItem | Where-Object { $_.Current.Name -eq $top } | Select-Object -First 1; $m.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 500; if (-not $item) { return }; $i = All $Sort::MenuItem | Where-Object { $_.Current.Name -like "$item*" } | Select-Object -First 1; $i.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 400 }
function Front { $script:proc.Refresh(); $null = [W]::SetForegroundWindow($script:proc.MainWindowHandle); Start-Sleep -Milliseconds 300 }
function Keys($k) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 600 }
# The page of the stand-in is cream, everything of the app's own is grey
function Painted { $script:proc.Refresh(); $r = $Any::FromHandle($script:proc.MainWindowHandle).Current.BoundingRectangle; $b = New-Object Drawing.Bitmap 1, 1; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]($r.X + $r.Width * 0.6), [int]($r.Y + $r.Height * 0.85), 0, 0, $b.Size); $c = $b.GetPixel(0, 0); $g.Dispose(); $b.Dispose(); $c.R - $c.B -gt 4 }
function Dialog { [W]::Front() -eq '#32770' }
function Name($path) { Keys (($path -replace '[+^%~(){}\[\]]', '{$0}') + '{ENTER}') }
function Choose($path) { Name $path; foreach ($k in '{ENTER}', '^a{DEL}{ENTER}', '^a{DEL}{ENTER}') { if (-not (Dialog)) { break }; Keys $k; Start-Sleep -Milliseconds 500 } }      # a folder: the first Enter may only go into it, and with no name Windows takes the one it shows
function Say($json) { [IO.File]::AppendAllText("$D\say", $json + "`n") }
function State($s) { [IO.File]::WriteAllText("$D\state", $s) }
function Heard($s) { (Test-Path "$D\heard") -and (Get-Content "$D\heard" -Raw) -match $s }
function Inside($line) { [IO.File]::AppendAllText("$D\linux", $line + "`n") }      # what a program in the cage does: see files_test.py
function Answered($s) { (Test-Path "$D\linux.out") -and (Get-Content "$D\linux.out" -Raw) -match $s }
function Filtering { [bool](Get-CimInstance Win32_Process -Filter "Name='goldcage.exe'" | Where-Object CommandLine -match ' pc serve') }
function Calls($s) { @(Get-Content "$D\calls" | Where-Object { $_ -match $s }).Count }
function Open($name) { $script:proc = Start-Process "$app\$name.exe" -PassThru; $null = Soon { $script:proc.Refresh(); $script:proc.MainWindowHandle -ne 0 } 30 }
function Dark([int]$light) { Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize AppsUseLightTheme $light -Type DWord; Add-Type -Name S -Namespace U -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint t, out IntPtr r);' -ErrorAction SilentlyContinue; $r = [IntPtr]::Zero; $null = [U.S]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [IntPtr]::Zero, 'ImmersiveColorSet', 2, 2000, [ref]$r); Start-Sleep 1 }
$downloads = (New-Object -ComObject Shell.Application).NameSpace('shell:Downloads').Self.Path; Remove-Item "$downloads\report*.pdf", "$downloads\from-chrome.zip" -ErrorAction SilentlyContinue

function NativeApp {
  Write-Host "`nClaude Cage Native"; $mine = "$env:USERPROFILE\work-folder"; Remove-Item -Recurse -Force $mine -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force "$mine\src", "$mine\.git" | Out-Null
  Set-Content "$mine\src\main.py" 'print("one")'; Set-Content "$mine\.env" 'SECRET=1'; Set-Content "$mine\README.md" "# notes, in $env:USERPROFILE\x"; Set-Content "$mine\.git\HEAD" 'ref: refs/heads/main'; Set-Content "$D\gate" 'ask' -NoNewline
  Open 'Claude Cage Native'; Ok 'asks whether this is your VPN' (Soon { Shown 'Is this your VPN' } 40); Shot '01-ask'
  Press 'Yes, That Is My VPN'; Ok 'ready after a yes' (Soon { Shown 'Claude Cage is ready' }); Shot '02-ready'; Ok 'the yes was saved' ((Calls 'vpn yes "?AS20473 US') -eq 1)
  Press 'Show all'; Dark 0; Shot '03-dark'; Dark 1; Press 'Hide'; Ok 'Claude is not started by itself' (-not (Heard '"open"'))
  Menu 'Cage' 'Use My Graphics Card'; Ok 'the graphics card: asks first' (Soon { Shown 'Let the cage use your graphics card' }); Shot '03-card'; Press 'Cancel'; Ok 'and Cancel leaves it alone' ((Calls ' gpu ') -eq 0)
  Menu 'Cage' 'Use My Graphics Card'; $null = Soon { Shown 'Let the cage use your graphics card' }; Press 'Turn On'; Ok 'then it is turned on' (Soon { (Calls 'gpu on$') -eq 1 }); Start-Sleep 1; Shot '03-card-on'; Keys '%{F4}'; Menu 'Cage'; Shot '03-menu'; Keys '{ESC}'; Keys '{ESC}'
  Menu 'Cage' 'Use My Graphics Card'; Ok 'and off without a question' (Soon { (Calls 'gpu off$') -eq 1 }); Start-Sleep 1; Keys '%{F4}'
  Press 'Claude'; Ok 'the tile opens Claude' (Soon { Heard '"open".*claude' }); Ok 'and it can be seen' (Soon { Painted }); Shot '04-claude'
  Say '{"dialog":1,"kind":"open","title":"Open","folder":false,"many":true,"kinds":[{"name":"Images","match":["*.[jJ][pP][gG]","image/png"]}],"names":[],"at":""}'
  Ok 'a file dialog is Windows'' own' (Soon { Dialog }); Start-Sleep 1; Shot '05-dialog'; Copy-Item "$here\..\..\macos\test\photo.jpg" "$env:TEMP\holiday.jpg"; Name "$env:TEMP\holiday.jpg"
  Ok 'the file goes in as a copy' (Soon { Heard 'holiday.jpg' }); $f = Get-ChildItem "$D\shared\Uploads" -Recurse -Filter 'holiday*.jpg' -ErrorAction SilentlyContinue | Select-Object -First 1
  $hex = if ($f) { [BitConverter]::ToString([IO.File]::ReadAllBytes($f.FullName)) } else { '' }; Ok 'without the place it was taken' ($hex.Length -gt 3000 -and $hex -notmatch '88-25-00-04|25-88-04-00')
  Say '{"dialog":2,"kind":"open","title":"Open","folder":true,"many":false,"kinds":[],"names":[],"at":""}'; $null = Soon { Dialog }; Start-Sleep 1; Shot '05-folder-dialog'; Choose $mine
  Ok 'a folder is asked about first' (Soon { Shown 'Let Claude work' }); Shot '06-connect'; Press 'Connect'
  Ok 'Claude gets its own copy of the folder' (Soon { Heard 'Projects.*work-folder' }); $c = "$D\shared\Projects\work-folder"
  Ok 'but no passwords, and no .git' ((Test-Path "$c\src\main.py") -and -not (Test-Path "$c\.env") -and -not (Test-Path "$c\.git"))
  Set-Content "$c\src\main.py" 'print("two")'; Set-Content "$c\added.txt" 'new'; New-Item -ItemType Directory "$c\.vscode" | Out-Null; Set-Content "$c\.vscode\tasks.json" '{}'
  $t = [Diagnostics.Stopwatch]::StartNew(); Ok 'what Claude changes arrives in yours' (Soon { (Get-Content "$mine\src\main.py") -match 'two' -and (Test-Path "$mine\added.txt") }); "        after $($t.ElapsedMilliseconds) ms"; Ok 'but nothing that runs by itself' (-not (Test-Path "$mine\.vscode\tasks.json"))
  Press 'work-folder'; Start-Sleep 1; Shot '07-folder'; Ok 'says which file names you' (Soon { Shown 'Your account name is written in README.md' }); Press 'Kept From Claude'; Shot '08-kept'; Ok 'says what was kept' (Shown '.env'); Press 'What Claude Changed'
  $n = @(All $Sort::Text | Where-Object { $_.Current.Name -in 'src/main.py', 'added.txt' }).Name; $e = @(All $Sort::Button | Where-Object { $_.Current.Name -eq 'Undo' }); foreach ($b in $e) { $row = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($b); if ($row.FindFirst($Tree::Descendants, (New-Object Windows.Automation.PropertyCondition $Any::NameProperty, 'src/main.py'))) { $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); break } }
  Ok 'undo' (Soon { (Get-Content "$mine\src\main.py") -match 'one' -and (Get-Content "$c\src\main.py") -match 'one' }); Press 'Undo'; Start-Sleep 1; Shot '08-undo'; Keys '{ESC}'
  Press 'Claude'; Start-Sleep 1; Say '{"dialog":3,"kind":"save","title":"Save","folder":false,"many":false,"kinds":[],"names":["report.pdf"],"at":""}'; $null = Soon { Dialog }; Start-Sleep 1; Shot '09-save'; Keys '{ENTER}'; $null = Soon { Heard 'report.pdf' }
  $r = [regex]::Matches((Get-Content "$D\heard" -Raw), '/workspace[^"]*report\.pdf') | Select-Object -Last 1; if ($r) { $p = "$D\shared" + $r.Value.Substring(10).Replace('/', '\'); New-Item -ItemType Directory -Force (Split-Path $p) | Out-Null; Set-Content $p 'pdf' }
  Ok 'saving puts it where you said' (Soon { Test-Path "$downloads\report.pdf" }); $z = Get-Content "$downloads\report.pdf" -Stream Zone.Identifier -ErrorAction SilentlyContinue; Ok 'marked as downloaded' ("$z" -match 'ZoneId=3')
  Set-Content "$D\shared\Downloads\from-chrome.zip.crdownload" 'zip'; Start-Sleep -Milliseconds 500; Rename-Item "$D\shared\Downloads\from-chrome.zip.crdownload" 'from-chrome.zip'; Ok 'a download lands in your Downloads' (Soon { Test-Path "$downloads\from-chrome.zip" }); Start-Sleep 1; Shot '09-notification'
  Front; $r = [Windows.Forms.Screen]::PrimaryScreen.Bounds; [Windows.Forms.Cursor]::Position = New-Object Drawing.Point ($r.Width * 0.6), ($r.Height * 0.6); [W]::mouse_event(2, 0, 0, 0, 0); [W]::mouse_event(4, 0, 0, 0, 0); Start-Sleep 1
  $l = New-Object Collections.Specialized.StringCollection; $null = $l.Add("$env:TEMP\holiday.jpg"); [Windows.Forms.Clipboard]::SetFileDropList($l); Keys '^v'; Ok 'Ctrl-V with a file from Explorer' (Soon { (Heard '"paste"') -and (Get-Content "$D\sent" -Raw) -match '65507' }); Set-Clipboard 'plain'
  Keys 'q'; Ok 'typing reaches the page' (Soon { Shown 'q' } 4); Shot '09-typed'; Keys '{F11}'; Start-Sleep 1; Shot '09-full'; Keys '{F11}'; Start-Sleep 1; $n = 0; foreach ($i in 1..5) { Keys '^%1'; if (Soon { Shown 'Claude Cage is ready' } 5) { $n++ }; Keys '^%2'; if (Soon { -not (Shown 'Claude Cage is ready') } 5) { $n++ } }; Ok 'Ctrl+Alt+1 and 2, five times each' ($n -eq 10) "$n of 10"
  State 'closed offline||||'; Ok 'covered at once when the VPN goes' (Soon { Shown 'Paused' }); Shot '10-paused'; State 'open|203.0.113.7|AS20473 US|'; Ok 'goes on by itself' (Soon { -not (Shown 'Paused') }); Start-Sleep 1; Shot '11-back'
  Set-Content "$D\gate" 'leak' -NoNewline; State 'closed changed||||'; Ok 'another place: checked again, and locked' (Soon { Shown 'Something got out' }); Shot '12-locked'; Press 'Home'; Set-Content "$D\gate" 'open' -NoNewline; Press 'Check Again'; Press 'Claude'; Ok 'Claude, pressed during the check, opens after it' (Soon { Painted }); Shot '13-again'
  MyPC
  $m = New-Object Threading.Mutex $false, 'Local\ClaudeCage-terminal-default'; Front; $null = $script:proc.CloseMainWindow(); Ok 'asks first when Claude Code is at work' (Soon { Shown 'still running in a terminal' }); Shot '17-quit'; Press 'Cancel'; $m.Dispose(); Start-Sleep 1; Ok 'and Cancel means it' (-not $script:proc.HasExited)
  $null = $script:proc.CloseMainWindow(); Ok 'quitting ends it' ($script:proc.WaitForExit(15000)); Ok 'and stops the cage' ((Get-Content "$D\calls" | Select-Object -Last 1) -match 'stop'); Ok 'and leaves nothing running' (Soon { -not (Get-Process goldcage -ErrorAction SilentlyContinue) })
}
function MyPC {      # Claude in the real files
  Write-Host "`nAll your files"; $far = 'C:\other-place'; Remove-Item -Recurse -Force $far -ErrorAction SilentlyContinue; New-Item -ItemType Directory "$far\deeper" | Out-Null; Set-Content "$far\far.txt" 'far'
  Menu 'File' 'Claude Works in All My Files'; Ok 'all your files: asks first' (Soon { Shown 'Let Claude work in all your files' }); Shot '14-all'; Press 'Let Claude'; Ok 'then they are there' (Soon { Filtering }); Ok 'and it is remembered' ((Calls '(^| )pc on$') -eq 1)
  Press 'My PC'; Ok 'a page for your files' (Soon { Shown 'Claude works in your real files' }); Shot '14-mypc'; Inside "write`twork-folder/src/main.py`tprint(`"direct`")"; Ok 'Claude writes straight into them' (Soon { (Get-Content "$mine\src\main.py") -match 'direct' }); Ok 'and it is on the page' (Soon { Shown 'main.py' }); Start-Sleep 1; Shot '14-changed'
  $e = All $Sort::Button | Where-Object { $_.Current.Name -eq 'Undo' } | Select-Object -First 1; $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Ok 'undo' (Soon { (Get-Content "$mine\src\main.py") -match 'one' }); Start-Sleep 1; Shot '14-undone'
  Press 'Claude'; Start-Sleep 1; Inside "read`twork-folder/.env"; Ok 'a file with passwords is kept back' (Soon { Answered 'refused 13' }); Ok 'and you are told' (Soon { Shown 'kept from Claude' }); Shot '14-kept'; Press 'Decide'; Ok 'on the page for it' (Soon { Shown '.env' }); Start-Sleep 1; Shot '14-decide'
  Press 'Claude'; Start-Sleep 1; Say '{"dialog":5,"kind":"open","title":"Open","folder":true,"many":false,"kinds":[],"names":[],"at":""}'; $null = Soon { Dialog }; Start-Sleep 1; Choose $mine; Ok 'a folder is used where it is, without a question' (Soon { Heard '/home/me/work-folder' })
  Say '{"dialog":6,"kind":"save","title":"Save","folder":false,"many":false,"kinds":[],"names":["report.pdf"],"at":""}'; Ok 'a download goes to Downloads without asking, beside the older one' ((Soon { Heard '/home/me/Downloads/report \(1\)\.pdf' }) -and -not (Dialog))
  Inside "write`tDownloads/report (1).pdf`t%PDF"; Ok 'and is there' (Soon { (Get-Item "$downloads\report (1).pdf").Length -gt 3 }); Ok 'and the window says so' (Soon { Shown 'is in your Downloads folder' }); Shot '14-saved'; $z = Get-Content "$downloads\report (1).pdf" -Stream Zone.Identifier -ErrorAction SilentlyContinue; Ok 'marked as downloaded too' ("$z" -match 'ZoneId=3')
  Menu 'File' 'Ask Where to Save'; Say '{"dialog":7,"kind":"save","title":"Save","folder":false,"many":false,"kinds":[],"names":["other.pdf"],"at":""}'; Ok 'or asks, if you like that better' (Soon { Dialog }); Start-Sleep 1; Name "$far\deeper\chosen.pdf"; Ok 'a place Claude does not see: over the shared folder' (Soon { Heard '/workspace/[^"]*chosen\.pdf' }); Menu 'File' 'Ask Where to Save'
  Press 'My PC'; Press 'Other Folders'; Start-Sleep 1; Shot '15-others'; Press 'Add a Folder'; $null = Soon { Dialog }; Start-Sleep 1; Choose $far; Ok 'a folder on this PC outside of yours: asks first' (Soon { Shown 'Let Claude work in' }); Shot '15-place'; Press 'Let Claude'; Ok 'then it is there' (Soon { Shown $far }); Shot '15-placed'
  Inside "read`tother-place/far.txt"; Ok 'and Claude can read it' (Soon { Answered 'far\.txt: far' }); Press 'Take Away'; $null = Soon { Shown 'away from Claude' }; Press 'Take Away'; Ok 'and take it away again' (Soon { -not (Shown $far) }); Inside "read`tother-place/far.txt"; Ok 'which means it' (Soon { Answered 'far\.txt: refused 2' }); Ok 'the folder itself stays' (Test-Path "$far\far.txt")
  Remove-Item "$downloads\report (1).pdf"; Press 'Claude'
}
function DesktopApp {
  Write-Host "`nClaude Cage"; Set-Content "$D\gate" 'open' -NoNewline; Set-Content "$D\heard" ''; foreach ($slow in 0, 1, 2) { Set-Content "$D\slow" "$slow" -NoNewline; Open 'Claude Cage'; $null = Soon { Shown 'Claude Cage is ready' } 40; Press 'Open Desktop'; $t = [Diagnostics.Stopwatch]::StartNew(); Ok "the desktop can be seen when its page takes $slow s" (Soon { Front; Painted } 15); "        after $($t.ElapsedMilliseconds) ms"; $null = $script:proc.CloseMainWindow(); $null = $script:proc.WaitForExit(9000) }
  Set-Content "$D\slow" '5' -NoNewline; Open 'Claude Cage'; $desk = $script:proc; Ok 'ready page' (Soon { Shown 'Claude Cage is ready' } 40)
  Press 'Open Desktop'; Remove-Item "$D\slow"; Ok 'it says that it is opening' (Soon { Shown 'Opening' } 3); Ok 'and shows the page as soon as it is there' (Soon { Front; Painted } 15); Shot '20-slow'; Menu 'Desktop' 'Safety Page'; Ok 'and the first page again' (Soon { Shown 'Claude Cage is ready' }); Shot '20-desktop-ready'
  Ok 'folders are looked after here too' (Soon { Get-CimInstance Win32_Process -Filter "Name='goldcage.exe'" | Where-Object CommandLine -match 'sync serve' })
  if (-not (Filtering)) { Menu 'Desktop' 'Claude Works in All My Files'; Press 'Let Claude' }; Ok 'your files are there too' (Soon { Filtering }); Menu 'Desktop' 'What Claude Changed'; Ok 'with their page' (Soon { Shown 'Claude works in your real files' }); Shot '20-mypc'; Keys '%{F4}'
  Menu 'Desktop' 'Use My Graphics Card'; Ok 'the graphics card: asks here too' (Soon { Shown 'Let the cage use your graphics card' }); Press 'Cancel'
  Press 'Open Desktop'; Ok 'the desktop can be seen' (Soon { Painted }); Shot '21-desktop'; Menu 'Desktop'; Shot '21-menu'; Keys '{ESC}'; Keys '{ESC}'; Menu 'Desktop' 'Safety Page'; Ok 'back to the page' (Soon { Shown 'Claude Cage is ready' }); Set-Content "$D\gate" 'own' -NoNewline; Menu 'Desktop' 'Check Again'; Ok 'locked again' (Soon { Shown 'Websites would see your own' }); Shot '22-desktop-locked'
  Start-Sleep -Milliseconds 600; Set-Content "$D\gate" 'open' -NoNewline; State 'open|203.0.113.7|AS20473 US|'; Ok 'opened in a terminal: seen here too' (Soon { Shown 'Claude Cage is ready' }); Set-Content "$D\gate" 'own' -NoNewline; Menu 'Desktop' 'Check Again'; Ok 'and locked once more' (Soon { Shown 'Websites would see your own' })
  Press 'But That Is My VPN'; Ok 'a wrong no can be put right' (Soon { Shown 'Claude Cage is ready' })
  Open 'Claude Cage Native'; $alone = $script:proc; Ok 'one app at a time: Native has it now' (Soon { Shown 'Claude Cage is ready' } 40); Ok 'with your folders' (Soon { Button 'work-folder' }); Ok 'and your files' (Soon { (Filtering) -and (Button 'My PC') }); $script:proc = $desk; Ok 'the desktop steps aside' (Soon { Shown 'Open in Claude Cage Native' }); Front; Shot '23-both'
  Press 'Show It Here'; Ok 'and takes it back' (Soon { Shown 'Claude Cage is ready' }); $script:proc = $alone; Ok 'then Native steps aside' (Soon { Shown 'Open in Claude Cage' })
  $n = Calls ' stop$'; $null = $alone.CloseMainWindow(); Ok 'Native quits' ($alone.WaitForExit(15000)); Ok 'without stopping the cage under the other' ((Calls ' stop$') -eq $n); Ok 'which looks after your folders again' (Soon { Get-CimInstance Win32_Process -Filter "Name='goldcage.exe'" | Where-Object CommandLine -match 'sync serve' })
  $again = Start-Process "$app\Claude Cage.exe" -PassThru; Ok 'a second start only shows the first' ($again.WaitForExit(10000)); $script:proc = $desk; $null = $desk.CloseMainWindow(); Ok 'closing ends it' ($desk.WaitForExit(15000)); Ok 'and leaves the desktop running' ((Calls ' stop$') -eq $n)
}
try { if ($Only -ne 'desktop') { NativeApp } } catch { Write-Host "  FAIL  $_ $($_.ScriptStackTrace)" -ForegroundColor Red; $script:bad++; Shot 'fail-native'; Get-Process 'Claude Cage*' -ErrorAction SilentlyContinue | Stop-Process -Force }
try { if ($Only -ne 'native') { DesktopApp } } catch { Write-Host "  FAIL  $_ $($_.ScriptStackTrace)" -ForegroundColor Red; $script:bad++; Shot 'fail-desktop' }
$log = "$app\..\window.log"; if (Test-Path $log) { Write-Host "`nwindow.log"; Get-Content $log; $script:bad++ }
Stop-Process $web.Id -Force -ErrorAction SilentlyContinue; Write-Host "`nWhat the app said to the cage"; Get-Content "$D\heard" -ErrorAction SilentlyContinue | ForEach-Object { $_.Substring(0, [Math]::Min(200, $_.Length)) }; Write-Host "`n$script:bad problems"; exit [int]($script:bad -gt 0)
