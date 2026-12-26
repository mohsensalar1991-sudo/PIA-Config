# CI smoke test for Phase 4 safety task functions and the real test script startup path.
# Runs only on Windows (CI windows-latest) with Windows PowerShell 5.1. No PIA account,
# no tunnel and no real PiaConfig.exe are used. ASCII only.
# 1) Exercises the safety task lifecycle as SYSTEM (missing task, register, run, armed log,
#    stop/delete, register again) and checks the battery settings in the task XML.
# 2) Runs test1.ps1 .. test5.ps1 with a stub PiaConfig.exe and a temporary credentials.dat so
#    each script reaches safety task registration and its finally cleanup, then stops at the
#    stubbed connect failure (no tunnel).

$ErrorActionPreference = 'Stop'
$script:Phase4Dir = $PSScriptRoot
. (Join-Path $PSScriptRoot 'phase4-common.ps1')

function Assert-CiTrue {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw ('CI ASSERT FAILED: ' + $Message) }
}

function Wait-CiLogMatch {
    param([string]$Path, [string]$Pattern, [int]$TimeoutSec)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        try {
            if (Test-Path -LiteralPath $Path) {
                $text = [IO.File]::ReadAllText($Path)
                if ($text -and [regex]::IsMatch($text, $Pattern)) { return $true }
            }
        } catch { }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

function Wait-CiTaskAbsent {
    param([string]$TaskName, [int]$TimeoutSec)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (-not (Test-Phase4ScheduledTaskExists -TaskName $TaskName)) { return $true }
        Start-Sleep -Milliseconds 300
    }
    return (-not (Test-Phase4ScheduledTaskExists -TaskName $TaskName))
}

function Wait-CiNoSafetyProcess {
    param([int]$TimeoutSec)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (@(Get-Phase4SafetyProcesses -RunId '').Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 300
    }
    return (@(Get-Phase4SafetyProcesses -RunId '').Count -eq 0)
}

function Stop-CiTempSafetyProcesses {
    param([string]$TempRoot)
    try {
        foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue)) {
            $cmd = [string]$p.CommandLine
            if ($cmd -and ($cmd -like '*safety-restore.ps1*') -and ($cmd -like ('*' + $TempRoot + '*'))) {
                try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
            }
        }
    } catch { }
}

$runIds = @()
$tempRoot = Join-Path $env:ProgramData ('PiaTest-ci-' + [guid]::NewGuid().ToString('N'))
$dataDir = Join-Path $env:ProgramData 'PiaConfig'
$credPath = Join-Path $dataDir 'credentials.dat'
$createdCredDir = $false
$createdCredFile = $false

