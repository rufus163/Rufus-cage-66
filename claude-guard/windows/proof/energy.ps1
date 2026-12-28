# How much of a processor Claude Guard uses while Claude is open and nobody does anything, and how often it asks through the VPN. Part of test.ps1
function Used { $all = @{}; foreach ($p in Get-CimInstance Win32_Process -Filter "Name='Claude Guard.exe' or Name='claude.exe'") { $who = if ($p.Name -eq 'claude.exe') { 'the Claude app' } elseif ($p.CommandLine -match '--service') { 'its service' } elseif ($p.CommandLine -match '--links') { 'its helper for links' } elseif ($p.CommandLine -match '--') { 'other' } else { 'its window' }; $all[$who] += ($p.KernelModeTime + $p.UserModeTime) / 1e4 }; $all }
function Energy($what, $seconds) {
    $ways = 'claude.ai', 'claude.com', 'api.anthropic.com', 'checkip.amazonaws.com', 'www.cloudflare.com', 'api.ipify.org', 'ipinfo.io', 'icanhazip.com', 'myip.ipip.net', 'api.bilibili.com'
    $n = @(Get-Content $log).Count; $a = Used; $t = [Diagnostics.Stopwatch]::StartNew(); Start-Sleep $seconds; $b = Used; $s = $t.Elapsed.TotalSeconds; "   $what, $([int]$s) s:"; foreach ($k in $b.Keys | Sort-Object) { "      {0,-22} {1:0.00} % of one processor" -f $k, (($b[$k] - $a[$k]) / 10 / $s) }
    $l = @(Get-Content $log | Select-Object -Skip $n | ForEach-Object { ($_ -split ' ')[3] } | Where-Object { $ways -contains $_ }); "      asked through the VPN: $($l.Count) times ($(($l | Group-Object | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', '))"
}
