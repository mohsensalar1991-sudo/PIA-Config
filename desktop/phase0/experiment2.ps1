# Phase 0 experiment 2: connect with tunnel.dll (amneziawg-windows) and verify
# handshake/traffic + route/DNS restoration. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [Parameter(Mandatory = $true)][string]$ResultsPath
)

$ErrorActionPreference = 'Continue'
$svcName = 'PIAConfigTunnelTest'
$dummyName = 'PIAConfigWatchdogDummy'
$taskName = 'PIAConfigWatchdogTask'
$watchdog = Join-Path $PSScriptRoot 'watchdog.ps1'
$binDir = Join-Path $WorkDir 'bin'
$stub = Join-Path $binDir 'PIAConfigTunnelStub.exe'
$conf = Join-Path $WorkDir 'PIAConfigTest.conf'
$watchLog = Join-Path $WorkDir 'watchdog.log'
$res = [ordered]@{
    experiment2 = [ordered]@{
        status = 'skipped'
        ran = $false
        service_name = $svcName
        watchdog_self_test = [ordered]@{ ran = $false; removed_dummy = $false; other_service_untouched = $false }
        watchdog_task_scheduled = $false
        service_started = $false
        tunnel_adapter_seen = $false
        tunnel_routes_seen = $false
        tunnel_dns_seen = $false
        traffic_ok = $false
        ip_before = $null
        ip_after = $null
        http_ok = $false
        dns_resolution_ok = $false
        service_removed = $false
        adapter_removed = $false
        routes_restored = $false
        dns_restored = $false
        ip_restored = $false
        service_statuses_seen = @()
        adapters_seen = @()
        stub_process_seen = $false
        tunnel_log_found = $false
        tunnel_log_tail = ''
        errors = @()
    }
}

function Write-Results {
    $json = $res | ConvertTo-Json -Depth 8
    $dir = Split-Path -Parent $ResultsPath
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($ResultsPath, $json, (New-Object System.Text.UTF8Encoding($false)))
}

