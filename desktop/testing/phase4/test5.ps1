# Phase 4 test 5: detached tunnel, block UDP only to the tunnel endpoint for PiaConfig.exe,
# verify watchdog detects the dead server (PC-8241) and cleanup restores the internet.
# Safety task timeout is capped at 360 seconds. Runs as the elevated logged-in user (DPAPI user
# scope), with no tray app running. ASCII only.
param(
    [switch]$DryRun,
    [string]$ResultsDir = 'C:\PiaTest\results',
    [string]$ExePath = '',
    [string]$Region = 'us_california',
    [int]$MaxWaitSec = 300,
    [int]$SafetyTimeoutSec = 360
)

$ErrorActionPreference = 'Stop'
$script:Phase4Dir = $PSScriptRoot
. (Join-Path $PSScriptRoot 'phase4-common.ps1')
if (-not $ExePath) { $ExePath = $script:PiaConfigExeDefault }

$runId = [guid]::NewGuid().ToString('N')
$started = Get-Phase4UtcIso
$ruleName = 'PiaTest-Block-Udp-Endpoint'

if ($SafetyTimeoutSec -lt 60 -or $SafetyTimeoutSec -gt 360) {
    throw 'test5 SafetyTimeoutSec must be between 60 and 360 seconds'
}
if ($MaxWaitSec -lt 30 -or $MaxWaitSec -gt ($SafetyTimeoutSec - 10)) {
    throw 'test5 MaxWaitSec must be between 30 and SafetyTimeoutSec-10 seconds'
}

if ($DryRun) {
    $dry = [ordered]@{
        test_id = 'test5'
        dry_run = $true
        status = 'passed'
        started_at_utc = $started
        region = $Region
        max_wait_sec = $MaxWaitSec
        safety_timeout_sec = $SafetyTimeoutSec
        preflight = (Get-Phase4EnvironmentInfo)
        planned_steps = @(
            'Assert elevated non-SYSTEM user and stored DPAPI login; ensure no tray app is running',
            'Clean pre-existing PiaConfig tray/tunnel leftovers and PiaTest* rules',
            'Register SYSTEM safety task PiaTest-SafetySentinel with delay <= 360s before connecting',
            'Connect via CLI (detached intent), verify DetachedIntentional lease and endpoint',
            'Create PiaTest-Block-Udp-Endpoint: outbound block UDP to endpoint IP for PiaConfig.exe only',
            'Wait for PC-8241 dead-server detection and watchdog cleanup (PC-8214)',
            'Verify no tunnel/state/lease remains, default route exists, and direct HTTP works',
            'Restore in finally: remove PiaTest* rules, disconnect if needed, stop safety task'
        )
        not_run_in_dry_run = @('Real detached dead-server detection (~3-4 min watchdog ticks)', 'Real internet restoration after cleanup')
    }
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test5' -Data $dry
    Write-Host ('[DRY-RUN] test5 ok -> ' + (Mask-Phase4Value $path))
    exit 0
}

