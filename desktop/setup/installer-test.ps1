# Setup.exe smoke test on a clean Windows runner: install, verify files/registry/shortcuts,
# verify the installed app runs without prerequisites, then uninstall with keep-data and
# delete-data paths. No credentials are used. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$SetupPath,
    [Parameter(Mandatory = $true)][string]$BuildInfoPath,
    [Parameter(Mandatory = $true)][string]$ResultsPath,
    [string]$HotUpdateZipPath = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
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
$fakeTunnelService = 'PIAConfigTunnel'
$fakeWatchdogTask = 'PIAConfigTunnelWatchdog'
$statePath = Join-Path $dataDir 'state.json'
$leasePath = Join-Path $dataDir 'tunnel-lease.json'
$watchdogStatePath = Join-Path $dataDir 'watchdog-state.json'
$sessionConfPath = Join-Path $dataDir 'session.conf'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$routesInitial = @()
$dnsInitial = @()
$servicesInitial = @()
$snapshotsTaken = $false

$phase02c = [ordered]@{
    status = 'failed'
    scenarios = [ordered]@{
        D11 = [ordered]@{ status = 'failed'; reason = 'not run'; checks = [ordered]@{} }
        D12 = [ordered]@{ status = 'failed'; reason = 'not run'; checks = [ordered]@{} }
        D13 = [ordered]@{ status = 'failed'; reason = 'not run'; checks = [ordered]@{} }
    }
    snapshots = [ordered]@{
        routes_unchanged = $false
        dns_unchanged = $false
        key_services_unchanged = $false
    }
}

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
    hot_update = [ordered]@{
        status = 'not_run'
        zip_path = ''
        zip_size_bytes = 0
        zip_sha256 = ''
        app_version = ''
        commit_sha = ''
        run_id = ''
        negative_exit_code = -1
        negative_no_changes = $false
        previous_version_label_ok = $false
        dry_run_exit_code = -1
        dry_run_no_changes = $false
        rollback_on_copy_error_exit_code = -1
        rollback_on_copy_error_restored = $false
        apply_exit_code = -1
        applied_hashes_match = $false
        backup_created = $false
        app_runs_after_update = $false
        rollback_exit_code = -1
        rollback_restored = $false
        reapply_exit_code = -1
        reapply_hashes_match = $false
        already_current_exit_code = -1
        log_written = $false
        errors = @()
    }
    phase02c = $phase02c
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

