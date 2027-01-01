# Smoke test for desktop/tools/Update-PiaConfig.cmd elevation branches and path quoting.
# Runs with Windows PowerShell 5.1 (no external modules). Uses a stub "powershell.bat"
# placed in the working directory so the cmd file resolves it before the system powershell.exe.
$ErrorActionPreference = 'Stop'

$toolsDir = $PSScriptRoot
$cmdSource = Join-Path $toolsDir 'Update-PiaConfig.cmd'
$psSource = Join-Path $toolsDir 'Update-PiaConfig.ps1'
$winPs = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$root = Join-Path $env:TEMP ("PiaConfigCmdTest's " + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null

function Write-Test([string]$message) {
    Write-Host ('PASS ' + $message)
}

function Assert([bool]$condition, [string]$message, [string]$detail = '') {
    if (-not $condition) {
        throw ($message + $(if ($detail) { ' [' + $detail + ']' } else { '' }))
    }
    Write-Test $message
}

function New-StubDir([string]$name) {
    $dir = Join-Path $root $name
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    Copy-Item -LiteralPath $cmdSource -Destination (Join-Path $dir 'Update-PiaConfig.cmd') -Force
    [IO.File]::WriteAllText((Join-Path $dir 'Update-PiaConfig.ps1'), '# stub', (New-Object System.Text.UTF8Encoding($false)))
    $stub = @"
@echo off
>>"%~dp0powershell-calls.log" echo %*
echo %* | findstr /C:"-Command" >nul
if not errorlevel 1 exit /b %STUB_ADMIN_RC%
echo %* | findstr /C:"-Elevate" >nul
if not errorlevel 1 exit /b %STUB_ELEVATE_RC%
exit /b %STUB_RUN_RC%
"@
    [IO.File]::WriteAllText((Join-Path $dir 'powershell.bat'), $stub.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
    return $dir
}

function Start-CmdProcess([string]$dir, [string]$zipPath, [string]$adminRc, [string]$elevateRc, [string]$runRc) {
    $cmdPath = Join-Path $dir 'Update-PiaConfig.cmd'
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $env:ComSpec
    if ([string]::IsNullOrEmpty($zipPath)) {
        $psi.Arguments = '/d /s /c ""' + $cmdPath + '""'
    } else {
        $psi.Arguments = '/d /s /c ""' + $cmdPath + '" "' + $zipPath + '""'
    }
    $psi.WorkingDirectory = $dir
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.EnvironmentVariables['STUB_ADMIN_RC'] = $adminRc
    $psi.EnvironmentVariables['STUB_ELEVATE_RC'] = $elevateRc
    $psi.EnvironmentVariables['STUB_RUN_RC'] = $runRc
    $psi.EnvironmentVariables['PATH'] = $dir + ';' + $env:PATH
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    return [pscustomobject]@{ Process = $p; OutTask = $outTask; ErrTask = $errTask; CmdPath = $cmdPath }
}

function Complete-Process($run, [string]$stdinText, [int]$timeoutMs = 15000) {
    try {
        if ($null -ne $stdinText) {
            $run.Process.StandardInput.Write($stdinText)
        }
        $run.Process.StandardInput.Close()
    } catch { }
    if (-not $run.Process.WaitForExit($timeoutMs)) {
        try { $run.Process.Kill() } catch { }
        throw 'cmd process did not exit in time'
    }
    $run.Process.WaitForExit()
    return [pscustomobject]@{
        ExitCode = $run.Process.ExitCode
        StdOut = $run.OutTask.Result
        StdErr = $run.ErrTask.Result
    }
}

function Invoke-RealPowerShellFile([string[]]$arguments, [int]$timeoutMs = 30000) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $winPs
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.Arguments = ($arguments | ForEach-Object {
        if ($_ -match '[\s"]') { '"' + $_.Replace('"', '\"') + '"' } else { $_ }
    }) -join ' '
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($timeoutMs)) {
        try { $p.Kill() } catch { }
        throw 'powershell process did not exit in time'
    }
    $p.WaitForExit()
    return [pscustomobject]@{ ExitCode = $p.ExitCode; StdOut = $outTask.Result; StdErr = $errTask.Result }
}

