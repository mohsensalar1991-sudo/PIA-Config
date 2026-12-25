# Phase 0 verification on the current desktop app build without PIA credentials.
# Verifies the SYSTEM scheduled-task watchdog self-test and no-tunnel recovery paths:
# missing, corrupted and stale state.json (corrupted state is quarantined, never deleted
# solely because it is invalid), CLI disconnect, tray startup recovery, conservative
# resource-only cleanup when a PIAConfigTunnel service exists, and preservation of routes,
# DNS and unrelated services. Requires Administrator and a clean environment (no
# PIAConfigTunnel service/adapter and no existing state.json). ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [Parameter(Mandatory = $true)][string]$ResultsPath,
    [string]$RepoRoot = ''
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $AppDir 'PiaConfig.exe'
$watchdog = Join-Path $PSScriptRoot 'watchdog.ps1'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$dataDir = Join-Path $env:ProgramData 'PiaConfig'
$statePath = Join-Path $dataDir 'state.json'
$logFile = Join-Path $dataDir 'logs\pia-config.log'
$markerPath = Join-Path $dataDir 'phase0-marker.txt'
$watchLog = Join-Path $dataDir 'phase0-watchdog.log'
$taskName = 'PIAConfigPhase0WatchdogTask'
$dummyName = 'PIAConfigPhase0Dummy'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$snapshotsTaken = $false
$routesInitial = @()
$dnsInitial = @()
$servicesInitial = @()
$physIf = 0
$physGw = '0.0.0.0'
$preExistingQuarantine = @()
$createdDummyTunnel = $false

function Get-QuarantineFiles {
    if (-not (Test-Path -LiteralPath $dataDir)) { return @() }
    return @(Get-ChildItem -LiteralPath $dataDir -Filter 'state.corrupt-*.json' -File -ErrorAction SilentlyContinue | Sort-Object Name)
}

function Get-NewQuarantineFiles {
    $all = @(Get-QuarantineFiles)
    return @($all | Where-Object { $preExistingQuarantine -notcontains $_.Name })
}

function Get-NewQuarantineNames {
    return @(Get-NewQuarantineFiles | ForEach-Object { $_.Name })
}

function Test-NewQuarantineFile([string[]]$beforeNames) {
    if ($null -eq $beforeNames) { $beforeNames = @() }
    foreach ($name in @(Get-NewQuarantineNames)) {
        if ($beforeNames -notcontains $name) { return $true }
    }
    return $false
}

