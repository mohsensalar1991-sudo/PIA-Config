# SYSTEM safety task handler for phase 4 tests. It runs as SYSTEM, waits DelaySec, then:
# 1) runs PiaConfig.exe disconnect, 2) removes firewall rules whose Name/DisplayName starts with
# RulesPrefix (PiaTest), 3) runs desktop/testing/tunnel-safety-watchdog.ps1 as a fallback that
# removes only the exact PIAConfigTunnel service and adapter, 4) deletes its scheduled task.
# ASCII only. It never touches other services, adapters, rules or user data.
param(
    [int]$DelaySec = 360,
    [string]$ExePath = '',
    [string]$ResultsDir = 'C:\PiaTest\results',
    [string]$RunId = '',
    [string]$RulesPrefix = 'PiaTest',
    [string]$TunnelWatchdogPath = '',
    [string]$TaskName = 'PiaTest-SafetySentinel',
    [switch]$DryRun
)

$ErrorActionPreference = 'Continue'

if (-not $ExePath) { $ExePath = Join-Path $env:ProgramFiles 'PiaConfig\PiaConfig.exe' }
if (-not $TunnelWatchdogPath) { $TunnelWatchdogPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'tunnel-safety-watchdog.ps1' }

if ($DryRun) {
    Write-Host ('DRY-RUN safety-restore delay=' + [Math]::Max(1, $DelaySec) + ' rules_prefix=' + $RulesPrefix + ' task=' + $TaskName)
    Write-Host ('DRY-RUN steps: disconnect -> remove ' + $RulesPrefix + '* firewall rules -> run tunnel-safety-watchdog.ps1 -> delete safety task')
    exit 0
}

if (-not (Test-Path -LiteralPath $ResultsDir)) {
    New-Item -ItemType Directory -Path $ResultsDir -Force | Out-Null
}
$logPath = Join-Path $ResultsDir 'phase4-safety.log'

function Write-SafetyLog([string]$line) {
    try {
        $safe = [regex]::Replace([string]$line, '(?i)[A-Z]:\\Users\\[^\\\s"]+', 'C:\Users\<user>')
        if ($env:USERNAME) { $safe = [regex]::Replace($safe, [regex]::Escape([string]$env:USERNAME), '<user>', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) }
        $stamp = (Get-Date).ToUniversalTime().ToString('o')
        [IO.File]::AppendAllText($logPath, $stamp + ' ' + $safe + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
    } catch { }
}

function Invoke-SafetyExe([string]$FilePath, [string[]]$Arguments, [int]$TimeoutSec) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $FilePath
        $quoted = @()
        foreach ($a in $Arguments) {
            if ([string]$a -match '\s') { $quoted += ('"' + [string]$a + '"') } else { $quoted += [string]$a }
        }
        $psi.Arguments = ($quoted -join ' ')
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $p = [System.Diagnostics.Process]::Start($psi)
        $outTask = $p.StandardOutput.ReadToEndAsync()
        $errTask = $p.StandardError.ReadToEndAsync()
        $timedOut = $false
        if (-not $p.WaitForExit($TimeoutSec * 1000)) {
            $timedOut = $true
            try { $p.Kill() } catch { }
            try { [void]$p.WaitForExit(5000) } catch { }
        }
        try { $p.WaitForExit() } catch { }
        try { [void]$outTask.Result } catch { }
        try { [void]$errTask.Result } catch { }
        $exit = -1
        try { $exit = $p.ExitCode } catch { }
        $sw.Stop()
        return [pscustomobject]@{ exit = $exit; timed_out = $timedOut; elapsed_ms = [int]$sw.ElapsedMilliseconds }
    } catch {
        $sw.Stop()
        return [pscustomobject]@{ exit = -1; timed_out = $false; elapsed_ms = [int]$sw.ElapsedMilliseconds }
    }
}

Write-SafetyLog ('armed run=' + $RunId + ' delay=' + [Math]::Max(1, $DelaySec) + 's task=' + $TaskName)
Start-Sleep -Seconds ([Math]::Max(1, $DelaySec))
Write-SafetyLog ('firing run=' + $RunId)

# 1) disconnect PIAConfig tunnel (PIAConfig resources only)
if (Test-Path -LiteralPath $ExePath) {
    $d = Invoke-SafetyExe -FilePath $ExePath -Arguments @('disconnect') -TimeoutSec 90
    Write-SafetyLog ('disconnect exit=' + $d.exit + ' timed_out=' + $d.timed_out + ' elapsed_ms=' + $d.elapsed_ms)
} else {
    Write-SafetyLog 'disconnect skipped: executable missing'
}

# 2) remove only firewall rules whose Name or DisplayName starts with RulesPrefix
$removed = 0
$failed = 0
try {
    foreach ($r in @(Get-NetFirewallRule -ErrorAction SilentlyContinue)) {
        $name = [string]$r.Name
        $display = [string]$r.DisplayName
        if ($name -like ($RulesPrefix + '*') -or $display -like ($RulesPrefix + '*')) {
            try {
                Remove-NetFirewallRule -Name $name -ErrorAction SilentlyContinue | Out-Null
                $removed++
            } catch {
                $failed++
            }
        }
    }
} catch { }
Write-SafetyLog ('firewall rules removed=' + $removed + ' failed=' + $failed + ' prefix=' + $RulesPrefix)

# 3) run tunnel-safety-watchdog.ps1 fallback (exact PIAConfigTunnel service/adapter only)
if (Test-Path -LiteralPath $TunnelWatchdogPath) {
    $wdLog = Join-Path $ResultsDir 'phase4-tunnel-safety-watchdog.log'
    $wdArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $TunnelWatchdogPath, '-DelaySec', '1', '-LogPath', $wdLog)
    $wd = Invoke-SafetyExe -FilePath 'powershell.exe' -Arguments $wdArgs -TimeoutSec 120
    Write-SafetyLog ('tunnel-safety-watchdog exit=' + $wd.exit + ' timed_out=' + $wd.timed_out + ' elapsed_ms=' + $wd.elapsed_ms)
} else {
    Write-SafetyLog 'tunnel-safety-watchdog skipped: script missing'
}

# 4) remove this safety task when it exists
try { & schtasks.exe /delete /tn $TaskName /f 2>$null | Out-Null } catch { }
Write-SafetyLog ('done run=' + $RunId)
exit 0
