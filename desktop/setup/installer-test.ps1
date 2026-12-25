# Setup.exe smoke test on a clean Windows runner: install, verify files/registry/shortcuts,
# verify the installed app runs without prerequisites, then uninstall with keep-data and
# delete-data paths. No credentials are used. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$SetupPath,
    [Parameter(Mandatory = $true)][string]$BuildInfoPath,
    [Parameter(Mandatory = $true)][string]$ResultsPath
)

$ErrorActionPreference = 'Stop'
$setupFull = (Resolve-Path -LiteralPath $SetupPath).Path
$buildInfo = Get-Content -LiteralPath $BuildInfoPath -Raw | ConvertFrom-Json
$version = [string]$buildInfo.version
$expectedSetupSha = [string]$buildInfo.setup_sha256
$expectedBinHashes = $buildInfo.binary_sha256
$installDir = Join-Path $env:ProgramFiles 'PiaConfig'
$dataDir = Join-Path $env:ProgramData 'PiaConfig'
$startMenuLnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\PiaConfig.lnk'
$desktopLnk = Join-Path $env:PUBLIC 'Desktop\PiaConfig.lnk'
$uninstallKeyPath = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall'

$res = [ordered]@{
    smoke = [ordered]@{
        status = 'failed'
        started_at = (Get-Date).ToUniversalTime().ToString('o')
        setup_version = $version
        setup_sha256 = $expectedSetupSha
        setup_size_bytes = 0
        clean_environment = $false
        install_exit_code = -1
        files_installed = $false
        binary_hashes_match = $false
        version_info_ok = $false
        uninstall_registry_ok = $false
        start_menu_shortcut = $false
        desktop_shortcut_absent = $false
        no_builder_account_info = $false
        no_secret_files = $false
        no_pdb_files = $false
        diagnose_ok = $false
        diagnose_version = ''
        runs_without_dotnet = $false
        status_disconnected_exit2 = $false
        tray_startup_ok = $false
        uninstall_keep_data = $false
        upgrade_only_watchdog_state_ok = $false
        keep_data_marker_kept = $false
        reinstall_preserves_data = $false
        uninstall_kills_tray = $false
        uninstall_delete_data = $false
        uninstall_only_watchdog_state_ok = $false
        delete_data_removed = $false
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

function Fail([string]$message) {
    $res.smoke.errors += $message
    throw $message
}

function Assert([bool]$condition, [string]$message) {
    if (-not $condition) { Fail $message }
}

function Invoke-Process([string]$file, [string[]]$arguments, [int]$timeoutSec = 120, [bool]$restrictedEnv = $false, [string]$stdin = $null) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $file
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $psi.CreateNoWindow = $true
    foreach ($a in $arguments) { $psi.ArgumentList.Add($a) }
    if ($restrictedEnv) {
        $psi.Environment.Remove('DOTNET_ROOT') | Out-Null
        $psi.Environment['PATH'] = "$env:SystemRoot\System32;$env:SystemRoot;$env:SystemRoot\System32\WindowsPowerShell\v1.0"
    }
    $p = [System.Diagnostics.Process]::Start($psi)
    if ($null -ne $stdin) { $p.StandardInput.Write($stdin) }
    $p.StandardInput.Close()
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($timeoutSec * 1000)) {
        try { $p.Kill($true) } catch { }
    }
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

function Wait-Until([scriptblock]$condition, [int]$timeoutSec) {
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return (& $condition)
}

function Invoke-Setup([string[]]$extraArgs, [string]$logPath) {
    $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', ('/LOG=' + $logPath)) + $extraArgs
    $r = Invoke-Process $setupFull $args 240
    return $r.exit
}

function Invoke-Uninstall([string]$dir, [string[]]$extraArgs) {
    $unins = Join-Path $dir 'unins000.exe'
    if (-not (Test-Path -LiteralPath $unins)) { Fail 'unins000.exe not found' }
    $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') + $extraArgs
    $r = Invoke-Process $unins $args 240
    return $r.exit
}

function Find-TextInFile([string]$path, [string[]]$needles) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $ascii = [Text.Encoding]::GetEncoding(28591).GetString($bytes)
    $uni = [Text.Encoding]::Unicode.GetString($bytes)
    $found = @()
    foreach ($n in $needles) {
        if ($ascii.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or $uni.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $found += $n }
    }
    return $found
}

function Get-InstalledFileHashes([string]$dir, $expectedMap) {
    $ok = $true
    foreach ($name in $expectedMap.PSObject.Properties.Name) {
        $p = Join-Path $dir $name
        if (-not (Test-Path -LiteralPath $p)) { return $false }
        $got = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($got -ne [string]$expectedMap.$name) { $ok = $false }
    }
    return $ok
}

function Stop-AllAppProcesses {
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='PiaConfig.exe'" -ErrorAction SilentlyContinue)
    foreach ($p in $procs) { try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { } }
}