$res = [ordered]@{
    phase0_verification = [ordered]@{
        status = 'failed'
        started_at = (Get-Date).ToUniversalTime().ToString('o')
        commit = [string]$env:GITHUB_SHA
        app_version = ''
        environment = [ordered]@{
            os = ''
            powershell = [string]$PSVersionTable.PSVersion
            admin = $false
        }
        tests = [ordered]@{
            watchdog_code_exists = $false
            watchdog_installed_by_app_source = $false
            watchdog_app_source_hits = 0
            watchdog_self_test = [ordered]@{
                ran = $false
                task_created = $false
                task_run_as_user = ''
                task_run_as_system = $false
                removed_dummy = $false
                other_service_untouched = $false
                watchdog_log_written = $false
                task_cleaned = $false
            }
            missing_state_disconnect = [ordered]@{
                ran = $false
                exit_code = -1
                already_disconnected = $false
                state_absent_after = $false
                marker_kept = $false
                no_tunnel = $false
            }
            corrupt_state_disconnect = [ordered]@{
                ran = $false
                exit_code = -1
                disconnected_message = $false
                quarantine_reported = $false
                state_absent_after = $false
                quarantine_file_created = $false
                quarantine_content_preserved = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            corrupt_state_dummy_service = [ordered]@{
                ran = $false
                exit_code = -1
                disconnected_message = $false
                conservative_note_reported = $false
                service_removed = $false
                state_absent_after = $false
                quarantine_file_created = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            stale_state_no_tunnel_disconnect = [ordered]@{
                ran = $false
                exit_code = -1
                disconnected_message = $false
                ip_mismatch_reported = $false
                state_deleted = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
                stale_ifindex_positive = $false
            }
            tray_startup_stale_state = [ordered]@{
                ran = $false
                state_deleted = $false
                startup_recovery_logged = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            tray_startup_corrupt_state = [ordered]@{
                ran = $false
                state_absent_after = $false
                quarantine_file_created = $false
                quarantine_logged = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            invalid_state_disconnect = [ordered]@{
                ran = $false
                exit_code = -1
                disconnected_message = $false
                invalid_quarantine_reported = $false
                reason_reported = $false
                state_absent_after = $false
                quarantine_file_created = $false
                quarantine_content_preserved = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            invalid_state_dummy_service = [ordered]@{
                ran = $false
                exit_code = -1
                disconnected_message = $false
                invalid_quarantine_reported = $false
                conservative_note_reported = $false
                service_removed = $false
                state_absent_after = $false
                quarantine_file_created = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
                stale_ifindex_positive = $false
            }
            tray_startup_invalid_state = [ordered]@{
                ran = $false
                state_absent_after = $false
                quarantine_file_created = $false
                quarantine_logged = $false
                marker_kept = $false
                no_tunnel = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            quarantine_failure_retry = [ordered]@{
                ran = $false
                failure_exit_code = -1
                failure_reported = $false
                log_error_reported = $false
                file_intact_after_failure = $false
                no_quarantine_created_on_failure = $false
                routes_unchanged_after_failure = $false
                dns_unchanged_after_failure = $false
                retry_exit_code = -1
                retry_quarantined = $false
                retry_content_preserved = $false
                retry_message = $false
                routes_unchanged_after_retry = $false
                dns_unchanged_after_retry = $false
                marker_kept = $false
                no_tunnel = $false
            }
        }
        snapshots = [ordered]@{
            global_routes_unchanged = $false
            global_dns_unchanged = $false
            key_services_unchanged = $false
            no_pia_tunnel_resources = $false
            no_stray_test_files = $false
        }
        findings = @()
        errors = @()
    }
}

function Write-Results {
    $json = $res | ConvertTo-Json -Depth 10
    $dir = Split-Path -Parent $ResultsPath
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($ResultsPath, $json, $utf8)
}

function Invoke-App([string[]]$AppArgs, [int]$TimeoutSec = 120) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $psi.CreateNoWindow = $true
    foreach ($a in $AppArgs) { $psi.ArgumentList.Add($a) }
    $p = [System.Diagnostics.Process]::Start($psi)
    $p.StandardInput.Close()
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutSec * 1000)) {
        try { $p.Kill($true) } catch { }
    }
    $p.WaitForExit()
    return [pscustomobject]@{ exit = $p.ExitCode; out = [string]$outTask.Result; err = [string]$errTask.Result }
}

function Get-RouteSnapshot {
    $items = @()
    foreach ($r in @(Get-NetRoute -AddressFamily IPv4 -ErrorAction SilentlyContinue)) {
        if ($r.DestinationPrefix -like '224.*' -or $r.DestinationPrefix -like '255.*') { continue }
        $items += ('v4|{0}|{1}|{2}|{3}' -f $r.DestinationPrefix, $r.NextHop, $r.InterfaceIndex, $r.RouteMetric)
    }
    foreach ($r in @(Get-NetRoute -AddressFamily IPv6 -ErrorAction SilentlyContinue)) {
        if ($r.DestinationPrefix -like 'ff00::*') { continue }
        $items += ('v6|{0}|{1}|{2}|{3}' -f $r.DestinationPrefix, $r.NextHop, $r.InterfaceIndex, $r.RouteMetric)
    }
    return @($items | Sort-Object)
}

function Get-DnsSnapshot {
    $items = @()
    foreach ($d in @(Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue)) {
        $items += ('{0}|{1}|{2}' -f $d.InterfaceIndex, $d.AddressFamily, (($d.ServerAddresses) -join ','))
    }
    foreach ($d in @(Get-DnsClientServerAddress -AddressFamily IPv6 -ErrorAction SilentlyContinue)) {
        $items += ('{0}|{1}|{2}' -f $d.InterfaceIndex, $d.AddressFamily, (($d.ServerAddresses) -join ','))
    }
    return @($items | Sort-Object)
}

function Get-KeyServiceState {
    $names = @('Dnscache', 'Dhcp', 'EventLog', 'LanmanWorkstation', 'NlaSvc', 'RpcSs')
    $items = @()
    foreach ($n in $names) {
        $s = Get-Service -Name $n -ErrorAction SilentlyContinue
        if ($s) { $items += ($n + '=' + $s.Status) } else { $items += ($n + '=MISSING') }
    }
    return @($items)
}

function Test-ListEqual([object]$a, [object]$b) {
    $left = @($a)
    $right = @($b)
    if ($left.Count -ne $right.Count) { return $false }
    for ($i = 0; $i -lt $left.Count; $i++) {
        if ([string]$left[$i] -ne [string]$right[$i]) { return $false }
    }
    return $true
}

function Test-NoTunnel {
    $svc = Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue
    if ($svc) { return $false }
    $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1
    if ($ad) { return $false }
    return $true
}

function Write-FakeState([int]$ifIndex, [string]$gateway) {
    $now = (Get-Date).ToUniversalTime()
    $state = [ordered]@{
        status = 'connected'
        region = 'us_california'
        serverIp = '192.0.2.20'
        serverCn = 'Server-Phase0'
        serverPort = 1338
        peerIp = '10.107.4.142'
        dnsServers = @('10.0.0.243', '10.0.0.242')
        tunnelIfIndex = $ifIndex
        endpointIp = '192.0.2.10'
        endpointIfIndex = $ifIndex
        endpointNextHop = $gateway
        exitPublicIp = '203.0.113.10'
        baselinePublicIp = '203.0.113.1'
        baselineRoutes = @('0.0.0.0/0|0.0.0.0|1|0')
        baselineDns = @('1|1.1.1.1')
        startedAtUtc = $now.AddMinutes(-5).ToString('o')
        updatedAtUtc = $now.ToString('o')
    }
    [IO.File]::WriteAllText($statePath, ($state | ConvertTo-Json -Depth 5), $utf8)
}

function Wait-Until([scriptblock]$condition, [int]$timeoutSec) {
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return [bool](& $condition)
}

$exp = $res.phase0_verification
try {
    if (-not (Test-Path -LiteralPath $exe)) { throw ('missing executable: ' + $exe) }
    if (-not (Test-Path -LiteralPath $watchdog)) { throw ('missing watchdog: ' + $watchdog) }

    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    $isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $exp.environment.admin = $isAdmin
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
    if ($os) { $exp.environment.os = ([string]$os.Caption + ' ' + [string]$os.Version) }
    if (-not $isAdmin) { throw 'phase0 verification must run as Administrator' }

    $csproj = Join-Path $RepoRoot 'desktop\src\PiaConfig\PiaConfig.csproj'
    if (Test-Path -LiteralPath $csproj) {
        [xml]$proj = Get-Content -LiteralPath $csproj -Raw
        $vg = @($proj.Project.PropertyGroup | Where-Object { $_.Version })
        if ($vg.Count -gt 0) { $exp.app_version = ([string]$vg[0].Version).Trim() }
    }

    $exp.tests.watchdog_code_exists = Test-Path -LiteralPath $watchdog
    $srcDir = Join-Path $RepoRoot 'desktop\src\PiaConfig'
    $hits = @()
    if (Test-Path -LiteralPath $srcDir) {
        $hits = @(Select-String -Path (Join-Path $srcDir '*.cs') -Pattern 'schtasks|ScheduledTask|Register-ScheduledTask|watchdog' -ErrorAction SilentlyContinue)
    }
    $exp.tests.watchdog_app_source_hits = $hits.Count
    $exp.tests.watchdog_installed_by_app_source = ($hits.Count -eq 0)

    if (-not (Test-NoTunnel)) { throw 'precondition failed: PIAConfigTunnel service or adapter already exists' }
    if (Test-Path -LiteralPath $statePath) { throw 'precondition failed: state.json already exists' }
    if (Test-Path -LiteralPath $markerPath) { throw 'precondition failed: phase0 marker already exists' }
    $preExistingQuarantine = @(Get-QuarantineFiles | ForEach-Object { $_.Name })

    $routesInitial = @(Get-RouteSnapshot)
    $dnsInitial = @(Get-DnsSnapshot)
    $servicesInitial = @(Get-KeyServiceState)
    $snapshotsTaken = $true

    if (-not (Test-Path -LiteralPath $dataDir)) { New-Item -ItemType Directory -Path $dataDir -Force | Out-Null }
    [IO.File]::WriteAllText($markerPath, 'phase0 marker', $utf8)
    if (Test-Path -LiteralPath $watchLog) { Remove-Item -LiteralPath $watchLog -Force -ErrorAction SilentlyContinue }

    # ---- 1. watchdog self-test via a SYSTEM scheduled task
    $wd = $exp.tests.watchdog_self_test
    try {
        & sc.exe delete $dummyName 2>$null | Out-Null
        & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null
        New-Service -Name $dummyName -BinaryPathName 'cmd.exe /c ping -n 120 127.0.0.1' -StartupType Manual | Out-Null
        $dummyBefore = [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue)
        $dnsBefore = [bool](Get-Service -Name 'Dnscache' -ErrorAction SilentlyContinue)
        $action = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $watchdog + '" -DelaySec 3 -Pattern "' + $dummyName + '" -LogPath "' + $watchLog + '"'
        & schtasks.exe /create /tn $taskName /tr $action /sc ONCE /st 00:00 /sd 12/31/2099 /ru SYSTEM /rl HIGHEST /f | Out-Null
        $created = ($LASTEXITCODE -eq 0)
        $wd.task_created = $created
        $wd.ran = $true
        if (-not $created) { throw 'could not create the SYSTEM watchdog scheduled task' }
        $q = & schtasks.exe /query /tn $taskName /fo list /v 2>$null | Out-String
        foreach ($line in ($q -split "`r?`n")) {
            if ($line -match 'Run As User:\s*(.+)$') { $wd.task_run_as_user = $Matches[1].Trim() }
        }
        $wd.task_run_as_system = ($wd.task_run_as_user -match 'SYSTEM')
        & schtasks.exe /run /tn $taskName | Out-Null
        Wait-Until { -not [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue) } 30 | Out-Null
        Start-Sleep -Seconds 1
        $dummyAfter = [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue)
        $dnsAfter = [bool](Get-Service -Name 'Dnscache' -ErrorAction SilentlyContinue)
        $wd.removed_dummy = ($dummyBefore -and -not $dummyAfter)
        $wd.other_service_untouched = ($dnsBefore -and $dnsAfter)
        if (Test-Path -LiteralPath $watchLog) {
            $txt = [IO.File]::ReadAllText($watchLog)
            $wd.watchdog_log_written = ($txt.Contains('stop ' + $dummyName) -and $txt.Contains('delete ' + $dummyName))
        }
    } finally {
        & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null
        & schtasks.exe /query /tn $taskName 2>$null | Out-Null
        $wd.task_cleaned = ($LASTEXITCODE -ne 0)
        & sc.exe delete $dummyName 2>$null | Out-Null
    }
    if (-not ($wd.ran -and $wd.task_run_as_system -and $wd.removed_dummy -and $wd.other_service_untouched)) {
        $exp.findings += 'watchdog SYSTEM self-test did not fully pass; see tests.watchdog_self_test'
    }

    # ---- 2. missing state.json + no tunnel
    $t = $exp.tests.missing_state_disconnect
    try {
        if (Test-Path -LiteralPath $statePath) { Remove-Item -LiteralPath $statePath -Force }
        $r = Invoke-App @('disconnect')
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.already_disconnected = (($r.out + "`n" + $r.err) -match 'Already disconnected\.')
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
    } catch {
        $exp.errors += ('missing_state_disconnect: ' + $_.Exception.Message)
    }

    # ---- 3. corrupted state.json + no tunnel: quarantine only, no network cleanup
    $t = $exp.tests.corrupt_state_disconnect
    try {
        $corruptText = '{ this is not valid json'
        [IO.File]::WriteAllText($statePath, $corruptText, $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $r = Invoke-App @('disconnect')
        $t.ran = $true
        $t.exit_code = $r.exit
        $text = ($r.out + "`n" + $r.err)
        $t.disconnected_message = ($text -match 'Disconnected\.')
        $t.quarantine_reported = ($text -match 'Corrupted state file was quarantined as state\.corrupt-')
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $newQ = @(Get-NewQuarantineFiles)
        $t.quarantine_file_created = ($newQ.Count -eq 1)
        $t.quarantine_content_preserved = ($newQ.Count -ge 1 -and ([IO.File]::ReadAllText($newQ[0].FullName) -eq $corruptText))
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('corrupt_state_disconnect: ' + $_.Exception.Message)
    }

    # ---- 4. stale state.json from a previous connection, no service/adapter, changed public IP,
    #         and a stale ifIndex that points at the current physical adapter
    $t = $exp.tests.stale_state_no_tunnel_disconnect
    try {
        $def = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric, InterfaceMetric | Select-Object -First 1
        if ($def) {
            $physIf = [int]$def.InterfaceIndex
            if ($def.NextHop) { $physGw = [string]$def.NextHop }
        }
        $t.stale_ifindex_positive = ($physIf -gt 0)
        Write-FakeState $physIf $physGw
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $r = Invoke-App @('disconnect')
        $t.ran = $true
        $t.exit_code = $r.exit
        $text = ($r.out + "`n" + $r.err)
        $t.disconnected_message = ($text -match 'Disconnected\.')
        $t.ip_mismatch_reported = ($text -match 'public IP matches session baseline: (false|unknown)')
        $t.state_deleted = -not (Test-Path -LiteralPath $statePath)
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('stale_state_no_tunnel_disconnect: ' + $_.Exception.Message)
    }

    # ---- 5. tray app startup recovery for a stale state.json (no active tunnel)
    $t = $exp.tests.tray_startup_stale_state
    try {
        Write-FakeState $physIf $physGw
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $p = Start-Process -FilePath $exe -PassThru
        Wait-Until { (-not (Test-Path -LiteralPath $statePath)) -or $p.HasExited } 45 | Out-Null
        $t.ran = $true
        $t.state_deleted = -not (Test-Path -LiteralPath $statePath)
        Start-Sleep -Milliseconds 500
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
        Start-Sleep -Milliseconds 500
        if (Test-Path -LiteralPath $logFile) {
            try {
                $logText = [IO.File]::ReadAllText($logFile)
                $t.startup_recovery_logged = ($logText.Contains('PC-8140') -and $logText.Contains('PC-8141'))
            } catch { }
        }
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('tray_startup_stale_state: ' + $_.Exception.Message)
    }

    # ---- 6. tray startup recovery with a corrupted state.json: quarantine only, no network cleanup
    $t = $exp.tests.tray_startup_corrupt_state
    try {
        [IO.File]::WriteAllText($statePath, '{ this is not valid json', $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $qBefore = @(Get-NewQuarantineNames)
        $logBefore = ''
        if (Test-Path -LiteralPath $logFile) {
            try { $logBefore = [IO.File]::ReadAllText($logFile) } catch { }
        }
        $p = Start-Process -FilePath $exe -PassThru
        Wait-Until { (-not (Test-Path -LiteralPath $statePath)) -or $p.HasExited } 30 | Out-Null
        $t.ran = $true
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
        Start-Sleep -Milliseconds 500
        if (Test-Path -LiteralPath $logFile) {
            try {
                $logText = [IO.File]::ReadAllText($logFile)
                if ($logText.Length -gt $logBefore.Length) {
                    $t.quarantine_logged = ($logText.Substring($logBefore.Length).Contains('PC-8144'))
                }
            } catch { }
        }
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('tray_startup_corrupt_state: ' + $_.Exception.Message)
    }

    # ---- 7. corrupted state.json + actual PIAConfigTunnel service (dummy): resource-only cleanup
    $t = $exp.tests.corrupt_state_dummy_service
    try {
        & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null
        New-Service -Name 'PIAConfigTunnel' -BinaryPathName 'cmd.exe /c ping -n 120 127.0.0.1' -StartupType Manual | Out-Null
        $createdDummyTunnel = $true
        [IO.File]::WriteAllText($statePath, '{ broken state with service', $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $qBefore = @(Get-NewQuarantineNames)
        $r = Invoke-App @('disconnect')
        $t.ran = $true
        $t.exit_code = $r.exit
        $text = ($r.out + "`n" + $r.err)
        $t.disconnected_message = ($text -match 'Disconnected\.')
        $t.conservative_note_reported = ($text -match 'PC-4021')
        $t.service_removed = -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('corrupt_state_dummy_service: ' + $_.Exception.Message)
    } finally {
        if ($createdDummyTunnel) { & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null }
    }

    # ---- 8. structurally invalid state.json + no tunnel resources: quarantine with explicit reason
    $t = $exp.tests.invalid_state_disconnect
    try {
        $invalidText = '{}'
        [IO.File]::WriteAllText($statePath, $invalidText, $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $qBefore = @(Get-NewQuarantineNames)
        $r = Invoke-App @('disconnect')
        $t.ran = $true
        $t.exit_code = $r.exit
        $text = ($r.out + "`n" + $r.err)
        $t.disconnected_message = ($text -match 'Disconnected\.')
        $t.invalid_quarantine_reported = ($text -match 'Invalid state file was quarantined as state\.corrupt-')
        $t.reason_reported = ($text -match '\(reason: .*status')
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $newQ = @(Get-NewQuarantineFiles)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        $t.quarantine_content_preserved = (@($newQ | Where-Object { [IO.File]::ReadAllText($_.FullName) -eq $invalidText }).Count -ge 1)
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('invalid_state_disconnect: ' + $_.Exception.Message)
    }

    # ---- 9. structurally invalid state + dummy PIAConfigTunnel service + stale ifIndex matching the
    #         physical adapter: conservative resource-only cleanup, no speculative route/DNS cleanup
    $t = $exp.tests.invalid_state_dummy_service
    try {
        & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null
        Wait-Until { -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue) } 15 | Out-Null
        $def = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric, InterfaceMetric | Select-Object -First 1
        $pif = 0
        $pgw = '0.0.0.0'
        if ($def) {
            $pif = [int]$def.InterfaceIndex
            if ($def.NextHop) { $pgw = [string]$def.NextHop }
        }
        $t.stale_ifindex_positive = ($pif -gt 0)
        New-Service -Name 'PIAConfigTunnel' -BinaryPathName 'cmd.exe /c ping -n 120 127.0.0.1' -StartupType Manual | Out-Null
        $createdDummyTunnel = $true
        $invalidText = '{"status":"connected","region":"us_california","tunnelIfIndex":' + $pif + ',"endpointIfIndex":' + $pif + ',"endpointNextHop":"' + $pgw + '","baselineRoutes":[],"baselineDns":[]}'
        [IO.File]::WriteAllText($statePath, $invalidText, $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $qBefore = @(Get-NewQuarantineNames)
        $r = Invoke-App @('disconnect')
        $t.ran = $true
        $t.exit_code = $r.exit
        $text = ($r.out + "`n" + $r.err)
        $t.disconnected_message = ($text -match 'Disconnected\.')
        $t.invalid_quarantine_reported = ($text -match 'Invalid state file was quarantined as state\.corrupt-')
        $t.conservative_note_reported = ($text -match 'PC-4021')
        $t.service_removed = -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('invalid_state_dummy_service: ' + $_.Exception.Message)
    } finally {
        if ($createdDummyTunnel) {
            & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null
            Wait-Until { -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue) } 15 | Out-Null
        }
    }

    # ---- 10. tray startup recovery with structurally invalid state.json: quarantine only, no network cleanup
    $t = $exp.tests.tray_startup_invalid_state
    try {
        [IO.File]::WriteAllText($statePath, '{}', $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $qBefore = @(Get-NewQuarantineNames)
        $logBefore = ''
        if (Test-Path -LiteralPath $logFile) {
            try { $logBefore = [IO.File]::ReadAllText($logFile) } catch { }
        }
        $p = Start-Process -FilePath $exe -PassThru
        Wait-Until { (-not (Test-Path -LiteralPath $statePath)) -or $p.HasExited } 30 | Out-Null
        $t.ran = $true
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
        Start-Sleep -Milliseconds 500
        if (Test-Path -LiteralPath $logFile) {
            try {
                $logText = [IO.File]::ReadAllText($logFile)
                if ($logText.Length -gt $logBefore.Length) {
                    $appended = $logText.Substring($logBefore.Length)
                    $t.quarantine_logged = ($appended.Contains('PC-8144') -and $appended.Contains('reason:'))
                }
            } catch { }
        }
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('tray_startup_invalid_state: ' + $_.Exception.Message)
    }

    # ---- 11. quarantine failure under a real Windows file-sharing lock, then safe retry
    $t = $exp.tests.quarantine_failure_retry
    try {
        $lockedContent = '{"status":"connected"}'
        [IO.File]::WriteAllText($statePath, $lockedContent, $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $qBefore = @(Get-NewQuarantineNames)
        $logBefore = ''
        if (Test-Path -LiteralPath $logFile) {
            try { $logBefore = [IO.File]::ReadAllText($logFile) } catch { }
        }
        $lock = [System.IO.File]::Open($statePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $r = Invoke-App @('disconnect')
            $t.ran = $true
            $t.failure_exit_code = $r.exit
            $text = ($r.out + "`n" + $r.err)
            $t.failure_reported = (($text -match 'PC-4021') -and ($text -match 'could not be quarantined'))
            $t.file_intact_after_failure = ((Test-Path -LiteralPath $statePath) -and ([IO.File]::ReadAllText($statePath) -eq $lockedContent))
            $t.no_quarantine_created_on_failure = (-not (Test-NewQuarantineFile $qBefore))
            $routesAfterFail = @(Get-RouteSnapshot)
            $dnsAfterFail = @(Get-DnsSnapshot)
            $t.routes_unchanged_after_failure = Test-ListEqual $routesBefore $routesAfterFail
            $t.dns_unchanged_after_failure = Test-ListEqual $dnsBefore $dnsAfterFail
        } finally {
            $lock.Close()
        }
        if (Test-Path -LiteralPath $logFile) {
            try {
                $logText = [IO.File]::ReadAllText($logFile)
                if ($logText.Length -gt $logBefore.Length) {
                    $appended = $logText.Substring($logBefore.Length)
                    $t.log_error_reported = ($appended.Contains('PC-8144') -and $appended.Contains('could not quarantine'))
                }
            } catch { }
        }
        $r2 = Invoke-App @('disconnect')
        $t.retry_exit_code = $r2.exit
        $text2 = ($r2.out + "`n" + $r2.err)
        $newQ2 = @(Get-NewQuarantineFiles)
        $t.retry_quarantined = ((-not (Test-Path -LiteralPath $statePath)) -and (Test-NewQuarantineFile $qBefore))
        $t.retry_content_preserved = (@($newQ2 | Where-Object { [IO.File]::ReadAllText($_.FullName) -eq $lockedContent }).Count -ge 1)
        $t.retry_message = ($text2 -match 'Invalid state file was quarantined')
        $routesAfterRetry = @(Get-RouteSnapshot)
        $dnsAfterRetry = @(Get-DnsSnapshot)
        $t.routes_unchanged_after_retry = Test-ListEqual $routesBefore $routesAfterRetry
        $t.dns_unchanged_after_retry = Test-ListEqual $dnsBefore $dnsAfterRetry
        $t.marker_kept = Test-Path -LiteralPath $markerPath
        $t.no_tunnel = Test-NoTunnel
    } catch {
        $exp.errors += ('quarantine_failure_retry: ' + $_.Exception.Message)
    }
} catch {
    $exp.errors += $_.Exception.Message
} finally {
    try { & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null } catch { }
    try { & sc.exe delete $dummyName 2>$null | Out-Null } catch { }
    if ($createdDummyTunnel) { try { & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null } catch { } }
    try {
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
    } catch { }
    foreach ($f in @($statePath, $markerPath, $watchLog)) {
        try { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } } catch { }
    }
    try {
        foreach ($qf in @(Get-NewQuarantineFiles)) {
            Remove-Item -LiteralPath $qf.FullName -Force -ErrorAction SilentlyContinue
        }
    } catch { }

    if ($snapshotsTaken) {
        $routesFinal = @(Get-RouteSnapshot)
        $dnsFinal = @(Get-DnsSnapshot)
        $servicesFinal = @(Get-KeyServiceState)
        $exp.snapshots.global_routes_unchanged = Test-ListEqual $routesInitial $routesFinal
        $exp.snapshots.global_dns_unchanged = Test-ListEqual $dnsInitial $dnsFinal
        $exp.snapshots.key_services_unchanged = Test-ListEqual $servicesInitial $servicesFinal
    }
    $strayServices = @(Get-Service -Name 'PIAConfig*' -ErrorAction SilentlyContinue)
    $exp.snapshots.no_pia_tunnel_resources = ((Test-NoTunnel) -and ($strayServices.Count -eq 0))
    $exp.snapshots.no_stray_test_files = ((-not (Test-Path -LiteralPath $statePath)) -and (-not (Test-Path -LiteralPath $markerPath)) -and (-not (Test-Path -LiteralPath $watchLog)) -and (@(Get-NewQuarantineFiles).Count -eq 0))

    $wd = $exp.tests.watchdog_self_test
    $ms = $exp.tests.missing_state_disconnect
    $cs = $exp.tests.corrupt_state_disconnect
    $cds = $exp.tests.corrupt_state_dummy_service
    $iss = $exp.tests.invalid_state_disconnect
    $ids = $exp.tests.invalid_state_dummy_service
    $tis = $exp.tests.tray_startup_invalid_state
    $qfr = $exp.tests.quarantine_failure_retry
    $ss = $exp.tests.stale_state_no_tunnel_disconnect
    $ts = $exp.tests.tray_startup_stale_state
    $tc = $exp.tests.tray_startup_corrupt_state
    $ok = ($exp.errors.Count -eq 0) -and
          $exp.tests.watchdog_code_exists -and $exp.tests.watchdog_installed_by_app_source -and
          $wd.ran -and $wd.task_created -and $wd.task_run_as_system -and $wd.removed_dummy -and $wd.other_service_untouched -and $wd.watchdog_log_written -and $wd.task_cleaned -and
          $ms.ran -and ($ms.exit_code -eq 0) -and $ms.already_disconnected -and $ms.state_absent_after -and $ms.marker_kept -and $ms.no_tunnel -and
          $cs.ran -and ($cs.exit_code -eq 0) -and $cs.disconnected_message -and $cs.quarantine_reported -and $cs.state_absent_after -and $cs.quarantine_file_created -and $cs.quarantine_content_preserved -and $cs.marker_kept -and $cs.no_tunnel -and $cs.routes_unchanged -and $cs.dns_unchanged -and
          $cds.ran -and ($cds.exit_code -eq 0) -and $cds.disconnected_message -and $cds.conservative_note_reported -and $cds.service_removed -and $cds.state_absent_after -and $cds.quarantine_file_created -and $cds.marker_kept -and $cds.no_tunnel -and $cds.routes_unchanged -and $cds.dns_unchanged -and
          $iss.ran -and ($iss.exit_code -eq 0) -and $iss.disconnected_message -and $iss.invalid_quarantine_reported -and $iss.reason_reported -and $iss.state_absent_after -and $iss.quarantine_file_created -and $iss.quarantine_content_preserved -and $iss.marker_kept -and $iss.no_tunnel -and $iss.routes_unchanged -and $iss.dns_unchanged -and
          $ids.ran -and ($ids.exit_code -eq 0) -and $ids.disconnected_message -and $ids.invalid_quarantine_reported -and $ids.conservative_note_reported -and $ids.service_removed -and $ids.state_absent_after -and $ids.quarantine_file_created -and $ids.marker_kept -and $ids.no_tunnel -and $ids.routes_unchanged -and $ids.dns_unchanged -and $ids.stale_ifindex_positive -and
          $tis.ran -and $tis.state_absent_after -and $tis.quarantine_file_created -and $tis.quarantine_logged -and $tis.marker_kept -and $tis.no_tunnel -and $tis.routes_unchanged -and $tis.dns_unchanged -and
          $qfr.ran -and ($qfr.failure_exit_code -eq 0) -and $qfr.failure_reported -and $qfr.log_error_reported -and $qfr.file_intact_after_failure -and $qfr.no_quarantine_created_on_failure -and $qfr.routes_unchanged_after_failure -and $qfr.dns_unchanged_after_failure -and
          ($qfr.retry_exit_code -eq 0) -and $qfr.retry_quarantined -and $qfr.retry_content_preserved -and $qfr.retry_message -and $qfr.routes_unchanged_after_retry -and $qfr.dns_unchanged_after_retry -and $qfr.marker_kept -and $qfr.no_tunnel -and
          $ss.ran -and ($ss.exit_code -eq 0) -and $ss.disconnected_message -and $ss.ip_mismatch_reported -and $ss.state_deleted -and $ss.marker_kept -and $ss.no_tunnel -and $ss.routes_unchanged -and $ss.dns_unchanged -and $ss.stale_ifindex_positive -and
          $ts.ran -and $ts.state_deleted -and $ts.startup_recovery_logged -and $ts.marker_kept -and $ts.no_tunnel -and $ts.routes_unchanged -and $ts.dns_unchanged -and
          $tc.ran -and $tc.state_absent_after -and $tc.quarantine_file_created -and $tc.quarantine_logged -and $tc.marker_kept -and $tc.no_tunnel -and $tc.routes_unchanged -and $tc.dns_unchanged -and
          $exp.snapshots.global_routes_unchanged -and $exp.snapshots.global_dns_unchanged -and $exp.snapshots.key_services_unchanged -and
          $exp.snapshots.no_pia_tunnel_resources -and $exp.snapshots.no_stray_test_files
    if ($ok) { $exp.status = 'passed' } else { $exp.status = 'failed' }
    Write-Results
}

if ($exp.status -ne 'passed') { exit 1 }
