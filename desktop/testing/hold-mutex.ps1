# Holds one of PiaConfig's global named mutexes for a fixed time (A18 and contention tests).
# Run from an elevated PowerShell window. ASCII only.
param(
    [ValidateSet('Operation', 'Watchdog', 'Lease')][string]$Mutex = 'Operation',
    [int]$Seconds = 30,
    [string]$ReadyFile = ''
)

$ErrorActionPreference = 'Stop'
$names = @{
    Operation = 'Global\PiaConfigTunnelOperationMutex'
    Watchdog = 'Global\PiaConfigTunnelWatchdogMutex'
    Lease = 'Global\PiaConfigLeaseMutex'
}
$name = $names[$Mutex]
$m = [System.Threading.Mutex]::new($false, $name)
$acquired = $false
try {
    try { $acquired = $m.WaitOne(10000) }
    catch [System.Threading.AbandonedMutexException] { $acquired = $true }
    if (-not $acquired) {
        Write-Error ('could not acquire ' + $name + ' within 10s')
        exit 1
    }
    if ($ReadyFile) {
        $dir = Split-Path -Parent $ReadyFile
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        [IO.File]::WriteAllText($ReadyFile, 'LOCKED ' + $name, (New-Object System.Text.UTF8Encoding($false)))
    }
    Write-Host ('LOCKED ' + $name + ' for ' + [Math]::Max(1, $Seconds) + 's')
    Start-Sleep -Seconds ([Math]::Max(1, $Seconds))
} finally {
    if ($acquired) {
        try { $m.ReleaseMutex() } catch { }
    }
    try { $m.Dispose() } catch { }
    if ($acquired) { Write-Host ('RELEASED ' + $name) }
}
