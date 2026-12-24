# Setup.exe integration test: install, log in with the PIA test account, connect a real tunnel with
# a SYSTEM watchdog, then uninstall while connected (delete data) and verify the service, adapter,
# data, registry entry and internet are cleaned up. Contains no secrets in its output. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$SetupPath,
    [Parameter(Mandatory = $true)][string]$BuildInfoPath,
    [Parameter(Mandatory = $true)][string]$ResultsPath,
    [string]$Region = 'us_california'
)

$ErrorActionPreference = 'Stop'
$setupFull = (Resolve-Path -LiteralPath $SetupPath).Path
$buildInfo = Get-Content -LiteralPath $BuildInfoPath -Raw | ConvertFrom-Json
$version = [string]$buildInfo.version
$installDir = Join-Path $env:ProgramFiles 'PiaConfig'
$dataDir = Join-Path $env:ProgramData 'PiaConfig'
$exe = Join-Path $installDir 'PiaConfig.exe'
$startMenuLnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\PiaConfig.lnk'
$uninstallKeyPath = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$watchdog = Join-Path (Split-Path -Parent $PSScriptRoot) 'phase0\watchdog.ps1'
$taskName = 'PIAConfigSetupWatchdog'
$dummyName = 'PIAConfigSetupDummy'
$tempRoot = $env:RUNNER_TEMP
if (-not $tempRoot) { $tempRoot = $env:TEMP }
$workLog = Join-Path $tempRoot 'setup-watchdog.log'

$res = [ordered]@{
    integration = [ordered]@{
        status = 'failed'
        started_at = (Get-Date).ToUniversalTime().ToString('o')
        region = $Region
        app_version = $version
        setup_sha256 = [string]$buildInfo.setup_sha256
        watchdog_self_test = [ordered]@{ ran = $false; removed_dummy = $false; other_service_untouched = $false }
        install_exit_code = -1
        install_ok = $false
        login_ok = $false
        basic_ip_before = ''
        tunnel_connect = $false
        tunnel_exit_ip = ''
        tunnel_service_and_adapter = $false
        uninstall_exit_code = -1
        uninstall_service_gone = $false
        uninstall_adapter_gone = $false
        uninstall_install_dir_gone = $false
        uninstall_data_dir_gone = $false
        uninstall_registry_gone = $false
        uninstall_shortcut_gone = $false
        uninstall_process_gone = $false
        public_ip_restored = $false
        internet_after_uninstall = $false
        dns_after_uninstall = $false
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

function Invoke-Process([string]$file, [string[]]$arguments, [string]$stdin = $null, [int]$timeoutSec = 120) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $file
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $psi.CreateNoWindow = $true
    foreach ($a in $arguments) { $psi.ArgumentList.Add($a) }
    $p = [System.Diagnostics.Process]::Start($psi)
    if ($null -ne $stdin) { $p.StandardInput.Write($stdin) }
    $p.StandardInput.Close()
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($timeoutSec * 1000)) { try { $p.Kill($true) } catch { } }
    $p.WaitForExit()
    return [pscustomobject]@{ exit = $p.ExitCode; out = $outTask.Result; err = $errTask.Result }
}

function Get-UninstallEntry {
    $items = @(Get-ChildItem -Path $uninstallKeyPath -ErrorAction SilentlyContinue | ForEach-Object { Get-ItemProperty -Path $_.PSPath -ErrorAction SilentlyContinue })
    return $items | Where-Object { $_.DisplayName -eq 'PiaConfig' } | Select-Object -First 1
}

