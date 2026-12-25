# Phase 0 verification on the current desktop app build without PIA credentials.
# Verifies the SYSTEM scheduled-task watchdog self-test, the in-app watchdog/lease
# architecture (PiaConfig.exe watchdog in non-interactive SYSTEM context, lease
# quarantine, two-check cleanup policy, operation mutex serialization, duplicate tick
# skip, installed-path task install/verify/remove, file ACL restriction) and no-tunnel
# recovery paths (missing, corrupted and stale state.json, CLI disconnect, tray startup
# recovery, conservative resource-only cleanup, and preservation of routes, DNS and
# unrelated services). Requires Administrator and a clean environment (no
# PIAConfigTunnel service/adapter and no existing state.json/lease). ASCII only.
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
$leasePath = Join-Path $dataDir 'tunnel-lease.json'
$watchdogStatePath = Join-Path $dataDir 'watchdog-state.json'
$logFile = Join-Path $dataDir 'logs\pia-config.log'
$markerPath = Join-Path $dataDir 'phase0-marker.txt'
$watchLog = Join-Path $dataDir 'phase0-watchdog.log'
$taskName = 'PIAConfigPhase0WatchdogTask'
$appTaskName = 'PIAConfigPhase0AppWatchdog'
$appWatchdogTask = 'PIAConfigTunnelWatchdog'
$dummyName = 'PIAConfigPhase0Dummy'
$installedDir = Join-Path $env:ProgramFiles 'PiaConfig'
$lockFlag = Join-Path $dataDir 'phase0-mutex-lock.txt'
$releaseFlag = Join-Path $dataDir 'phase0-mutex-released.txt'
$utf8 = New-Object System.Text.UTF8Encoding($false)

$snapshotsTaken = $false
$routesInitial = @()
$dnsInitial = @()
$servicesInitial = @()
$physIf = 0
$physGw = '0.0.0.0'
$preExistingQuarantine = @()
$preExistingLeaseQuarantine = @()
$createdDummyTunnel = $false
$installedDirCreated = $false

function Get-QuarantineFiles {
    if (-not (Test-Path -LiteralPath $dataDir)) { return @() }
    return @(Get-ChildItem -LiteralPath $dataDir -Filter 'state.corrupt-*.json' -File -ErrorAction SilentlyContinue | Sort-Object Name)
}

function Get-LeaseQuarantineFiles {
    if (-not (Test-Path -LiteralPath $dataDir)) { return @() }
    return @(Get-ChildItem -LiteralPath $dataDir -Filter 'tunnel-lease.corrupt-*.json' -File -ErrorAction SilentlyContinue | Sort-Object Name)
}

function Get-NewQuarantineFiles {
    $all = @(Get-QuarantineFiles)
    return @($all | Where-Object { $preExistingQuarantine -notcontains $_.Name })
}

function Get-NewLeaseQuarantineFiles {
    $all = @(Get-LeaseQuarantineFiles)
    return @($all | Where-Object { $preExistingLeaseQuarantine -notcontains $_.Name })
}

function Get-NewLeaseQuarantineNames {
    return @(Get-NewLeaseQuarantineFiles | ForEach-Object { $_.Name })
}

