# Phase 0 experiment 3: userspace test with wireproxy-awg (SOCKS5 proxy; no
# system route/DNS changes). ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [Parameter(Mandatory = $true)][string]$ResultsPath,
    [string]$WireproxyExe = ''
)

$ErrorActionPreference = 'Continue'
$binDir = Join-Path $WorkDir 'bin'
if (-not $WireproxyExe) { $WireproxyExe = Join-Path $binDir 'wireproxy-awg.exe' }
$conf = Join-Path $WorkDir 'PIAConfigTest.conf'
$wpConf = Join-Path $WorkDir 'wireproxy-phase0.conf'
$res = [ordered]@{
    experiment3 = [ordered]@{
        status = 'skipped'
        ran = $false
        proxy = 'socks5-hostname 127.0.0.1:25344'
        configtest_ok = $false
        proxy_port_up = $false
        proxy_ip = $null
        direct_ip_before = $null
        direct_ip_after = $null
        proxy_ip_changed = $false
        proxy_http_code = $null
        proxy_http_ok = $false
        routes_unchanged = $false
        dns_unchanged = $false
        errors = @()
    }
}

function Write-Results {
    $json = $res | ConvertTo-Json -Depth 8
    $dir = Split-Path -Parent $ResultsPath
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($ResultsPath, $json, (New-Object System.Text.UTF8Encoding($false)))
}

function Get-PublicIpDirect {
    try {
        $out = & curl.exe -sS --max-time 15 https://api.ipify.org 2>$null
        if ($LASTEXITCODE -eq 0 -and $out) { return ($out | Out-String).Trim() }
    } catch { }
    return $null
}

function Get-RouteSnapshot {
    $items = @()
    $rs = Get-NetRoute -AddressFamily IPv4 -ErrorAction SilentlyContinue
    foreach ($r in $rs) {
        if ($r.DestinationPrefix -like '224.*' -or $r.DestinationPrefix -like '255.*') { continue }
        $items += ("{0}|{1}|{2}|{3}" -f $r.DestinationPrefix, $r.NextHop, $r.InterfaceIndex, $r.RouteMetric)
    }
    return @($items | Sort-Object)
}

function Get-DnsSnapshot {
    $items = @()
    $ds = Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue
    foreach ($d in $ds) {
        $items += ("{0}|{1}" -f $d.InterfaceIndex, (($d.ServerAddresses) -join ','))
    }
    return @($items | Sort-Object)
}

$exp = $res.experiment3
$proc = $null

try {
    if (-not (Test-Path -LiteralPath $conf)) {
        $exp.errors += 'no config from experiment 1'
        Write-Results
        Write-Host 'exp3: skipped (no config)'
        return
    }
    if (-not (Test-Path -LiteralPath $WireproxyExe)) {
        $exp.errors += 'wireproxy-awg.exe not available'
        Write-Results
        Write-Host 'exp3: skipped (binary missing)'
        return
    }
    $exp.ran = $true

    $directBefore = Get-PublicIpDirect
    $exp.direct_ip_before = $directBefore
    $routesBefore = (Get-RouteSnapshot) -join "`n"
    $dnsBefore = (Get-DnsSnapshot) -join "`n"

    # wireproxy-awg accepts the awg-quick style config; append a local SOCKS5 listener.
    $confText = [IO.File]::ReadAllText($conf)
    if ($confText -notmatch '(?m)^\s*\[Socks5\]') {
        $confText = $confText.TrimEnd() + "`r`n`r`n[Socks5]`r`nBindAddress = 127.0.0.1:25344`r`n"
    }
    [IO.File]::WriteAllText($wpConf, $confText, (New-Object System.Text.UTF8Encoding($false)))
    $confText = $null

    & $WireproxyExe -c $wpConf -n *> $null
    $exp.configtest_ok = ($LASTEXITCODE -eq 0)
    Write-Host ('exp3: configtest=' + $exp.configtest_ok)

    if ($exp.configtest_ok) {
        $outLog = Join-Path $WorkDir 'wireproxy.out.log'
        $errLog = Join-Path $WorkDir 'wireproxy.err.log'
        $proc = Start-Process -FilePath $WireproxyExe -ArgumentList @('-c', $wpConf, '-s') -PassThru -WindowStyle Hidden -RedirectStandardOutput $outLog -RedirectStandardError $errLog

        $listening = $false
        for ($i = 0; $i -lt 20; $i++) {
            Start-Sleep -Milliseconds 500
            try {
                $client = New-Object System.Net.Sockets.TcpClient
                $iar = $client.BeginConnect('127.0.0.1', 25344, $null, $null)
                $ok = $iar.AsyncWaitHandle.WaitOne(500)
                if ($ok -and $client.Connected) { $listening = $true }
                $client.Close()
                if ($listening) { break }
            } catch { }
        }
        $exp.proxy_port_up = $listening
        if ($listening) {
            for ($i = 0; $i -lt 6; $i++) {
                $out = & curl.exe -sS --max-time 20 --socks5-hostname 127.0.0.1:25344 https://api.ipify.org 2>$null
                if ($LASTEXITCODE -eq 0 -and $out) { $exp.proxy_ip = ($out | Out-String).Trim(); break }
                Start-Sleep -Seconds 2
            }
            $exp.proxy_ip_changed = [bool]($exp.proxy_ip -and $directBefore -and ($exp.proxy_ip -ne $directBefore))
            $code = (& curl.exe -sS --max-time 20 --socks5-hostname 127.0.0.1:25344 -o NUL -w '%{http_code}' http://example.com 2>$null | Out-String).Trim()
            $exp.proxy_http_code = $code
            $exp.proxy_http_ok = ($code -match '^[23][0-9][0-9]$')
        }
        $directDuring = Get-PublicIpDirect
        $exp.direct_ip_during = $directDuring
        $exp.routes_unchanged = (((Get-RouteSnapshot) -join "`n") -eq $routesBefore)
        $exp.dns_unchanged = (((Get-DnsSnapshot) -join "`n") -eq $dnsBefore)

        if ($proc -and -not $proc.HasExited) {
            Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 500
        }
        $proc = $null
        $exp.direct_ip_after = Get-PublicIpDirect
        $passed = ($exp.configtest_ok -and $exp.proxy_port_up -and $exp.proxy_ip_changed -and
                   $exp.proxy_http_ok -and $exp.routes_unchanged -and $exp.dns_unchanged)
        if ($passed) { $exp.status = 'passed' } else { $exp.status = 'failed' }
    } else {
        $exp.status = 'failed'
        $exp.errors += 'wireproxy configtest failed'
        if (Test-Path -LiteralPath (Join-Path $WorkDir 'wireproxy.err.log')) {
            $exp.errors += ('stderr: ' + ((Get-Content -LiteralPath (Join-Path $WorkDir 'wireproxy.err.log') -ErrorAction SilentlyContinue | Select-Object -Last 3) -join ' | '))
        }
    }
    Write-Host ('exp3: status=' + $exp.status)
} catch {
    $exp.errors += ('exp3 error: ' + $_.Exception.Message)
    $exp.status = 'failed'
} finally {
    if ($proc) {
        try { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue } } catch { }
    }
    try { if (Test-Path -LiteralPath $wpConf) { Remove-Item -LiteralPath $wpConf -Force } } catch { }
    Write-Results
}