function Get-PublicIp {
    try {
        $out = & curl.exe -sS --max-time 6 https://api.ipify.org 2>$null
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

function Remove-TestService([string]$name) {
    $svc = Get-Service -Name $name -ErrorAction SilentlyContinue
    if ($svc) {
        if ($svc.Status -ne 'Stopped') {
            & sc.exe stop $name | Out-Null
            Start-Sleep -Seconds 2
        }
        & sc.exe delete $name | Out-Null
        Start-Sleep -Seconds 1
    }
}

$exp = $res.experiment2

try {
    if (-not (Test-Path -LiteralPath $conf)) {
        $exp.status = 'skipped'
        $exp.errors += 'no config from experiment 1'
        Write-Results
        Write-Host 'exp2: skipped (no config)'
        return
    }
    if (-not (Test-Path -LiteralPath $stub) -or -not (Test-Path -LiteralPath (Join-Path $binDir 'tunnel.dll'))) {
        $exp.status = 'skipped'
        $exp.errors += 'tunnel.dll / stub not available'
        Write-Results
        Write-Host 'exp2: skipped (binaries missing)'
        return
    }
    $exp.ran = $true

    $running = [Security.Principal.WindowsIdentity]::GetCurrent()
    $pr = New-Object Security.Principal.WindowsPrincipal($running)
    if (-not $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        $exp.errors += 'runner is not Administrator'
    }

    # ---- watchdog self-test (no real tunnel)
    try {
        & sc.exe delete $dummyName 2>$null | Out-Null
        New-Service -Name $dummyName -BinaryPathName 'cmd.exe /c ping -n 120 127.0.0.1' -StartupType Manual | Out-Null
        $dummyBefore = [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue)
        $dnsBefore = [bool](Get-Service -Name 'Dnscache' -ErrorAction SilentlyContinue)
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $watchdog -DelaySec 3 -Pattern $dummyName -LogPath $watchLog
        Start-Sleep -Seconds 2
        $dummyAfter = [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue)
        $dnsAfter = [bool](Get-Service -Name 'Dnscache' -ErrorAction SilentlyContinue)
        $exp.watchdog_self_test.ran = $true
        $exp.watchdog_self_test.removed_dummy = ($dummyBefore -and -not $dummyAfter)
        $exp.watchdog_self_test.other_service_untouched = ($dnsBefore -and $dnsAfter)
        if (-not $exp.watchdog_self_test.removed_dummy) { $exp.errors += 'watchdog did not remove dummy service' }
        Write-Host ('exp2: watchdog self-test removed_dummy=' + $exp.watchdog_self_test.removed_dummy)
    } catch {
        $exp.errors += ('watchdog self-test error: ' + $_.Exception.Message)
        Write-Host 'exp2: watchdog self-test error'
    } finally {
        Remove-TestService $dummyName
    }

    $ipBefore = Get-PublicIp
    $exp.ip_before = $ipBefore
    $routesBefore = (Get-RouteSnapshot) -join "`n"
    $dnsBeforeSnap = (Get-DnsSnapshot) -join "`n"
    $exp.routes_before_count = @(Get-RouteSnapshot).Count

    if (-not $exp.watchdog_self_test.removed_dummy) {
        $exp.status = 'failed'
        $exp.errors += 'watchdog self-test failed; tunnel test not started'
        Write-Results
        return
    }

    # ---- schedule real watchdog as SYSTEM (starts now, fires after 60s)
    $action = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $watchdog + '" -DelaySec 60 -Pattern "PIAConfig*" -LogPath "' + $watchLog + '"'
    & schtasks.exe /create /tn $taskName /tr $action /sc ONCE /st 00:00 /sd 12/31/2099 /ru SYSTEM /rl HIGHEST /f | Out-Null
    $taskCreated = ($LASTEXITCODE -eq 0)
    if ($taskCreated) { & schtasks.exe /run /tn $taskName | Out-Null }
    $exp.watchdog_task_scheduled = [bool]$taskCreated
    if (-not $taskCreated) {
        $exp.errors += 'watchdog scheduled task not created; tunnel test not started'
        $exp.status = 'failed'
        Write-Results
        return
    }
    Write-Host 'exp2: watchdog task started as SYSTEM'

    try {
        # ---- install and start tunnel service
        & sc.exe delete $svcName 2>$null | Out-Null
        $binPath = '"' + $stub + '" /service "' + $conf + '" ' + $svcName
        New-Service -Name $svcName -BinaryPathName $binPath -DisplayName 'PIAConfig Phase0 Test Tunnel' -StartupType Manual | Out-Null
        & sc.exe sidtype $svcName unrestricted | Out-Null
        & sc.exe config $svcName depend= Nsi/TcpIp | Out-Null
        Start-Process -FilePath 'sc.exe' -ArgumentList @('start', $svcName) -WindowStyle Hidden | Out-Null

        $dnsWanted = @()
        $confText = [IO.File]::ReadAllText($conf)
        $m = [regex]::Match($confText, '(?m)^\s*DNS\s*=\s*(.+?)\s*$')
        if ($m.Success) {
            $dnsWanted = @($m.Groups[1].Value.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        }
        $confText = $null

        $started = $false
        $seenIp = $null
        $adapter = $null
        $adapterSeen = $false
        $seenStatuses = @()
        $seenAdapters = @()
        $stubProcSeen = $false
        $deadline = (Get-Date).AddSeconds(25)
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 800
            $svc = Get-Service -Name $svcName -ErrorAction SilentlyContinue
            if ($svc) {
                $st = [string]$svc.Status
                if ($seenStatuses -notcontains $st) { $seenStatuses += $st }
                if ($st -eq 'Running') { $started = $true }
            }
            $allAdapters = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue)
            foreach ($a in $allAdapters) {
                $label = ('{0}|{1}' -f $a.Name, $a.InterfaceDescription)
                if ($label.Length -gt 80) { $label = $label.Substring(0, 80) }
                if ($seenAdapters.Count -lt 30 -and $seenAdapters -notcontains $label) { $seenAdapters += $label }
            }
            $match = $allAdapters | Where-Object { $_.Name -eq $svcName -or $_.Name -like 'PIAConfig*' -or $_.InterfaceDescription -match 'Wintun|Amnezia|WireGuard' } | Select-Object -First 1
            if ($match) {
                $adapter = $match
                $adapterSeen = $true
                if (-not $stubProcSeen) { $stubProcSeen = [bool](Get-Process -Name 'PIAConfigTunnelStub' -ErrorAction SilentlyContinue) }
            }
            if ($started -and $adapterSeen) {
                $seenIp = Get-PublicIp
                if ($seenIp -and $seenIp -ne $ipBefore) { break }
            }
        }
        $exp.service_statuses_seen = @($seenStatuses)
        $exp.adapters_seen = @($seenAdapters)
        $exp.stub_process_seen = $stubProcSeen
        $exp.service_started = $started
        $exp.tunnel_adapter_seen = $adapterSeen
        $exp.ip_after = $seenIp
        $exp.traffic_ok = [bool]($seenIp -and $ipBefore -and ($seenIp -ne $ipBefore))
        if (-not $exp.traffic_ok) { $exp.errors += 'tunnel traffic check did not show a changed public IP' }

        if ($adapter) {
            $tunRoutes = @(Get-NetRoute -AddressFamily IPv4 -InterfaceIndex $adapter.ifIndex -ErrorAction SilentlyContinue |
                Where-Object { $_.DestinationPrefix -eq '0.0.0.0/1' -or $_.DestinationPrefix -eq '128.0.0.0/1' })
            $exp.tunnel_routes_seen = ($tunRoutes.Count -ge 2)
            $tunDns = @()
            $dnsAddrs = Get-DnsClientServerAddress -InterfaceIndex $adapter.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue
            foreach ($d in $dnsAddrs) { $tunDns += @($d.ServerAddresses) }
            $dnsMatch = $true
            foreach ($w in $dnsWanted) { if ($tunDns -notcontains $w) { $dnsMatch = $false } }
            $exp.tunnel_dns_seen = ($dnsWanted.Count -gt 0 -and $dnsMatch)
        }

        if ($adapter -or $exp.traffic_ok) {
            $httpCode = (& curl.exe -sS --max-time 8 -o NUL -w '%{http_code}' http://example.com 2>$null | Out-String).Trim()
            $exp.http_ok = ($httpCode -match '^[23][0-9][0-9]$')
            $exp.http_code = $httpCode

            & ipconfig.exe /flushdns | Out-Null
            try {
                $dnr = Resolve-DnsName -Name 'example.com' -Type A -QuickTimeout -ErrorAction Stop
                $exp.dns_resolution_ok = (@($dnr).Count -gt 0)
            } catch {
                $exp.dns_resolution_ok = $false
            }
        } else {
            $exp.errors += 'http/dns checks skipped: tunnel interface not detected'
        }
        Write-Host ('exp2: started=' + $started + ' adapter=' + [bool]$adapter + ' traffic=' + $exp.traffic_ok)

        # ---- stop and delete the tunnel
        & sc.exe stop $svcName | Out-Null
        for ($i = 0; $i -lt 12; $i++) {
            Start-Sleep -Milliseconds 500
            $s = Get-Service -Name $svcName -ErrorAction SilentlyContinue
            if (-not $s -or $s.Status -eq 'Stopped') { break }
        }
        & sc.exe delete $svcName | Out-Null

        $gone = $false
        for ($i = 0; $i -lt 15; $i++) {
            Start-Sleep -Seconds 1
            $still = Get-Service -Name $svcName -ErrorAction SilentlyContinue
            $ad = Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $svcName -or $_.Name -like 'PIAConfig*' -or $_.InterfaceDescription -match 'Wintun|Amnezia|WireGuard' } | Select-Object -First 1
            if (-not $still -and -not $ad) { $gone = $true; break }
        }
        $exp.service_removed = -not [bool](Get-Service -Name $svcName -ErrorAction SilentlyContinue)
        $exp.adapter_removed = $gone

        $restored = $false
        for ($i = 0; $i -lt 15; $i++) {
            $routesNow = (Get-RouteSnapshot) -join "`n"
            $dnsNow = (Get-DnsSnapshot) -join "`n"
            if ($routesNow -eq $routesBefore -and $dnsNow -eq $dnsBeforeSnap) { $restored = $true; break }
            Start-Sleep -Seconds 1
        }
        $exp.routes_restored = [bool]($restored -or (((Get-RouteSnapshot) -join "`n") -eq $routesBefore))
        $exp.dns_restored = [bool]($restored -or (((Get-DnsSnapshot) -join "`n") -eq $dnsBeforeSnap))
        $ipAfterCleanup = Get-PublicIp
        $exp.ip_restored = [bool]($ipAfterCleanup -and $ipBefore -and ($ipAfterCleanup -eq $ipBefore))
        $exp.ip_after_cleanup = $ipAfterCleanup

        $passed = ($exp.service_started -and $exp.tunnel_adapter_seen -and $exp.traffic_ok -and
                   $exp.routes_restored -and $exp.dns_restored -and $exp.ip_restored -and
                   $exp.service_removed -and $exp.adapter_removed)
        if ($passed) { $exp.status = 'passed' } else { $exp.status = 'failed' }
    } catch {
        $exp.errors += ('tunnel test error: ' + $_.Exception.Message)
        $exp.status = 'failed'
    } finally {
        Remove-TestService $svcName
        & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null
    }
    if (Test-Path -LiteralPath $watchLog) {
        $exp.watchdog_log_tail = ((Get-Content -LiteralPath $watchLog -ErrorAction SilentlyContinue | Select-Object -Last 6) -join ' | ')
    }
    try {
        $ringLog = Join-Path (Join-Path $env:ProgramFiles 'AmneziaWG') 'Data\log.bin'
        $exp.tunnel_log_found = [bool](Test-Path -LiteralPath $ringLog)
        if ($exp.tunnel_log_found) {
            $logOut = Join-Path $WorkDir 'tunnel-log.txt'
            & python (Join-Path $PSScriptRoot 'read_tunnel_log.py') --path $ringLog --out $logOut --max-lines 60 | Out-Null
            if (Test-Path -LiteralPath $logOut) {
                $exp.tunnel_log_tail = ((Get-Content -LiteralPath $logOut -ErrorAction SilentlyContinue | Select-Object -Last 30) -join ' | ')
            }
        }
    } catch { }
    Write-Host ('exp2: status=' + $exp.status)
} catch {
    $exp.errors += ('fatal: ' + $_.Exception.Message)
    $exp.status = 'failed'
} finally {
    Remove-TestService $svcName
    Remove-TestService $dummyName
    & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null
    Write-Results
}
