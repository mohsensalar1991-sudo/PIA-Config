# Shared helper for running external programs in desktop/testing scripts. ASCII only.
# Uses ProcessStartInfo + redirected stdout/stderr so Windows PowerShell 5.1 with
# $ErrorActionPreference = 'Stop' does not turn native stderr into a terminating error.
# Callers decide what to do from the returned exit code (and .ok / .timed_out).

function ConvertTo-TestingArgument {
    param([string]$Argument)
    if ($null -eq $Argument) { return '""' }
    $s = [string]$Argument
    if ($s.Length -eq 0) { return '""' }
    if ($s -notmatch '[\s"]') { return $s }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $backslashes = 0
    for ($i = 0; $i -lt $s.Length; $i++) {
        $ch = $s[$i]
        if ($ch -eq '\') {
            $backslashes++
            continue
        }
        if ($ch -eq '"') {
            if ($backslashes -gt 0) { [void]$sb.Append(('\' * ($backslashes * 2 + 1))) }
            else { [void]$sb.Append('\') }
            [void]$sb.Append('"')
            $backslashes = 0
            continue
        }
        if ($backslashes -gt 0) {
            [void]$sb.Append(('\' * $backslashes))
            $backslashes = 0
        }
        [void]$sb.Append($ch)
    }
    if ($backslashes -gt 0) { [void]$sb.Append(('\' * ($backslashes * 2))) }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function Invoke-TestingProcess {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @(),
        [int]$TimeoutSec = 120
    )
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $result = [pscustomobject]@{
        exit = -1
        ok = $false
        out = ''
        err = ''
        timed_out = $false
        elapsed_sec = 0
    }
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $FilePath
        $parts = @()
        foreach ($a in @($Arguments)) { $parts += (ConvertTo-TestingArgument ([string]$a)) }
        $psi.Arguments = ($parts -join ' ')
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $p = [System.Diagnostics.Process]::Start($psi)
        if ($null -eq $p) {
            $sw.Stop()
            $result.elapsed_sec = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
            return $result
        }
        $outTask = $p.StandardOutput.ReadToEndAsync()
        $errTask = $p.StandardError.ReadToEndAsync()
        $timedOut = $false
        if (-not $p.WaitForExit($TimeoutSec * 1000)) {
            $timedOut = $true
            try { $p.Kill() } catch { }
            try { [void]$p.WaitForExit(5000) } catch { }
        }
        try { $p.WaitForExit() } catch { }
        $sw.Stop()
        $outText = ''
        $errText = ''
        try { $outText = $outTask.Result } catch { }
        try { $errText = $errTask.Result } catch { }
        $exitCode = -1
        try { $exitCode = $p.ExitCode } catch { }
        $result.exit = $exitCode
        $result.out = $outText
        $result.err = $errText
        $result.timed_out = $timedOut
        $result.elapsed_sec = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        $result.ok = (($exitCode -eq 0) -and (-not $timedOut))
        return $result
    } catch {
        $sw.Stop()
        $result.elapsed_sec = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        $result.err = $_.Exception.Message
        return $result
    }
}
