# PiaConfig hot update script. PowerShell 5.1 compatible; no external modules, no Git.
# Applies the small PiaConfig-HotUpdate.zip next to an installed PiaConfig build.
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$ZipPath = '',
    [switch]$DryRun,
    [switch]$NoRestart,
    [string]$InstallDir = '',
    [switch]$Rollback,
    [switch]$Elevate,
    [string]$CmdPath = ''
)

$ErrorActionPreference = 'Stop'

$script:ExitApplied = 0
$script:ExitAlreadyCurrent = 2
$script:ExitNeedSetup = 3
$script:ExitTunnelIncomplete = 4
$script:ExitError = 5
$script:ExitElevationFailed = 6

# Names taken from the application code (not from documentation):
# ServiceManager.TunnelName, NetworkOps/tunnel adapter name, WatchdogTaskManager.TaskName,
# StartupTaskManager.TaskName.
$script:ServiceName = 'PIAConfigTunnel'
$script:AdapterName = 'PIAConfigTunnel'
$script:WatchdogTaskName = 'PIAConfigTunnelWatchdog'
$script:StartupTaskName = 'PiaConfigStartup'

$script:DataDir = Join-Path $env:ProgramData 'PiaConfig'
$script:LogDir = Join-Path $script:DataDir 'logs'
$script:LogPath = Join-Path $script:LogDir 'hot-update.log'
$script:BackupRoot = Join-Path $script:DataDir 'hot-update-backup'
$script:StatePath = Join-Path $script:DataDir 'hot-update-state.json'
$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = Join-Path $env:ProgramFiles 'PiaConfig'
}
$InstallDir = $InstallDir.TrimEnd('\')

function Write-Log {
    param([string]$Message, [string]$Level = 'INFO')
    try {
        if (-not (Test-Path -LiteralPath $script:LogDir)) {
            New-Item -ItemType Directory -Path $script:LogDir -Force | Out-Null
        }
        $stamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fff')
        [System.IO.File]::AppendAllText($script:LogPath, ($stamp + 'Z [' + $Level + '] ' + $Message + "`r`n"), $script:Utf8NoBom)
    } catch {
        # logging is best effort
    }
}

function Fail {
    param([int]$Code, [string]$MessageFa, [string]$MessageEn, [string]$Detail = '')
    if (-not [string]::IsNullOrWhiteSpace($MessageEn)) { Write-Log $MessageEn 'ERROR' }
    if (-not [string]::IsNullOrWhiteSpace($Detail)) { Write-Log ('detail: ' + $Detail) 'ERROR' }
    $ex = New-Object System.Exception($MessageEn)
    $ex.Data['ExitCode'] = $Code
    $ex.Data['MessageFa'] = $MessageFa
    $ex.Data['Detail'] = $Detail
    throw $ex
}

function Test-IsAdmin {
    try {
        $identity = [System.Security.Principal.WindowsIdentity]::GetCurrent()
        $principal = New-Object System.Security.Principal.WindowsPrincipal -ArgumentList $identity
        return $principal.IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch {
        return $false
    }
}

function Test-SafeRelativePath {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    if ($Path.StartsWith('/')) { return $false }
    if ($Path.Contains('\')) { return $false }
    if ($Path.Contains(':')) { return $false }
    $parts = $Path.Split('/')
    foreach ($part in $parts) {
        if ($part.Length -eq 0) { return $false }
        if ($part -eq '.' -or $part -eq '..') { return $false }
        if ($part -match '[<>:"|?*]') { return $false }
    }
    return $true
}

function Join-RelativePath {
    param([string]$BaseDir, [string]$RelativePath)
    return (Join-Path $BaseDir ($RelativePath.Replace('/', '\')))
}

function Get-FileSha256 {
    param([string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try {
            $bytes = $sha.ComputeHash($stream)
            return ([System.BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
        } finally {
            $stream.Dispose()
        }
    } finally {
        $sha.Dispose()
    }
}

function Test-HasProperty {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $false }
    return (@($Object.PSObject.Properties.Name) -contains $Name)
}

function Test-TaskExists {
    param([string]$TaskName)
    try {
        $schtasks = Join-Path $env:SystemRoot 'System32\schtasks.exe'
        & $schtasks /Query /TN $TaskName 2>$null | Out-Null
        return ($LASTEXITCODE -eq 0)
    } catch {
        return $false
    }
}

function Test-ConnectionNameMatches {
    param([string]$GuidValue)
    $guid = ([string]$GuidValue).Trim()
    if ($guid.Length -eq 0) { return $false }
    if (-not $guid.StartsWith('{')) { $guid = '{' + $guid + '}' }
    $key = 'HKLM:\SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}\' + $guid + '\Connection'
    try {
        $item = Get-ItemProperty -Path $key -Name Name -ErrorAction SilentlyContinue
        if ($null -eq $item) { return $false }
        return ([string]$item.Name -ieq $script:AdapterName)
    } catch {
        return $false
    }
}

function Test-TunnelAdapterExists {
    $root = 'HKLM:\SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}'
    if (-not (Test-Path -Path $root)) { return $false }
    foreach ($item in @(Get-ChildItem -Path $root -ErrorAction SilentlyContinue)) {
        if (Test-ConnectionNameMatches ([string]$item.PSChildName)) { return $true }
    }
    return $false
}

function Test-TunnelWintunDeviceExists {
    $root = 'HKLM:\SYSTEM\CurrentControlSet\Enum\SWD\Wintun'
    if (-not (Test-Path -Path $root)) { return $false }
    foreach ($item in @(Get-ChildItem -Path $root -ErrorAction SilentlyContinue)) {
        if (Test-ConnectionNameMatches ([string]$item.PSChildName)) { return $true }
        $v1 = Get-ItemProperty -Path $item.PSPath -Name NetCfgInstanceId -ErrorAction SilentlyContinue
        if ($null -ne $v1 -and (Test-ConnectionNameMatches ([string]$v1.NetCfgInstanceId))) { return $true }
        $v2 = Get-ItemProperty -Path ($item.PSPath + '\Device Parameters') -Name NetCfgInstanceId -ErrorAction SilentlyContinue
        if ($null -ne $v2 -and (Test-ConnectionNameMatches ([string]$v2.NetCfgInstanceId))) { return $true }
    }
    return $false
}

function Get-TunnelResources {
    $items = @()
    if ($null -ne (Get-Service -Name $script:ServiceName -ErrorAction SilentlyContinue)) {
        $items += ('service:' + $script:ServiceName)
    }
    if (Test-TunnelAdapterExists) { $items += ('adapter:' + $script:AdapterName) }
    if (Test-TunnelWintunDeviceExists) { $items += ('wintun:' + $script:AdapterName) }
    foreach ($name in @('state.json', 'tunnel-lease.json', 'session.conf', 'watchdog-state.json')) {
        if (Test-Path -LiteralPath (Join-Path $script:DataDir $name)) { $items += ('file:' + $name) }
    }
    return $items
}

function Invoke-ProcessHidden {
    param([string]$FileName, [string]$Arguments, [int]$TimeoutSec = 120)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FileName
    $psi.Arguments = $Arguments
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    if (-not $proc.WaitForExit($TimeoutSec * 1000)) {
        try { $proc.Kill() } catch { }
        return -1
    }
    return $proc.ExitCode
}

function Stop-PiaConfigProcesses {
    $taskkill = Join-Path $env:SystemRoot 'System32\taskkill.exe'
    [void](Invoke-ProcessHidden $taskkill '/IM PiaConfig.exe /F /T' 30)
    Start-Sleep -Milliseconds 500
    for ($i = 0; $i -lt 30; $i++) {
        $procs = @(Get-Process -Name 'PiaConfig' -ErrorAction SilentlyContinue)
        if ($procs.Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Stop-TunnelIfNeeded {
    param([string]$ExePath)
    $resources = @(Get-TunnelResources)
    if ($resources.Count -eq 0) {
        Write-Log 'tunnel resources absent; disconnect not needed'
        return
    }
    Write-Log ('tunnel resources present: ' + ($resources -join ','))
    if (-not (Test-Path -LiteralPath $ExePath)) {
        Fail $script:ExitTunnelIncomplete 'پاک سازی تونل کامل انجام نشد؛ فایل ها و داده ها دست نخورده باقی ماندند.' 'cannot disconnect because PiaConfig.exe is missing' ('resources=' + ($resources -join ','))
    }
    $code = Invoke-ProcessHidden $ExePath 'disconnect' 120
    $left = @(Get-TunnelResources)
    if ($code -eq 0 -and $left.Count -gt 0) {
        # Adapter removal can finish slightly after disconnect exits; wait briefly before failing.
        for ($i = 0; $i -lt 10 -and $left.Count -gt 0; $i++) {
            Start-Sleep -Milliseconds 500
            $left = @(Get-TunnelResources)
        }
        if ($left.Count -eq 0) {
            Write-Log ('tunnel adapter removal completed after retry wait: attempts=' + ($i + 1))
        }
    } elseif ($code -ne 0) {
        Start-Sleep -Milliseconds 500
        $left = @(Get-TunnelResources)
    }
    if ($code -ne 0 -or $left.Count -gt 0) {
        Fail $script:ExitTunnelIncomplete 'پاک سازی تونل کامل انجام نشد؛ فایل ها و داده ها دست نخورده باقی ماندند.' ('tunnel cleanup incomplete: disconnect exit=' + $code + ' remaining=' + ($left -join ',') + '; recovery files and data preserved')
    }
    Write-Log 'tunnel cleanup verified after disconnect'
}

function Start-PiaConfigApp {
    param([string]$ExePath)
    if (-not (Test-Path -LiteralPath $ExePath)) { return }
    try {
        # The app is requireAdministrator; launch the same exe normally (no explorer workaround).
        Start-Process -FilePath $ExePath -WorkingDirectory (Split-Path -Parent $ExePath) | Out-Null
        Write-Log ('app started: ' + $ExePath)
    } catch {
        Write-Log ('app start failed: ' + $_.Exception.Message) 'WARN'
        Write-Host 'هشدار: برنامه به طور خودکار اجرا نشد؛ آن را دستی باز کنید.' -ForegroundColor Yellow
    }
}

function Read-AppliedState {
    if (-not (Test-Path -LiteralPath $script:StatePath)) { return $null }
    try {
        return (Get-Content -LiteralPath $script:StatePath -Raw | ConvertFrom-Json)
    } catch {
        return $null
    }
}

function Write-AppliedState {
    param([string]$Version, [string]$Commit, [string]$AppliedAt)
    try {
        if (-not (Test-Path -LiteralPath $script:DataDir)) {
            New-Item -ItemType Directory -Path $script:DataDir -Force | Out-Null
        }
        $obj = [ordered]@{
            app_version = $Version
            commit_sha = $Commit
            applied_at_utc = $AppliedAt
        }
        $json = $obj | ConvertTo-Json -Depth 4
        [System.IO.File]::WriteAllText($script:StatePath, $json, $script:Utf8NoBom)
    } catch {
        Write-Log ('state write failed: ' + $_.Exception.Message) 'WARN'
    }
}

function Read-HotUpdatePackage {
    param([string]$ZipFile, [string]$ExtractDir)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (-not (Test-Path -LiteralPath $ZipFile)) { throw 'zip file not found' }
    $zipFull = (Resolve-Path -LiteralPath $ZipFile).Path
    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipFull)
    try {
        $manifestEntry = $null
        $entryByName = @{}
        foreach ($entry in $zip.Entries) {
            $name = [string]$entry.FullName
            if (-not (Test-SafeRelativePath $name)) { throw ('unsafe zip entry path: ' + $name) }
            if ($entryByName.ContainsKey($name)) { throw ('duplicate zip entry: ' + $name) }
            $entryByName[$name] = $entry
            if ($name -eq 'manifest.json') {
                if ($null -ne $manifestEntry) { throw 'duplicate manifest.json' }
                $manifestEntry = $entry
            } elseif (-not $name.StartsWith('files/')) {
                throw ('unexpected zip entry: ' + $name)
            }
        }
        if ($null -eq $manifestEntry) { throw 'manifest.json is missing' }
        $stream = $manifestEntry.Open()
        $reader = New-Object System.IO.StreamReader -ArgumentList $stream, ([System.Text.Encoding]::UTF8)
        try { $manifestText = $reader.ReadToEnd() } finally { $reader.Dispose(); $stream.Dispose() }
        $manifest = $manifestText | ConvertFrom-Json
        if ($null -eq $manifest) { throw 'manifest.json is empty' }
        foreach ($field in @('manifest_version', 'app_version', 'commit_sha', 'run_id', 'run_number', 'built_at_utc', 'setup_sha256', 'setup_size_bytes', 'files')) {
            if (-not (Test-HasProperty $manifest $field)) { throw ('missing manifest field: ' + $field) }
        }
        if ([int]$manifest.manifest_version -ne 1) { throw 'unsupported manifest_version' }
        if ([string]$manifest.app_version -notmatch '^\d+\.\d+\.\d+$') { throw 'invalid app_version' }
        if ([string]$manifest.commit_sha -notmatch '^[0-9a-fA-F]{7,64}$') { throw 'invalid commit_sha' }
        if (([string]$manifest.setup_sha256).ToLowerInvariant() -notmatch '^[0-9a-f]{64}$') { throw 'invalid setup_sha256' }
        if ([int64]$manifest.setup_size_bytes -le 0) { throw 'invalid setup_size_bytes' }
        $files = @($manifest.files)
        if ($files.Count -eq 0) { throw 'manifest files are empty' }
        $seen = @{}
        $payloadEntries = @()
        foreach ($entry in $files) {
            if ($null -eq $entry) { throw 'null manifest file entry' }
            $rel = [string]$entry.path
            if (-not (Test-SafeRelativePath $rel)) { throw ('unsafe manifest path: ' + $rel) }
            $key = $rel.ToLowerInvariant()
            if ($seen.ContainsKey($key)) { throw ('duplicate manifest path: ' + $rel) }
            $seen[$key] = $true
            if (-not (Test-HasProperty $entry 'size') -or -not (Test-HasProperty $entry 'sha256') -or -not (Test-HasProperty $entry 'in_payload')) {
                throw ('manifest entry missing fields: ' + $rel)
            }
            if (([string]$entry.sha256).ToLowerInvariant() -notmatch '^[0-9a-f]{64}$') { throw ('invalid sha256 for ' + $rel) }
            if ([int64]$entry.size -lt 0) { throw ('invalid size for ' + $rel) }
            if ($key.EndsWith('.pdb')) { throw ('pdb file in manifest: ' + $rel) }
            $leaf = $rel.Substring($rel.LastIndexOf('/') + 1).ToLowerInvariant()
            if ($key.EndsWith('.conf') -or $leaf -eq 'account.json' -or $leaf -eq 'credentials.dat' -or $leaf -eq 'session.conf' -or $leaf -eq 'token.dat') {
                throw ('credential-like file in manifest: ' + $rel)
            }
            if (-not ($entry.in_payload -is [bool])) { throw ('in_payload is not boolean for ' + $rel) }
            if ($entry.in_payload -eq $true) { $payloadEntries += $entry }
        }
        $payloadDir = Join-Path $ExtractDir 'files'
        if (-not (Test-Path -LiteralPath $payloadDir)) { New-Item -ItemType Directory -Path $payloadDir -Force | Out-Null }
        $payloadMap = @{}
        foreach ($entry in $payloadEntries) {
            $rel = [string]$entry.path
            $zipName = 'files/' + $rel
            if (-not $entryByName.ContainsKey($zipName)) { throw ('payload file missing from zip: ' + $rel) }
            $zipEntry = $entryByName[$zipName]
            $dest = Join-RelativePath $payloadDir $rel
            $destDir = Split-Path -Parent $dest
            if ($destDir -and -not (Test-Path -LiteralPath $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($zipEntry, $dest, $true)
            $length = (Get-Item -LiteralPath $dest).Length
            if ([int64]$length -ne [int64]$entry.size) { throw ('payload size mismatch for ' + $rel) }
            $sha = Get-FileSha256 $dest
            if ($sha -ne ([string]$entry.sha256).ToLowerInvariant()) { throw ('payload sha256 mismatch for ' + $rel) }
            $payloadMap[$rel.ToLowerInvariant()] = $dest
        }
        foreach ($name in $entryByName.Keys) {
            if ($name.StartsWith('files/')) {
                $rel = $name.Substring(6)
                if (-not $payloadMap.ContainsKey($rel.ToLowerInvariant())) { throw ('unexpected payload file in zip: ' + $name) }
            }
        }
        return [pscustomobject]@{
            Manifest = $manifest
            Files = $files
            PayloadMap = $payloadMap
            PayloadDir = $payloadDir
        }
    } finally {
        $zip.Dispose()
    }
}

function Get-UpdateDiff {
    param($Package, [string]$InstallDir)
    foreach ($entry in $Package.Files) {
        $rel = [string]$entry.path
        if ([bool]$entry.in_payload) { continue }
        $dest = Join-RelativePath $InstallDir $rel
        if (-not (Test-Path -LiteralPath $dest)) {
            return [pscustomobject]@{ Compatible = $false; Mismatch = ($rel + ' (missing)'); Files = @() }
        }
        if ((Get-FileSha256 $dest) -ne ([string]$entry.sha256).ToLowerInvariant()) {
            return [pscustomobject]@{ Compatible = $false; Mismatch = ($rel + ' (hash mismatch)'); Files = @() }
        }
    }
    $diff = @()
    foreach ($entry in $Package.Files) {
        if (-not [bool]$entry.in_payload) { continue }
        $rel = [string]$entry.path
        $dest = Join-RelativePath $InstallDir $rel
        $needs = $true
        if (Test-Path -LiteralPath $dest) {
            if ((Get-FileSha256 $dest) -eq ([string]$entry.sha256).ToLowerInvariant()) { $needs = $false }
        }
        if ($needs) { $diff += $entry }
    }
    return [pscustomobject]@{ Compatible = $true; Mismatch = ''; Files = $diff }
}

function New-HotUpdateBackup {
    param([string]$InstallDir, [string]$Version, $DiffFiles, [string]$PrevVersion, [string]$PrevCommit, [bool]$HadPrevState)
    if (-not (Test-Path -LiteralPath $script:BackupRoot)) {
        New-Item -ItemType Directory -Path $script:BackupRoot -Force | Out-Null
    }
    $stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmssfff')
    $name = $Version + '-' + $stamp
    $dir = Join-Path $script:BackupRoot $name
    $suffix = 1
    while (Test-Path -LiteralPath $dir) {
        $name = $Version + '-' + $stamp + '-' + $suffix
        $dir = Join-Path $script:BackupRoot $name
        $suffix++
    }
    $filesDir = Join-Path $dir 'files'
    New-Item -ItemType Directory -Path $filesDir -Force | Out-Null
    $entries = @()
    foreach ($entry in $DiffFiles) {
        $rel = [string]$entry.path
        $dest = Join-RelativePath $InstallDir $rel
        $existed = Test-Path -LiteralPath $dest
        $size = [int64]0
        $sha = ''
        if ($existed) {
            $size = [int64](Get-Item -LiteralPath $dest).Length
            $sha = Get-FileSha256 $dest
            $bkp = Join-RelativePath $filesDir $rel
            $bdir = Split-Path -Parent $bkp
            if ($bdir -and -not (Test-Path -LiteralPath $bdir)) { New-Item -ItemType Directory -Path $bdir -Force | Out-Null }
            Copy-Item -LiteralPath $dest -Destination $bkp -Force
        }
        $entries += [ordered]@{
            path = $rel
            existed = [bool]$existed
            size = $size
            sha256 = $sha
        }
    }
    $meta = [ordered]@{
        backup_version = 1
        target_app_version = $Version
        created_at_utc = (Get-Date).ToUniversalTime().ToString('o')
        previous_app_version = $PrevVersion
        previous_commit_sha = $PrevCommit
        had_previous_state = [bool]$HadPrevState
        files = @($entries)
    }
    $json = $meta | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText((Join-Path $dir 'backup.json'), $json, $script:Utf8NoBom)
    Write-Log ('backup created: ' + $dir)
    return $dir
}

function Restore-BackupFiles {
    param([string]$BackupDir, [string]$InstallDir)
    $metaPath = Join-Path $BackupDir 'backup.json'
    if (-not (Test-Path -LiteralPath $metaPath)) { throw 'backup.json is missing' }
    $meta = Get-Content -LiteralPath $metaPath -Raw | ConvertFrom-Json
    $files = @($meta.files)
    foreach ($entry in $files) {
        $rel = [string]$entry.path
        if (-not (Test-SafeRelativePath $rel)) { throw ('unsafe backup path: ' + $rel) }
        $dest = Join-RelativePath $InstallDir $rel
        if ([bool]$entry.existed) {
            $src = Join-RelativePath (Join-Path $BackupDir 'files') $rel
            if (-not (Test-Path -LiteralPath $src)) { throw ('backup file is missing: ' + $rel) }
            if ((Get-FileSha256 $src) -ne ([string]$entry.sha256).ToLowerInvariant()) { throw ('backup hash mismatch: ' + $rel) }
            $destDir = Split-Path -Parent $dest
            if ($destDir -and -not (Test-Path -LiteralPath $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
            Copy-Item -LiteralPath $src -Destination $dest -Force
            if ((Get-FileSha256 $dest) -ne ([string]$entry.sha256).ToLowerInvariant()) { throw ('restored hash mismatch: ' + $rel) }
        } else {
            if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Force }
        }
    }
    return $meta
}

function Remove-OldBackups {
    param([int]$Keep = 3)
    try {
        if (-not (Test-Path -LiteralPath $script:BackupRoot)) { return }
        $dirs = @(Get-ChildItem -LiteralPath $script:BackupRoot -Directory -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending)
        if ($dirs.Count -le $Keep) { return }
        for ($i = $Keep; $i -lt $dirs.Count; $i++) {
            try {
                Remove-Item -LiteralPath $dirs[$i].FullName -Recurse -Force
                Write-Log ('pruned old backup: ' + $dirs[$i].Name)
            } catch {
                Write-Log ('prune failed: ' + $dirs[$i].Name + ' ' + $_.Exception.Message) 'WARN'
            }
        }
    } catch {
        Write-Log ('prune backups failed: ' + $_.Exception.Message) 'WARN'
    }
}

function Get-LatestBackupDir {
    if (-not (Test-Path -LiteralPath $script:BackupRoot)) { return $null }
    $dirs = @(Get-ChildItem -LiteralPath $script:BackupRoot -Directory -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending)
    if ($dirs.Count -eq 0) { return $null }
    return $dirs[0].FullName
}

function Invoke-Rollback {
    param([string]$InstallDir, [bool]$DryRun, [bool]$NoRestart)
    $backupDir = Get-LatestBackupDir
    if ($null -eq $backupDir) {
        Fail $script:ExitError 'پشتیبانی برای برگرداندن پیدا نشد.' 'no backup directory found under ' + $script:BackupRoot
    }
    $metaPath = Join-Path $backupDir 'backup.json'
    if (-not (Test-Path -LiteralPath $metaPath)) { Fail $script:ExitError 'فایل اطلاعات پشتیبان پیدا نشد.' ('backup.json missing in ' + $backupDir) }
    $meta = Get-Content -LiteralPath $metaPath -Raw | ConvertFrom-Json
    $files = @($meta.files)
    Write-Log ('rollback requested: backup=' + $backupDir + ' files=' + $files.Count)
    if ($DryRun) {
        Write-Host 'اجرای آزمایشی برگرداندن پشتیبان (DryRun): هیچ فایلی تغییر نکرد.'
        Write-Host ('پشتیبان: ' + $backupDir)
        Write-Host 'فایل های برگشت داده شونده:'
        foreach ($entry in $files) { Write-Host (' - ' + [string]$entry.path) }
        return $script:ExitApplied
    }
    $installedExe = Join-Path $InstallDir 'PiaConfig.exe'
    Stop-TunnelIfNeeded -ExePath $installedExe
    if (-not (Stop-PiaConfigProcesses)) {
        Fail $script:ExitError 'برنامه PiaConfig بسته نشد؛ فایل ها تغییر نکردند.' 'failed to stop PiaConfig processes before rollback'
    }
    try {
        $restoredMeta = Restore-BackupFiles -BackupDir $backupDir -InstallDir $InstallDir
    } catch {
        Fail $script:ExitError 'برگرداندن پشتیبان ناموفق بود؛ پشتیبان دست نخورده باقی ماند.' ('rollback restore failed: ' + $_.Exception.Message)
    }
    try {
        if ([bool]$restoredMeta.had_previous_state) {
            Write-AppliedState -Version ([string]$restoredMeta.previous_app_version) -Commit ([string]$restoredMeta.previous_commit_sha) -AppliedAt ((Get-Date).ToUniversalTime().ToString('o'))
        } else {
            if (Test-Path -LiteralPath $script:StatePath) { Remove-Item -LiteralPath $script:StatePath -Force }
        }
    } catch {
        Write-Log ('rollback state restore failed: ' + $_.Exception.Message) 'WARN'
    }
    Write-Log ('rollback applied from ' + $backupDir)
    Write-Host 'آخرین پشتیبان با موفقیت برگردانده شد.'
    Write-Host ('پشتیبان: ' + $backupDir)
    Write-Host 'فایل های برگشت داده شده:'
    foreach ($entry in $files) { Write-Host (' - ' + [string]$entry.path) }
    if (-not $NoRestart) { Start-PiaConfigApp $installedExe }
    return $script:ExitApplied
}

function Quote-ProcessArgument {
    param([string]$Value)
    if ([string]::IsNullOrEmpty($Value)) { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    return '"' + $Value.Replace('"', '\"') + '"'
}

function Invoke-ElevationRequest {
    param([string]$CmdPath, [string]$ZipPath)
    try {
        if ([string]::IsNullOrWhiteSpace($CmdPath)) { throw 'cmd path is missing' }
        if (-not (Test-Path -LiteralPath $CmdPath)) { throw ('cmd file not found: ' + $CmdPath) }
        $scriptPath = Join-Path (Split-Path -Parent $CmdPath) 'Update-PiaConfig.ps1'
        if (-not (Test-Path -LiteralPath $scriptPath)) {
            if (-not [string]::IsNullOrWhiteSpace($PSCommandPath) -and (Test-Path -LiteralPath $PSCommandPath)) {
                $scriptPath = $PSCommandPath
            } else {
                throw ('update script not found next to cmd: ' + $CmdPath)
            }
        }
        $psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        if (-not (Test-Path -LiteralPath $psExe)) { $psExe = 'powershell.exe' }
        # Elevate PowerShell directly and pass -File with explicit arguments: elevating a .cmd
        # breaks batch arguments containing spaces (the elevated batch sees a truncated %1).
        $arguments = '-NoExit -NoProfile -ExecutionPolicy Bypass -File ' + (Quote-ProcessArgument $scriptPath)
        if (-not [string]::IsNullOrWhiteSpace($ZipPath)) {
            $arguments += ' -ZipPath ' + (Quote-ProcessArgument $ZipPath)
        }
        Start-Process -FilePath $psExe -Verb RunAs -ArgumentList $arguments -ErrorAction Stop | Out-Null
        Write-Log ('elevation requested: powershell=' + $psExe + ' script=' + $scriptPath)
        return $script:ExitApplied
    } catch {
        $detail = $_.Exception.Message
        Write-Log ('elevation failed: ' + $detail) 'ERROR'
        Write-Host 'درخواست دسترسی Administrator لغو یا ناموفق بود؛ به روزرسانی انجام نشد.' -ForegroundColor Red
        Write-Host ('جزئیات: ' + $detail)
        Write-Host ('اجرای دوباره با دسترسی Administrator یا تایید UAC لازم است.')
        return $script:ExitElevationFailed
    }
}

function Invoke-Main {
    if ($Elevate) {
        return (Invoke-ElevationRequest -CmdPath $CmdPath -ZipPath $ZipPath)
    }
    if (-not (Test-IsAdmin) -and -not $DryRun) {
        Fail $script:ExitError 'برای تغییر فایل ها دسترسی Administrator لازم است؛ Update-PiaConfig.cmd را اجرا کنید.' 'script is not running as Administrator'
    }
    $installedExe = Join-Path $InstallDir 'PiaConfig.exe'
    $prevState = Read-AppliedState
    $hadPrevState = ($null -ne $prevState)
    # The previous-version label always describes the installed executable. hot-update-state.json
    # can belong to an older apply (for example after installing Setup.exe over it), so it is only
    # used for the previous commit, never for the version label.
    $prevVersion = ''
    $prevCommit = 'unknown'
    if ($hadPrevState) {
        if (Test-HasProperty $prevState 'commit_sha') { $prevCommit = [string]$prevState.commit_sha }
    }
    if (Test-Path -LiteralPath $installedExe) {
        try {
            $vi = (Get-Item -LiteralPath $installedExe).VersionInfo
            $productVersion = ([string]$vi.ProductVersion).Trim()
            $fileVersion = ([string]$vi.FileVersion).Trim()
            if (-not [string]::IsNullOrWhiteSpace($productVersion)) { $prevVersion = $productVersion }
            elseif (-not [string]::IsNullOrWhiteSpace($fileVersion)) { $prevVersion = $fileVersion }
        } catch { }
    }
    if ([string]::IsNullOrWhiteSpace($prevVersion)) { $prevVersion = 'نامشخص' }
    if ([string]::IsNullOrWhiteSpace($prevCommit)) { $prevCommit = 'unknown' }

    if ($Rollback) {
        return (Invoke-Rollback -InstallDir $InstallDir -DryRun ([bool]$DryRun) -NoRestart ([bool]$NoRestart))
    }

    if ([string]::IsNullOrWhiteSpace($ZipPath)) {
        Fail $script:ExitError 'مسیر فایل zip مشخص نشده است؛ فایل zip را روی Update-PiaConfig.cmd بکشید یا مسیر آن را به عنوان پارامتر بدهید.' 'zip path is missing'
    }
    $zipResolved = (Resolve-Path -LiteralPath $ZipPath -ErrorAction Stop).Path
    $tempRoot = Join-Path $env:TEMP ('PiaConfigHotUpdate-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    try {
        $package = $null
        try {
            $package = Read-HotUpdatePackage -ZipFile $zipResolved -ExtractDir $tempRoot
        } catch {
            Fail $script:ExitError 'فایل zip یا manifest معتبر نیست (خطای hash/manifest).' ('package validation failed: ' + $_.Exception.Message)
        }
        $manifest = $package.Manifest
        $newVersion = [string]$manifest.app_version
        $newCommit = [string]$manifest.commit_sha
        $diffResult = Get-UpdateDiff -Package $package -InstallDir $InstallDir
        if (-not $diffResult.Compatible) {
            Fail $script:ExitNeedSetup 'ساختار نصب عوض شده؛ Setup.exe همین run را نصب کن' ('compatibility check failed: ' + $diffResult.Mismatch)
        }
        $diffFiles = @($diffResult.Files)
        Write-Log ('package validated: version=' + $newVersion + ' commit=' + $newCommit + ' run_id=' + [string]$manifest.run_id + ' files=' + $package.Files.Count + ' payload=' + $package.PayloadMap.Count + ' changed=' + $diffFiles.Count)
        if ($diffFiles.Count -eq 0) {
            Write-Host 'برنامه از قبل به روز است.'
            Write-Host ('نسخه: ' + $newVersion + '  commit: ' + $newCommit)
            return $script:ExitAlreadyCurrent
        }
        if ($DryRun) {
            Write-Host 'اجرای آزمایشی (DryRun): هیچ فایلی تغییر نکرد.'
            Write-Host ('نسخه قبلی: ' + $prevVersion + '  commit: ' + $prevCommit)
            Write-Host ('نسخه جدید: ' + $newVersion + '  commit: ' + $newCommit)
            Write-Host 'فایل های جایگزین شونده:'
            foreach ($entry in $diffFiles) { Write-Host (' - ' + [string]$entry.path) }
            Write-Log ('dry-run: would replace ' + $diffFiles.Count + ' file(s)')
            return $script:ExitApplied
        }

        $watchdogBefore = Test-TaskExists $script:WatchdogTaskName
        $startupBefore = Test-TaskExists $script:StartupTaskName
        Write-Log ('tasks before: ' + $script:WatchdogTaskName + '=' + $watchdogBefore + ' ' + $script:StartupTaskName + '=' + $startupBefore)

        Stop-TunnelIfNeeded -ExePath $installedExe

        if (-not (Stop-PiaConfigProcesses)) {
            Fail $script:ExitError 'برنامه PiaConfig بسته نشد؛ فایل ها تغییر نکردند.' 'failed to stop PiaConfig processes'
        }
        Write-Log 'PiaConfig processes stopped'

        $backupDir = New-HotUpdateBackup -InstallDir $InstallDir -Version $newVersion -DiffFiles $diffFiles -PrevVersion $prevVersion -PrevCommit $prevCommit -HadPrevState $hadPrevState
        $copyError = ''
        try {
            $copied = 0
            $failAfter = -1
            if (-not [string]::IsNullOrWhiteSpace($env:PIACONFIG_HOTUPDATE_TEST_FAIL_AFTER_COPIES)) {
                try { $failAfter = [int]$env:PIACONFIG_HOTUPDATE_TEST_FAIL_AFTER_COPIES } catch { $failAfter = -1 }
            }
            foreach ($entry in $diffFiles) {
                $rel = [string]$entry.path
                $src = $package.PayloadMap[$rel.ToLowerInvariant()]
                $dest = Join-RelativePath $InstallDir $rel
                $destDir = Split-Path -Parent $dest
                if ($destDir -and -not (Test-Path -LiteralPath $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
                Copy-Item -LiteralPath $src -Destination $dest -Force
                $copied++
                Write-Log ('copied ' + $rel)
                if ($failAfter -ge 1 -and $copied -ge $failAfter) {
                    throw ('simulated copy failure after ' + $copied + ' file(s)')
                }
            }
            foreach ($entry in $diffFiles) {
                $rel = [string]$entry.path
                $dest = Join-RelativePath $InstallDir $rel
                if (-not (Test-Path -LiteralPath $dest)) { throw ('destination missing after copy: ' + $rel) }
                $length = (Get-Item -LiteralPath $dest).Length
                if ([int64]$length -ne [int64]$entry.size) { throw ('destination size mismatch: ' + $rel) }
                if ((Get-FileSha256 $dest) -ne ([string]$entry.sha256).ToLowerInvariant()) { throw ('destination hash mismatch: ' + $rel) }
            }
        } catch {
            $copyError = $_.Exception.Message
            Write-Log ('copy failed: ' + $copyError) 'ERROR'
            $restoreFailed = $false
            try {
                [void](Restore-BackupFiles -BackupDir $backupDir -InstallDir $InstallDir)
                Write-Log ('automatic restore completed from ' + $backupDir)
            } catch {
                $restoreFailed = $true
                Write-Log ('automatic restore failed: ' + $_.Exception.Message) 'ERROR'
            }
            if (-not $restoreFailed -and -not $NoRestart) { Start-PiaConfigApp $installedExe }
            if ($restoreFailed) {
                Fail $script:ExitError 'کپی فایل ها ناموفق بود و برگرداندن خودکار هم کامل نشد؛ پشتیبان در مسیر گزارش شده محفوظ است.' ('copy failed and automatic restore failed: ' + $copyError)
            }
            Fail $script:ExitError 'کپی فایل ها ناموفق بود؛ تغییرات قبلی به طور خودکار از پشتیبان برگشت داده شد.' ('copy failed and was automatically restored from backup: ' + $copyError)
        }

        Write-AppliedState -Version $newVersion -Commit $newCommit -AppliedAt ((Get-Date).ToUniversalTime().ToString('o'))
        $watchdogAfter = Test-TaskExists $script:WatchdogTaskName
        $startupAfter = Test-TaskExists $script:StartupTaskName
        if ($watchdogAfter -ne $watchdogBefore -or $startupAfter -ne $startupBefore) {
            Write-Log ('tasks changed during update: ' + $script:WatchdogTaskName + '=' + $watchdogAfter + ' ' + $script:StartupTaskName + '=' + $startupAfter) 'WARN'
        }
        Remove-OldBackups -Keep 3
        Write-Log ('hot update applied: version=' + $newVersion + ' commit=' + $newCommit + ' replaced=' + $diffFiles.Count + ' backup=' + $backupDir)
        Write-Host 'به روزرسانی با موفقیت اعمال شد.'
        Write-Host ('نسخه قبلی: ' + $prevVersion + '  commit: ' + $prevCommit)
        Write-Host ('نسخه جدید: ' + $newVersion + '  commit: ' + $newCommit)
        Write-Host 'فایل های جایگزین شده:'
        foreach ($entry in $diffFiles) { Write-Host (' - ' + [string]$entry.path) }
        Write-Host ('پشتیبان: ' + $backupDir)
        if (-not $NoRestart) {
            Start-PiaConfigApp $installedExe
            Write-Host 'برنامه دوباره اجرا شد.'
        } else {
            Write-Host 'برنامه اجرا نشد (NoRestart).'
        }
        return $script:ExitApplied
    } finally {
        try { if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue } } catch { }
    }
}

$finalCode = $script:ExitError
try {
    $finalCode = Invoke-Main
} catch {
    $ex = $_.Exception
    $code = $script:ExitError
    $messageFa = 'خطا در به روزرسانی؛ جزئیات در فایل لاگ ثبت شد.'
    if ($null -ne $ex.Data -and $ex.Data.Contains('ExitCode')) {
        $code = [int]$ex.Data['ExitCode']
        if ($ex.Data.Contains('MessageFa')) { $messageFa = [string]$ex.Data['MessageFa'] }
    } else {
        Write-Log ('unexpected error: ' + $ex.Message) 'ERROR'
    }
    Write-Host $messageFa -ForegroundColor Red
    Write-Host ('لاگ: ' + $script:LogPath)
    $finalCode = $code
}
exit $finalCode
