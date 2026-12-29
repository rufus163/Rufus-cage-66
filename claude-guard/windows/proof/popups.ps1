# Nothing may pop up while Claude Guard looks: popups.cs writes down every window that opens meanwhile. Part of test.ps1, which has the helpers
$net = 'Framework64', 'Framework' | ForEach-Object { "$env:WINDIR\Microsoft.NET\$_\v4.0.30319\csc.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1; if (-not (Test-Path C:\popups.exe)) { & $net /nologo /r:System.Management.dll /r:System.Drawing.dll /out:C:\popups.exe "$here\proof\popups.cs" }
function Watching { $script:pop = "C:\popups-$(Get-Random)"; New-Item -ItemType Directory $script:pop | Out-Null; Start-Process C:\popups.exe -ArgumentList $script:pop -WindowStyle Hidden; for ($i = 0; $i -lt 60 -and -not (Test-Path "$script:pop\ready"); $i++) { Start-Sleep -Milliseconds 200 }; Test-Path "$script:pop\ready" }
# all windows that opened since then
function Popped($name) {
    Set-Content "$script:pop\stop" ''; Start-Sleep 2; Get-ChildItem "$script:pop\*.jpg" -ErrorAction SilentlyContinue | ForEach-Object { Copy-Item $_ "$Out\$name-$($_.Name)" }
    $all = @(Get-Content "$script:pop\log.txt" -ErrorAction SilentlyContinue | ForEach-Object { $p = $_ -split "`t"; [pscustomobject]@{ When = $p[0]; Who = $p[1]; Name = $p[2]; Line = $p[3]; Size = $p[4]; Title = $p[5]; Words = $p[6] } }); $all }
function Tellpop($all) { foreach ($w in $all) { "   $($w.When) $($w.Who) $($w.Name) [$($w.Size)] '$($w.Title)' $($w.Words)"; "        $($w.Line)".Substring(0, [Math]::Min(300, "        $($w.Line)".Length)) } }
