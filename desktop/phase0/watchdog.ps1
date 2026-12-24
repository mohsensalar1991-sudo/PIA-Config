# Phase 0 tunnel watchdog. After DelaySec it stops and deletes only services
# whose name matches Pattern (default PIAConfig*). ASCII only.
param(
    [int]$DelaySec = 60,
    [string]$Pattern = 'PIAConfig*',
    [string]$LogPath = (Join-Path $env:TEMP 'pia-config-phase0-watchdog.log')
)

$ErrorActionPreference = 'Continue'
Start-Sleep -Seconds $DelaySec
$lines = @()
$lines += ("watchdog {0} delay={1} pattern={2}" -f (Get-Date -Format o), $DelaySec, $Pattern)
try {
    $svcs = @(Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.Name -like $Pattern })
    if ($svcs.Count -eq 0) {
        $lines += 'no matching services'
    } else {
        foreach ($s in $svcs) {
            $lines += ('stop ' + $s.Name + ' (' + $s.Status + ')')
            & sc.exe stop $s.Name | Out-Null
        }
        Start-Sleep -Seconds 3
        foreach ($s in $svcs) {
            $lines += ('delete ' + $s.Name)
            & sc.exe delete $s.Name | Out-Null
        }
    }
} catch {
    $lines += ('error: ' + $_.Exception.Message)
}
try {
    Add-Content -Path $LogPath -Value ($lines -join "`n")
} catch { }
