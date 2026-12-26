# Independent safety watchdog for manual desktop tests. After DelaySec it removes ONLY the exact
# PIAConfigTunnel service and the exact PIAConfigTunnel adapter (case-insensitive exact name, no
# wildcard). It never touches other services, adapters, tasks or files. ASCII only.
param(
    [int]$DelaySec = 60,
    [string]$LogPath = (Join-Path $env:TEMP 'pia-tunnel-safety-watchdog.log')
)

$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'safe-process.ps1')
$Target = 'PIAConfigTunnel'

function Write-SafetyLog([string]$line) {
    try {
        $dir = Split-Path -Parent $LogPath
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        Add-Content -LiteralPath $LogPath -Value ((Get-Date).ToUniversalTime().ToString('o') + ' ' + $line)
    } catch { }
}

Write-SafetyLog ('safety watchdog armed; delay=' + [Math]::Max(1, $DelaySec) + 's target=' + $Target)
Start-Sleep -Seconds ([Math]::Max(1, $DelaySec))
Write-SafetyLog 'safety watchdog firing; touching exact service and adapter name only'

$svc = Get-Service -Name $Target -ErrorAction SilentlyContinue
if ($svc) {
    Write-SafetyLog ('service found status=' + $svc.Status)
    $stopResult = Invoke-TestingProcess -FilePath 'sc.exe' -Arguments @('stop', $Target) -TimeoutSec 15
    Write-SafetyLog ('sc stop exit=' + $stopResult.exit + ' timed_out=' + $stopResult.timed_out)
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $s = Get-Service -Name $Target -ErrorAction SilentlyContinue
        if (-not $s) { break }
        if ($s.Status -eq 'Stopped') { break }
        Start-Sleep -Milliseconds 300
    }
    $deleteResult = Invoke-TestingProcess -FilePath 'sc.exe' -Arguments @('delete', $Target) -TimeoutSec 15
    Write-SafetyLog ('sc delete exit=' + $deleteResult.exit + ' timed_out=' + $deleteResult.timed_out)
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        if (-not [bool](Get-Service -Name $Target -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Milliseconds 300
    }
    Write-SafetyLog ('service removed=' + (-not [bool](Get-Service -Name $Target -ErrorAction SilentlyContinue)))
} else {
    Write-SafetyLog 'service absent'
}

$adapters = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -ieq $Target })
if ($adapters.Count -gt 0) {
    foreach ($ad in $adapters) {
        Write-SafetyLog ('adapter found name=' + $ad.Name + ' status=' + $ad.Status + ' ifIndex=' + $ad.ifIndex)
        try { Disable-NetAdapter -Name $ad.Name -Confirm:$false -ErrorAction SilentlyContinue | Out-Null } catch { }
        try { Remove-NetAdapter -Name $ad.Name -Confirm:$false -ErrorAction SilentlyContinue | Out-Null } catch { }
    }
} else {
    Write-SafetyLog 'adapter absent'
}
$still = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -ieq $Target })
Write-SafetyLog ('safety watchdog done; adapter present=' + ($still.Count -gt 0))