try {
    $resultsDir = Split-Path -Parent $ResultsPath
    if ($resultsDir -and -not (Test-Path -LiteralPath $resultsDir)) { New-Item -ItemType Directory -Path $resultsDir -Force | Out-Null }
    Write-Host ('setup sha256=' + (Get-FileHash -LiteralPath $setupFull -Algorithm SHA256).Hash.ToLowerInvariant())
    $res.smoke.setup_size_bytes = (Get-Item -LiteralPath $setupFull).Length

    # ---- clean baseline
    $clean = (Test-Path -LiteralPath $installDir) -eq $false -and
             (Test-Path -LiteralPath $dataDir) -eq $false -and
             (Test-Path -LiteralPath $startMenuLnk) -eq $false -and
             (Test-NoTunnel) -and
             ($null -eq (Get-UninstallEntry))
    $res.smoke.clean_environment = $clean
    Assert $clean 'environment is not clean before the test'

    # ---- install
    $setupLog = Join-Path (Split-Path -Parent $ResultsPath) 'setup-install.log'
    $code = Invoke-Setup @() $setupLog
    $res.smoke.install_exit_code = $code
    Assert ($code -eq 0) ('Setup.exe failed with exit code ' + $code)
    Assert (Test-Path -LiteralPath (Join-Path $installDir 'PiaConfig.exe')) 'PiaConfig.exe missing after install'
    foreach ($f in @('PiaConfig.exe', 'tunnel.dll', 'wintun.dll', 'wireproxy-awg.exe', 'ca.rsa.4096.crt', 'unins000.exe')) {
        Assert (Test-Path -LiteralPath (Join-Path $installDir $f)) ('installed file missing: ' + $f)
    }
    $res.smoke.files_installed = $true

    $res.smoke.binary_hashes_match = Get-InstalledFileHashes $installDir $expectedBinHashes
    Assert $res.smoke.binary_hashes_match 'installed binary hashes do not match the build'

    $uninstallEntry = Get-UninstallEntry
    $regOk = $null -ne $uninstallEntry -and
             ([string]$uninstallEntry.DisplayVersion) -eq $version -and
             ([string]$uninstallEntry.Publisher) -eq 'PiaConfig' -and
             ([string]$uninstallEntry.InstallLocation).TrimEnd('\') -ieq $installDir.TrimEnd('\') -and
             ([string]$uninstallEntry.UninstallString) -match 'unins000\.exe'
    $res.smoke.uninstall_registry_ok = $regOk
    Assert $regOk 'uninstall registry entry is missing or has unexpected values'

    $res.smoke.start_menu_shortcut = Test-Path -LiteralPath $startMenuLnk
    Assert $res.smoke.start_menu_shortcut 'Start Menu shortcut missing'
    $res.smoke.desktop_shortcut_absent = -not (Test-Path -LiteralPath $desktopLnk)
    Assert $res.smoke.desktop_shortcut_absent 'desktop shortcut should be opt-in'

    # ---- no builder account info inside the package / installed files
    $needles = @('mohsensalar', 'runneradmin', 'PIA_USER', 'PIA_PASS')
    $scanFiles = @($setupFull)
    $scanFiles += @(Get-ChildItem -LiteralPath $installDir -Recurse -File | Where-Object {
        $_.Name -like 'PiaConfig*' -or $_.Name -in @('tunnel.dll', 'wintun.dll', 'wireproxy-awg.exe', 'ca.rsa.4096.crt', 'unins000.exe') -or $_.Extension -eq '.json'
    } | ForEach-Object { $_.FullName })
    $foundInfo = @()
    foreach ($f in $scanFiles) {
        $hit = Find-TextInFile $f $needles
        if ($hit.Count -gt 0) { $foundInfo += ((Split-Path -Leaf $f) + ':' + ($hit -join ',')) }
    }
    $res.smoke.no_builder_account_info = ($foundInfo.Count -eq 0)
    Assert $res.smoke.no_builder_account_info ('builder/account strings found: ' + ($foundInfo -join '; '))

    $secretFiles = @(Get-ChildItem -LiteralPath $installDir -Recurse -File | Where-Object {
        $_.Extension -eq '.conf' -or $_.Name -in @('account.json', 'credentials.dat', 'session.conf', 'token.dat')
    })
    $res.smoke.no_secret_files = ($secretFiles.Count -eq 0)
    Assert $res.smoke.no_secret_files 'credential-like files were installed'
    $pdbs = @(Get-ChildItem -LiteralPath $installDir -Recurse -File -Filter '*.pdb' -ErrorAction SilentlyContinue)
    $res.smoke.no_pdb_files = ($pdbs.Count -eq 0)
    Assert $res.smoke.no_pdb_files 'pdb files were installed'

    $setupVi = (Get-Item -LiteralPath $setupFull).VersionInfo
    $appExe = Join-Path $installDir 'PiaConfig.exe'
    $appVi = (Get-Item -LiteralPath $appExe).VersionInfo
    $setupCompany = ([string]$setupVi.CompanyName).Trim()
    $setupProduct = ([string]$setupVi.ProductName).Trim()
    $appCompany = ([string]$appVi.CompanyName).Trim()
    $appProduct = ([string]$appVi.ProductName).Trim()
    $appProductVersion = ([string]$appVi.ProductVersion).Trim()
    $appFileVersion = ([string]$appVi.FileVersion).Trim()
    $viDetail = 'setupCompany=[' + $setupCompany + '] setupProduct=[' + $setupProduct + '] appCompany=[' + $appCompany + '] appProduct=[' + $appProduct + '] appProductVersion=[' + $appProductVersion + '] appFileVersion=[' + $appFileVersion + '] expected=[' + $version + ']'
    $res.smoke['version_info_detail'] = $viDetail
    $viOk = ($setupCompany -eq 'PiaConfig') -and ($setupProduct -eq 'PiaConfig') -and
            ($appCompany -eq 'PiaConfig') -and ($appProduct -eq 'PiaConfig') -and
            $appProductVersion.StartsWith($version)
    $res.smoke.version_info_ok = $viOk
    Assert $viOk ('file version info is missing neutral PiaConfig values or version mismatch: ' + $viDetail)

    # ---- installed app runs without dotnet or other prerequisites
    $diagRun = Invoke-Process $appExe @('diagnose') 90 $true
    Assert ($diagRun.exit -eq 0) ('installed diagnose failed: ' + $diagRun.err)
    $diag = $diagRun.out | ConvertFrom-Json
    $res.smoke.diagnose_version = [string]$diag.app.version
    $hashOk = $true
    foreach ($name in $expectedBinHashes.PSObject.Properties.Name) {
        if ($name -eq 'ca.rsa.4096.crt') { continue }
        $key = switch ($name) { 'tunnel.dll' { 'tunnelDllSha256' } 'wintun.dll' { 'wintunDllSha256' } default { $null } }
        if ($key -and [string]$diag.binaries.$key -ne [string]$expectedBinHashes.$name) { $hashOk = $false }
    }
    $diagOk = ([string]$diag.app.version -eq $version) -and $diag.binaries.tunnelDllPresent -and $diag.binaries.wintunDllPresent -and $diag.binaries.caPresent -and $hashOk -and (-not $diag.service.exists)
    $res.smoke.diagnose_ok = [bool]$diagOk
    Assert $diagOk 'installed diagnose output did not match the build'
    $res.smoke.runs_without_dotnet = $true

    $statusRun = Invoke-Process $appExe @('status') 90 $true
    $res.smoke.status_disconnected_exit2 = ($statusRun.exit -eq 2)
    Assert $res.smoke.status_disconnected_exit2 ('installed status exit code was ' + $statusRun.exit + ', expected 2')

    # ---- tray starts from the installed location
    $trayPsi = New-Object System.Diagnostics.ProcessStartInfo
    $trayPsi.FileName = $appExe
    $trayPsi.UseShellExecute = $false
    $trayPsi.CreateNoWindow = $true
    $trayProc = [System.Diagnostics.Process]::Start($trayPsi)
    Start-Sleep -Seconds 5
    $trayAlive = -not $trayProc.HasExited
    if ($trayAlive) { try { $trayProc.Kill($true) } catch { } }
    $res.smoke.tray_startup_ok = $trayAlive
    Assert $trayAlive 'installed tray app exited early'
    Stop-AllAppProcesses

    # ---- upgrade over existing install when only watchdog-state.json remains
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    $watchdogState = Join-Path $dataDir 'watchdog-state.json'
    $watchdogJson = '{"connectionId":"orphan","unhealthyChecks":2,"updatedAtUtc":"2026-01-01T00:00:00.0000000Z"}'
    [IO.File]::WriteAllText($watchdogState, $watchdogJson, (New-Object System.Text.UTF8Encoding($false)))
    $setupLogUpgrade = Join-Path (Split-Path -Parent $ResultsPath) 'setup-upgrade.log'
    $code = Invoke-Setup @() $setupLogUpgrade
    $res.smoke.upgrade_only_watchdog_state_ok = ($code -eq 0) -and
        (-not (Test-Path -LiteralPath $watchdogState)) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'PiaConfig.exe'))
    Assert $res.smoke.upgrade_only_watchdog_state_ok 'upgrade with only watchdog-state.json blocked or failed to clear recovery state'
    Assert (Test-Path -LiteralPath $dataDir) 'upgrade removed existing data directory'

    # ---- uninstall keeping data (default for silent uninstall)
    $marker = Join-Path $dataDir 'smoke-keep-marker.txt'
    [IO.File]::WriteAllText($marker, 'keep', (New-Object System.Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText($watchdogState, $watchdogJson, (New-Object System.Text.UTF8Encoding($false)))
    $code = Invoke-Uninstall $installDir @()
    $gone = Wait-Until { -not (Test-Path -LiteralPath $installDir) } 90
    $res.smoke.uninstall_keep_data = ($code -eq 0) -and $gone -and ($null -eq (Get-UninstallEntry)) -and (-not (Test-Path -LiteralPath $startMenuLnk)) -and (Test-NoTunnel)
    Assert $res.smoke.uninstall_keep_data 'uninstall (keep data) left files, registry entry, shortcut or tunnel behind'
    $res.smoke.keep_data_marker_kept = (Test-Path -LiteralPath $dataDir) -and (Test-Path -LiteralPath $marker)
    Assert $res.smoke.keep_data_marker_kept 'keep-data uninstall removed user data'
    $res.smoke.uninstall_only_watchdog_state_ok = (-not (Test-Path -LiteralPath $watchdogState)) -and (Test-Path -LiteralPath $marker)
    Assert $res.smoke.uninstall_only_watchdog_state_ok 'uninstall with only watchdog-state.json did not clear recovery state cleanly'

    # ---- reinstall keeps existing data, then uninstall with delete-data kills tray and removes data
    $setupLog2 = Join-Path (Split-Path -Parent $ResultsPath) 'setup-reinstall.log'
    $code = Invoke-Setup @() $setupLog2
    Assert ($code -eq 0) ('reinstall failed with exit code ' + $code)
    $res.smoke.reinstall_preserves_data = (Test-Path -LiteralPath $marker) -and (Test-Path -LiteralPath (Join-Path $installDir 'PiaConfig.exe'))
    Assert $res.smoke.reinstall_preserves_data 'reinstall did not keep existing data'

    $trayProc2 = [System.Diagnostics.Process]::Start($trayPsi)
    Start-Sleep -Seconds 4
    Assert (-not $trayProc2.HasExited) 'tray app exited early before uninstall'
    $code = Invoke-Uninstall $installDir @('/DELETEDATA=1')
    $gone2 = Wait-Until { -not (Test-Path -LiteralPath $installDir) } 90
    $trayKilled = Wait-Until { $trayProc2.HasExited } 30
    if (-not $trayKilled) { try { $trayProc2.Kill($true) } catch { } }
    $res.smoke.uninstall_kills_tray = $trayKilled
    $res.smoke.uninstall_delete_data = ($code -eq 0) -and $gone2 -and ($null -eq (Get-UninstallEntry)) -and (-not (Test-Path -LiteralPath $startMenuLnk)) -and (Test-NoTunnel)
    Assert $res.smoke.uninstall_kills_tray 'uninstall did not close the running tray app'
    Assert $res.smoke.uninstall_delete_data 'uninstall (delete data) left files, registry entry, shortcut or tunnel behind'
    $res.smoke.delete_data_removed = -not (Test-Path -LiteralPath $dataDir)
    Assert $res.smoke.delete_data_removed 'delete-data uninstall left the data directory behind'
    Stop-AllAppProcesses
    $res.smoke.final_clean = (Test-NoTunnel) -and (-not (Test-Path -LiteralPath $installDir)) -and (-not (Test-Path -LiteralPath $dataDir)) -and ($null -eq (Get-UninstallEntry))
    Assert $res.smoke.final_clean 'environment is not clean after the test'

    $res.smoke.status = 'passed'
}
catch {
    if ($res.smoke.errors.Count -eq 0) { $res.smoke.errors += $_.Exception.Message }
    Write-Host ('smoke test error: ' + $_.Exception.Message)
    try {
        $logPath = Join-Path (Split-Path -Parent $ResultsPath) 'setup-install.log'
        if (Test-Path -LiteralPath $logPath) {
            Write-Host '--- setup log tail ---'
            Get-Content -LiteralPath $logPath -Tail 20 | ForEach-Object { Write-Host $_ }
        }
    } catch { }
}
finally {
    try { Stop-AllAppProcesses } catch { }
    try {
        if (Test-Path -LiteralPath (Join-Path $installDir 'unins000.exe')) {
            $null = Invoke-Uninstall $installDir @('/DELETEDATA=1')
            $null = Wait-Until { -not (Test-Path -LiteralPath $installDir) } 60
        }
    } catch { }
    try {
        & sc.exe stop PIAConfigTunnel 2>$null | Out-Null
        & sc.exe delete PIAConfigTunnel 2>$null | Out-Null
    } catch { }
    Write-Results
}

if ($res.smoke.status -ne 'passed') { exit 1 }
Write-Host 'SMOKE TEST PASSED'
exit 0