function Get-WintunGhostInstanceIds {
    $ids = @()
    $net = 'HKLM:\SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}'
    $root = 'HKLM:\SYSTEM\CurrentControlSet\Enum\SWD\Wintun'
    if (Test-Path -Path $root) {
        foreach ($item in @(Get-ChildItem -Path $root -ErrorAction SilentlyContinue)) {
            $candidates = @([string]$item.PSChildName)
            $v = (Get-ItemProperty -Path $item.PSPath -ErrorAction SilentlyContinue).NetCfgInstanceId
            if ($v) { $candidates += [string]$v }
            $v = (Get-ItemProperty -Path ($item.PSPath + '\Device Parameters') -ErrorAction SilentlyContinue).NetCfgInstanceId
            if ($v) { $candidates += [string]$v }
            $exact = $false
            foreach ($id in $candidates) {
                $g = [string]$id
                if (-not $g.StartsWith('{')) { $g = '{' + $g + '}' }
                $name = (Get-ItemProperty -Path ($net + '\' + $g + '\Connection') -ErrorAction SilentlyContinue).Name
                if ($name -ieq 'PIAConfigTunnel') { $exact = $true }
            }
            if ($exact) { $ids += ('SWD\Wintun\' + [string]$item.PSChildName) }
        }
    }
    return @($ids)
}

function Test-NoTunnel {
    $svc = Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue
    if ($svc) { return $false }
    $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1
    if ($ad) { return $false }
    if (@(Get-WintunGhostInstanceIds).Count -gt 0) { return $false }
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

function Get-HotUpdateManifest([string]$ZipPath) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $entry = $zip.GetEntry('manifest.json')
        if ($null -eq $entry) { throw 'manifest.json is missing in hot update zip' }
        $ms = New-Object System.IO.MemoryStream
        $stream = $entry.Open()
        try { $stream.CopyTo($ms) } finally { $stream.Dispose() }
        return ([System.Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json)
    } finally {
        $zip.Dispose()
    }
}

function New-NegativeHotUpdateZip([string]$SourceZip, [string]$TargetZip, [string]$FileName) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $TargetZip) { Remove-Item -LiteralPath $TargetZip -Force }
    $src = [System.IO.Compression.ZipFile]::OpenRead($SourceZip)
    try {
        $dst = [System.IO.Compression.ZipFile]::Open($TargetZip, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($entry in $src.Entries) {
                if ($entry.FullName -eq 'manifest.json') {
                    $ms = New-Object System.IO.MemoryStream
                    $inStream = $entry.Open()
                    try { $inStream.CopyTo($ms) } finally { $inStream.Dispose() }
                    $manifest = ([System.Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json)
                    $changed = $false
                    foreach ($f in @($manifest.files)) {
                        if ([string]$f.path -ieq $FileName) {
                            $f.sha256 = ('0' * 64)
                            $changed = $true
                        }
                    }
                    if (-not $changed) { throw ('manifest file not found: ' + $FileName) }
                    $newText = $manifest | ConvertTo-Json -Depth 10
                    $newBytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($newText)
                    $outEntry = $dst.CreateEntry('manifest.json', [System.IO.Compression.CompressionLevel]::Optimal)
                    $outStream = $outEntry.Open()
                    try { $outStream.Write($newBytes, 0, $newBytes.Length) } finally { $outStream.Dispose() }
                } else {
                    $outEntry = $dst.CreateEntry([string]$entry.FullName, [System.IO.Compression.CompressionLevel]::Optimal)
                    $inStream = $entry.Open()
                    $outStream = $outEntry.Open()
                    try { $inStream.CopyTo($outStream) } finally { $outStream.Dispose(); $inStream.Dispose() }
                }
            }
        } finally {
            $dst.Dispose()
        }
    } finally {
        $src.Dispose()
    }
}

function Invoke-HotUpdateTool([string[]]$extraArgs) {
    $tool = Join-Path $repoRoot 'desktop\tools\Update-PiaConfig.ps1'
    $winPs = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $args = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $tool) + $extraArgs
    return Invoke-Process $winPs $args 180
}

function Format-HotUpdateRun($run, [string]$logPath) {
    $tail = ''
    try {
        if (Test-Path -LiteralPath $logPath) {
            $tail = @(Get-Content -LiteralPath $logPath -Tail 12 -ErrorAction SilentlyContinue) -join ' | '
        }
    } catch { }
    return ('exit=' + $run.exit + ' out=' + $run.out + ' err=' + $run.err + ' log=' + $tail)
}

function Get-ManifestInstalledHashes([string]$dir, $manifest) {
    $map = @{}
    foreach ($f in @($manifest.files)) {
        $rel = [string]$f.path
        $p = Join-Path $dir ($rel.Replace('/', '\'))
        $key = $rel.ToLowerInvariant()
        if (Test-Path -LiteralPath $p) {
            $map[$key] = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()
        } else {
            $map[$key] = '<missing>'
        }
    }
    return $map
}

function Get-ManifestExpectedHashes($manifest) {
    $map = @{}
    foreach ($f in @($manifest.files)) {
        $map[([string]$f.path).ToLowerInvariant()] = ([string]$f.sha256).ToLowerInvariant()
    }
    return $map
}

function Test-HashMapsEqual($left, $right) {
    if ($left.Count -ne $right.Count) { return $false }
    foreach ($key in $left.Keys) {
        if (-not $right.ContainsKey($key)) { return $false }
        if ([string]$left[$key] -ne [string]$right[$key]) { return $false }
    }
    return $true
}

function Stop-AllAppProcesses {
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='PiaConfig.exe'" -ErrorAction SilentlyContinue)
    foreach ($p in $procs) { try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { } }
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

function Test-TaskExists([string]$name) {
    & schtasks.exe /query /tn $name 2>$null | Out-Null
    return ($LASTEXITCODE -eq 0)
}

function Remove-FakeTunnelService {
    try { & sc.exe stop $fakeTunnelService 2>$null | Out-Null } catch { }
    try { & sc.exe delete $fakeTunnelService 2>$null | Out-Null } catch { }
    try {
        $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'PIAConfigTunnel' }) | Select-Object -First 1
        if ($ad) {
            & powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { `$_.Name -eq 'PIAConfigTunnel' } | ForEach-Object { Disable-NetAdapter -Name `$_.Name -Confirm:`$false -ErrorAction SilentlyContinue; Remove-NetAdapter -Name `$_.Name -Confirm:`$false -ErrorAction SilentlyContinue }" | Out-Null
        }
        $svcLeft = Get-Service -Name $fakeTunnelService -ErrorAction SilentlyContinue
        if (-not $svcLeft) {
            foreach ($ghost in @(Get-WintunGhostInstanceIds)) {
                & "$env:SystemRoot\System32\pnputil.exe" /remove-device $ghost 2>$null | Out-Null
            }
        }
    } catch { }
}

function New-FakeTunnelService {
    Remove-FakeTunnelService
    & sc.exe create $fakeTunnelService binPath= 'cmd.exe /c ping -n 120 127.0.0.1' start= demand | Out-Null
    return [bool](Get-Service -Name $fakeTunnelService -ErrorAction SilentlyContinue)
}

function New-FakeWatchdogTask {
    try { & schtasks.exe /delete /tn $fakeWatchdogTask /f 2>$null | Out-Null } catch { }
    $action = '"' + (Join-Path $installDir 'PiaConfig.exe') + '" watchdog'
    & schtasks.exe /create /tn $fakeWatchdogTask /tr $action /sc ONCE /st 00:00 /sd 12/31/2099 /ru SYSTEM /rl HIGHEST /f | Out-Null
    return [bool](Test-TaskExists $fakeWatchdogTask)
}

function Remove-FakeWatchdogTask {
    try { & schtasks.exe /delete /tn $fakeWatchdogTask /f 2>$null | Out-Null } catch { }
}

function Write-FakeLeaseFile([string]$mode = 'DetachedIntentional') {
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    $now = (Get-Date).ToUniversalTime()
    $owned = ($mode -eq 'OwnedActive' -or $mode -eq 'Connecting')
    $lease = [ordered]@{
        connectionId = [guid]::NewGuid().ToString('N')
        mode = $mode
        reason = 'installer-test'
        ownerPid = $(if ($owned) { [int]$PID } else { 0 })
        ownerProcessStartUtc = $(if ($owned) { $now.AddMinutes(-5).ToString('o') } else { '' })
        ownerSessionId = 0
        processHeartbeatUtc = $now.AddMinutes(-5).ToString('o')
        monitorHeartbeatUtc = $now.AddMinutes(-5).ToString('o')
        updatedAtUtc = $now.ToString('o')
        tunnelServiceName = 'PIAConfigTunnel'
        adapterName = 'PIAConfigTunnel'
        endpointIp = ''
        endpointIfIndex = 0
        endpointNextHop = ''
        exePath = (Join-Path $installDir 'PiaConfig.exe')
    }
    [IO.File]::WriteAllText($leasePath, ($lease | ConvertTo-Json -Depth 4), $utf8)
}

function Write-FakeSessionAndWatchdogState {
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    [IO.File]::WriteAllText($sessionConfPath, "PrivateKey = dummy`r`n", $utf8)
    [IO.File]::WriteAllText($watchdogStatePath, '{"connectionId":"orphan","unhealthyChecks":1,"updatedAtUtc":"2026-01-01T00:00:00.0000000Z"}', $utf8)
}

function Remove-FakeRuntimeFiles {
    foreach ($f in @($leasePath, $statePath, $watchdogStatePath, $sessionConfPath)) {
        try { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } } catch { }
    }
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

    $routesInitial = @(Get-RouteSnapshot)
    $dnsInitial = @(Get-DnsSnapshot)
    $servicesInitial = @(Get-KeyServiceState)
    $snapshotsTaken = $true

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

    # ---- hot update package smoke (optional, supplied by CI workflow)
    if (-not [string]::IsNullOrWhiteSpace($HotUpdateZipPath)) {
        $hu = $res.hot_update
        $hu.status = 'running'
        try {
            Assert (Test-Path -LiteralPath $HotUpdateZipPath) 'hot update zip was not found'
            $hotZipFull = (Resolve-Path -LiteralPath $HotUpdateZipPath).Path
            $hu.zip_path = $hotZipFull
            $hu.zip_size_bytes = (Get-Item -LiteralPath $hotZipFull).Length
            Assert ($hu.zip_size_bytes -lt 2621440) ('hot update zip exceeds 2.5 MiB: ' + $hu.zip_size_bytes)
            $hu.zip_sha256 = (Get-FileHash -LiteralPath $hotZipFull -Algorithm SHA256).Hash.ToLowerInvariant()
            Write-Host ('hot_update_zip_bytes=' + $hu.zip_size_bytes)
            Write-Host ('hot_update_zip_sha256=' + $hu.zip_sha256)
            $huManifest = Get-HotUpdateManifest $hotZipFull
            $hu.app_version = [string]$huManifest.app_version
            $hu.commit_sha = [string]$huManifest.commit_sha
            $hu.run_id = [string]$huManifest.run_id
            Assert ($hu.app_version -eq $version) ('hot update manifest version ' + $hu.app_version + ' does not match setup version ' + $version)
            Assert ([string]$huManifest.setup_sha256 -eq $expectedSetupSha) 'hot update manifest setup hash does not match setup-artifact.json'
            $payloadEntries = @($huManifest.files | Where-Object { $_.in_payload -eq $true })
            Assert ($payloadEntries.Count -ge 2) 'hot update manifest has no payload files'
            $expectedManifestHashes = Get-ManifestExpectedHashes $huManifest
            $updateLog = Join-Path $dataDir 'logs\hot-update.log'

            # Simulate an older install by modifying two payload files.
            $perturb = @('GUIDE.md', 'PiaConfig.runtimeconfig.json')
            foreach ($name in $perturb) {
                $inPayload = $false
                foreach ($f in $payloadEntries) { if ([string]$f.path -ieq $name) { $inPayload = $true } }
                Assert $inPayload ('payload file missing from manifest: ' + $name)
                $p = Join-Path $installDir $name
                Assert (Test-Path -LiteralPath $p) ('installed file missing for perturbation: ' + $name)
                [IO.File]::AppendAllText($p, "`r`n", $utf8)
            }
            $perturbedSnapshot = Get-ManifestInstalledHashes $installDir $huManifest
            Assert (-not (Test-HashMapsEqual $expectedManifestHashes $perturbedSnapshot)) 'perturbation did not change installed files'

            # Negative test: runtime file hash in manifest differs -> exit 3 and no file changes.
            $negativeFile = $null
            foreach ($f in @($huManifest.files)) {
                if (([bool]$f.in_payload) -eq $false -and ([string]$f.path).ToLowerInvariant().EndsWith('.dll')) {
                    $negativeFile = [string]$f.path
                    break
                }
            }
            Assert (-not [string]::IsNullOrWhiteSpace($negativeFile)) 'hot update manifest has no non-payload runtime dll for negative test'
            $negZip = Join-Path (Split-Path -Parent $ResultsPath) 'hot-update-negative.zip'
            New-NegativeHotUpdateZip -SourceZip $hotZipFull -TargetZip $negZip -FileName $negativeFile
            $beforeNeg = Get-ManifestInstalledHashes $installDir $huManifest
            $negRun = Invoke-HotUpdateTool @('-ZipPath', $negZip, '-InstallDir', $installDir, '-NoRestart')
            $hu.negative_exit_code = $negRun.exit
            $afterNeg = Get-ManifestInstalledHashes $installDir $huManifest
            $hu.negative_no_changes = Test-HashMapsEqual $beforeNeg $afterNeg
            Assert ($negRun.exit -eq 3) ('hot update negative test expected exit 3, got ' + (Format-HotUpdateRun $negRun $updateLog))
            Assert $hu.negative_no_changes 'hot update negative test changed installed files'

            # DryRun must report the plan (exit 0 for pending changes) and change nothing.
            # A stale hot-update-state.json must not leak into the previous-version label: the
            # label comes from the installed PiaConfig.exe version resource.
            $hotStatePath = Join-Path $dataDir 'hot-update-state.json'
            $staleState = [ordered]@{
                app_version = '9.9.9'
                commit_sha = 'stalecommit'
                applied_at_utc = '2020-01-01T00:00:00Z'
            }
            [IO.File]::WriteAllText($hotStatePath, ($staleState | ConvertTo-Json -Depth 4), $utf8)
            $dryRun = Invoke-HotUpdateTool @('-ZipPath', $hotZipFull, '-InstallDir', $installDir, '-DryRun', '-NoRestart')
            $hu.dry_run_exit_code = $dryRun.exit
            $afterDry = Get-ManifestInstalledHashes $installDir $huManifest
            $hu.dry_run_no_changes = Test-HashMapsEqual $perturbedSnapshot $afterDry
            $hu.previous_version_label_ok = $dryRun.out.Contains($version) -and (-not $dryRun.out.Contains('9.9.9'))
            Assert ($dryRun.exit -eq 0) ('hot update DryRun expected exit 0, got ' + (Format-HotUpdateRun $dryRun $updateLog))
            Assert $hu.dry_run_no_changes 'hot update DryRun changed installed files'
            Assert $hu.previous_version_label_ok ('hot update previous-version label did not use the installed exe version: ' + (Format-HotUpdateRun $dryRun $updateLog))

            # Automatic rollback when a copy fails halfway.
            $env:PIACONFIG_HOTUPDATE_TEST_FAIL_AFTER_COPIES = '1'
            try {
                $failRun = Invoke-HotUpdateTool @('-ZipPath', $hotZipFull, '-InstallDir', $installDir, '-NoRestart')
            } finally {
                Remove-Item -Path 'Env:PIACONFIG_HOTUPDATE_TEST_FAIL_AFTER_COPIES' -ErrorAction SilentlyContinue
            }
            $hu.rollback_on_copy_error_exit_code = $failRun.exit
            $afterFail = Get-ManifestInstalledHashes $installDir $huManifest
            $hu.rollback_on_copy_error_restored = Test-HashMapsEqual $perturbedSnapshot $afterFail
            Assert ($failRun.exit -ne 0) ('hot update copy failure test expected nonzero exit, got ' + $failRun.exit)
            Assert $hu.rollback_on_copy_error_restored 'hot update did not restore files after a copy failure'

            # Real apply; the updater restarts the app.
            $backupRoot = Join-Path $dataDir 'hot-update-backup'
            $backupsBefore = @(Get-ChildItem -LiteralPath $backupRoot -Directory -ErrorAction SilentlyContinue).Count
            $applyRun = Invoke-HotUpdateTool @('-ZipPath', $hotZipFull, '-InstallDir', $installDir)
            $hu.apply_exit_code = $applyRun.exit
            Assert ($applyRun.exit -eq 0) ('hot update apply expected exit 0, got ' + (Format-HotUpdateRun $applyRun $updateLog))
            $afterApply = Get-ManifestInstalledHashes $installDir $huManifest
            $hu.applied_hashes_match = Test-HashMapsEqual $expectedManifestHashes $afterApply
            Assert $hu.applied_hashes_match 'installed files do not match the hot update manifest after apply'
            $backupsAfter = @(Get-ChildItem -LiteralPath $backupRoot -Directory -ErrorAction SilentlyContinue)
            $hu.backup_created = ($backupsAfter.Count -gt $backupsBefore)
            Assert $hu.backup_created 'hot update did not create a backup directory'
            $hu.log_written = (Test-Path -LiteralPath $updateLog) -and ((Get-Item -LiteralPath $updateLog).Length -gt 0)
            Assert $hu.log_written 'hot-update.log was not written'
            $appStarted = Wait-Until { @(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -gt 0 } 15
            $appAlive = $false
            if ($appStarted) {
                Start-Sleep -Seconds 4
                $appAlive = @(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -gt 0
            }
            $hu.app_runs_after_update = [bool]($appStarted -and $appAlive)
            Assert $hu.app_runs_after_update 'PiaConfig did not run after the hot update'
            Stop-AllAppProcesses

            # Rollback restores the previous backed-up files, then re-apply brings the manifest state back.
            $rollbackRun = Invoke-HotUpdateTool @('-Rollback', '-InstallDir', $installDir, '-NoRestart')
            $hu.rollback_exit_code = $rollbackRun.exit
            Assert ($rollbackRun.exit -eq 0) ('hot update rollback expected exit 0, got ' + (Format-HotUpdateRun $rollbackRun $updateLog))
            $afterRollback = Get-ManifestInstalledHashes $installDir $huManifest
            $hu.rollback_restored = Test-HashMapsEqual $perturbedSnapshot $afterRollback
            Assert $hu.rollback_restored 'hot update rollback did not restore the previous files'
            $reapplyRun = Invoke-HotUpdateTool @('-ZipPath', $hotZipFull, '-InstallDir', $installDir, '-NoRestart')
            $hu.reapply_exit_code = $reapplyRun.exit
            Assert ($reapplyRun.exit -eq 0) ('hot update re-apply expected exit 0, got ' + (Format-HotUpdateRun $reapplyRun $updateLog))
            $afterReapply = Get-ManifestInstalledHashes $installDir $huManifest
            $hu.reapply_hashes_match = Test-HashMapsEqual $expectedManifestHashes $afterReapply
            Assert $hu.reapply_hashes_match 'installed files do not match the manifest after hot update re-apply'
            $alreadyRun = Invoke-HotUpdateTool @('-ZipPath', $hotZipFull, '-InstallDir', $installDir, '-NoRestart')
            $hu.already_current_exit_code = $alreadyRun.exit
            Assert ($alreadyRun.exit -eq 2) ('hot update already-current expected exit 2, got ' + (Format-HotUpdateRun $alreadyRun $updateLog))
            $hu.status = 'passed'
        } catch {
            $hu.status = 'failed'
            $hu.errors += $_.Exception.Message
            try {
                $hl = Join-Path $dataDir 'logs\hot-update.log'
                if (Test-Path -LiteralPath $hl) {
                    Write-Host '--- hot-update.log tail ---'
                    Get-Content -LiteralPath $hl -Tail 80 -ErrorAction SilentlyContinue
                }
            } catch { }
            throw
        }
    }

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

    $marker = Join-Path $dataDir 'smoke-keep-marker.txt'
    [IO.File]::WriteAllText($marker, 'keep', $utf8)

    # ---- phase02c D13: upgrade over an existing install with fake tunnel resources; incomplete
    #      cleanup must abort the upgrade preserving recovery files and the watchdog task
    $d13 = $phase02c.scenarios['D13']
    try {
        Stop-AllAppProcesses
        $d13.checks['dummy_service_created'] = New-FakeTunnelService
        Write-FakeSessionAndWatchdogState
        Write-FakeLeaseFile 'DetachedIntentional'
        $d13.checks['watchdog_task_created'] = New-FakeWatchdogTask
        $routesBeforeD13 = @(Get-RouteSnapshot)
        $dnsBeforeD13 = @(Get-DnsSnapshot)
        $servicesBeforeD13 = @(Get-KeyServiceState)
        $setupLogD13 = Join-Path (Split-Path -Parent $ResultsPath) 'setup-upgrade-active.log'
        $code = Invoke-Setup @() $setupLogD13
        $d13.checks['clean_upgrade_exit'] = $code
        $d13.checks['clean_service_removed'] = -not [bool](Get-Service -Name $fakeTunnelService -ErrorAction SilentlyContinue)
        $d13.checks['clean_lease_removed'] = -not (Test-Path -LiteralPath $leasePath)
        $d13.checks['clean_watchdog_state_removed'] = -not (Test-Path -LiteralPath $watchdogStatePath)
        $d13.checks['clean_session_conf_removed'] = -not (Test-Path -LiteralPath $sessionConfPath)
        $d13.checks['clean_task_removed_not_reregistered'] = -not (Test-TaskExists $fakeWatchdogTask)
        $d13.checks['clean_data_marker_kept'] = Test-Path -LiteralPath $marker
        $d13.checks['silent_upgrade_no_tray_launch'] = (@(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -eq 0)

        $d13.checks['incomplete_service_created'] = New-FakeTunnelService
        Write-FakeSessionAndWatchdogState
        Write-FakeLeaseFile 'DetachedIntentional'
        $d13.checks['incomplete_task_created'] = New-FakeWatchdogTask
        $exePathD13 = Join-Path $installDir 'PiaConfig.exe'
        $exeHashBefore = (Get-FileHash -LiteralPath $exePathD13 -Algorithm SHA256).Hash
        $leaseLockD13 = [System.IO.File]::Open($leasePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $setupLogD13i = Join-Path (Split-Path -Parent $ResultsPath) 'setup-upgrade-incomplete.log'
            $codeIncomplete = Invoke-Setup @() $setupLogD13i
        } finally {
            $leaseLockD13.Close()
        }
        $d13.checks['incomplete_exit_nonzero'] = ($codeIncomplete -ne 0)
        $d13.checks['incomplete_install_dir_preserved'] = Test-Path -LiteralPath $exePathD13
        $d13.checks['incomplete_installed_exe_unchanged'] = ((Get-FileHash -LiteralPath $exePathD13 -Algorithm SHA256).Hash -eq $exeHashBefore)
        $d13.checks['incomplete_data_marker_preserved'] = Test-Path -LiteralPath $marker
        $d13.checks['incomplete_recovery_task_preserved'] = Test-TaskExists $fakeWatchdogTask
        $d13.checks['incomplete_recovery_lease_preserved'] = Test-Path -LiteralPath $leasePath
        $setupLogD13r = Join-Path (Split-Path -Parent $ResultsPath) 'setup-upgrade-retry.log'
        $codeRetry = Invoke-Setup @() $setupLogD13r
        $d13.checks['retry_upgrade_exit'] = $codeRetry
        $d13.checks['retry_service_removed'] = -not [bool](Get-Service -Name $fakeTunnelService -ErrorAction SilentlyContinue)
        $d13.checks['retry_lease_removed'] = -not (Test-Path -LiteralPath $leasePath)
        $d13.checks['retry_watchdog_state_removed'] = -not (Test-Path -LiteralPath $watchdogStatePath)
        $d13.checks['retry_task_removed'] = -not (Test-TaskExists $fakeWatchdogTask)
        $d13.checks['retry_data_marker_kept'] = Test-Path -LiteralPath $marker
        $routesAfterD13 = @(Get-RouteSnapshot)
        $dnsAfterD13 = @(Get-DnsSnapshot)
        $servicesAfterD13 = @(Get-KeyServiceState)
        $d13.checks['routes_unchanged'] = Test-ListEqual $routesBeforeD13 $routesAfterD13
        $d13.checks['dns_unchanged'] = Test-ListEqual $dnsBeforeD13 $dnsAfterD13
        $d13.checks['key_services_unchanged'] = Test-ListEqual $servicesBeforeD13 $servicesAfterD13
        $passD13 = ($d13.checks['dummy_service_created'] -and $d13.checks['watchdog_task_created'] -and $d13.checks['clean_upgrade_exit'] -eq 0) -and
                   $d13.checks['clean_service_removed'] -and $d13.checks['clean_lease_removed'] -and $d13.checks['clean_watchdog_state_removed'] -and
                   $d13.checks['clean_session_conf_removed'] -and $d13.checks['clean_task_removed_not_reregistered'] -and
                   $d13.checks['clean_data_marker_kept'] -and $d13.checks['silent_upgrade_no_tray_launch'] -and
                   $d13.checks['incomplete_exit_nonzero'] -and $d13.checks['incomplete_install_dir_preserved'] -and
                   $d13.checks['incomplete_installed_exe_unchanged'] -and $d13.checks['incomplete_data_marker_preserved'] -and
                   $d13.checks['incomplete_recovery_task_preserved'] -and $d13.checks['incomplete_recovery_lease_preserved'] -and
                   ($d13.checks['retry_upgrade_exit'] -eq 0) -and $d13.checks['retry_service_removed'] -and $d13.checks['retry_lease_removed'] -and
                   $d13.checks['retry_watchdog_state_removed'] -and $d13.checks['retry_task_removed'] -and $d13.checks['retry_data_marker_kept'] -and
                   $d13.checks['routes_unchanged'] -and $d13.checks['dns_unchanged'] -and $d13.checks['key_services_unchanged']
        if ($passD13) {
            $d13.status = 'passed'
            $d13.reason = 'clean upgrade ran disconnect first; incomplete cleanup aborted the upgrade preserving files/data/task; retry succeeded and data was preserved; silent install did not re-register the watchdog task'
        } else {
            $d13.reason = 'one or more D13 upgrade checks failed'
        }
    } catch {
        $d13.status = 'failed'
        $d13.reason = $_.Exception.Message
    } finally {
        Remove-FakeWatchdogTask
        Remove-FakeTunnelService
        foreach ($f in @($leasePath, $statePath, $watchdogStatePath, $sessionConfPath)) {
            try { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } } catch { }
        }
        Stop-AllAppProcesses
    }

    # ---- phase02c D12: uninstall with incomplete cleanup must abort and preserve recovery files/task
    $d12 = $phase02c.scenarios['D12']
    try {
        Stop-AllAppProcesses
        $d12.checks['service_created'] = New-FakeTunnelService
        Write-FakeSessionAndWatchdogState
        Write-FakeLeaseFile 'DetachedIntentional'
        $d12.checks['task_created'] = New-FakeWatchdogTask
        $leaseLockD12 = [System.IO.File]::Open($leasePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $uninstallAbortedCode = Invoke-Uninstall $installDir @()
        } finally {
            $leaseLockD12.Close()
        }
        $d12.checks['uninstall_attempt_exit'] = $uninstallAbortedCode
        $d12.checks['install_dir_preserved'] = (Test-Path -LiteralPath (Join-Path $installDir 'PiaConfig.exe')) -and (Test-Path -LiteralPath (Join-Path $installDir 'unins000.exe'))
        $d12.checks['uninstall_registry_preserved'] = ($null -ne (Get-UninstallEntry))
        $d12.checks['data_marker_preserved'] = Test-Path -LiteralPath $marker
        $d12.checks['recovery_lease_preserved'] = Test-Path -LiteralPath $leasePath
        $d12.checks['recovery_watchdog_state_preserved'] = Test-Path -LiteralPath $watchdogStatePath
        $d12.checks['recovery_task_preserved'] = Test-TaskExists $fakeWatchdogTask
        $d12.checks['session_conf_removed_by_disconnect'] = -not (Test-Path -LiteralPath $sessionConfPath)
        $passD12 = $d12.checks['service_created'] -and $d12.checks['task_created'] -and $d12.checks['install_dir_preserved'] -and
                   $d12.checks['uninstall_registry_preserved'] -and $d12.checks['data_marker_preserved'] -and
                   $d12.checks['recovery_lease_preserved'] -and $d12.checks['recovery_watchdog_state_preserved'] -and
                   $d12.checks['recovery_task_preserved']
        if ($passD12) {
            $d12.status = 'passed'
            $d12.reason = 'incomplete cleanup aborted the uninstall and preserved installed files, registry entry, data, lease, watchdog state and watchdog task; disconnect had already removed session.conf'
        } else {
            $failedD12 = @($d12.checks.Keys | Where-Object { $d12.checks[$_] -eq $false })
            $d12.reason = ('one or more D12 incomplete uninstall checks failed: ' + ($failedD12 -join ', '))
        }
    } catch {
        $d12.status = 'failed'
        $d12.reason = $_.Exception.Message
    } finally {
        Remove-FakeWatchdogTask
        Remove-FakeTunnelService
        foreach ($f in @($leasePath, $statePath, $watchdogStatePath, $sessionConfPath)) {
            try { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue } } catch { }
        }
        Stop-AllAppProcesses
        Wait-Until { $null -ne (Get-UninstallEntry) } 10 | Out-Null
    }

    # ---- phase02c D11 setup: fake active tunnel resources for a fully cleanable uninstall
    $d11 = $phase02c.scenarios['D11']
    $routesBeforeD11 = @(Get-RouteSnapshot)
    $dnsBeforeD11 = @(Get-DnsSnapshot)
    $servicesBeforeD11 = @(Get-KeyServiceState)
    try {
        Stop-AllAppProcesses
        $d11.checks['service_created'] = New-FakeTunnelService
        Write-FakeSessionAndWatchdogState
        Write-FakeLeaseFile 'DetachedIntentional'
        $d11.checks['task_created'] = New-FakeWatchdogTask
    } catch {
        $d11.status = 'failed'
        $d11.reason = $_.Exception.Message
    }

    # ---- uninstall keeping data (default for silent uninstall)
    [IO.File]::WriteAllText($marker, 'keep', $utf8)
    [IO.File]::WriteAllText($watchdogState, $watchdogJson, (New-Object System.Text.UTF8Encoding($false)))
    $code = Invoke-Uninstall $installDir @()
    $gone = Wait-Until { -not (Test-Path -LiteralPath $installDir) } 90
    $res.smoke.uninstall_keep_data = ($code -eq 0) -and $gone -and ($null -eq (Get-UninstallEntry)) -and (-not (Test-Path -LiteralPath $startMenuLnk)) -and (Test-NoTunnel)
    Assert $res.smoke.uninstall_keep_data 'uninstall (keep data) left files, registry entry, shortcut or tunnel behind'
    $res.smoke.keep_data_marker_kept = (Test-Path -LiteralPath $dataDir) -and (Test-Path -LiteralPath $marker)
    Assert $res.smoke.keep_data_marker_kept 'keep-data uninstall removed user data'
    $res.smoke.uninstall_only_watchdog_state_ok = (-not (Test-Path -LiteralPath $watchdogState)) -and (Test-Path -LiteralPath $marker)
    Assert $res.smoke.uninstall_only_watchdog_state_ok 'uninstall with only watchdog-state.json did not clear recovery state cleanly'

    try {
        $d11.checks['uninstall_exit'] = $code
        $d11.checks['service_removed'] = -not [bool](Get-Service -Name $fakeTunnelService -ErrorAction SilentlyContinue)
        $d11.checks['lease_removed'] = -not (Test-Path -LiteralPath $leasePath)
        $d11.checks['watchdog_state_removed'] = -not (Test-Path -LiteralPath $watchdogStatePath)
        $d11.checks['session_conf_removed'] = -not (Test-Path -LiteralPath $sessionConfPath)
        $d11.checks['watchdog_task_removed'] = -not (Test-TaskExists $fakeWatchdogTask)
        $d11.checks['data_preserved'] = Test-Path -LiteralPath $marker
        $d11.checks['uninstall_registry_removed'] = ($null -eq (Get-UninstallEntry))
        $d11.checks['no_pia_process'] = (@(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue).Count -eq 0)
        $routesAfterD11 = @(Get-RouteSnapshot)
        $dnsAfterD11 = @(Get-DnsSnapshot)
        $servicesAfterD11 = @(Get-KeyServiceState)
        $d11.checks['routes_unchanged'] = Test-ListEqual $routesBeforeD11 $routesAfterD11
        $d11.checks['dns_unchanged'] = Test-ListEqual $dnsBeforeD11 $dnsAfterD11
        $d11.checks['key_services_unchanged'] = Test-ListEqual $servicesBeforeD11 $servicesAfterD11
        $passD11 = ($d11.checks['service_created'] -and $d11.checks['task_created'] -and ($d11.checks['uninstall_exit'] -eq 0)) -and
                   $d11.checks['service_removed'] -and $d11.checks['lease_removed'] -and $d11.checks['watchdog_state_removed'] -and
                   $d11.checks['session_conf_removed'] -and $d11.checks['watchdog_task_removed'] -and $d11.checks['data_preserved'] -and
                   $d11.checks['uninstall_registry_removed'] -and $d11.checks['no_pia_process'] -and
                   $d11.checks['routes_unchanged'] -and $d11.checks['dns_unchanged'] -and $d11.checks['key_services_unchanged']
        if ($passD11) {
            $d11.status = 'passed'
            $d11.reason = 'fully cleanable fake active tunnel was removed by the uninstaller; data kept; unrelated routes/DNS/services unchanged'
        } else {
            $d11.reason = 'one or more D11 uninstall checks failed'
        }
    } catch {
        $d11.status = 'failed'
        $d11.reason = $_.Exception.Message
    } finally {
        Remove-FakeWatchdogTask
        Remove-FakeTunnelService
    }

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

    if ($snapshotsTaken) {
        $routesFinal = @(Get-RouteSnapshot)
        $dnsFinal = @(Get-DnsSnapshot)
        $servicesFinal = @(Get-KeyServiceState)
        $phase02c.snapshots.routes_unchanged = Test-ListEqual $routesInitial $routesFinal
        $phase02c.snapshots.dns_unchanged = Test-ListEqual $dnsInitial $dnsFinal
        $phase02c.snapshots.key_services_unchanged = Test-ListEqual $servicesInitial $servicesFinal
    }
    $failedPhase02c = @()
    foreach ($scenarioKey in @($phase02c.scenarios.Keys)) {
        if ([string]$phase02c.scenarios[$scenarioKey].status -ne 'passed') { $failedPhase02c += [string]$scenarioKey }
    }
    if (($failedPhase02c.Count -eq 0) -and $phase02c.snapshots.routes_unchanged -and
        $phase02c.snapshots.dns_unchanged -and $phase02c.snapshots.key_services_unchanged) {
        $phase02c.status = 'passed'
    } else {
        $phase02c.status = 'failed'
        $res.smoke.errors += ('phase02c installer scenarios failed: ' + ($failedPhase02c -join ','))
        $res.smoke.status = 'failed'
        throw ('phase02c installer scenarios failed: ' + ($failedPhase02c -join ','))
    }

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
    try { Remove-FakeWatchdogTask } catch { }
    try { Remove-FakeTunnelService } catch { }
    try {
        foreach ($f in @($leasePath, $statePath, $watchdogStatePath, $sessionConfPath)) {
            if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }
        }
    } catch { }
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
    if ($snapshotsTaken) {
        $routesFinal = @(Get-RouteSnapshot)
        $dnsFinal = @(Get-DnsSnapshot)
        $servicesFinal = @(Get-KeyServiceState)
        $phase02c.snapshots.routes_unchanged = Test-ListEqual $routesInitial $routesFinal
        $phase02c.snapshots.dns_unchanged = Test-ListEqual $dnsInitial $dnsFinal
        $phase02c.snapshots.key_services_unchanged = Test-ListEqual $servicesInitial $servicesFinal
    }
    $failedPhase02c = @()
    foreach ($scenarioKey in @($phase02c.scenarios.Keys)) {
        if ([string]$phase02c.scenarios[$scenarioKey].status -ne 'passed') { $failedPhase02c += [string]$scenarioKey }
    }
    if (($failedPhase02c.Count -eq 0) -and $phase02c.snapshots.routes_unchanged -and
        $phase02c.snapshots.dns_unchanged -and $phase02c.snapshots.key_services_unchanged) {
        $phase02c.status = 'passed'
    } else {
        $phase02c.status = 'failed'
    }
    Write-Results
}

if ($res.smoke.status -ne 'passed') { exit 1 }
Write-Host 'SMOKE TEST PASSED'
exit 0
