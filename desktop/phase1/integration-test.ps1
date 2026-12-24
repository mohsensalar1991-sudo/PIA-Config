# Phase 1 integration test: real PIA login + connect/disconnect cycles on a Windows
# runner, protected by a SYSTEM watchdog task before every test tunnel. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$PublishDir,
    [Parameter(Mandatory = $true)][string]$ResultsPath,
    [string]$Region = 'us_california'
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PublishDir 'PiaConfig.exe'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$testsExe = Join-Path $repoRoot 'desktop\tests\PiaConfig.Tests\bin\Release\net10.0-windows\PiaConfig.Tests.exe'
$watchdog = Join-Path (Split-Path -Parent $PSScriptRoot) 'phase0\watchdog.ps1'
$taskName = 'PIAConfigPhase1Watchdog'
$dummyName = 'PIAConfigPhase1Dummy'
$fwRule = 'PIAConfigPhase1Block1338'
$tempRoot = $env:RUNNER_TEMP
if (-not $tempRoot) { $tempRoot = $env:TEMP }
$workLog = Join-Path $tempRoot 'phase1-watchdog.log'

$res = [ordered]@{
    phase1 = [ordered]@{
        status = 'failed'
        started_at = (Get-Date).ToUniversalTime().ToString('o')
        region = $Region
        watchdog_self_test = [ordered]@{ ran = $false; removed_dummy = $false; other_service_untouched = $false }
        login_ok = $false
        basic_connect = $false
        basic_exit_ip = ''
        speed_test = $false
        servers_command = $false
        serverlist_cache = $false
        basic_ip_before = ''
        cycles_requested = 20
        cycles_passed = 0
        cycles_failed_at = 0
        dead_endpoint_test = $false
        forced_kill_test = $false
        reconnect_after_kill_test = $false
        secret_leak_check = $false
        final_clean = $false
        errors = @()
    }
}

function Write-Results {
    $json = $res | ConvertTo-Json -Depth 8
    $dir = Split-Path -Parent $ResultsPath
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($ResultsPath, $json, (New-Object System.Text.UTF8Encoding($false)))
}

function New-AppProcess([string[]]$AppArgs, [string]$StdInText = $null) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $psi.CreateNoWindow = $true
    foreach ($a in $AppArgs) { $psi.ArgumentList.Add($a) }
    $p = [System.Diagnostics.Process]::Start($psi)
    if ($null -ne $StdInText) { $p.StandardInput.Write($StdInText) }
    $p.StandardInput.Close()
    return $p
}

function Read-AppResult($p, [int]$TimeoutMin = 2) {
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutMin * 60000)) {
        try { $p.Kill($true) } catch { }
    }
    $p.WaitForExit()
    return [pscustomobject]@{ exit = $p.ExitCode; out = $outTask.Result; err = $errTask.Result }
}

function Invoke-App([string[]]$AppArgs, [string]$StdInText = $null, [int]$TimeoutMin = 2) {
    $p = New-AppProcess $AppArgs $StdInText
    return Read-AppResult $p $TimeoutMin
}

function Get-Diag {
    $r = Invoke-App @('diagnose')
    if ($r.exit -ne 0) { throw ('diagnose failed exit=' + $r.exit) }
    return ($r.out | ConvertFrom-Json)
}

function Get-ExtIp {
    for ($i = 0; $i -lt 5; $i++) {
        $o = & curl.exe -sS --max-time 8 https://api.ipify.org 2>$null
        if ($LASTEXITCODE -eq 0 -and $o) {
            $s = ($o | Out-String).Trim()
            if ($s) { return $s }
        }
        Start-Sleep -Seconds 1
    }
    return ''
}

function Test-NoTunnel {
    $svc = Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue
    if ($svc) { return $false }
    $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1
    if ($ad) { return $false }
    return $true
}

function Start-Watchdog([int]$DelaySec = 60) {
    $action = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $watchdog + '" -DelaySec ' + $DelaySec + ' -Pattern "PIAConfig*" -LogPath "' + $workLog + '"'
    & schtasks.exe /create /tn $taskName /tr $action /sc ONCE /st 00:00 /sd 12/31/2099 /ru SYSTEM /rl HIGHEST /f | Out-Null
    & schtasks.exe /run /tn $taskName | Out-Null
}

function Stop-Watchdog {
    & schtasks.exe /delete /tn $taskName /f 2>$null | Out-Null
    try {
        Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
            Where-Object { $_.CommandLine -and $_.CommandLine -like '*watchdog.ps1*' } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    } catch { }
}

function Remove-FirewallRule {
    try { Remove-NetFirewallRule -DisplayName $fwRule -ErrorAction SilentlyContinue | Out-Null } catch { }
}

