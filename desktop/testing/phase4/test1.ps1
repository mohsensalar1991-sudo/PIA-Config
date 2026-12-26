# Phase 4 test 1: three connect/disconnect cycles and extraction of Checks and
# PC-3105/PC-3107/PC-3108/PC-3109. Runs as the elevated logged-in user (DPAPI user scope).
# ASCII only. Results are sanitized (no IP, no username) under C:\PiaTest\results.
param(
    [switch]$DryRun,
    [string]$ResultsDir = 'C:\PiaTest\results',
    [string]$ExePath = '',
    [string]$Region = 'us_california',
    [int]$Cycles = 3,
    [int]$SafetyTimeoutSec = 420
)

$ErrorActionPreference = 'Stop'
$script:Phase4Dir = $PSScriptRoot
. (Join-Path $PSScriptRoot 'phase4-common.ps1')
if (-not $ExePath) { $ExePath = $script:PiaConfigExeDefault }

$runId = [guid]::NewGuid().ToString('N')
$started = Get-Phase4UtcIso

if ($DryRun) {
    $dry = [ordered]@{
        test_id = 'test1'
        dry_run = $true
        status = 'passed'
        started_at_utc = $started
        region = $Region
        cycles = $Cycles
        safety_timeout_sec = $SafetyTimeoutSec
        preflight = (Get-Phase4EnvironmentInfo)
        planned_steps = @(
            'Assert elevated non-SYSTEM user and stored DPAPI login',
            'Stop pre-existing PiaConfig tray processes, remove PiaTest* rules and clean tunnel leftovers',
            'Register SYSTEM safety task PiaTest-SafetySentinel before connecting',
            'For each cycle: connect <region>, status (expect 0), disconnect, status (expect 2)',
            'Extract Checks line and PC-3105/PC-3107/PC-3108/PC-3109 counts and sanitized messages',
            'Restore in finally: disconnect, remove PiaTest* rules, stop safety task'
        )
        not_run_in_dry_run = @('Real PIA login/connect/disconnect cycles', 'Real app log extraction')
    }
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test1' -Data $dry
    Write-Host ('[DRY-RUN] test1 ok -> ' + (Mask-Phase4Value $path))
    exit 0
}

$result = [ordered]@{
    test_id = 'test1'
    dry_run = $false
    started_at_utc = $started
    finished_at_utc = ''
    status = 'failed'
    region = $Region
    cycles = $Cycles
    safety_timeout_sec = $SafetyTimeoutSec
    preflight = $null
    cycles_result = @()
    totals = [ordered]@{ pc3105 = 0; pc3107 = 0; pc3108 = 0; pc3109 = 0 }
    cycles_passed = 0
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

    $rows = @()
    $passed = 0
    for ($i = 1; $i -le $Cycles; $i++) {
        $logBefore = Get-Phase4LogText
        $c = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('connect', $Region) -TimeoutSec 120
        $checksLine = Get-Phase4ChecksLine $c.out
        $httpOk = ($checksLine -match '(?i)HTTP ok')
        $dnsOk = ($checksLine -match '(?i)DNS ok')
        $st = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('status') -TimeoutSec 30
        $disconnectExit = -1
        $disconnectTimedOut = $false
        $disconnectElapsed = 0
        if ($c.exit -eq 0) {
            $d = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('disconnect') -TimeoutSec 120
            $disconnectExit = $d.exit
            $disconnectTimedOut = $d.timed_out
            $disconnectElapsed = $d.elapsed_sec
        }
        $st2 = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('status') -TimeoutSec 30
        $appended = Get-Phase4AppendedLog $logBefore
        $counts = [ordered]@{
            pc3105 = (Get-Phase4CodeCount $appended 'PC-3105')
            pc3107 = (Get-Phase4CodeCount $appended 'PC-3107')
            pc3108 = (Get-Phase4CodeCount $appended 'PC-3108')
            pc3109 = (Get-Phase4CodeCount $appended 'PC-3109')
        }
        $result.totals['pc3105'] = [int]$result.totals['pc3105'] + [int]$counts['pc3105']
        $result.totals['pc3107'] = [int]$result.totals['pc3107'] + [int]$counts['pc3107']
        $result.totals['pc3108'] = [int]$result.totals['pc3108'] + [int]$counts['pc3108']
        $result.totals['pc3109'] = [int]$result.totals['pc3109'] + [int]$counts['pc3109']
        $clean = Test-Phase4NoTunnel
        $row = [ordered]@{
            cycle = $i
            connect_exit = $c.exit
            connect_timed_out = $c.timed_out
            connect_elapsed_sec = $c.elapsed_sec
            checks_line = (Mask-Phase4Value $checksLine)
            checks_http_ok = $httpOk
            checks_dns_ok = $dnsOk
            status_connected_exit = $st.exit
            disconnect_exit = $disconnectExit
            disconnect_timed_out = $disconnectTimedOut
            disconnect_elapsed_sec = $disconnectElapsed
            status_after_disconnect_exit = $st2.exit
            tunnel_clean_after_disconnect = $clean
            log_counts = $counts
            pc3105_messages = @(Get-Phase4CodeMessages $appended 'PC-3105' 10)
            pc3107_messages = @(Get-Phase4CodeMessages $appended 'PC-3107' 10)
            pc3108_messages = @(Get-Phase4CodeMessages $appended 'PC-3108' 10)
            pc3109_messages = @(Get-Phase4CodeMessages $appended 'PC-3109' 10)
        }
        if ($c.exit -ne 0) {
            $row.connect_error = (Get-Phase4ShortText ($c.err + ' ' + $c.out))
        }
        $rows += $row
        if ($c.exit -eq 0 -and $st.exit -eq 0 -and $disconnectExit -eq 0 -and $st2.exit -eq 2 -and $clean -and $checksLine) {
            $passed++
        } else {
            $result.errors += ('cycle ' + $i + ' failed: connect=' + $c.exit + ' status=' + $st.exit + ' disconnect=' + $disconnectExit + ' status_after=' + $st2.exit + ' clean=' + $clean + ' checks=' + [bool]$checksLine)
        }
    }
    $result.cycles_result = $rows
    $result.cycles_passed = $passed
    if ($passed -eq $Cycles) { $result.status = 'passed' } else { $result.status = 'failed' }
} catch {
    $result.errors += (Mask-Phase4Value $_.Exception.Message)
    $result.status = 'failed'
} finally {
    $result.cleanup = Invoke-Phase4Restore -ExePath $ExePath -ResultsDir $ResultsDir -RunId $runId -TrayProcess $trayProc
    if (-not $result.cleanup.no_tunnel -or -not $result.cleanup.service_gone -or -not $result.cleanup.adapter_gone) {
        if ($result.status -eq 'passed') { $result.status = 'failed' }
        $result.errors += 'final cleanup left PIAConfigTunnel resources'
    }
    $result.finished_at_utc = Get-Phase4UtcIso
    $path = Write-Phase4Result -ResultsDir $ResultsDir -TestId 'test1' -Data $result
    Write-Host ('phase4 test1 status=' + $result.status + ' cycles=' + $result.cycles_passed + '/' + $Cycles + ' result=' + (Mask-Phase4Value $path))
}
if ($result.status -eq 'passed') { exit 0 } else { exit 1 }