try {
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

    # Make sure no stale sentinel task is present before testing the missing-task path.
    if (Test-Phase4ScheduledTaskExists -TaskName $script:SafetyTaskName) {
        [void](Stop-Phase4SafetyTask -RunId '')
    }
    Assert-CiTrue (-not (Test-Phase4ScheduledTaskExists -TaskName $script:SafetyTaskName)) 'sentinel task should be absent before the test'

    Write-Host '[CI] safe external commands under ErrorActionPreference=Stop (PowerShell 5.1)'
    $info = Get-Phase4EnvironmentInfo
    Assert-CiTrue ($null -ne $info) 'Get-Phase4EnvironmentInfo returned null'
    Assert-CiTrue (-not (Test-Phase4ScheduledTaskExists -TaskName $script:WatchdogTaskName)) 'watchdog task should be absent on a clean runner'
    $missingInit = Initialize-Phase4Environment -ExePath (Join-Path $env:TEMP 'PiaTest-missing-PiaConfig.exe') -ResultsDir (Join-Path $tempRoot 'init')
    Assert-CiTrue ([bool]$missingInit.initial_clean) 'Initialize-Phase4Environment did not report a clean runner'
    $httpProbes = Test-Phase4DirectHttp
    Assert-CiTrue ($null -ne $httpProbes) 'Test-Phase4DirectHttp returned null'
    $stopMissing = Stop-Phase4SafetyTask -RunId ''
    Assert-CiTrue ([bool]$stopMissing) 'Stop-Phase4SafetyTask should tolerate a missing task'
    Assert-CiTrue (-not (Test-Phase4ScheduledTaskExists -TaskName $script:SafetyTaskName)) 'stop on missing task must not create the task'

    Write-Host '[CI] safety task: register, run as SYSTEM, armed log, stop/delete'
    $runId1 = [guid]::NewGuid().ToString('N')
    $runIds += $runId1
    $res1 = Join-Path $tempRoot 'safety-run1'
    $missingExe = Join-Path $tempRoot 'missing\PiaConfig.exe'
    $startedName = Start-Phase4SafetyTask -RunId $runId1 -TimeoutSec 120 -ExePath $missingExe -ResultsDir $res1
    Assert-CiTrue ($startedName -eq $script:SafetyTaskName) 'Start-Phase4SafetyTask returned an unexpected name'
    Assert-CiTrue (Test-Phase4ScheduledTaskExists -TaskName $script:SafetyTaskName) 'sentinel task is missing after registration'

    $xml = ''
    try { $xml = [string](Export-ScheduledTask -TaskName $script:SafetyTaskName -ErrorAction Stop) } catch { $xml = '' }
    Assert-CiTrue ($xml.Length -gt 0) 'Export-ScheduledTask returned no XML'
    Assert-CiTrue ([regex]::IsMatch($xml, '(?i)<UserId>\s*(S-1-5-18|SYSTEM|NT AUTHORITY\\SYSTEM)\s*</UserId>')) 'sentinel task principal is not SYSTEM'
    Assert-CiTrue ([regex]::IsMatch($xml, '(?i)<RunLevel>HighestAvailable</RunLevel>')) 'sentinel task run level is not HighestAvailable'
    Assert-CiTrue ([regex]::IsMatch($xml, '(?i)<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>')) 'sentinel task does not start on battery'
    Assert-CiTrue ([regex]::IsMatch($xml, '(?i)<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>')) 'sentinel task stops on battery'
    Assert-CiTrue ([regex]::IsMatch($xml, '(?i)-RunId\s+' + [regex]::Escape($runId1))) 'sentinel task action does not name the run id'

    $log1 = Join-Path $res1 'phase4-safety.log'
    Assert-CiTrue (Wait-CiLogMatch -Path $log1 -Pattern ('armed run=' + [regex]::Escape($runId1)) -TimeoutSec 15) 'safety log has no armed line'
    $procs1 = @(Get-Phase4SafetyProcesses -RunId $runId1)
    if ($procs1.Count -gt 0) {
        try {
            $owner = Invoke-CimMethod -InputObject $procs1[0] -MethodName GetOwner
            Write-Host ('[CI] safety process owner: ' + [string]$owner.Domain + '\' + [string]$owner.User)
            Assert-CiTrue (([string]$owner.User -ieq 'SYSTEM') -or ((([string]$owner.Domain) + '\' + ([string]$owner.User)) -match '(?i)SYSTEM$')) 'safety process is not running as SYSTEM'
        } catch {
            if ($_.Exception.Message -like 'CI ASSERT FAILED:*') { throw }
            Write-Host '[CI] process owner lookup unavailable; principal XML check already verified SYSTEM'
        }
    }

    $stopped1 = Stop-Phase4SafetyTask -RunId $runId1
    Assert-CiTrue ([bool]$stopped1) 'Stop-Phase4SafetyTask did not stop the sentinel task'
    Assert-CiTrue (Wait-CiTaskAbsent -TaskName $script:SafetyTaskName -TimeoutSec 10) 'sentinel task still exists after delete'
    Assert-CiTrue (Wait-CiNoSafetyProcess -TimeoutSec 10) 'safety powershell process still exists after stop'

    Write-Host '[CI] safety task: register again after delete'
    $runId2 = [guid]::NewGuid().ToString('N')
    $runIds += $runId2
    $res2 = Join-Path $tempRoot 'safety-run2'
    [void](Start-Phase4SafetyTask -RunId $runId2 -TimeoutSec 120 -ExePath $missingExe -ResultsDir $res2)
    Assert-CiTrue (Test-Phase4ScheduledTaskExists -TaskName $script:SafetyTaskName) 'sentinel task was not registered again'
    $log2 = Join-Path $res2 'phase4-safety.log'
    Assert-CiTrue (Wait-CiLogMatch -Path $log2 -Pattern ('armed run=' + [regex]::Escape($runId2)) -TimeoutSec 15) 'second safety log has no armed line'
    $stopped2 = Stop-Phase4SafetyTask -RunId $runId2
    Assert-CiTrue ([bool]$stopped2) 'second Stop-Phase4SafetyTask did not stop the task'
    Assert-CiTrue (Wait-CiTaskAbsent -TaskName $script:SafetyTaskName -TimeoutSec 10) 'sentinel task still exists after second delete'
    Assert-CiTrue (Wait-CiNoSafetyProcess -TimeoutSec 10) 'safety process still exists after second stop'

    Write-Host '[CI] stub PiaConfig.exe and credentials for test1..test5 startup path'
    $stubDir = Join-Path $tempRoot 'stub'
    New-Item -ItemType Directory -Path $stubDir -Force | Out-Null
    $stubExe = Join-Path $stubDir 'PiaConfig.exe'
    $stubCode = @'
using System;
public static class StubProgram {
    public static int Main(string[] args) {
        string a = args.Length > 0 ? args[0].ToLowerInvariant() : "";
        if (a == "servers") { Console.WriteLine("us_california|California|US|2"); return 0; }
        if (a == "disconnect") { Console.WriteLine("Disconnected."); return 0; }
        if (a == "status") { Console.WriteLine("Status: DISCONNECTED"); return 2; }
        if (a == "connect") { Console.Error.WriteLine("ERROR PC-1001: not logged in. Run 'login' first."); return 1; }
        return 0;
    }
}
'@
    Add-Type -TypeDefinition $stubCode -OutputAssembly $stubExe -OutputType ConsoleApplication
    Assert-CiTrue (Test-Path -LiteralPath $stubExe) 'stub PiaConfig.exe was not built'

    if (-not (Test-Path -LiteralPath $credPath)) {
        if (-not (Test-Path -LiteralPath $dataDir)) {
            New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
            $createdCredDir = $true
        }
        [IO.File]::WriteAllBytes($credPath, [byte[]]@())
        $createdCredFile = $true
    }

    for ($n = 1; $n -le 5; $n++) {
        $testScript = Join-Path $PSScriptRoot ('test' + $n + '.ps1')
        $resDir = Join-Path $tempRoot ('test' + $n)
        $r = Invoke-TestingProcess -FilePath 'powershell.exe' -Arguments @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $testScript,
            '-ResultsDir', $resDir, '-ExePath', $stubExe
        ) -TimeoutSec 180
        Assert-CiTrue (-not $r.timed_out) ('test' + $n + ' timed out in CI startup smoke')
        Assert-CiTrue ($r.exit -eq 1) ('test' + $n + ' expected exit 1 from the stubbed connect failure, got ' + $r.exit + ' err=' + $r.err)
        $safetyLog = Join-Path $resDir 'phase4-safety.log'
        Assert-CiTrue (Test-Path -LiteralPath $safetyLog) ('test' + $n + ' did not write phase4-safety.log')
        $logText = [IO.File]::ReadAllText($safetyLog)
        Assert-CiTrue ([regex]::IsMatch($logText, 'armed run=')) ('test' + $n + ' safety task never wrote its armed line')
        $resultPath = Join-Path $resDir ('phase4-test' + $n + '.json')
        Assert-CiTrue (Test-Path -LiteralPath $resultPath) ('test' + $n + ' did not write its result JSON')
        $result = [IO.File]::ReadAllText($resultPath) | ConvertFrom-Json
        Assert-CiTrue ([string]$result.test_id -eq ('test' + $n)) ('test' + $n + ' result has wrong test_id')
        Assert-CiTrue ([bool]$result.preflight.initial_clean) ('test' + $n + ' preflight was not clean')
        Assert-CiTrue ([bool]$result.cleanup.safety_task_stopped) ('test' + $n + ' cleanup did not stop the safety task')
        Assert-CiTrue (@($result.errors).Count -gt 0) ('test' + $n + ' should record the stubbed connect failure')
        Assert-CiTrue (Wait-CiTaskAbsent -TaskName $script:SafetyTaskName -TimeoutSec 10) ('test' + $n + ' left the sentinel task behind')
        Assert-CiTrue (Wait-CiNoSafetyProcess -TimeoutSec 10) ('test' + $n + ' left a safety powershell process behind')
        Write-Host ('[CI] test' + $n + ' reached safety task registration and cleanup; stopped at stubbed connect failure')
    }

    Write-Host 'PASS: Phase 4 safety task lifecycle (Windows PowerShell 5.1) and test1..test5 startup path'
}
finally {
    try { [void](Stop-Phase4SafetyTask -RunId '') } catch { }
    Stop-CiTempSafetyProcesses -TempRoot $tempRoot
    try {
        foreach ($rid in $runIds) {
            foreach ($p in @(Get-Phase4SafetyProcesses -RunId $rid)) {
                try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
            }
        }
    } catch { }
    try { if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue } } catch { }
    try {
        if ($createdCredFile -and (Test-Path -LiteralPath $credPath)) { Remove-Item -LiteralPath $credPath -Force -ErrorAction SilentlyContinue }
        if ($createdCredDir -and (Test-Path -LiteralPath $dataDir)) {
            $left = @(Get-ChildItem -LiteralPath $dataDir -Force -ErrorAction SilentlyContinue)
            if ($left.Count -eq 0) { Remove-Item -LiteralPath $dataDir -Force -ErrorAction SilentlyContinue }
        }
    } catch { }
}
