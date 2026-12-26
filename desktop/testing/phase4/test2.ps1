# Phase 4 test 2: app open, block public-IP probe traffic only for PiaConfig.exe (outbound
# TCP 80/443), stay idle for 10 minutes, and verify no PC-8120 reconnect occurs.
# Runs as the elevated logged-in user (DPAPI user scope). ASCII only.
param(
    [switch]$DryRun,
    [string]$ResultsDir = 'C:\PiaTest\results',
    [string]$ExePath = '',
    [string]$Region = 'us_california',
    [int]$IdleSec = 600,
    [int]$SafetyTimeoutSec = 780
)

$ErrorActionPreference = 'Stop'
$script:Phase4Dir = $PSScriptRoot
. (Join-Path $PSScriptRoot 'phase4-common.ps1')
if (-not $ExePath) { $ExePath = $script:PiaConfigExeDefault }

$runId = [guid]::NewGuid().ToString('N')
$started = Get-Phase4UtcIso
$ruleName = 'PiaTest-Block-PublicIpProbe'

if ($DryRun) {
    $dry = [ordered]@{
        test_id = 'test2'
        dry_run = $true
        status = 'passed'
        started_at_utc = $started
        region = $Region
        idle_sec = $IdleSec
        safety_timeout_sec = $SafetyTimeoutSec
        preflight = (Get-Phase4EnvironmentInfo)
        planned_steps = @(
            'Assert elevated non-SYSTEM user and stored DPAPI login',
            'Clean pre-existing PiaConfig tray/tunnel leftovers and PiaTest* rules',
            'Register SYSTEM safety task PiaTest-SafetySentinel before connecting',
            'Start tray app as the same user and connect via CLI; wait for PC-8110 and OwnedActive lease',
            'Create PiaTest-Block-PublicIpProbe: outbound block, TCP 80/443, Program=PiaConfig.exe',
            'Sleep idle_sec (600s) without generating tunnel traffic',
            'Verify no PC-8120, tunnel still connected, and probe failure was observed',
            'Restore in finally: stop tray, remove PiaTest* rules, disconnect, stop safety task'
        )
        not_run_in_dry_run = @('Real PIA tunnel and 10-minute real idle window', 'Real PC-8120 log observation')
    }
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test2' -Data $dry
    Write-Host ('[DRY-RUN] test2 ok -> ' + (Mask-Phase4Value $path))
    exit 0
}

$result = [ordered]@{
    test_id = 'test2'
    dry_run = $false
    started_at_utc = $started
    finished_at_utc = ''
    status = 'failed'
    region = $Region
    idle_sec = $IdleSec
    safety_timeout_sec = $SafetyTimeoutSec
    firewall_rule = $ruleName
    firewall_rule_installed = $false
    preflight = $null
    monitor_active = $false
    lease_mode = ''
    app_open_before_block = $false
    idle_elapsed_sec = 0
    probe_failure_observed = $false
    pc8120_count = 0
    pc8112_count = 0
    pc8114_count = 0
    verdict_counts = [ordered]@{}
    pc3107_count = 0
    pc3108_count = 0
    pc3109_count = 0
    pc8120_messages = @()
    status_exit = -1
    app_alive_at_end = $false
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
    $result.lease_mode = $leaseMode
    $result.app_open_before_block = (Test-Phase4ProcessAlive $trayProc)
    if (-not $monitorActive) { throw 'tray monitor did not become active (PC-8110/OwnedActive lease)' }

    New-NetFirewallRule -Name $ruleName -DisplayName $ruleName -Direction Outbound -Action Block -Protocol TCP -RemotePort '80','443' -Program $ExePath -Profile Any -Enabled $true | Out-Null
    $ruleFound = @(Get-Phase4PiaTestFirewallRules | Where-Object { [string]$_.Name -eq $ruleName })
    $result.firewall_rule_installed = ($ruleFound.Count -gt 0)
    if (-not $result.firewall_rule_installed) { throw 'firewall rule PiaTest-Block-PublicIpProbe was not created' }

    $logBefore = Get-Phase4LogText
    $blockStart = Get-Date
    Start-Sleep -Seconds $IdleSec
    $result.idle_elapsed_sec = [Math]::Round(((Get-Date) - $blockStart).TotalSeconds, 1)

    $appended = Get-Phase4AppendedLog $logBefore
    $status = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('status') -TimeoutSec 30
    $info = Get-Phase4TunnelInfo
    $pc8120 = Get-Phase4CodeCount $appended 'PC-8120'
    $pc8112 = Get-Phase4CodeCount $appended 'PC-8112'
    $pc8114 = Get-Phase4CodeCount $appended 'PC-8114'
    $pc3107 = Get-Phase4CodeCount $appended 'PC-3107'
    $pc3108 = Get-Phase4CodeCount $appended 'PC-3108'
    $pc3109 = Get-Phase4CodeCount $appended 'PC-3109'
    $probeObserved = (($pc3107 + $pc3108 + $pc8112 + $pc8114) -gt 0)

    $result.pc8120_count = $pc8120
    $result.pc8112_count = $pc8112
    $result.pc8114_count = $pc8114
    $result.verdict_counts = Get-Phase4FieldCounts $appended 'verdict'
    $result.pc3107_count = $pc3107
    $result.pc3108_count = $pc3108
    $result.pc3109_count = $pc3109
    $result.probe_failure_observed = $probeObserved
    $result.pc8120_messages = @(Get-Phase4CodeMessages $appended 'PC-8120' 10)
    $result.status_exit = $status.exit
    $result.app_alive_at_end = (Test-Phase4ProcessAlive $trayProc)
    $result.tunnel = $info

    if ($pc8120 -ne 0) { $result.errors += ('unexpected PC-8120 count=' + $pc8120) }
    if ($status.exit -ne 0 -or -not $info.connected) { $result.errors += ('tunnel not connected at end: status=' + $status.exit + ' connected=' + $info.connected) }
    if (-not $probeObserved) { $result.errors += 'no public-IP probe failure was logged while the firewall rule was active' }
    if (-not $result.app_alive_at_end) { $result.errors += 'tray app exited during the idle window' }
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
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test2' -Data $result
    Write-Host ('phase4 test2 status=' + $result.status + ' idle_sec=' + $result.idle_elapsed_sec + ' pc8120=' + $result.pc8120_count + ' result=' + (Mask-Phase4Value $path))
}
if ($result.status -eq 'passed') { exit 0 } else { exit 1 }