try {
    # 1) Already elevated: the cmd must pass the script and a zip path containing spaces and an
    #    apostrophe unchanged to Update-PiaConfig.ps1 and propagate its exit code.
    $adminDir = New-StubDir "admin branch's dir"
    $adminZip = Join-Path $adminDir "my zip's file.zip"
    [IO.File]::WriteAllText($adminZip, 'zip', (New-Object System.Text.UTF8Encoding($false)))
    $run = Start-CmdProcess $adminDir $adminZip '0' '0' '7'
    $result = Complete-Process $run "`r`n"
    $calls = @(Get-Content -LiteralPath (Join-Path $adminDir 'powershell-calls.log') -ErrorAction SilentlyContinue)
    Assert ($result.ExitCode -eq 7) 'admin branch propagates Update-PiaConfig.ps1 exit code' ('exit=' + $result.ExitCode)
    Assert ($calls.Count -eq 2) 'admin branch runs only the admin check and the update script' ('calls=' + $calls.Count)
    $updateCall = [string]$calls[1]
    Assert ($updateCall.Contains((Join-Path $adminDir 'Update-PiaConfig.ps1')) -and
            $updateCall.Contains($adminZip) -and $updateCall.Contains('-ZipPath')) `
        'admin branch passes script path and zip path with spaces and apostrophe unchanged' $updateCall

    # 2) Not elevated, elevation accepted: the cmd hands the exact cmd path and zip path to
    #    Update-PiaConfig.ps1 -Elevate and exits 0.
    $elevDir = New-StubDir "elevate branch's dir"
    $elevZip = Join-Path $elevDir "update zip's file.zip"
    [IO.File]::WriteAllText($elevZip, 'zip', (New-Object System.Text.UTF8Encoding($false)))
    $run = Start-CmdProcess $elevDir $elevZip '1' '0' '99'
    $result = Complete-Process $run "`r`n"
    $calls = @(Get-Content -LiteralPath (Join-Path $elevDir 'powershell-calls.log') -ErrorAction SilentlyContinue)
    $elevateCall = [string]($calls | Where-Object { $_ -like '*-Elevate*' } | Select-Object -First 1)
    Assert ($result.ExitCode -eq 0 -and $result.StdOut.Contains('Requesting elevation')) `
        'elevation branch requests elevation through Update-PiaConfig.ps1 -Elevate' ('exit=' + $result.ExitCode)
    Assert ($elevateCall.Contains('-CmdPath') -and $elevateCall.Contains($run.CmdPath) -and
            $elevateCall.Contains('-ZipPath') -and $elevateCall.Contains($elevZip)) `
        'elevation branch passes cmd and zip paths with spaces and apostrophe unchanged' $elevateCall

    # 3) Elevation declined or failed: the cmd prints a clear message, reaches its pause prompt
    #    (so an interactive window stays open) and returns the elevation failure code.
    $failDir = New-StubDir "elevate fail's dir"
    $failZip = Join-Path $failDir "fail zip's file.zip"
    [IO.File]::WriteAllText($failZip, 'zip', (New-Object System.Text.UTF8Encoding($false)))
    $run = Start-CmdProcess $failDir $failZip '1' '6' '99'
    $result = Complete-Process $run "`r`n" 15000
    $cmdText = [IO.File]::ReadAllText((Join-Path $failDir 'Update-PiaConfig.cmd'))
    $hasPauseAfterMessage = $cmdText -match 'The update was not applied\.[\s\S]*?\r?\n\s*pause\s*[\r\n]+exit /b %ELEVATE_RC%'
    Assert ($result.ExitCode -eq 6) 'elevation failure returns the elevation failure code 6' ('exit=' + $result.ExitCode)
    Assert ($result.StdOut.Contains('Elevation was cancelled or failed (error 6).') -and
            $result.StdOut.Contains('The update was not applied.') -and $hasPauseAfterMessage) `
        'elevation failure shows a clear message and keeps the window open at pause' ('exit=' + $result.ExitCode + ' out=' + $result.StdOut)

    # 4) The real elevation helper catches Start-Process failures and returns exit code 6
    #    with a Persian message, even with spaces and apostrophes in both paths.
    $missingCmd = Join-Path $root "missing dir's\Update-PiaConfig.cmd"
    $missingZip = Join-Path $root "missing zip's\file.zip"
    $helper = Invoke-RealPowerShellFile @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $psSource,
        '-Elevate', '-CmdPath', $missingCmd, '-ZipPath', $missingZip)
    Assert ($helper.ExitCode -eq 6) 'Update-PiaConfig.ps1 -Elevate returns exit 6 when elevation cannot start' ('exit=' + $helper.ExitCode + ' err=' + $helper.StdErr)
    Assert ($helper.StdOut.Contains('Administrator')) 'Update-PiaConfig.ps1 -Elevate prints the elevation failure message' $helper.StdOut

    # 5) Without an argument, the cmd uses PiaConfig-HotUpdate.zip next to it when present.
    $defaultDir = New-StubDir "default zip's dir"
    $defaultZip = Join-Path $defaultDir 'PiaConfig-HotUpdate.zip'
    [IO.File]::WriteAllText($defaultZip, 'zip', (New-Object System.Text.UTF8Encoding($false)))
    $run = Start-CmdProcess $defaultDir '' '0' '0' '7'
    $result = Complete-Process $run "`r`n"
    $calls = @(Get-Content -LiteralPath (Join-Path $defaultDir 'powershell-calls.log') -ErrorAction SilentlyContinue)
    $defaultCall = [string]($calls | Where-Object { $_ -like '*-ZipPath*' } | Select-Object -First 1)
    Assert ($result.ExitCode -eq 7 -and $defaultCall.Contains('-ZipPath') -and $defaultCall.Contains($defaultZip)) `
        'cmd uses PiaConfig-HotUpdate.zip next to it when no zip argument is given' ('exit=' + $result.ExitCode + ' call=' + $defaultCall)

    # 6) Elevation launches powershell.exe directly (not the .cmd) with -File and -ZipPath
    #    quoted, so paths containing spaces and apostrophes survive the UAC launch.
    $mockDir = Join-Path $root "elev tool's dir"
    New-Item -ItemType Directory -Path $mockDir -Force | Out-Null
    $mockScript = Join-Path $mockDir 'Update-PiaConfig.ps1'
    $mockCmd = Join-Path $mockDir 'Update-PiaConfig.cmd'
    Copy-Item -LiteralPath $psSource -Destination $mockScript -Force
    Copy-Item -LiteralPath $cmdSource -Destination $mockCmd -Force
    $mockZip = Join-Path $mockDir "update zip's file.zip"
    [IO.File]::WriteAllText($mockZip, 'zip', (New-Object System.Text.UTF8Encoding($false)))
    $captureFile = Join-Path $root 'elevation-capture.json'
    $mockData = Join-Path $root 'mock programdata'
    New-Item -ItemType Directory -Path $mockData -Force | Out-Null
    $wrapper = Join-Path $root 'mock-elevate.ps1'
    $wrapperText = @'
param([string]$TargetScript, [string]$TargetCmd, [string]$TargetZip, [string]$CaptureFile, [string]$DataDir)
$env:ProgramData = $DataDir
function Start-Process {
    [CmdletBinding()]
    param(
        [string]$FilePath,
        [string]$ArgumentList = '',
        [string]$Verb = '',
        [string]$WorkingDirectory = ''
    )
    $obj = [ordered]@{ FilePath = $FilePath; Verb = $Verb; ArgumentList = $ArgumentList; WorkingDirectory = $WorkingDirectory }
    [IO.File]::WriteAllText($CaptureFile, ($obj | ConvertTo-Json -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
}
& $TargetScript -Elevate -CmdPath $TargetCmd -ZipPath $TargetZip
exit $LASTEXITCODE
'@
    [IO.File]::WriteAllText($wrapper, $wrapperText.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
    $elevateMock = Invoke-RealPowerShellFile @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $wrapper,
        '-TargetScript', $mockScript, '-TargetCmd', $mockCmd, '-TargetZip', $mockZip,
        '-CaptureFile', $captureFile, '-DataDir', $mockData)
    Assert ($elevateMock.ExitCode -eq 0) 'elevation helper returns 0 after requesting elevation' ('exit=' + $elevateMock.ExitCode + ' err=' + $elevateMock.StdErr + ' out=' + $elevateMock.StdOut)
    Assert (Test-Path -LiteralPath $captureFile) 'elevation helper calls Start-Process' $elevateMock.StdErr
    $captured = Get-Content -LiteralPath $captureFile -Raw | ConvertFrom-Json
    $elevateArgs = [string]$captured.ArgumentList
    Assert ($captured.Verb -eq 'RunAs' -and ([string]$captured.FilePath).ToLowerInvariant().EndsWith('powershell.exe')) `
        'elevation launches powershell.exe with RunAs' ('file=' + $captured.FilePath + ' verb=' + $captured.Verb)
    Assert ($elevateArgs.Contains('-NoExit') -and $elevateArgs.Contains('-NoProfile') -and
            $elevateArgs.Contains('-ExecutionPolicy Bypass') -and
            $elevateArgs.Contains(('-File "' + $mockScript + '"')) -and
            $elevateArgs.Contains(('-ZipPath "' + $mockZip + '"'))) `
        'elevation passes -File and -ZipPath with quoted paths containing spaces and apostrophe' $elevateArgs

    Write-Host 'ALL UPDATE CMD TESTS PASSED'
    exit 0
} catch {
    Write-Host ('FAILED: ' + $_.Exception.Message) -ForegroundColor Red
    exit 1
} finally {
    try {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    } catch { }
}