function Short-Text([string]$s) {
    if (-not $s) { return '' }
    $t = ($s -replace '\s+', ' ').Trim()
    if ($t.Length -gt 300) { $t = $t.Substring(0, 300) }
    return $t
}

$exp = $res.phase1
try {
    if (-not (Test-Path -LiteralPath $exe)) { throw ('missing executable: ' + $exe) }
    if (-not $env:PIA_USER -or -not $env:PIA_PASS) { throw 'PIA_USER / PIA_PASS secrets are not set' }

    # ---- watchdog self-test without a real tunnel
    try {
        & sc.exe delete $dummyName 2>$null | Out-Null
        New-Service -Name $dummyName -BinaryPathName 'cmd.exe /c ping -n 120 127.0.0.1' -StartupType Manual | Out-Null
        $dummyBefore = [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue)
        $dnsBefore = [bool](Get-Service -Name 'Dnscache' -ErrorAction SilentlyContinue)
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $watchdog -DelaySec 3 -Pattern $dummyName -LogPath $workLog
        Start-Sleep -Seconds 2
        $dummyAfter = [bool](Get-Service -Name $dummyName -ErrorAction SilentlyContinue)
        $dnsAfter = [bool](Get-Service -Name 'Dnscache' -ErrorAction SilentlyContinue)
        $exp.watchdog_self_test.ran = $true
        $exp.watchdog_self_test.removed_dummy = ($dummyBefore -and -not $dummyAfter)
        $exp.watchdog_self_test.other_service_untouched = ($dnsBefore -and $dnsAfter)
        if (-not $exp.watchdog_self_test.removed_dummy) { throw 'watchdog self-test did not remove the dummy service' }
    } finally {
        & sc.exe delete $dummyName 2>$null | Out-Null
    }

    # ---- login (stdin: username line, password line; never printed)
    $r = Invoke-App @('login') ($env:PIA_USER + "`n" + $env:PIA_PASS + "`n")
    if ($r.exit -ne 0) { throw ('login failed: ' + (Short-Text $r.err)) }
    $exp.login_ok = $true

    $ip0 = Get-ExtIp
    if (-not $ip0) { throw 'could not determine the baseline public IP' }
    $exp.basic_ip_before = $ip0

    # ---- servers command and server list cache with metadata
    $sv = Invoke-App @('servers')
    if ($sv.exit -ne 0) { throw ('servers command failed: ' + (Short-Text ($sv.err + ' ' + $sv.out))) }
    if ($sv.out -notmatch 'AWG regions:') { throw 'servers command output missing AWG regions line' }
    $exp.servers_command = $true
    $cachePath = Join-Path $env:ProgramData 'PiaConfig\serverlist-v7.json'
    $metaPath = $cachePath + '.meta.json'
    if (-not (Test-Path -LiteralPath $cachePath) -or -not (Test-Path -LiteralPath $metaPath)) {
        throw 'serverlist cache or cache metadata file missing'
    }
    $exp.serverlist_cache = $true

    # ---- basic connect/status/disconnect
    Start-Watchdog 60
    $r = Invoke-App @('connect', $Region) -TimeoutMin 3
    if ($r.exit -ne 0) { throw ('basic connect failed: ' + (Short-Text ($r.err + ' ' + $r.out))) }
    $s = Invoke-App @('status')
    if ($s.exit -ne 0) { throw ('status after connect did not report connected: ' + (Short-Text $s.out)) }
    $diag = Get-Diag
    if (-not $diag.service.exists) { throw 'diagnose after connect: service missing' }
    if (-not $diag.adapter -or $diag.adapter.name -ne 'PIAConfigTunnel') { throw 'diagnose after connect: adapter missing' }
    if ($diag.state.status -ne 'connected') { throw 'diagnose after connect: state not connected' }
    if (-not $diag.publicIp -or $diag.publicIp -eq $ip0) { throw 'diagnose after connect: public IP did not change' }
    $exp.basic_exit_ip = [string]$diag.publicIp

    # ---- speed test on the connected tunnel (selected server = the connected one)
    if (-not (Test-Path -LiteralPath $testsExe)) { Stop-Watchdog; throw ('speed test: missing test executable ' + $testsExe) }
    $speedResultPath = Join-Path (Split-Path -Parent $ResultsPath) 'speed.json'
    $env:PIACONFIG_RUN_SPEED_INTEGRATION = '1'
    $env:PIACONFIG_SPEED_RESULT_PATH = $speedResultPath
    $env:PIACONFIG_TEST_SPEED_BYTES = '2000000'
    try {
        $speedOut = & $testsExe 2>&1
        $speedCode = $LASTEXITCODE
    } finally {
        Remove-Item Env:PIACONFIG_RUN_SPEED_INTEGRATION, Env:PIACONFIG_SPEED_RESULT_PATH, Env:PIACONFIG_TEST_SPEED_BYTES -ErrorAction SilentlyContinue
    }
    if ($speedCode -ne 0) { Stop-Watchdog; throw ('speed test failed: ' + (Short-Text (($speedOut | Out-String)))) }
    $exp.speed_test = $true

    $d = Invoke-App @('disconnect')
    Stop-Watchdog
    if ($d.exit -ne 0) { throw ('basic disconnect failed: ' + (Short-Text ($d.err + ' ' + $d.out))) }
    $s2 = Invoke-App @('status')
    if ($s2.exit -ne 2) { throw ('status after disconnect = ' + $s2.exit + ' (expected 2)') }
    if (-not (Test-NoTunnel)) { throw 'basic disconnect left a service or adapter' }
    if ((Get-ExtIp) -ne $ip0) { throw 'basic disconnect did not restore the public IP' }
    $exp.basic_connect = $true

    # ---- 20 connect/disconnect cycles
    for ($i = 1; $i -le $exp.cycles_requested; $i++) {
        Start-Watchdog 60
        $c = Invoke-App @('connect', $Region) -TimeoutMin 3
        if ($c.exit -ne 0) {
            Stop-Watchdog
            $exp.cycles_failed_at = $i
            throw ('cycle ' + $i + ' connect failed: ' + (Short-Text ($c.err + ' ' + $c.out)))
        }
        $st = Invoke-App @('status')
        if ($st.exit -ne 0) {
            Stop-Watchdog
            $exp.cycles_failed_at = $i
            throw ('cycle ' + $i + ' status not connected')
        }
        $dc = Invoke-App @('disconnect')
        Stop-Watchdog
        if ($dc.exit -ne 0) {
            $exp.cycles_failed_at = $i
            throw ('cycle ' + $i + ' disconnect failed: ' + (Short-Text ($dc.err + ' ' + $dc.out)))
        }
        $st2 = Invoke-App @('status')
        if ($st2.exit -ne 2) {
            $exp.cycles_failed_at = $i
            throw ('cycle ' + $i + ' status after disconnect = ' + $st2.exit)
        }
        if (-not (Test-NoTunnel)) {
            $exp.cycles_failed_at = $i
            throw ('cycle ' + $i + ' left a service or adapter')
        }
        if ((Get-ExtIp) -ne $ip0) {
            $exp.cycles_failed_at = $i
            throw ('cycle ' + $i + ' did not restore the public IP')
        }
        $exp.cycles_passed = $i
    }

    # ---- dead endpoint: override the peer endpoint to TEST-NET-1 so no handshake can complete;
    # the tunnel must fail, be removed completely and internet must return
    $env:PIACONFIG_TEST_ENDPOINT_OVERRIDE = '192.0.2.1:1338'
    Start-Watchdog 60
    $dead = Invoke-App @('connect', $Region) -TimeoutMin 4
    Remove-Item Env:PIACONFIG_TEST_ENDPOINT_OVERRIDE -ErrorAction SilentlyContinue
    Stop-Watchdog
    if ($dead.exit -eq 0) { throw 'dead endpoint connect unexpectedly succeeded' }
    $dd = Invoke-App @('disconnect')
    if ($dd.exit -ne 0) { throw ('disconnect after dead endpoint failed: ' + (Short-Text ($dd.err + ' ' + $dd.out))) }
    if (-not (Test-NoTunnel)) { throw 'dead endpoint test left a service or adapter' }
    if ((Get-ExtIp) -ne $ip0) { throw 'dead endpoint test did not restore the public IP' }
    $exp.dead_endpoint_test = $true

    # ---- forced kill during connect, then recovery with disconnect
    Start-Watchdog 60
    $p = New-AppProcess @('connect', $Region)
    $seen = $false
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 500
        if ((Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue) -and
            (@(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1)) {
            $seen = $true
            break
        }
        if ($p.HasExited) { break }
    }
    if (-not $p.HasExited) { try { $p.Kill() } catch { } }
    if (-not $seen) { Stop-Watchdog; throw 'forced kill test: tunnel service/adapter never appeared' }
    Start-Sleep -Milliseconds 500
    $kd = Invoke-App @('disconnect') -TimeoutMin 2
    Stop-Watchdog
    if ($kd.exit -ne 0) { throw ('recovery disconnect after kill failed: ' + (Short-Text ($kd.err + ' ' + $kd.out))) }
    if (-not (Test-NoTunnel)) { throw 'forced kill recovery left a service or adapter' }
    if ((Get-ExtIp) -ne $ip0) { throw 'forced kill recovery did not restore the public IP' }
    $exp.forced_kill_test = $true

    # ---- forced kill during connect, then a new connect must recover and connect
    Start-Watchdog 60
    $p2 = New-AppProcess @('connect', $Region)
    $seen2 = $false
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 500
        if ((Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue) -and
            (@(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1)) {
            $seen2 = $true
            break
        }
        if ($p2.HasExited) { break }
    }
    if (-not $p2.HasExited) { try { $p2.Kill() } catch { } }
    if (-not $seen2) { Stop-Watchdog; throw 'reconnect-after-kill test: tunnel service/adapter never appeared' }
    Start-Sleep -Milliseconds 500
    $rc = Invoke-App @('connect', $Region) -TimeoutMin 3
    if ($rc.exit -ne 0) { Stop-Watchdog; throw ('connect after kill failed: ' + (Short-Text ($rc.err + ' ' + $rc.out))) }
    $rst = Invoke-App @('status')
    if ($rst.exit -ne 0) { Stop-Watchdog; throw 'status after reconnect not connected' }
    $rd = Invoke-App @('disconnect')
    Stop-Watchdog
    if ($rd.exit -ne 0) { throw ('disconnect after reconnect failed: ' + (Short-Text ($rd.err + ' ' + $rd.out))) }
    if (-not (Test-NoTunnel)) { throw 'reconnect-after-kill test left a service or adapter' }
    if ((Get-ExtIp) -ne $ip0) { throw 'reconnect-after-kill test did not restore the public IP' }
    $exp.reconnect_after_kill_test = $true

    # ---- secret / leftover checks
    $dataDir = Join-Path $env:ProgramData 'PiaConfig'
    $leak = $false
    $logDir = Join-Path $dataDir 'logs'
    if (Test-Path -LiteralPath $logDir) {
        foreach ($f in Get-ChildItem -LiteralPath $logDir -File -ErrorAction SilentlyContinue) {
            $txt = [IO.File]::ReadAllText($f.FullName)
            if ($env:PIA_PASS -and $txt.Contains($env:PIA_PASS)) { $leak = $true }
        }
    }
    $credFile = Join-Path $dataDir 'credentials.dat'
    if (Test-Path -LiteralPath $credFile) {
        $raw = [IO.File]::ReadAllText($credFile)
        if ($env:PIA_PASS -and $raw.Contains($env:PIA_PASS)) { $leak = $true }
    }
    if (Test-Path -LiteralPath (Join-Path $dataDir 'session.conf')) { $leak = $true }
    if (Test-Path -LiteralPath (Join-Path $dataDir 'state.json')) { $leak = $true }
    $diagOut = (Invoke-App @('diagnose')).out
    if ($diagOut -match 'PrivateKey' -or $diagOut -match 'pt=') { $leak = $true }
    $exp.secret_leak_check = (-not $leak)

    # ---- final clean check
    $fd = Invoke-App @('disconnect')
    if ($fd.exit -ne 0) { throw 'final disconnect failed' }
    if (-not (Test-NoTunnel)) { throw 'final state is not clean' }
    if ((Get-ExtIp) -ne $ip0) { throw 'final public IP is not restored' }
    $exp.final_clean = $true

    $allOk = $exp.login_ok -and $exp.servers_command -and $exp.serverlist_cache -and $exp.basic_connect -and $exp.speed_test -and ($exp.cycles_passed -eq $exp.cycles_requested) -and
             $exp.dead_endpoint_test -and $exp.forced_kill_test -and $exp.reconnect_after_kill_test -and
             $exp.secret_leak_check -and $exp.final_clean
    if ($allOk) { $exp.status = 'passed' } else { $exp.status = 'failed' }
} catch {
    $exp.errors += $_.Exception.Message
    $exp.status = 'failed'
} finally {
    Stop-Watchdog
    Remove-Item Env:PIACONFIG_TEST_ENDPOINT_OVERRIDE -ErrorAction SilentlyContinue
    Remove-FirewallRule
    try { $null = Invoke-App @('disconnect') -TimeoutMin 2 } catch { }
    foreach ($sn in @('PIAConfigTunnel')) {
        $svc = Get-Service -Name $sn -ErrorAction SilentlyContinue
        if ($svc) { & sc.exe stop $sn | Out-Null; Start-Sleep -Seconds 2; & sc.exe delete $sn | Out-Null }
    }
    & sc.exe delete $dummyName 2>$null | Out-Null
    Write-Host ('phase1: status=' + $exp.status + ' cycles=' + $exp.cycles_passed + '/' + $exp.cycles_requested)
    Write-Results
}
if ($exp.status -ne 'passed') { exit 1 }
