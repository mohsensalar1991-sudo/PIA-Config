# Phase 4 test 3: detached tunnel, healthy idle for 10 minutes, verify the watchdog liveness
# check does not clean up and summarize PC-8240 ticks. Runs as the elevated logged-in user
# (DPAPI user scope), with no tray app running. ASCII only.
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

if ($DryRun) {
    $dry = [ordered]@{
        test_id = 'test3'
        dry_run = $true
        status = 'passed'
        started_at_utc = $started
        region = $Region
        idle_sec = $IdleSec
        safety_timeout_sec = $SafetyTimeoutSec
        preflight = (Get-Phase4EnvironmentInfo)
        planned_steps = @(
            'Assert elevated non-SYSTEM user and stored DPAPI login; ensure no tray app is running',
            'Stop pre-existing PiaConfig tray leftovers, clean tunnel leftovers and PiaTest* rules',
            'Register SYSTEM safety task PiaTest-SafetySentinel before connecting',
            'Connect via CLI (detached intent), verify DetachedIntentional lease and PIAConfigTunnelWatchdog task',
            'Sleep idle_sec (600s) with the healthy tunnel untouched',
            'Verify no PC-8241/PC-8214/PC-8215 cleanup, tunnel still up, summarize PC-8240 ticks',
            'Restore in finally: disconnect, remove PiaTest* rules, stop safety task'
        )
        not_run_in_dry_run = @('Real detached tunnel and 10-minute idle window', 'Real watchdog PC-8240 ticks')
    }
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test3' -Data $dry
    Write-Host ('[DRY-RUN] test3 ok -> ' + (Mask-Phase4Value $path))
    exit 0
}

$result = [ordered]@{
    test_id = 'test3'
    dry_run = $false
    started_at_utc = $started
    finished_at_utc = ''
    status = 'failed'
    region = $Region
    idle_sec = $IdleSec
    safety_timeout_sec = $SafetyTimeoutSec
    preflight = $null
    lease_mode = ''
    watchdog_task_present = $false
    tray_apps_running_before = 0
    tray_apps_running_after = 0
    idle_elapsed_sec = 0
    liveness = [ordered]@{}
    pc8241_count = 0
    pc8214_count = 0
    pc8215_count = 0
    no_cleanup = $false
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

    [void](Start-Phase4SafetyTask -RunId $runId -TimeoutSec $SafetyTimeoutSec -ExePath $ExePath -ResultsDir $ResultsDir)

    $result.tray_apps_running_before = @(Get-Phase4TrayProcesses).Count
    if ($result.tray_apps_running_before -ne 0) { throw 'a PiaConfig tray app is running; detached test requires no tray app' }

    $c = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('connect', $Region) -TimeoutSec 120
    if ($c.exit -ne 0) { throw ('connect failed: ' + (Get-Phase4ShortText $c.err)) }

    $leaseMode = ''
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $lease = Get-Phase4LeaseJson
        if ($null -ne $lease) {
            $p = $lease.PSObject.Properties['mode']
            if ($p) { $leaseMode = [string]$p.Value }
        }
        if ($leaseMode) { break }
        Start-Sleep -Milliseconds 500
    }
    $result.lease_mode = $leaseMode
    if ($leaseMode -ine 'DetachedIntentional') { throw ('expected DetachedIntentional lease, got: ' + $leaseMode) }

    $info = Get-Phase4TunnelInfo
    if (-not $info.connected) { throw 'tunnel is not connected after CLI connect' }
    $wdTaskPresent = $false
    & schtasks.exe /query /tn $script:WatchdogTaskName 2>$null | Out-Null
    $wdTaskPresent = ($LASTEXITCODE -eq 0)
    $result.watchdog_task_present = $wdTaskPresent
    if (-not $wdTaskPresent) { throw 'PIAConfigTunnelWatchdog scheduled task is missing' }

    $logBefore = Get-Phase4LogText
    $idleStart = Get-Date
    Start-Sleep -Seconds $IdleSec
    $result.idle_elapsed_sec = [Math]::Round(((Get-Date) - $idleStart).TotalSeconds, 1)

    $appended = Get-Phase4AppendedLog $logBefore
    $summary = Get-Phase4LivenessSummary $appended
    $pc8214 = Get-Phase4CodeCount $appended 'PC-8214'
    $pc8215 = Get-Phase4CodeCount $appended 'PC-8215'
    $status = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('status') -TimeoutSec 30
    $infoEnd = Get-Phase4TunnelInfo
    $trayAfter = @(Get-Phase4TrayProcesses).Count

    $result.liveness = $summary
    $result.pc8241_count = [int]$summary.pc8241_count
    $result.pc8214_count = $pc8214
    $result.pc8215_count = $pc8215
    $result.status_exit = $status.exit
    $result.tunnel = $infoEnd
    $result.tray_apps_running_after = $trayAfter
    $noCleanup = (([int]$summary.pc8241_count -eq 0) -and ($pc8214 -eq 0) -and ($pc8215 -eq 0) -and
                  $infoEnd.service_running -and $infoEnd.adapter_up -and $infoEnd.state_exists -and
                  $infoEnd.lease_exists -and ($infoEnd.lease_mode -ieq 'DetachedIntentional') -and ($status.exit -eq 0))
    $result.no_cleanup = $noCleanup

    if (-not $noCleanup) { $result.errors += 'unexpected cleanup or tunnel state change during healthy detached idle window' }
    if ([int]$summary.pc8240_count -lt 2) { $result.errors += ('watchdog liveness PC-8240 ticks were not observed (count=' + $summary.pc8240_count + ')') }
    if ($trayAfter -ne 0) { $result.errors += 'a tray app appeared during detached test' }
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
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test3' -Data $result
    Write-Host ('phase4 test3 status=' + $result.status + ' pc8240=' + $result.liveness.pc8240_count + ' pc8241=' + $result.pc8241_count + ' result=' + (Mask-Phase4Value $path))
}
if ($result.status -eq 'passed') { exit 0 } else { exit 1 }
