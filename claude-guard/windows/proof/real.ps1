# What the real Claude app does with a folder or a file that a person chooses. Its page, claude.ai, calls the app for that, and it does so for anyone, also before signing in.
# Here the calls are typed into the app's own developer tools, which it opens by itself with a setting meant for that. Nothing in the app is changed. Part of test.ps1
. "$here\proof\dialog.ps1"
Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class Wins {
    delegate bool Each(IntPtr w, IntPtr x); [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Each f, IntPtr x); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    public class One { public IntPtr At; public string Kind, Title; }
    /// The windows of a program that can be seen
    public static One[] Of(string program) { var all = new List<One>(); EnumWindows((w, x) => { if (!IsWindowVisible(w)) return true; int id; GetWindowThreadProcessId(w, out id); try { using (var p = System.Diagnostics.Process.GetProcessById(id)) if (p.ProcessName != program) return true; } catch (Exception) { return true; } var k = new StringBuilder(200); GetClassName(w, k, 200); var t = new StringBuilder(400); GetWindowText(w, t, 400); all.Add(new One { At = w, Kind = k.ToString(), Title = t.ToString() }); return true; }, IntPtr.Zero); return all.ToArray(); }
    public static string Words(IntPtr w) { var all = new List<string>(); EnumChildWindows(w, (c, x) => { var t = new StringBuilder(400); GetWindowText(c, t, 400); if (t.Length > 0) all.Add(t.ToString()); return true; }, IntPtr.Zero); return string.Join(" | ", all); }
}
"@
function Tools { [Wins]::Of('claude') | Where-Object { $_.Title -match 'Developer Tools|DevTools' } | Select-Object -First 1 }
function Ask { [Wins]::Of('claude') | Where-Object { $_.Kind -eq '#32770' } | Select-Object -First 1 }
function Clip { try { Get-Clipboard -Raw -ErrorAction Stop } catch { '' } }
function Front_($w) { [W.U]::ShowWindow($w, 9) | Out-Null; [W.U]::SetWindowPos($w, [IntPtr](-1), 40, 40, 1200, 800, 0x40) | Out-Null; [W.U]::SetForegroundWindow($w) | Out-Null; Start-Sleep -Milliseconds 700 }
# puts a line into the console of the developer tools. What it gives to copy() is on the clipboard afterwards
function Line($code) { $t = Tools; if (-not $t) { return }; Front_ $t.At; Set-Clipboard $code; [Windows.Forms.SendKeys]::SendWait('^{`}'); Start-Sleep -Milliseconds 500; [Windows.Forms.SendKeys]::SendWait('^v'); Start-Sleep -Milliseconds 700; [Windows.Forms.SendKeys]::SendWait('{ENTER}') }
function Came($code, $seconds) { for ($i = 0; $i -lt $seconds * 4; $i++) { $c = Clip; if ($c -and $c.Trim() -ne $code.Trim()) { return $c }; Start-Sleep -Milliseconds 250 }; '' }
# as a person does: the path is typed into the dialog, and Enter
function Chosen($path, $name) {
    for ($i = 0; $i -lt 100 -and -not ($d = Ask); $i++) { Start-Sleep -Milliseconds 200 }; if (-not $d) { Write-Host '   no dialog came'; return }; Start-Sleep 3; if ($t = Tools) { [W.U]::SetWindowPos($t.At, [IntPtr](-2), 0, 0, 0, 0, 0x13) | Out-Null }
    for ($i = 0; $i -lt 20; $i++) { [W.U]::SetWindowPos($d.At, [IntPtr](-1), 40, 40, 0, 0, 0x41) | Out-Null; [W.U]::SetForegroundWindow($d.At) | Out-Null; Start-Sleep -Milliseconds 300; if ([Wins]::GetForegroundWindow() -eq $d.At) { break } }; [Windows.Forms.SendKeys]::SendWait($path); Start-Sleep 1; Picture $name | Out-Null
    [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 2; if ($n = Ask) { if ($n.At -eq $d.At) { [Wins]::PostMessage($n.At, 0x111, [IntPtr]1, [IntPtr]::Zero) | Out-Null; Start-Sleep 2 } }
    # whatever is there now is a message: of Windows, or of the app
    if ($n = Ask) { Write-Host "   a message came: '$($n.Title)' $([Wins]::Words($n.At))"; Picture "$name-message" | Out-Null; [Wins]::PostMessage($n.At, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Start-Sleep 1; if ($n = Ask) { [Wins]::PostMessage($n.At, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null } }
}
Asked11; [W.U]::keybd_event(0x1B, 0, 0, [IntPtr]::Zero); [W.U]::keybd_event(0x1B, 0, 2, [IntPtr]::Zero); Start-Sleep 1
for ($i = 0; $i -lt 40 -and -not (Tools); $i++) { Start-Sleep 1 }; [Wins]::Of('claude') | ForEach-Object { "   window: $($_.Kind) '$($_.Title)'" }; Expect 'the developer tools of the app are open, or this test proves nothing' ([bool](Tools)); Start-Sleep 5
# they ask for these two words before they take what is pasted
Line '1'; Start-Sleep 1; [Windows.Forms.SendKeys]::SendWait('allow pasting{ENTER}'); Start-Sleep 1; Picture 'real-console'
$js = '\\', '\\'; $of = { param($p) '"' + ($p -replace $js) + '"' }; $c = 'copy(JSON.stringify({at: location.origin, files: !!window["claude.web"]?.FileSystem, downloads: await window["claude.web"].FileSystem.getSystemPath("downloads")}))'; Line $c; $g = Came $c 20; "   $g"; Expect 'its page is there, with its calls for files' ($g -match '"at":"https://claude\.ai"' -and $g -match '"files":true'); Expect 'its downloads go to your folder' ($g -match [regex]::Escape(("$h\Downloads" -replace $js)))
'---- folders, as if their paths were typed in Claude'; $all = @("$h\Projects", "$h\Documents", 'C:\Work', 'D:\Code', 'D:\Mine', 'E:\Code', 'F:\Code') | Where-Object { Test-Path $_ }
$c = 'copy(JSON.stringify(await Promise.all([' + (($all | ForEach-Object { & $of $_ }) -join ', ') + '].map(async p => ({p, ...await window["claude.web"].FileSystem.listDirectory(p)})))))'; Line $c; $g = Came $c 40; try { $got = $g | ConvertFrom-Json } catch { $got = @(); "   not an answer: $g" }
foreach ($p in $all) { $x = $got | Where-Object p -eq $p; Expect "${p}: $($x.directories -join ', ') $($x.error)" ($x -and -not $x.error) }; Picture 'real-list'
'---- folders, chosen in its dialog'; $n = 0; foreach ($p in @("$h\Projects\novel", 'D:\Code\project', 'F:\Code\project') | Where-Object { Test-Path $_ }) { $n++; $c = 'copy(JSON.stringify({folder: await window["claude.web"].FileSystem.browseFolder("Choose a folder", false, true)}))'; Line $c; Chosen $p "real-folder-$n"; $g = Came $c 20; Expect "$p is taken: $g" ($g -match [regex]::Escape(($p -replace $js) + '"')) }
'---- files, chosen in the dialog of its page, as for attaching one'; $n = 0; foreach ($p in @("$h\Documents\letter.txt", 'D:\Code\project\a.txt') | Where-Object { Test-Path $_ }) { $n++; $c = 'copy(JSON.stringify(await new Promise(done => { const i = document.createElement("input"); i.type = "file"; i.onchange = async () => done([i.files[0].name, await i.files[0].text()]); i.click() })))'; Line $c; Chosen $p "real-file-$n"; $g = Came $c 20; Expect "$p can be read: $($g -replace '\s+', ' ')" ($g -match [regex]::Escape((Split-Path $p -Leaf)) -and $g -match 'made up') }
'---- several files, by the app''s own dialog for them'; $c = 'copy(JSON.stringify({files: await window["claude.web"].FileSystem.browseFiles("Choose files")}))'; Line $c; Chosen "$h\Documents\letter.txt" 'real-files'; $g = Came $c 20; Expect "taken: $g" ($g -match 'letter\.txt')
'---- a pasted picture, which the app keeps for sending (it may want somebody to be signed in for that)'; $c = 'copy(JSON.stringify(await window["claude.web"].FileSystem.savePastedFile(btoa("made up"), "text/plain", "pasted.txt")))'; Line $c; $g = Came $c 15; "   $g"
$t = Tools; if ($t) { [W.U]::SetWindowPos($t.At, [IntPtr](-2), 0, 0, 0, 0, 0x53) | Out-Null }
# its own part that is no JavaScript: without it the app keeps no files, moves no mouse and more. First why it could not be loaded, if so
function Logs($d) { @(Get-ChildItem "$d\AppData\Local\Claude*\logs\main*.log", "$d\AppData\Roaming\Claude*\logs\main*.log" -ErrorAction SilentlyContinue) }
function Native($d) { $l = @(Logs $d | Get-Content -Encoding UTF8); for ($i = 0; $i -lt $l.Count; $i++) { if ($l[$i] -match 'Failed to load Claude Native') { $l[$i..([Math]::Min($i + 14, $l.Count - 1))] | ForEach-Object { '      ' + $_.Substring(0, [Math]::Min(300, $_.Length)) }; break } } }
'---- the native part of the app'; $w = @(Native 'C:\Users\ClaudeGuard'); $w; Expect 'it is loaded' ($w.Count -eq 0)
'---- what the app wrote down about folders that it could not use'; $f = Logs 'C:\Users\ClaudeGuard'; $l = @($f | Get-Content -Encoding UTF8); $no = @($l | Where-Object { $_ -match "UnsafeRootError|ERR_SAFE_FS_ROOT|realpath" }); $no | Select-Object -First 12 | ForEach-Object { '      ' + $_.Substring(0, [Math]::Min(260, $_.Length)) }; Expect "it wrote $($l.Count) lines, $($no.Count) about that" ($l.Count -gt 20 -and $no.Count -eq 0)