function Test-NewLeaseQuarantineFile([string[]]$beforeNames) {
    if ($null -eq $beforeNames) { $beforeNames = @() }
    foreach ($name in @(Get-NewLeaseQuarantineNames)) {
        if ($beforeNames -notcontains $name) { return $true }
    }
    return $false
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
            app_watchdog_source = [ordered]@{
                implemented = $false
                runner_file = $false
                task_manager_file = $false
                logic_file = $false
                lease_file = $false
                mutex_file = $false
            }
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
            app_watchdog_fixed_args = [ordered]@{
                ran = $false
                exit_code = -1
                rejected_extra = $false
                usage_message = $false
            }
            app_watchdog_system_tick = [ordered]@{
                ran = $false
                task_created = $false
                task_run_as_system = $false
                tick_logged = $false
                summary_logged = $false
                no_tray_startup_recovery = $false
                process_exited = $false
                no_state_lease_created = $false
                routes_unchanged = $false
                dns_unchanged = $false
                task_last_result_zero = $false
            }
            app_watchdog_lease_quarantine = [ordered]@{
                ran = $false
                exit_code = -1
                lease_absent_after = $false
                quarantine_file_created = $false
                quarantine_content_preserved = $false
                log_reported = $false
                routes_unchanged = $false
                dns_unchanged = $false
                acl_restricted = $false
                data_dir_acl_restricted = $false
            }
            app_watchdog_state_quarantine = [ordered]@{
                ran = $false
                exit_code = -1
                state_absent_after = $false
                quarantine_file_created = $false
                quarantine_content_preserved = $false
                log_reported = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            lease_endpoint_route_cleanup = [ordered]@{
                ran = $false
                metadata_exit_code = -1
                metadata_route_removed = $false
                metadata_lease_deleted = $false
                metadata_note_reported = $false
                unknown_exit_code = -1
                unknown_route_kept = $false
                unknown_lease_quarantined = $false
                unknown_quarantine_reported = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            app_watchdog_unhealthy_two_ticks = [ordered]@{
                first_exit = -1
                first_state_saved = $false
                watchdog_state_acl_restricted = $false
                service_present_after_first = $false
                first_log_reported = $false
                second_exit = -1
                service_removed_after_second = $false
                watchdog_state_cleared = $false
                cleanup_log_reported = $false
                state_lease_absent = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            app_watchdog_operation_mutex_busy = [ordered]@{
                ran = $false
                lock_acquired = $false
                exit_code = -1
                exited_fast = $false
                skip_logged = $false
                summary_not_logged = $false
                service_untouched = $false
                no_watchdog_state = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            app_watchdog_duplicate_tick = [ordered]@{
                ran = $false
                lock_acquired = $false
                exit_code = -1
                exited_fast = $false
                duplicate_skip_logged = $false
                summary_not_logged = $false
                service_present = $false
                no_watchdog_state = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            app_watchdog_abandoned_mutex = [ordered]@{
                ran = $false
                lock_acquired = $false
                helper_killed_while_held = $false
                exit_code = -1
                summary_logged = $false
                not_skipped = $false
                exited_fast = $false
                no_state_lease = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            disconnect_waits_for_operation_mutex = [ordered]@{
                ran = $false
                lock_acquired = $false
                exit_code = -1
                waited_for_lock = $false
                already_disconnected = $false
                routes_unchanged = $false
                dns_unchanged = $false
            }
            app_watchdog_task_lifecycle = [ordered]@{
                installed_copy_ran = $false
                install_exit_code = -1
                install_ok_message = $false
                install_detail = ''
                task_exists = $false
                task_xml_system = $false
                task_xml_highest = $false
                task_xml_action = $false
                task_xml_schedule = $false
                task_dacl_checked = $false
                task_dacl_restricted = $false
                task_dacl_detail = ''
                system_task_ran = $false
                system_tick_logged = $false
                system_task_self_removed = $false
                self_remove_logged = $false
                reinstall_exit_code = -1
                disconnect_removed_task = $false
                installed_dir_removed = $false
            }
        }
        snapshots = [ordered]@{
            global_routes_unchanged = $false
            global_dns_unchanged = $false
            key_services_unchanged = $false
            no_pia_tunnel_resources = $false
            no_pia_watchdog_task = $false
            no_installed_test_copy = $false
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

function Invoke-App([string[]]$AppArgs, [int]$TimeoutSec = 120, [string]$ExePath = '', [hashtable]$EnvVars = @{}) {
    if (-not $ExePath) { $ExePath = $exe }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ExePath
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $psi.CreateNoWindow = $true
    foreach ($k in @($EnvVars.Keys)) { $psi.EnvironmentVariables[[string]$k] = [string]$EnvVars[$k] }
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

function Get-LogText {
    if (-not (Test-Path -LiteralPath $logFile)) { return '' }
    try { return [IO.File]::ReadAllText($logFile) } catch { return '' }
}

function Get-AppendedLog([string]$before) {
    $now = Get-LogText
    if ($before -and $now.Length -gt $before.Length -and $now.StartsWith($before)) {
        return $now.Substring($before.Length)
    }
    return $now
}

function Test-AclRestricted([string]$path) {
    try {
        if (-not (Test-Path -LiteralPath $path)) { return $false }
        $acl = Get-Acl -Path $path
        $sids = @()
        foreach ($rule in $acl.Access) {
            try {
                $sids += $rule.IdentityReference.Translate([System.Security.Principal.SecurityIdentifier]).Value
            } catch {
                $sids += [string]$rule.IdentityReference
            }
        }
        $unique = @($sids | Sort-Object -Unique)
        return ($unique.Count -eq 2 -and ($unique -contains 'S-1-5-18') -and ($unique -contains 'S-1-5-32-544'))
    } catch {
        return $false
    }
}

function Get-TaskQueryXml([string]$name) {
    $out = & schtasks.exe /query /tn $name /xml 2>$null | Out-String
    if ($LASTEXITCODE -ne 0) { return '' }
    return [string]$out
}

function Test-TaskExists([string]$name) {
    & schtasks.exe /query /tn $name 2>$null | Out-Null
    return ($LASTEXITCODE -eq 0)
}

function Reset-WatchdogFiles {
    foreach ($f in @($statePath, $leasePath, $watchdogStatePath, $lockFlag, $releaseFlag)) {
        try { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } } catch { }
    }
}

function Ensure-NoDummyTunnel {
    try { & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null } catch { }
    Wait-Until { -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue) } 15 | Out-Null
    $script:createdDummyTunnel = $false
}

function New-DummyTunnelService {
    Ensure-NoDummyTunnel
    New-Service -Name 'PIAConfigTunnel' -BinaryPathName 'cmd.exe /c ping -n 120 127.0.0.1' -StartupType Manual | Out-Null
    $script:createdDummyTunnel = $true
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
        $hits = @(Select-String -Path (Join-Path $srcDir '*.cs') -Pattern 'WatchdogRunner|WatchdogTaskManager|PiaConfigTunnelOperationMutex' -ErrorAction SilentlyContinue)
    }
    $exp.tests.watchdog_app_source_hits = $hits.Count
    $source = $exp.tests.app_watchdog_source
    $source.runner_file = Test-Path -LiteralPath (Join-Path $srcDir 'WatchdogRunner.cs')
    $source.task_manager_file = Test-Path -LiteralPath (Join-Path $srcDir 'WatchdogTaskManager.cs')
    $source.logic_file = Test-Path -LiteralPath (Join-Path $srcDir 'WatchdogLogic.cs')
    $source.lease_file = Test-Path -LiteralPath (Join-Path $srcDir 'TunnelLease.cs')
    $source.mutex_file = Test-Path -LiteralPath (Join-Path $srcDir 'NamedMutexGuard.cs')
    $source.implemented = ($source.runner_file -and $source.task_manager_file -and $source.logic_file -and
                           $source.lease_file -and $source.mutex_file -and ($hits.Count -gt 0))
    $exp.tests.watchdog_installed_by_app_source = $source.implemented

    if (-not (Test-NoTunnel)) { throw 'precondition failed: PIAConfigTunnel service or adapter already exists' }
    if (Test-Path -LiteralPath $statePath) { throw 'precondition failed: state.json already exists' }
    if (Test-Path -LiteralPath $leasePath) { throw 'precondition failed: tunnel-lease.json already exists' }
    if (Test-Path -LiteralPath $watchdogStatePath) { throw 'precondition failed: watchdog-state.json already exists' }
    if (Test-Path -LiteralPath $markerPath) { throw 'precondition failed: phase0 marker already exists' }
    $preExistingQuarantine = @(Get-QuarantineFiles | ForEach-Object { $_.Name })
    $preExistingLeaseQuarantine = @(Get-LeaseQuarantineFiles | ForEach-Object { $_.Name })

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
        $logBefore = Get-LogText
        $p = Start-Process -FilePath $exe -PassThru
        Wait-Until { (-not (Test-Path -LiteralPath $statePath)) -and (Get-AppendedLog $logBefore).Contains('PC-8140') -and (Get-AppendedLog $logBefore).Contains('PC-8141') } 45 | Out-Null
        if (-not (Test-Path -LiteralPath $statePath)) {
            Wait-Until { (Get-AppendedLog $logBefore).Contains('PC-8140') -and (Get-AppendedLog $logBefore).Contains('PC-8141') } 10 | Out-Null
        }
        $t.ran = $true
        $t.state_deleted = -not (Test-Path -LiteralPath $statePath)
        $appended5 = Get-AppendedLog $logBefore
        $t.startup_recovery_logged = ($appended5.Contains('PC-8140') -and $appended5.Contains('PC-8141'))
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
        Start-Sleep -Milliseconds 500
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
        $logBefore = Get-LogText
        $p = Start-Process -FilePath $exe -PassThru
        Wait-Until { (-not (Test-Path -LiteralPath $statePath)) -and (Get-AppendedLog $logBefore).Contains('PC-8144') } 30 | Out-Null
        if (-not (Test-Path -LiteralPath $statePath)) {
            Wait-Until { (Get-AppendedLog $logBefore).Contains('PC-8144') } 10 | Out-Null
        }
        $t.ran = $true
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        $t.quarantine_logged = (Get-AppendedLog $logBefore).Contains('PC-8144')
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
        Start-Sleep -Milliseconds 500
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
        $logBefore = Get-LogText
        $p = Start-Process -FilePath $exe -PassThru
        Wait-Until { (-not (Test-Path -LiteralPath $statePath)) -and (Get-AppendedLog $logBefore).Contains('PC-8144') -and (Get-AppendedLog $logBefore).Contains('reason:') } 30 | Out-Null
        if (-not (Test-Path -LiteralPath $statePath)) {
            Wait-Until { (Get-AppendedLog $logBefore).Contains('PC-8144') -and (Get-AppendedLog $logBefore).Contains('reason:') } 10 | Out-Null
        }
        $t.ran = $true
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        $appended10 = Get-AppendedLog $logBefore
        $t.quarantine_logged = ($appended10.Contains('PC-8144') -and $appended10.Contains('reason:'))
        try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
        Start-Sleep -Milliseconds 500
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

    # ---- 12. in-app watchdog fixed arguments (no free arguments accepted)
    $t = $exp.tests.app_watchdog_fixed_args
    try {
        $r = Invoke-App @('watchdog', 'extra') 15
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.rejected_extra = ($r.exit -eq 2)
        $t.usage_message = (($r.out + "`n" + $r.err) -match 'watchdog takes no arguments')
    } catch {
        $exp.errors += ('app_watchdog_fixed_args: ' + $_.Exception.Message)
    }

    # ---- 13. in-app watchdog in non-interactive SYSTEM context (clean idle)
    $t = $exp.tests.app_watchdog_system_tick
    try {
        Reset-WatchdogFiles
        & schtasks.exe /delete /tn $appTaskName /f 2>$null | Out-Null
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $logBefore = Get-LogText
        $action = '"' + $exe + '" watchdog'
        & schtasks.exe /create /tn $appTaskName /tr $action /sc ONCE /st 00:00 /sd 12/31/2099 /ru SYSTEM /rl HIGHEST /f | Out-Null
        $t.task_created = ($LASTEXITCODE -eq 0)
        if (-not $t.task_created) { throw 'could not create app watchdog SYSTEM task' }
        $q = & schtasks.exe /query /tn $appTaskName /fo list /v 2>$null | Out-String
        $runAs = ''
        foreach ($line in ($q -split "`r?`n")) {
            if ($line -match 'Run As User:\s*(.+)$') { $runAs = $Matches[1].Trim() }
        }
        $t.task_run_as_system = ($runAs -match 'SYSTEM')
        $t.ran = $true
        & schtasks.exe /run /tn $appTaskName | Out-Null
        Wait-Until { (Get-AppendedLog $logBefore).Contains('PC-8229') -and (Get-AppendedLog $logBefore).Contains('PC-8230') } 60 | Out-Null
        Wait-Until { @(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -eq 0 } 30 | Out-Null
        $appended = Get-AppendedLog $logBefore
        $t.tick_logged = $appended.Contains('PC-8229')
        $t.summary_logged = $appended.Contains('PC-8230')
        $t.no_tray_startup_recovery = (-not $appended.Contains('PC-8140')) -and (-not $appended.Contains('PC-8141'))
        $t.process_exited = (@(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -eq 0)
        $t.no_state_lease_created = (-not (Test-Path -LiteralPath $statePath)) -and (-not (Test-Path -LiteralPath $leasePath)) -and
                                    (-not (Test-Path -LiteralPath $watchdogStatePath)) -and (@(Get-NewLeaseQuarantineFiles).Count -eq 0)
        $q2 = & schtasks.exe /query /tn $appTaskName /fo list /v 2>$null | Out-String
        $lastResult = -1
        foreach ($line in ($q2 -split "`r?`n")) {
            if ($line -match 'Last Result:\s*(-?\d+)') { $lastResult = [int]$Matches[1] }
        }
        $t.task_last_result_zero = ($lastResult -eq 0)
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('app_watchdog_system_tick: ' + $_.Exception.Message)
    } finally {
        try { & schtasks.exe /delete /tn $appTaskName /f 2>$null | Out-Null } catch { }
        Reset-WatchdogFiles
    }

    # ---- 14. corrupt tunnel-lease.json: atomic quarantine, restrictive ACL, no network touch
    $t = $exp.tests.app_watchdog_lease_quarantine
    try {
        Reset-WatchdogFiles
        Ensure-NoDummyTunnel
        $corruptLease = '{ broken lease json'
        [IO.File]::WriteAllText($leasePath, $corruptLease, $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $logBefore = Get-LogText
        $r = Invoke-App @('watchdog') 90
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.lease_absent_after = -not (Test-Path -LiteralPath $leasePath)
        $newLQ = @(Get-NewLeaseQuarantineFiles)
        $t.quarantine_file_created = ($newLQ.Count -ge 1)
        $t.quarantine_content_preserved = (@($newLQ | Where-Object { [IO.File]::ReadAllText($_.FullName) -eq $corruptLease }).Count -ge 1)
        $appended = Get-AppendedLog $logBefore
        $t.log_reported = ($appended.Contains('PC-8202') -and $appended.Contains('PC-8230'))
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
        if ($newLQ.Count -ge 1) { $t.acl_restricted = Test-AclRestricted $newLQ[0].FullName }
        $t.data_dir_acl_restricted = Test-AclRestricted $dataDir
    } catch {
        $exp.errors += ('app_watchdog_lease_quarantine: ' + $_.Exception.Message)
    } finally {
        Reset-WatchdogFiles
    }

    # ---- 14b. corrupt state.json: watchdog quarantines it atomically without network changes
    $t = $exp.tests.app_watchdog_state_quarantine
    try {
        Reset-WatchdogFiles
        Ensure-NoDummyTunnel
        $corruptState = '{ broken state json'
        [IO.File]::WriteAllText($statePath, $corruptState, $utf8)
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $logBefore = Get-LogText
        $qBefore = @(Get-NewQuarantineNames)
        $r = Invoke-App @('watchdog') 90
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.state_absent_after = -not (Test-Path -LiteralPath $statePath)
        $newSQ = @(Get-NewQuarantineFiles)
        $t.quarantine_file_created = (Test-NewQuarantineFile $qBefore)
        $t.quarantine_content_preserved = (@($newSQ | Where-Object { [IO.File]::ReadAllText($_.FullName) -eq $corruptState }).Count -ge 1)
        $appended = Get-AppendedLog $logBefore
        $t.log_reported = ($appended.Contains('PC-8144') -and $appended.Contains('PC-8230'))
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('app_watchdog_state_quarantine: ' + $_.Exception.Message)
    } finally {
        Reset-WatchdogFiles
    }

    # ---- 14c. endpoint /32 route cleanup uses only validated lease ownership metadata, never guesses
    $t = $exp.tests.lease_endpoint_route_cleanup
    $routeIpKnown = '192.0.2.77'
    $routeIpUnknown = '192.0.2.78'
    try {
        Reset-WatchdogFiles
        Ensure-NoDummyTunnel
        if ($physIf -le 0) {
            $defNow = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric, InterfaceMetric | Select-Object -First 1
            if ($defNow) {
                $physIf = [int]$defNow.InterfaceIndex
                if ($defNow.NextHop) { $physGw = [string]$defNow.NextHop }
            }
        }
        if ($physIf -le 0) { throw 'no physical default route for endpoint route test' }
        if (-not $physGw -or $physGw -notmatch '^\d+\.\d+\.\d+\.\d+$') { $physGw = '0.0.0.0' }
        $routesBase = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        Remove-NetRoute -DestinationPrefix ($routeIpKnown + '/32') -Confirm:$false -ErrorAction SilentlyContinue | Out-Null
        Remove-NetRoute -DestinationPrefix ($routeIpUnknown + '/32') -Confirm:$false -ErrorAction SilentlyContinue | Out-Null
        New-NetRoute -DestinationPrefix ($routeIpKnown + '/32') -InterfaceIndex $physIf -NextHop $physGw -RouteMetric 1 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null
        $knownRoute = Get-NetRoute -DestinationPrefix ($routeIpKnown + '/32') -InterfaceIndex $physIf -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $knownRoute) { throw 'test endpoint route was not created' }
        $knownNextHop = [string]$knownRoute.NextHop
        $nowIso = (Get-Date).ToUniversalTime().ToString('o')
        $leaseObj = [ordered]@{
            connectionId = [guid]::NewGuid().ToString('N')
            mode = 'DetachedIntentional'
            reason = 'user-exit'
            ownerPid = 0
            ownerProcessStartUtc = ''
            ownerSessionId = 0
            processHeartbeatUtc = $nowIso
            monitorHeartbeatUtc = $nowIso
            updatedAtUtc = $nowIso
            tunnelServiceName = 'PIAConfigTunnel'
            adapterName = 'PIAConfigTunnel'
            endpointIp = $routeIpKnown
            endpointIfIndex = $physIf
            endpointNextHop = $knownNextHop
            exePath = $exe
        }
        [IO.File]::WriteAllText($leasePath, ($leaseObj | ConvertTo-Json -Depth 4), $utf8)
        $routesWithKnown = @(Get-RouteSnapshot)
        $r1 = Invoke-App @('disconnect') 90
        $t.metadata_exit_code = $r1.exit
        $text1 = ($r1.out + "`n" + $r1.err)
        $t.metadata_route_removed = (@(Get-NetRoute -DestinationPrefix ($routeIpKnown + '/32') -ErrorAction SilentlyContinue).Count -eq 0)
        $t.metadata_lease_deleted = -not (Test-Path -LiteralPath $leasePath)
        $t.metadata_note_reported = ($text1 -match 'PC-4021') -and ($text1 -match 'tunnel-lease\.json')
        $routesAfterKnown = @(Get-RouteSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBase $routesAfterKnown

        New-NetRoute -DestinationPrefix ($routeIpUnknown + '/32') -InterfaceIndex $physIf -NextHop $physGw -RouteMetric 1 -PolicyStore ActiveStore -ErrorAction Stop | Out-Null
        $routesWithUnknown = @(Get-RouteSnapshot)
        [IO.File]::WriteAllText($leasePath, '{ broken lease for unknown endpoint', $utf8)
        $qBeforeL = @(Get-NewLeaseQuarantineNames)
        $r2 = Invoke-App @('disconnect') 90
        $t.unknown_exit_code = $r2.exit
        $text2 = ($r2.out + "`n" + $r2.err)
        $t.unknown_route_kept = (@(Get-NetRoute -DestinationPrefix ($routeIpUnknown + '/32') -ErrorAction SilentlyContinue).Count -eq 1)
        $t.unknown_lease_quarantined = (-not (Test-Path -LiteralPath $leasePath)) -and (Test-NewLeaseQuarantineFile $qBeforeL)
        $t.unknown_quarantine_reported = ($text2 -match 'Invalid tunnel lease was quarantined as tunnel-lease\.corrupt-')
        $routesAfterUnknown = @(Get-RouteSnapshot)
        $t.routes_unchanged = $t.routes_unchanged -and (Test-ListEqual $routesWithUnknown $routesAfterUnknown)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
        $t.ran = $true
    } catch {
        $exp.errors += ('lease_endpoint_route_cleanup: ' + $_.Exception.Message)
    } finally {
        try { Remove-NetRoute -DestinationPrefix ($routeIpKnown + '/32') -Confirm:$false -ErrorAction SilentlyContinue | Out-Null } catch { }
        try { Remove-NetRoute -DestinationPrefix ($routeIpUnknown + '/32') -Confirm:$false -ErrorAction SilentlyContinue | Out-Null } catch { }
        Reset-WatchdogFiles
    }

    # ---- 15. unhealthy detached/orphan tunnel requires two consecutive watchdog checks
    $t = $exp.tests.app_watchdog_unhealthy_two_ticks
    try {
        Reset-WatchdogFiles
        New-DummyTunnelService
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $logBefore = Get-LogText
        $r1 = Invoke-App @('watchdog') 90
        $t.first_exit = $r1.exit
        $t.service_present_after_first = [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
        $t.first_state_saved = $false
        if (Test-Path -LiteralPath $watchdogStatePath) {
            try {
                $ws = Get-Content -LiteralPath $watchdogStatePath -Raw | ConvertFrom-Json
                $t.first_state_saved = ([int]$ws.unhealthyChecks -eq 1)
            } catch { }
            $t.watchdog_state_acl_restricted = Test-AclRestricted $watchdogStatePath
        }
        $appended1 = Get-AppendedLog $logBefore
        $t.first_log_reported = ($appended1.Contains('PC-8213') -and (-not $appended1.Contains('PC-8214')))
        $logBefore2 = Get-LogText
        $r2 = Invoke-App @('watchdog') 120
        $t.second_exit = $r2.exit
        $t.service_removed_after_second = -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
        $t.watchdog_state_cleared = -not (Test-Path -LiteralPath $watchdogStatePath)
        $appended2 = Get-AppendedLog $logBefore2
        $t.cleanup_log_reported = $appended2.Contains('PC-8214')
        $t.state_lease_absent = (-not (Test-Path -LiteralPath $statePath)) -and (-not (Test-Path -LiteralPath $leasePath))
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('app_watchdog_unhealthy_two_ticks: ' + $_.Exception.Message)
    } finally {
        Ensure-NoDummyTunnel
        Reset-WatchdogFiles
    }

    # ---- 16. watchdog skips safely when another process owns the operation mutex
    $t = $exp.tests.app_watchdog_operation_mutex_busy
    $lockProc = $null
    $lockScriptPath = ''
    try {
        Reset-WatchdogFiles
        New-DummyTunnelService
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $lockScriptPath = Join-Path ([IO.Path]::GetTempPath()) ('phase0-hold-mutex-' + [guid]::NewGuid().ToString('N') + '.ps1')
        $lockScript = @'
$m = [System.Threading.Mutex]::new($false, 'Global\PiaConfigTunnelOperationMutex')
[void]$m.WaitOne()
[IO.File]::WriteAllText('__LOCKFLAG__', 'LOCKED')
Start-Sleep -Seconds 8
[void]$m.ReleaseMutex()
$m.Dispose()
'@
        $lockScript = $lockScript.Replace('__LOCKFLAG__', $lockFlag.Replace("'", "''"))
        [IO.File]::WriteAllText($lockScriptPath, $lockScript, $utf8)
        $pwshPath = (Get-Process -Id $PID).Path
        $lockProc = Start-Process -FilePath $pwshPath -ArgumentList '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $lockScriptPath -PassThru -WindowStyle Hidden
        Wait-Until { Test-Path -LiteralPath $lockFlag } 15 | Out-Null
        $t.lock_acquired = Test-Path -LiteralPath $lockFlag
        if (-not $t.lock_acquired) { throw 'could not acquire operation mutex in helper process' }
        $logBefore = Get-LogText
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $r = Invoke-App @('watchdog') 15
        $sw.Stop()
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.exited_fast = ($sw.ElapsedMilliseconds -lt 7000)
        $appended = Get-AppendedLog $logBefore
        $t.skip_logged = $appended.Contains('PC-8201')
        $t.summary_not_logged = (-not $appended.Contains('PC-8230'))
        $t.service_untouched = [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
        $t.no_watchdog_state = -not (Test-Path -LiteralPath $watchdogStatePath)
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('app_watchdog_operation_mutex_busy: ' + $_.Exception.Message)
    } finally {
        if ($lockProc) {
            try {
                if (-not $lockProc.HasExited) { [void]$lockProc.WaitForExit(12000) }
                if (-not $lockProc.HasExited) { Stop-Process -Id $lockProc.Id -Force -ErrorAction SilentlyContinue }
            } catch { }
        }
        if ($lockScriptPath) { try { Remove-Item -LiteralPath $lockScriptPath -Force -ErrorAction SilentlyContinue } catch { } }
        Ensure-NoDummyTunnel
        Reset-WatchdogFiles
    }

    # ---- 17. duplicate watchdog tick exits safely while another tick holds the watchdog mutex
    $t = $exp.tests.app_watchdog_duplicate_tick
    $lockProc2 = $null
    $lockScriptPath2 = ''
    try {
        Reset-WatchdogFiles
        New-DummyTunnelService
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $lockScriptPath2 = Join-Path ([IO.Path]::GetTempPath()) ('phase0-hold-watchdog-mutex-' + [guid]::NewGuid().ToString('N') + '.ps1')
        $lockScript = @'
$m = [System.Threading.Mutex]::new($false, 'Global\PiaConfigTunnelWatchdogMutex')
[void]$m.WaitOne()
[IO.File]::WriteAllText('__LOCKFLAG__', 'LOCKED')
Start-Sleep -Seconds 6
[void]$m.ReleaseMutex()
$m.Dispose()
'@
        $lockScript = $lockScript.Replace('__LOCKFLAG__', $lockFlag.Replace("'", "''"))
        [IO.File]::WriteAllText($lockScriptPath2, $lockScript, $utf8)
        $pwshPath2 = (Get-Process -Id $PID).Path
        $lockProc2 = Start-Process -FilePath $pwshPath2 -ArgumentList '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $lockScriptPath2 -PassThru -WindowStyle Hidden
        Wait-Until { Test-Path -LiteralPath $lockFlag } 15 | Out-Null
        $t.lock_acquired = Test-Path -LiteralPath $lockFlag
        if (-not $t.lock_acquired) { throw 'could not acquire watchdog mutex in helper process' }
        $logBefore = Get-LogText
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $r = Invoke-App @('watchdog') 15
        $sw.Stop()
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.exited_fast = ($sw.ElapsedMilliseconds -lt 7000)
        $appended = Get-AppendedLog $logBefore
        $t.duplicate_skip_logged = $appended.Contains('PC-8200')
        $t.summary_not_logged = (-not $appended.Contains('PC-8230'))
        $t.service_present = [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
        $t.no_watchdog_state = -not (Test-Path -LiteralPath $watchdogStatePath)
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('app_watchdog_duplicate_tick: ' + $_.Exception.Message)
    } finally {
        if ($lockProc2) {
            try {
                if (-not $lockProc2.HasExited) { [void]$lockProc2.WaitForExit(10000) }
                if (-not $lockProc2.HasExited) { Stop-Process -Id $lockProc2.Id -Force -ErrorAction SilentlyContinue }
            } catch { }
        }
        if ($lockScriptPath2) { try { Remove-Item -LiteralPath $lockScriptPath2 -Force -ErrorAction SilentlyContinue } catch { } }
        Ensure-NoDummyTunnel
        Reset-WatchdogFiles
    }

    # ---- 17b. watchdog proceeds when a killed operation owner leaves the operation mutex abandoned
    $t = $exp.tests.app_watchdog_abandoned_mutex
    $lockProc3 = $null
    $lockScriptPath3 = ''
    try {
        Reset-WatchdogFiles
        Ensure-NoDummyTunnel
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $lockScriptPath3 = Join-Path ([IO.Path]::GetTempPath()) ('phase0-abandon-mutex-' + [guid]::NewGuid().ToString('N') + '.ps1')
        $lockScript = @'
$m = [System.Threading.Mutex]::new($false, 'Global\PiaConfigTunnelOperationMutex')
[void]$m.WaitOne()
[IO.File]::WriteAllText('__LOCKFLAG__', 'LOCKED')
Start-Sleep -Seconds 30
[void]$m.ReleaseMutex()
$m.Dispose()
'@
        $lockScript = $lockScript.Replace('__LOCKFLAG__', $lockFlag.Replace("'", "''"))
        [IO.File]::WriteAllText($lockScriptPath3, $lockScript, $utf8)
        $pwshPath3 = (Get-Process -Id $PID).Path
        $lockProc3 = Start-Process -FilePath $pwshPath3 -ArgumentList '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $lockScriptPath3 -PassThru -WindowStyle Hidden
        Wait-Until { Test-Path -LiteralPath $lockFlag } 15 | Out-Null
        $t.lock_acquired = Test-Path -LiteralPath $lockFlag
        if (-not $t.lock_acquired) { throw 'could not acquire operation mutex in helper process' }
        $logBefore = Get-LogText
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $wdProc = Start-Process -FilePath $exe -ArgumentList 'watchdog' -PassThru -WindowStyle Hidden
        Wait-Until { (Get-AppendedLog $logBefore).Contains('PC-8229') } 15 | Out-Null
        Start-Sleep -Milliseconds 400
        try { Stop-Process -Id $lockProc3.Id -Force -ErrorAction SilentlyContinue } catch { }
        try { [void]$lockProc3.WaitForExit(5000) } catch { }
        $t.helper_killed_while_held = $lockProc3.HasExited
        if (-not $wdProc.WaitForExit(30000)) { try { $wdProc.Kill($true) } catch { } }
        $wdProc.WaitForExit()
        $sw.Stop()
        $t.ran = $true
        $t.exit_code = $wdProc.ExitCode
        $t.exited_fast = ($sw.ElapsedMilliseconds -lt 9000)
        $appended = Get-AppendedLog $logBefore
        $t.summary_logged = ($appended.Contains('PC-8229') -and $appended.Contains('PC-8230'))
        $t.not_skipped = (-not $appended.Contains('PC-8201')) -and (-not $appended.Contains('PC-8234'))
        $t.no_state_lease = (-not (Test-Path -LiteralPath $statePath)) -and (-not (Test-Path -LiteralPath $leasePath)) -and
                            (-not (Test-Path -LiteralPath $watchdogStatePath))
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('app_watchdog_abandoned_mutex: ' + $_.Exception.Message)
    } finally {
        if ($lockProc3) { try { if (-not $lockProc3.HasExited) { Stop-Process -Id $lockProc3.Id -Force -ErrorAction SilentlyContinue } } catch { } }
        if ($lockScriptPath3) { try { Remove-Item -LiteralPath $lockScriptPath3 -Force -ErrorAction SilentlyContinue } catch { } }
        Ensure-NoDummyTunnel
        Reset-WatchdogFiles
    }

    # ---- 17c. disconnect waits for the cross-process operation mutex instead of racing its owner
    $t = $exp.tests.disconnect_waits_for_operation_mutex
    $lockProc4 = $null
    $lockScriptPath4 = ''
    try {
        Reset-WatchdogFiles
        Ensure-NoDummyTunnel
        $routesBefore = @(Get-RouteSnapshot)
        $dnsBefore = @(Get-DnsSnapshot)
        $lockScriptPath4 = Join-Path ([IO.Path]::GetTempPath()) ('phase0-wait-mutex-' + [guid]::NewGuid().ToString('N') + '.ps1')
        $lockScript = @'
$m = [System.Threading.Mutex]::new($false, 'Global\PiaConfigTunnelOperationMutex')
[void]$m.WaitOne()
[IO.File]::WriteAllText('__LOCKFLAG__', 'LOCKED')
Start-Sleep -Seconds 10
[IO.File]::WriteAllText('__RELEASEFLAG__', 'RELEASED')
[void]$m.ReleaseMutex()
$m.Dispose()
'@
        $lockScript = $lockScript.Replace('__LOCKFLAG__', $lockFlag.Replace("'", "''")).Replace('__RELEASEFLAG__', $releaseFlag.Replace("'", "''"))
        [IO.File]::WriteAllText($lockScriptPath4, $lockScript, $utf8)
        $pwshPath4 = (Get-Process -Id $PID).Path
        $lockProc4 = Start-Process -FilePath $pwshPath4 -ArgumentList '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $lockScriptPath4 -PassThru -WindowStyle Hidden
        Wait-Until { Test-Path -LiteralPath $lockFlag } 15 | Out-Null
        $t.lock_acquired = Test-Path -LiteralPath $lockFlag
        if (-not $t.lock_acquired) { throw 'could not acquire operation mutex in helper process' }
        $r = Invoke-App @('disconnect') 60
        $t.ran = $true
        $t.exit_code = $r.exit
        $t.waited_for_lock = Test-Path -LiteralPath $releaseFlag
        $t.already_disconnected = (($r.out + "`n" + $r.err) -match 'Already disconnected\.')
        $routesAfter = @(Get-RouteSnapshot)
        $dnsAfter = @(Get-DnsSnapshot)
        $t.routes_unchanged = Test-ListEqual $routesBefore $routesAfter
        $t.dns_unchanged = Test-ListEqual $dnsBefore $dnsAfter
    } catch {
        $exp.errors += ('disconnect_waits_for_operation_mutex: ' + $_.Exception.Message)
    } finally {
        if ($lockProc4) {
            try {
                if (-not $lockProc4.HasExited) { [void]$lockProc4.WaitForExit(12000) }
                if (-not $lockProc4.HasExited) { Stop-Process -Id $lockProc4.Id -Force -ErrorAction SilentlyContinue }
            } catch { }
        }
        if ($lockScriptPath4) { try { Remove-Item -LiteralPath $lockScriptPath4 -Force -ErrorAction SilentlyContinue } catch { } }
        Ensure-NoDummyTunnel
        Reset-WatchdogFiles
    }

    # ---- 18. installed-path watchdog task install/verify, SYSTEM tick self-remove, clean removal
    $t = $exp.tests.app_watchdog_task_lifecycle
    try {
        Reset-WatchdogFiles
        if (Test-Path -LiteralPath $installedDir) { throw 'precondition failed: Program Files\PiaConfig already exists' }
        if (Test-TaskExists $appWatchdogTask) { & schtasks.exe /delete /tn $appWatchdogTask /f 2>$null | Out-Null }
        New-Item -ItemType Directory -Path $installedDir -Force | Out-Null
        $installedDirCreated = $true
        Copy-Item -Path (Join-Path $AppDir '*') -Destination $installedDir -Recurse -Force
        $installedExe = Join-Path $installedDir 'PiaConfig.exe'
        if (-not (Test-Path -LiteralPath $installedExe)) { throw 'installed copy missing PiaConfig.exe' }
        $r = Invoke-App -AppArgs @('watchdog') -TimeoutSec 60 -ExePath $installedExe -EnvVars @{ PIACONFIG_TEST_TASK_ENSURE = '1' }
        $t.installed_copy_ran = $true
        $t.install_exit_code = $r.exit
        $t.install_ok_message = (($r.out + "`n" + $r.err) -match 'watchdog task ensure ok')
        $installDetail = (($r.out + " " + $r.err) -replace '\s+', ' ').Trim()
        if ($installDetail.Length -gt 400) { $installDetail = $installDetail.Substring(0, 400) }
        $t.install_detail = $installDetail
        $t.task_exists = Test-TaskExists $appWatchdogTask
        $taskXml = Get-TaskQueryXml $appWatchdogTask
        $t.task_xml_system = ($taskXml -match '<UserId>(S-1-5-18|SYSTEM|NT AUTHORITY\\SYSTEM)</UserId>') -and
                             (($taskXml -notmatch '<LogonType>') -or ($taskXml -match '<LogonType>(ServiceAccount|Password|S4U|InteractiveToken|InteractiveTokenOrPassword)</LogonType>'))
        $t.task_xml_highest = ($taskXml -match '<RunLevel>HighestAvailable</RunLevel>')
        $cmdMatch = [regex]::Match($taskXml, '<Command>([^<]*)</Command>')
        $cmdPath = ''
        if ($cmdMatch.Success) { $cmdPath = $cmdMatch.Groups[1].Value.Trim().Trim('"') }
        $t.task_xml_action = ([string]::Equals($cmdPath, $installedExe, [StringComparison]::OrdinalIgnoreCase)) -and ($taskXml -match '<Arguments>watchdog</Arguments>')
        $t.task_xml_schedule = ($taskXml -match '<Interval>PT1M</Interval>') -and ($taskXml -match '<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>') -and
                               ($taskXml -match '<ExecutionTimeLimit>PT2M</ExecutionTimeLimit>') -and ($taskXml -match '<Hidden>true</Hidden>')
        try {
            $svc = New-Object -ComObject Schedule.Service
            $svc.Connect()
            $rootFolder = $svc.GetFolder('\')
            $regTask = $rootFolder.GetTask($appWatchdogTask)
            $sd = $null
            try { $sd = $regTask.GetSecurityDescriptor(4) } catch { $sd = $null }
            if (($sd -is [string]) -and ([string]$sd).Length -gt 0) {
                $t.task_dacl_checked = $true
                $sdText = [string]$sd
                if ($sdText.Length -gt 240) { $t.task_dacl_detail = $sdText.Substring(0, 240) } else { $t.task_dacl_detail = $sdText }
                $daclIndex = $sdText.IndexOf('D:')
                $principals = @()
                if ($daclIndex -ge 0) {
                    $daclPart = $sdText.Substring($daclIndex)
                    foreach ($m in [regex]::Matches($daclPart, '\(([^()]*)\)')) {
                        $fields = $m.Groups[1].Value -split ';'
                        if ($fields.Count -ge 6) { $principals += $fields[5] }
                    }
                }
                $uniquePrincipals = @($principals | Sort-Object -Unique)
                $allowedPrincipals = @('SY', 'BA', 'S-1-5-18', 'S-1-5-32-544')
                $hasSystem = ($uniquePrincipals -contains 'SY') -or ($uniquePrincipals -contains 'S-1-5-18')
                $hasAdmin = ($uniquePrincipals -contains 'BA') -or ($uniquePrincipals -contains 'S-1-5-32-544')
                $otherPrincipals = @($uniquePrincipals | Where-Object { $allowedPrincipals -notcontains $_ })
                $t.task_dacl_restricted = $hasSystem -and $hasAdmin -and ($otherPrincipals.Count -eq 0)
            }
        } catch { }
        $logBefore = Get-LogText
        & schtasks.exe /run /tn $appWatchdogTask | Out-Null
        Wait-Until { (Get-AppendedLog $logBefore).Contains('PC-8230') } 60 | Out-Null
        Wait-Until { @(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -eq 0 } 30 | Out-Null
        $appended = Get-AppendedLog $logBefore
        $t.system_task_ran = $true
        $t.system_tick_logged = ($appended.Contains('PC-8229') -and $appended.Contains('PC-8230') -and (-not $appended.Contains('PC-8140')))
        $t.system_task_self_removed = -not (Test-TaskExists $appWatchdogTask)
        $t.self_remove_logged = $appended.Contains('PC-8217')
        $r2 = Invoke-App -AppArgs @('watchdog') -TimeoutSec 60 -ExePath $installedExe -EnvVars @{ PIACONFIG_TEST_TASK_ENSURE = '1' }
        $t.reinstall_exit_code = $r2.exit
        $taskReinstalled = Test-TaskExists $appWatchdogTask
        $rd = Invoke-App -AppArgs @('disconnect') -TimeoutSec 90 -ExePath $installedExe
        $t.disconnect_removed_task = $taskReinstalled -and (-not (Test-TaskExists $appWatchdogTask)) -and ($rd.exit -eq 0)
    } catch {
        $exp.errors += ('app_watchdog_task_lifecycle: ' + $_.Exception.Message)
    } finally {
        try { if (Test-TaskExists $appWatchdogTask) { & schtasks.exe /delete /tn $appWatchdogTask /f 2>$null | Out-Null } } catch { }
        try {
            if ($installedDirCreated -and (Test-Path -LiteralPath $installedDir)) {
                Remove-Item -LiteralPath $installedDir -Recurse -Force -ErrorAction SilentlyContinue
            }
        } catch { }
        $t.installed_dir_removed = -not (Test-Path -LiteralPath $installedDir)
        Reset-WatchdogFiles
    }
} catch {
    $exp.errors += $_.Exception.Message
} finally {
    try { & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null } catch { }
    try { & schtasks.exe /delete /tn $appTaskName /f 2>$null | Out-Null } catch { }
    try { if (Test-TaskExists $appWatchdogTask) { & schtasks.exe /delete /tn $appWatchdogTask /f 2>$null | Out-Null } } catch { }
    try { & sc.exe delete $dummyName 2>$null | Out-Null } catch { }
    try { & sc.exe delete 'PIAConfigTunnel' 2>$null | Out-Null } catch { }
    try {
        Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
    } catch { }
    foreach ($f in @($statePath, $leasePath, $watchdogStatePath, $markerPath, $watchLog, $lockFlag, $releaseFlag)) {
        try { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } } catch { }
    }
    try {
        foreach ($qf in @(Get-NewQuarantineFiles)) {
            Remove-Item -LiteralPath $qf.FullName -Force -ErrorAction SilentlyContinue
        }
    } catch { }
    try {
        foreach ($lqf in @(Get-NewLeaseQuarantineFiles)) {
            Remove-Item -LiteralPath $lqf.FullName -Force -ErrorAction SilentlyContinue
        }
    } catch { }
    try {
        if ($installedDirCreated -and (Test-Path -LiteralPath $installedDir)) {
            Remove-Item -LiteralPath $installedDir -Recurse -Force -ErrorAction SilentlyContinue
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
    $exp.snapshots.no_pia_watchdog_task = -not (Test-TaskExists $appWatchdogTask)
    $exp.snapshots.no_installed_test_copy = -not (Test-Path -LiteralPath $installedDir)
    $exp.snapshots.no_stray_test_files = ((-not (Test-Path -LiteralPath $statePath)) -and (-not (Test-Path -LiteralPath $leasePath)) -and
        (-not (Test-Path -LiteralPath $watchdogStatePath)) -and (-not (Test-Path -LiteralPath $markerPath)) -and
        (-not (Test-Path -LiteralPath $watchLog)) -and (-not (Test-Path -LiteralPath $lockFlag)) -and
        (-not (Test-Path -LiteralPath $releaseFlag)) -and
        (@(Get-NewQuarantineFiles).Count -eq 0) -and (@(Get-NewLeaseQuarantineFiles).Count -eq 0))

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
    $fa = $exp.tests.app_watchdog_fixed_args
    $st = $exp.tests.app_watchdog_system_tick
    $lq = $exp.tests.app_watchdog_lease_quarantine
    $sq = $exp.tests.app_watchdog_state_quarantine
    $er = $exp.tests.lease_endpoint_route_cleanup
    $ut = $exp.tests.app_watchdog_unhealthy_two_ticks
    $mb = $exp.tests.app_watchdog_operation_mutex_busy
    $dt = $exp.tests.app_watchdog_duplicate_tick
    $am = $exp.tests.app_watchdog_abandoned_mutex
    $dm = $exp.tests.disconnect_waits_for_operation_mutex
    $tl = $exp.tests.app_watchdog_task_lifecycle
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
          $fa.ran -and ($fa.exit_code -eq 2) -and $fa.rejected_extra -and $fa.usage_message -and
          $st.ran -and $st.task_created -and $st.task_run_as_system -and $st.tick_logged -and $st.summary_logged -and $st.no_tray_startup_recovery -and $st.process_exited -and $st.no_state_lease_created -and $st.routes_unchanged -and $st.dns_unchanged -and $st.task_last_result_zero -and
          $lq.ran -and ($lq.exit_code -eq 0) -and $lq.lease_absent_after -and $lq.quarantine_file_created -and $lq.quarantine_content_preserved -and $lq.log_reported -and $lq.routes_unchanged -and $lq.dns_unchanged -and $lq.acl_restricted -and $lq.data_dir_acl_restricted -and
          $sq.ran -and ($sq.exit_code -eq 0) -and $sq.state_absent_after -and $sq.quarantine_file_created -and $sq.quarantine_content_preserved -and $sq.log_reported -and $sq.routes_unchanged -and $sq.dns_unchanged -and
          $er.ran -and ($er.metadata_exit_code -eq 0) -and $er.metadata_route_removed -and $er.metadata_lease_deleted -and $er.metadata_note_reported -and
          ($er.unknown_exit_code -eq 0) -and $er.unknown_route_kept -and $er.unknown_lease_quarantined -and $er.unknown_quarantine_reported -and $er.routes_unchanged -and $er.dns_unchanged -and
          ($ut.first_exit -eq 0) -and $ut.first_state_saved -and $ut.watchdog_state_acl_restricted -and $ut.service_present_after_first -and $ut.first_log_reported -and
          ($ut.second_exit -eq 0) -and $ut.service_removed_after_second -and $ut.watchdog_state_cleared -and $ut.cleanup_log_reported -and $ut.state_lease_absent -and $ut.routes_unchanged -and $ut.dns_unchanged -and
          $mb.ran -and $mb.lock_acquired -and ($mb.exit_code -eq 0) -and $mb.exited_fast -and $mb.skip_logged -and $mb.summary_not_logged -and $mb.service_untouched -and $mb.no_watchdog_state -and $mb.routes_unchanged -and $mb.dns_unchanged -and
          $dt.ran -and $dt.lock_acquired -and ($dt.exit_code -eq 0) -and $dt.exited_fast -and $dt.duplicate_skip_logged -and $dt.summary_not_logged -and $dt.service_present -and $dt.no_watchdog_state -and $dt.routes_unchanged -and $dt.dns_unchanged -and
          $am.ran -and $am.lock_acquired -and $am.helper_killed_while_held -and ($am.exit_code -eq 0) -and $am.summary_logged -and $am.not_skipped -and $am.exited_fast -and $am.no_state_lease -and $am.routes_unchanged -and $am.dns_unchanged -and
          $dm.ran -and $dm.lock_acquired -and ($dm.exit_code -eq 0) -and $dm.waited_for_lock -and $dm.already_disconnected -and $dm.routes_unchanged -and $dm.dns_unchanged -and
          $tl.installed_copy_ran -and ($tl.install_exit_code -eq 0) -and $tl.install_ok_message -and $tl.task_exists -and $tl.task_xml_system -and $tl.task_xml_highest -and $tl.task_xml_action -and $tl.task_xml_schedule -and
          ((-not $tl.task_dacl_checked) -or $tl.task_dacl_restricted) -and
          $tl.system_task_ran -and $tl.system_tick_logged -and $tl.system_task_self_removed -and $tl.self_remove_logged -and
          ($tl.reinstall_exit_code -eq 0) -and $tl.disconnect_removed_task -and $tl.installed_dir_removed -and
          $exp.snapshots.global_routes_unchanged -and $exp.snapshots.global_dns_unchanged -and $exp.snapshots.key_services_unchanged -and
          $exp.snapshots.no_pia_tunnel_resources -and $exp.snapshots.no_pia_watchdog_task -and $exp.snapshots.no_installed_test_copy -and $exp.snapshots.no_stray_test_files
    if ($ok) { $exp.status = 'passed' } else { $exp.status = 'failed' }
    Write-Results
}

if ($exp.status -ne 'passed') { exit 1 }