$overallStart = Get-Date
$result = [ordered]@{
    test_id = 'test5'
    dry_run = $false
    started_at_utc = $started
    finished_at_utc = ''
    status = 'failed'
    region = $Region
    max_wait_sec = $MaxWaitSec
    safety_timeout_sec = $SafetyTimeoutSec
    firewall_rule = $ruleName
    firewall_rule_installed = $false
    preflight = $null
    lease_mode = ''
    tray_apps_running_before = 0
    pc8241_present = $false
    pc8241_elapsed_sec = $null
    pc8214_count = 0
    pc8215_count = 0
    pc8241_messages = @()
    liveness = [ordered]@{}
    status_exit = -1
    tunnel = $null
    default_route_present = $false
    direct_http_probes = [ordered]@{}
    direct_http_ok = $false
    internet_restored = $false
    cleanup_observed_elapsed_sec = $null
    total_elapsed_sec = 0
    safety_task_fired = $false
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
    $deadlineLease = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadlineLease) {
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
    $infoStart = Get-Phase4TunnelInfo
    if (-not $infoStart.connected) { throw 'tunnel is not connected after CLI connect' }

    $endpointIp = Get-Phase4EndpointIp
    if (-not (Test-Phase4Ipv4 $endpointIp)) { throw 'could not determine tunnel endpoint IPv4 from state/lease' }

    New-NetFirewallRule -Name $ruleName -DisplayName $ruleName -Direction Outbound -Action Block -Protocol UDP -RemoteAddress $endpointIp -Program $ExePath -Profile Any -Enabled $true | Out-Null
    $ruleFound = @(Get-Phase4PiaTestFirewallRules | Where-Object { [string]$_.Name -eq $ruleName })
    $result.firewall_rule_installed = ($ruleFound.Count -gt 0)
    if (-not $result.firewall_rule_installed) { throw 'firewall rule PiaTest-Block-Udp-Endpoint was not created' }

    $logBefore = Get-Phase4LogText
    $blockStart = Get-Date
    $pc8241Seen = $false
    $pc8241Elapsed = $null
    $cleanupDone = $false
    $cleanupElapsed = $null
    $appendedFinal = ''

    $pollEnd = (Get-Date).AddSeconds($MaxWaitSec)
    while ((Get-Date) -lt $pollEnd) {
        $appended = Get-Phase4AppendedLog $logBefore
        $nowElapsed = [Math]::Round(((Get-Date) - $blockStart).TotalSeconds, 1)
        if (-not $pc8241Seen -and [regex]::IsMatch($appended, '\[PC-8241\]')) {
            $pc8241Seen = $true
            $pc8241Elapsed = $nowElapsed
        }
        $info = Get-Phase4TunnelInfo
        $gone = ((-not $info.service_exists) -and (-not $info.adapter_exists) -and (-not $info.state_exists) -and (-not $info.lease_exists))
        if ($gone) {
            $cleanupDone = $true
            $cleanupElapsed = $nowElapsed
            $appendedFinal = $appended
            break
        }
        Start-Sleep -Seconds 5
    }
    if (-not $appendedFinal) { $appendedFinal = Get-Phase4AppendedLog $logBefore }

    if ($cleanupDone) { Start-Sleep -Seconds 2 }
    $status = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('status') -TimeoutSec 30
    $infoEnd = Get-Phase4TunnelInfo
    $defaultRoute = Test-Phase4DefaultRouteExists
    $httpProbes = Test-Phase4DirectHttp
    $directHttpOk = ([bool]$httpProbes.neverssl -or [bool]$httpProbes.cloudflare)
    $summary = Get-Phase4LivenessSummary $appendedFinal
    $pc8214 = Get-Phase4CodeCount $appendedFinal 'PC-8214'
    $pc8215 = Get-Phase4CodeCount $appendedFinal 'PC-8215'

    $result.pc8241_present = ($pc8241Seen -or ([int]$summary.pc8241_count -gt 0))
    $result.pc8241_elapsed_sec = $pc8241Elapsed
    $result.pc8214_count = $pc8214
    $result.pc8215_count = $pc8215
    $result.pc8241_messages = @(Get-Phase4CodeMessages $appendedFinal 'PC-8241' 5)
    $result.liveness = $summary
    $result.status_exit = $status.exit
    $result.tunnel = $infoEnd
    $result.default_route_present = $defaultRoute
    $result.direct_http_probes = $httpProbes
    $result.direct_http_ok = $directHttpOk
    $result.cleanup_observed_elapsed_sec = $cleanupElapsed
    $result.total_elapsed_sec = [Math]::Round(((Get-Date) - $overallStart).TotalSeconds, 1)
    $internetRestored = (($status.exit -eq 2) -and (-not $infoEnd.service_exists) -and (-not $infoEnd.adapter_exists) -and
                          (-not $infoEnd.state_exists) -and (-not $infoEnd.lease_exists) -and $defaultRoute -and $directHttpOk)
    $result.internet_restored = $internetRestored

    if (-not $result.pc8241_present) { $result.errors += 'PC-8241 dead-server detection was not observed' }
    if (-not $cleanupDone) { $result.errors += 'watchdog cleanup did not complete before the wait limit' }
    if ($pc8214 -lt 1) { $result.errors += 'PC-8214 watchdog cleanup complete log was not observed' }
    if ($pc8215 -gt 0) { $result.errors += ('PC-8215 incomplete cleanup was observed count=' + $pc8215) }
    if (-not $internetRestored) { $result.errors += 'internet was not confirmed restored after cleanup' }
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
    $safetyLog = Join-Path $ResultsDir 'phase4-safety.log'
    if (Test-Path -LiteralPath $safetyLog) {
        try {
            $safetyText = [IO.File]::ReadAllText($safetyLog)
            if ($safetyText -and ($safetyText -like ('*firing run=' + $runId + '*'))) { $result.safety_task_fired = $true }
        } catch { }
    }
    $result.total_elapsed_sec = [Math]::Round(((Get-Date) - $overallStart).TotalSeconds, 1)
    $result.finished_at_utc = Get-Phase4UtcIso
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test5' -Data $result
    Write-Host ('phase4 test5 status=' + $result.status + ' pc8241=' + $result.pc8241_present + ' internet=' + $result.internet_restored + ' result=' + (Mask-Phase4Value $path))
}
if ($result.status -eq 'passed') { exit 0 } else { exit 1 }