function Test-NoTunnel {
    $svc = Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue
    if ($svc) { return $false }
    $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1
    if ($ad) { return $false }
    return $true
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

function Get-HttpStatus([string]$url) {
    $o = & curl.exe -sS --max-time 12 -o NUL -w '%{http_code}' $url 2>$null
    if ($LASTEXITCODE -ne 0) { return '' }
    return ($o | Out-String).Trim()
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

function Wait-Until([scriptblock]$condition, [int]$timeoutSec) {
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return (& $condition)
}

$exp = $res.integration
try {
    $resultsDir = Split-Path -Parent $ResultsPath
    if ($resultsDir -and -not (Test-Path -LiteralPath $resultsDir)) { New-Item -ItemType Directory -Path $resultsDir -Force | Out-Null }
    if (-not $env:PIA_USER -or -not $env:PIA_PASS) { throw 'PIA_USER / PIA_PASS secrets are not set' }
    if (-not (Test-Path -LiteralPath $setupFull)) { throw 'Setup.exe not found' }
    if (-not (Test-NoTunnel)) { throw 'a tunnel exists before the test' }
    if (Test-Path -LiteralPath $installDir) { throw 'install dir already exists before the test' }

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

    # ---- silent install
    $setupLog = Join-Path (Split-Path -Parent $ResultsPath) 'setup-integration-install.log'
    $r = Invoke-Process $setupFull @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', ('/LOG=' + $setupLog)) $null 240
    $exp.install_exit_code = $r.exit
    if ($r.exit -ne 0) { throw ('Setup.exe failed exit=' + $r.exit) }
    if (-not (Test-Path -LiteralPath $exe)) { throw 'PiaConfig.exe missing after install' }
    if ($null -eq (Get-UninstallEntry)) { throw 'uninstall registry entry missing after install' }
    $exp.install_ok = $true

    # ---- login with stdin (never printed)
    $r = Invoke-Process $exe @('login') ($env:PIA_USER + "`n" + $env:PIA_PASS + "`n") 120
    if ($r.exit -ne 0) { throw ('login failed: exit=' + $r.exit) }
    $exp.login_ok = $true

    $ip0 = Get-ExtIp
    if (-not $ip0) { throw 'could not determine baseline public IP' }
    $exp.basic_ip_before = $ip0

    # ---- real tunnel connect, protected by the watchdog installed before the tunnel
    Start-Watchdog 60
    $r = Invoke-Process $exe @('connect', $Region) $null 220
    if ($r.exit -ne 0) { throw ('connect failed: exit=' + $r.exit + ' ' + (($r.out + ' ' + $r.err) -replace '\s+', ' ')) }
    $exp.tunnel_connect = $true

    $s = Invoke-Process $exe @('status') $null 60
    if ($s.exit -ne 0) { throw ('status after connect failed: exit=' + $s.exit) }
    $statusOut = $s.out
    $hasSvc = $statusOut -match 'Service: PIAConfigTunnel \(Running\)'
    $hasAd = $statusOut -match 'Adapter: PIAConfigTunnel \(Up'
    $exp.tunnel_service_and_adapter = ($hasSvc -and $hasAd)
    if (-not $exp.tunnel_service_and_adapter) { throw 'status does not show the tunnel service and adapter up' }
    $m = [regex]::Match($statusOut, 'Public IP:\s*(\S+)')
    if (-not $m.Success) { throw 'status output did not include the public IP' }
    $exitIp = $m.Groups[1].Value.Trim()
    $exp.tunnel_exit_ip = $exitIp
    if ($exitIp -eq $ip0) { throw 'public IP did not change while connected' }

    # ---- uninstall while connected; a fresh watchdog covers the uninstall window
    Stop-Watchdog
    Start-Watchdog 60
    $unins = Join-Path $installDir 'unins000.exe'
    if (-not (Test-Path -LiteralPath $unins)) { throw 'unins000.exe missing before uninstall' }
    $u = Invoke-Process $unins @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/DELETEDATA=1') $null 220
    $exp.uninstall_exit_code = $u.exit
    $null = Wait-Until { -not (Test-Path -LiteralPath $installDir) } 90
    Stop-Watchdog

    $exp.uninstall_service_gone = -not [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
    $adLeft = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1
    $exp.uninstall_adapter_gone = ($null -eq $adLeft)
    $exp.uninstall_install_dir_gone = -not (Test-Path -LiteralPath $installDir)
    $exp.uninstall_data_dir_gone = -not (Test-Path -LiteralPath $dataDir)
    $exp.uninstall_registry_gone = ($null -eq (Get-UninstallEntry))
    $exp.uninstall_shortcut_gone = -not (Test-Path -LiteralPath $startMenuLnk)
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='PiaConfig.exe'" -ErrorAction SilentlyContinue)
    $exp.uninstall_process_gone = ($procs.Count -eq 0)

    $ip1 = Get-ExtIp
    $exp.public_ip_restored = ($ip1 -eq $ip0)
    $http = Get-HttpStatus 'https://example.com'
    $exp.internet_after_uninstall = ($http -eq '200' -or $http -eq '301' -or $http -eq '302')
    $dnsOk = $false
    try {
        $addrs = [System.Net.Dns]::GetHostAddresses('example.com')
        $dnsOk = ($addrs.Count -gt 0)
    } catch { }
    $exp.dns_after_uninstall = $dnsOk

    $partial = $res | ConvertTo-Json -Depth 8
    $leak = $false
    if ($env:PIA_USER -and $partial.IndexOf([string]$env:PIA_USER, [StringComparison]::Ordinal) -ge 0) { $leak = $true }
    if ($env:PIA_PASS -and $partial.IndexOf([string]$env:PIA_PASS, [StringComparison]::Ordinal) -ge 0) { $leak = $true }
    $exp.secret_leak_check = -not $leak

    $allOk = ($exp.uninstall_exit_code -eq 0) -and $exp.uninstall_service_gone -and $exp.uninstall_adapter_gone -and
             $exp.uninstall_install_dir_gone -and $exp.uninstall_data_dir_gone -and $exp.uninstall_registry_gone -and
             $exp.uninstall_shortcut_gone -and $exp.uninstall_process_gone -and $exp.public_ip_restored -and
             $exp.internet_after_uninstall -and $exp.dns_after_uninstall -and $exp.secret_leak_check
    $exp.final_clean = (Test-NoTunnel) -and (-not (Test-Path -LiteralPath $installDir)) -and (-not (Test-Path -LiteralPath $dataDir))
    if ($allOk -and $exp.final_clean) { $exp.status = 'passed' }
    if ($exp.status -ne 'passed') { $exp.errors += 'one or more uninstall checks failed' }
}
catch {
    $exp.errors += ($_.Exception.Message -replace '\s+', ' ')
    Write-Host ('integration test error: ' + $_.Exception.Message)
    try {
        $logPath = Join-Path (Split-Path -Parent $ResultsPath) 'setup-integration-install.log'
        if (Test-Path -LiteralPath $logPath) {
            Write-Host '--- setup log tail ---'
            Get-Content -LiteralPath $logPath -Tail 20 | ForEach-Object { Write-Host $_ }
        }
    } catch { }
}
finally {
    try { Stop-Watchdog } catch { }
    try {
        Get-CimInstance Win32_Process -Filter "Name='PiaConfig.exe'" -ErrorAction SilentlyContinue |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    } catch { }
    try {
        $unins2 = Join-Path $installDir 'unins000.exe'
        if (Test-Path -LiteralPath $unins2) {
            $null = Invoke-Process $unins2 @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/DELETEDATA=1') $null 120
            $null = Wait-Until { -not (Test-Path -LiteralPath $installDir) } 60
        }
    } catch { }
    try {
        & sc.exe stop PIAConfigTunnel 2>$null | Out-Null
        & sc.exe delete PIAConfigTunnel 2>$null | Out-Null
    } catch { }
    try {
        if ($exp.secret_leak_check -eq $false) { $exp.status = 'failed' }
        Write-Results
    } catch { }
}

if ($res.integration.status -ne 'passed') { exit 1 }
Write-Host 'SETUP INTEGRATION TEST PASSED'
exit 0
