# Phase 4 test 4: app open, block UDP only to the tunnel endpoint for PiaConfig.exe, measure
# DeadServer time and verify automatic reconnect. Runs as the elevated logged-in user
# (DPAPI user scope). ASCII only.
param(
    [switch]$DryRun,
    [string]$ResultsDir = 'C:\PiaTest\results',
    [string]$ExePath = '',
    [string]$Region = 'us_california',
    [int]$MaxWaitSec = 180,
    [int]$SafetyTimeoutSec = 300
)

$ErrorActionPreference = 'Stop'
$script:Phase4Dir = $PSScriptRoot
. (Join-Path $PSScriptRoot 'phase4-common.ps1')
if (-not $ExePath) { $ExePath = $script:PiaConfigExeDefault }

$runId = [guid]::NewGuid().ToString('N')
$started = Get-Phase4UtcIso
$ruleName = 'PiaTest-Block-Udp-Endpoint'

if ($DryRun) {
    $dry = [ordered]@{
        test_id = 'test4'
        dry_run = $true
        status = 'passed'
        started_at_utc = $started
        region = $Region
        max_wait_sec = $MaxWaitSec
        safety_timeout_sec = $SafetyTimeoutSec
        preflight = (Get-Phase4EnvironmentInfo)
        planned_steps = @(
            'Assert elevated non-SYSTEM user, stored DPAPI login, and a region with at least 2 AWG servers',
            'Clean pre-existing PiaConfig tray/tunnel leftovers and PiaTest* rules',
            'Register SYSTEM safety task PiaTest-SafetySentinel before connecting',
            'Start tray app as the same user, connect via CLI, wait for PC-8110 and OwnedActive lease',
            'Create PiaTest-Block-Udp-Endpoint: outbound block UDP to endpoint IP for PiaConfig.exe only',
            'Poll log for PC-8112 verdict=DeadServer, PC-8120 and PC-8122 reconnect; record elapsed times',
            'Verify app stayed open, tunnel reconnected, and cleanup in finally'
        )
        not_run_in_dry_run = @('Real PIA tunnel with endpoint UDP block', 'Real DeadServer and reconnect timing')
    }
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test4' -Data $dry
    Write-Host ('[DRY-RUN] test4 ok -> ' + (Mask-Phase4Value $path))
    exit 0
}

$result = [ordered]@{
    test_id = 'test4'
    dry_run = $false
    started_at_utc = $started
    finished_at_utc = ''
    status = 'failed'
    region = $Region
    region_awg_servers = -1
    max_wait_sec = $MaxWaitSec
    safety_timeout_sec = $SafetyTimeoutSec
    firewall_rule = $ruleName
    firewall_rule_installed = $false
    preflight = $null
    monitor_active = $false
    lease_mode_before_block = ''
    lease_mode_after_reconnect = ''
    app_open_before_block = $false
    app_open_at_dead_detection = $false
    app_alive_at_end = $false
    dead_server_present = $false
    dead_server_elapsed_sec = $null
    pc8120_present = $false
    pc8120_elapsed_sec = $null
    reconnect_success = $false
    reconnect_failed = $false
    reconnect_elapsed_sec = $null
    dead_within_about_60s = $false
    verdict_counts = [ordered]@{}
    pc8112_count = 0
    pc8120_count = 0
    pc8122_count = 0
    pc8124_count = 0
    dead_messages = @()
    reconnect_messages = @()
    status_exit = -1
    tunnel = $null
    errors = @()
    cleanup = [ordered]@{}
}

$trayProc = $null
try {
    Assert-Phase4Preflight -ExePath $ExePath
    $init = Initialize-Phase4Environment -ExePath $ExePath -ResultsDir $ResultsDir
    $result.preflight = $init
    if (-not $init.initial_clean) { throw 'initial cleanup left PIAConfigTunnel resources' }
    if (-not (Test-Path -LiteralPath $ResultsDir)) { New-Item -ItemType Directory -Path $ResultsDir -Force | Out-Null }

    $serverCount = Get-Phase4RegionServerCount -ExePath $ExePath -Region $Region
    $result.region_awg_servers = $serverCount
    if ($serverCount -lt 2) { throw ('test4 requires a region with at least 2 AWG servers; got ' + $serverCount + ' for ' + $Region + ' (pass -Region <id>)') }

    [void](Start-Phase4SafetyTask -RunId $runId -TimeoutSec $SafetyTimeoutSec -ExePath $ExePath -ResultsDir $ResultsDir)

    $c = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('connect', $Region) -TimeoutSec 120
    if ($c.exit -ne 0) { throw ('connect failed: ' + (Get-Phase4ShortText $c.err)) }

    $preLog = Get-Phase4LogText
    $trayProc = Start-Phase4TrayApp -ExePath $ExePath
    if (-not (Test-Phase4ProcessAlive $trayProc)) { throw 'tray app did not stay running' }

    $monitorActive = $false
    $leaseMode = ''
    $deadline = (Get-Date).AddSeconds(35)
    while ((Get-Date) -lt $deadline) {
        $lease = Get-Phase4LeaseJson
        if ($null -ne $lease) {
            $p = $lease.PSObject.Properties['mode']
            if ($p -and ([string]$p.Value -ieq 'OwnedActive')) { $leaseMode = 'OwnedActive' }
        }
        $appended = Get-Phase4AppendedLog $preLog
        if ($leaseMode -eq 'OwnedActive' -and $appended -match 'PC-8110') { $monitorActive = $true; break }
        Start-Sleep -Seconds 2
    }
    $result.monitor_active = $monitorActive
    $result.lease_mode_before_block = $leaseMode
    $result.app_open_before_block = (Test-Phase4ProcessAlive $trayProc)
    if (-not $monitorActive) { throw 'tray monitor did not become active (PC-8110/OwnedActive lease)' }

    $endpointIp = Get-Phase4EndpointIp
    if (-not (Test-Phase4Ipv4 $endpointIp)) { throw 'could not determine tunnel endpoint IPv4 from state/lease' }

    New-NetFirewallRule -Name $ruleName -DisplayName $ruleName -Direction Outbound -Action Block -Protocol UDP -RemoteAddress $endpointIp -Program $ExePath -Profile Any -Enabled $true | Out-Null
    $ruleFound = @(Get-Phase4PiaTestFirewallRules | Where-Object { [string]$_.Name -eq $ruleName })
    $result.firewall_rule_installed = ($ruleFound.Count -gt 0)
    if (-not $result.firewall_rule_installed) { throw 'firewall rule PiaTest-Block-Udp-Endpoint was not created' }

    $logBefore = Get-Phase4LogText
    $blockStart = Get-Date
    $deadSeen = $false
    $pc8120Seen = $false
    $pc8122Seen = $false
    $pc8124Seen = $false
    $deadElapsed = $null
    $pc8120Elapsed = $null
    $pc8122Elapsed = $null
    $appAliveAtDead = $false

    $pollEnd = (Get-Date).AddSeconds($MaxWaitSec)
    while ((Get-Date) -lt $pollEnd) {
        $appended = Get-Phase4AppendedLog $logBefore
        $nowElapsed = [Math]::Round(((Get-Date) - $blockStart).TotalSeconds, 1)
        if (-not $deadSeen -and [regex]::IsMatch($appended, '(?m)\[PC-8112\][^\r\n]*verdict=DeadServer')) {
            $deadSeen = $true
            $deadElapsed = $nowElapsed
            $appAliveAtDead = (Test-Phase4ProcessAlive $trayProc)
        }
        if (-not $pc8120Seen -and [regex]::IsMatch($appended, '\[PC-8120\]')) {
            $pc8120Seen = $true
            $pc8120Elapsed = $nowElapsed
        }
        if (-not $pc8122Seen -and [regex]::IsMatch($appended, '\[PC-8122\]')) {
            $pc8122Seen = $true
            $pc8122Elapsed = $nowElapsed
        }
        if (-not $pc8124Seen -and [regex]::IsMatch($appended, '\[PC-8124\]')) {
            $pc8124Seen = $true
        }
        if ($pc8120Seen -and ($pc8122Seen -or $pc8124Seen)) { break }
        if (-not (Test-Phase4ProcessAlive $trayProc)) { break }
        Start-Sleep -Seconds 5
    }

    if ($pc8122Seen) { Start-Sleep -Seconds 2 }
    $appendedFinal = Get-Phase4AppendedLog $logBefore
    $status = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('status') -TimeoutSec 30
    $info = Get-Phase4TunnelInfo
    $leaseAfter = Get-Phase4LeaseJson
    $leaseModeAfter = ''
    if ($null -ne $leaseAfter) {
        $p = $leaseAfter.PSObject.Properties['mode']
        if ($p) { $leaseModeAfter = [string]$p.Value }
    }

    $pc8112 = Get-Phase4CodeCount $appendedFinal 'PC-8112'
    $pc8120 = Get-Phase4CodeCount $appendedFinal 'PC-8120'
    $pc8122 = Get-Phase4CodeCount $appendedFinal 'PC-8122'
    $pc8124 = Get-Phase4CodeCount $appendedFinal 'PC-8124'
    $deadMessages = @()
    foreach ($line in ($appendedFinal -split "`r?`n")) {
        if ($line -match '\[PC-8112\]' -and $line -match 'verdict=DeadServer') { $deadMessages += (Mask-Phase4Value $line) }
    }
    $reconnectMessages = @()
    foreach ($line in ($appendedFinal -split "`r?`n")) {
        if ($line -match '\[PC-8120\]' -or $line -match '\[PC-8122\]' -or $line -match '\[PC-8124\]') { $reconnectMessages += (Mask-Phase4Value $line) }
    }

    $result.dead_server_present = $deadSeen
    $result.dead_server_elapsed_sec = $deadElapsed
    $result.pc8120_present = $pc8120Seen
    $result.pc8120_elapsed_sec = $pc8120Elapsed
    $result.reconnect_success = $pc8122Seen
    $result.reconnect_failed = $pc8124Seen
    $result.reconnect_elapsed_sec = $pc8122Elapsed
    $result.app_open_at_dead_detection = $appAliveAtDead
    $result.app_alive_at_end = (Test-Phase4ProcessAlive $trayProc)
    $result.verdict_counts = Get-Phase4FieldCounts $appendedFinal 'verdict'
    $result.pc8112_count = $pc8112
    $result.pc8120_count = $pc8120
    $result.pc8122_count = $pc8122
    $result.pc8124_count = $pc8124
    $result.dead_messages = @($deadMessages | Select-Object -First 5)
    $result.reconnect_messages = @($reconnectMessages | Select-Object -First 10)
    $result.lease_mode_after_reconnect = $leaseModeAfter
    $result.status_exit = $status.exit
    $result.tunnel = $info
    if ($null -ne $deadElapsed) { $result.dead_within_about_60s = ($deadElapsed -le 65) }

    if (-not $deadSeen) { $result.errors += 'PC-8112 verdict=DeadServer was not observed' }
    if (-not $pc8120Seen) { $result.errors += 'PC-8120 reconnect attempt was not observed' }
    if (-not $pc8122Seen) { $result.errors += 'PC-8122 reconnect succeeded was not observed' }
    if ($pc8124Seen) { $result.errors += 'PC-8124 reconnect failed was observed' }
    if ($null -ne $deadElapsed -and $deadElapsed -gt 70) { $result.errors += ('DeadServer took too long: ' + $deadElapsed + 's') }
    if (-not $result.app_open_at_dead_detection) { $result.errors += 'tray app was not alive at DeadServer detection' }
    if ($status.exit -ne 0 -or -not $info.connected) { $result.errors += ('tunnel not connected after reconnect: status=' + $status.exit + ' connected=' + $info.connected) }
    if ($result.errors.Count -eq 0) { $result.status = 'passed' } else { $result.status = 'failed' }
} catch {
    $result.errors += (Mask-Phase4Value $_.Exception.Message)
    $result.status = 'failed'
} finally {
    $result.cleanup = Invoke-Phase4Restore -ExePath $ExePath -ResultsDir $ResultsDir -RunId $runId -TrayProcess $trayProc
    if (-not $result.cleanup.no_tunnel -or -not $result.cleanup.service_gone -or -not $result.cleanup.adapter_gone -or [int]$result.cleanup.firewall_rules_remaining -ne 0) {
        if ($result.status -eq 'passed') { $result.status = 'failed' }
        $result.errors += 'final cleanup left PIAConfigTunnel or PiaTest firewall resources'
    }
    $result.finished_at_utc = Get-Phase4UtcIso
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test4' -Data $result
    Write-Host ('phase4 test4 status=' + $result.status + ' dead=' + $result.dead_server_elapsed_sec + 's reconnect=' + $result.reconnect_success + ' result=' + (Mask-Phase4Value $path))
}
if ($result.status -eq 'passed') { exit 0 } else { exit 1 }
