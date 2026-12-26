# CI smoke test for Phase 4 safety task functions and the real test script startup path.
# Runs only on Windows (CI windows-latest) with Windows PowerShell 5.1. No PIA account and no
# real tunnel are used. ASCII only.
# 1) Exercises the safety task lifecycle as SYSTEM (missing task, register, run, armed log,
#    stop/delete, register again) and checks the battery settings in the task XML.
# 2) Runs the real test1.ps1 .. test5.ps1 with a stub PiaConfig.exe that simulates a connected
#    tunnel (state/lease/log/fake service+adapter markers, tray app, watchdog ticker/cleanup) so
#    all steps run: real firewall rules created and removed, JSON results written, cleanup
#    verified. Nothing is left behind.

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

function Stop-CiStubProcesses {
    param([string]$StubExe)
    try {
        foreach ($p in @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)) {
            if ($p.ExecutablePath -and ($p.ExecutablePath -ieq $StubExe)) {
                try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
            }
        }
    } catch { }
    Start-Sleep -Milliseconds 300
}

$runIds = @()
$tempRoot = Join-Path $env:ProgramData ('PiaTest-ci-' + [guid]::NewGuid().ToString('N'))
$dataDir = Join-Path $env:ProgramData 'PiaConfig'
$credPath = Join-Path $dataDir 'credentials.dat'
$createdDataDir = $false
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

    Write-Host '[CI] stub PiaConfig.exe and credentials for test1..test5 full path'
    $stubDir = Join-Path $tempRoot 'stub'
    New-Item -ItemType Directory -Path $stubDir -Force | Out-Null
    $stubExe = Join-Path $stubDir 'PiaConfig.exe'
    $stubCode = @'
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

public static class StubProgram
{
    static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PiaConfig");
    static string StatePath { get { return Path.Combine(DataDir, "state.json"); } }
    static string LeasePath { get { return Path.Combine(DataDir, "tunnel-lease.json"); } }
    static string LogPath { get { return Path.Combine(Path.Combine(DataDir, "logs"), "pia-config.log"); } }
    static string ServiceFlag { get { return Path.Combine(DataDir, "ci-fake-service.flag"); } }
    static string AdapterFlag { get { return Path.Combine(DataDir, "ci-fake-adapter.flag"); } }
    static string TrayPidPath { get { return Path.Combine(DataDir, "ci-fake-tray.pid"); } }
    static string EndpointIp = "203.0.113.10";

    static void EnsureDirs() { Directory.CreateDirectory(DataDir); Directory.CreateDirectory(Path.Combine(DataDir, "logs")); }

    static void AppendLog(string code, string message)
    {
        for (int i = 0; i < 8; i++)
        {
            try
            {
                EnsureDirs();
                string line = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + " [INFO] [" + code + "] " + message + "\r\n";
                using (FileStream fs = new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                using (StreamWriter sw = new StreamWriter(fs)) { sw.Write(line); }
                return;
            }
            catch { Thread.Sleep(50); }
        }
    }

    static void WriteText(string path, string text)
    {
        EnsureDirs();
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        if (File.Exists(path)) File.Delete(path);
        File.Move(tmp, path);
    }

    static void DeleteIfExists(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }

    static void WriteState()
    {
        WriteText(StatePath, "{\"status\":\"connected\",\"region\":\"us_california\",\"serverIp\":\"" + EndpointIp + "\",\"exitPublicIp\":\"203.0.113.42\"}");
        WriteText(LeasePath, "{\"mode\":\"DetachedIntentional\",\"endpointIp\":\"" + EndpointIp + "\",\"ownerPid\":" + Process.GetCurrentProcess().Id + "}");
        File.WriteAllText(ServiceFlag, "1");
        File.WriteAllText(AdapterFlag, "1");
    }

    static void RemoveTunnelFiles()
    {
        DeleteIfExists(StatePath); DeleteIfExists(LeasePath); DeleteIfExists(ServiceFlag);
        DeleteIfExists(AdapterFlag); DeleteIfExists(TrayPidPath);
    }

    static void RunSchtasks(string args)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            Process p = Process.Start(psi);
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
        }
        catch { }
    }

    static void CreateWatchdogTask()
    {
        RunSchtasks("/create /tn PIAConfigTunnelWatchdog /tr \"cmd.exe /c exit 0\" /sc ONCE /st 00:00 /sd 12/31/2099 /f");
    }

    static void DeleteWatchdogTask() { RunSchtasks("/delete /tn PIAConfigTunnelWatchdog /f"); }

    static bool RuleExists(string name)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"if (Get-NetFirewallRule -Name '" + name + "' -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }\"");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            Process p = Process.Start(psi);
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    static bool TrayAlive()
    {
        try
        {
            if (!File.Exists(TrayPidPath)) return false;
            int pid = 0;
            if (!int.TryParse(File.ReadAllText(TrayPidPath).Trim(), out pid)) return false;
            Process p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch { return false; }
    }

    static void StartBackground(string self)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(self, "bg");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Process.Start(psi);
        }
        catch { }
    }

    static void Background()
    {
        while (File.Exists(StatePath))
        {
            if (!TrayAlive())
            {
                if (RuleExists("PiaTest-Block-Udp-Endpoint"))
                {
                    Thread.Sleep(1500);
                    AppendLog("PC-8241", "detached tunnel server appears dead; running cleanup-only");
                    AppendLog("PC-8214", "watchdog cleanup complete");
                    DeleteWatchdogTask();
                    RemoveTunnelFiles();
                    return;
                }
                AppendLog("PC-8240", "detached liveness verdict=Healthy action=passive-detached-healthy checks=0/3 active_ok=True stats_available=True physical_internet=True resume_settle=False");
            }
            Thread.Sleep(700);
        }
    }

    static void Tray()
    {
        try { EnsureDirs(); File.WriteAllText(TrayPidPath, Process.GetCurrentProcess().Id.ToString()); } catch { }
        try { File.WriteAllText(LeasePath, "{\"mode\":\"OwnedActive\",\"endpointIp\":\"" + EndpointIp + "\"}"); } catch { }
        AppendLog("PC-8110", "tunnel monitor active region=us_california");
        bool sentDead = false;
        int tick = 0;
        while (File.Exists(StatePath))
        {
            tick++;
            if (tick % 2 == 0) AppendLog("PC-8112", "public IP probe failed verdict=ProbeFailedTunnelAlive failure_streak=1/3 data_path_alive=True");
            if (!sentDead && RuleExists("PiaTest-Block-Udp-Endpoint"))
            {
                sentDead = true;
                Thread.Sleep(1200);
                AppendLog("PC-8112", "public IP probe failed verdict=DeadServer failure_streak=3/3 data_path_alive=False");
                AppendLog("PC-8120", "tunnel monitor: reconnecting reason=tunnel server appears dead region=us_california");
                AppendLog("PC-8122", "tunnel monitor: reconnect succeeded region=us_california");
            }
            Thread.Sleep(700);
        }
    }

    public static int Main(string[] args)
    {
        string a = args.Length > 0 ? args[0].ToLowerInvariant() : "";
        if (a == "servers") { Console.WriteLine("us_california|California|US|2"); return 0; }
        if (a == "connect")
        {
            EnsureDirs();
            WriteState();
            CreateWatchdogTask();
            Console.WriteLine("Checks: HTTP ok, DNS ok");
            Console.WriteLine("Exit IP: 203.0.113.42");
            StartBackground(Process.GetCurrentProcess().MainModule.FileName);
            return 0;
        }
        if (a == "disconnect")
        {
            RemoveTunnelFiles();
            DeleteWatchdogTask();
            Console.WriteLine("Disconnected.");
            return 0;
        }
        if (a == "status")
        {
            if (File.Exists(StatePath)) { Console.WriteLine("Status: CONNECTED"); return 0; }
            Console.WriteLine("Status: DISCONNECTED"); return 2;
        }
        if (a == "bg") { Background(); return 0; }
        Tray();
        return 0;
    }
}
'@
    Add-Type -TypeDefinition $stubCode -OutputAssembly $stubExe -OutputType ConsoleApplication
    Assert-CiTrue (Test-Path -LiteralPath $stubExe) 'stub PiaConfig.exe was not built'

    if (-not (Test-Path -LiteralPath $credPath)) {
        if (-not (Test-Path -LiteralPath $dataDir)) {
            New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
            $createdDataDir = $true
        }
        [IO.File]::WriteAllBytes($credPath, [byte[]]@())
        $createdCredFile = $true
    }

    $env:PHASE4_CI_FAKE_TUNNEL = '1'
    for ($n = 1; $n -le 5; $n++) {
        $testScript = Join-Path $PSScriptRoot ('test' + $n + '.ps1')
        $resDir = Join-Path $tempRoot ('test' + $n)
        $testArgs = @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $testScript,
            '-ResultsDir', $resDir, '-ExePath', $stubExe
        )
        if ($n -eq 2 -or $n -eq 3) { $testArgs += @('-IdleSec', '5') }
        if ($n -eq 4 -or $n -eq 5) { $testArgs += @('-MaxWaitSec', '30') }
        $r = Invoke-TestingProcess -FilePath 'powershell.exe' -Arguments $testArgs -TimeoutSec 180
        Assert-CiTrue (-not $r.timed_out) ('test' + $n + ' timed out in CI full path')
        Assert-CiTrue ($r.exit -eq 0) ('test' + $n + ' expected exit 0, got ' + $r.exit + ' err=' + $r.err + ' out=' + $r.out)
        $safetyLog = Join-Path $resDir 'phase4-safety.log'
        Assert-CiTrue (Test-Path -LiteralPath $safetyLog) ('test' + $n + ' did not write phase4-safety.log')
        Assert-CiTrue ([regex]::IsMatch([IO.File]::ReadAllText($safetyLog), 'armed run=')) ('test' + $n + ' safety task never wrote its armed line')
        $resultPath = Join-Path $resDir ('phase4-test' + $n + '.json')
        Assert-CiTrue (Test-Path -LiteralPath $resultPath) ('test' + $n + ' did not write its result JSON')
        $result = [IO.File]::ReadAllText($resultPath) | ConvertFrom-Json
        Assert-CiTrue ([string]$result.test_id -eq ('test' + $n)) ('test' + $n + ' result has wrong test_id')
        Assert-CiTrue ([string]$result.status -eq 'passed') ('test' + $n + ' result status is not passed: ' + (($result.errors) -join '; '))
        Assert-CiTrue ([bool]$result.preflight.initial_clean) ('test' + $n + ' preflight was not clean')
        Assert-CiTrue ([bool]$result.cleanup.no_tunnel) ('test' + $n + ' cleanup left a tunnel')
        Assert-CiTrue ([int]$result.cleanup.firewall_rules_remaining -eq 0) ('test' + $n + ' left PiaTest firewall rules')
        Assert-CiTrue ([bool]$result.cleanup.safety_task_stopped) ('test' + $n + ' cleanup did not stop the safety task')
        if ($n -eq 1) { Assert-CiTrue ([int]$result.cycles_passed -eq 3) 'test1 did not pass all 3 cycles' }
        if ($n -eq 2) { Assert-CiTrue ([bool]$result.firewall_rule_installed) 'test2 firewall rule was not created'; Assert-CiTrue ([bool]$result.probe_failure_observed) 'test2 probe failure was not observed'; Assert-CiTrue ([int]$result.pc8120_count -eq 0) 'test2 saw unexpected PC-8120' }
        if ($n -eq 3) { Assert-CiTrue ([bool]$result.watchdog_task_present) 'test3 did not see PIAConfigTunnelWatchdog'; Assert-CiTrue ([bool]$result.no_cleanup) 'test3 saw cleanup in idle window'; Assert-CiTrue ([int]$result.liveness.pc8240_count -ge 2) 'test3 did not see PC-8240 ticks' }
        if ($n -eq 4) { Assert-CiTrue ([bool]$result.firewall_rule_installed) 'test4 firewall rule was not created'; Assert-CiTrue ([bool]$result.dead_server_present) 'test4 did not see DeadServer'; Assert-CiTrue ([bool]$result.reconnect_success) 'test4 did not reconnect' }
        if ($n -eq 5) { Assert-CiTrue ([bool]$result.firewall_rule_installed) 'test5 firewall rule was not created'; Assert-CiTrue ([bool]$result.pc8241_present) 'test5 did not see PC-8241'; Assert-CiTrue ([bool]$result.internet_restored) 'test5 did not confirm restored internet' }
        Stop-CiStubProcesses -StubExe $stubExe
        Assert-CiTrue (Wait-CiTaskAbsent -TaskName $script:SafetyTaskName -TimeoutSec 10) ('test' + $n + ' left the sentinel task behind')
        Assert-CiTrue (Wait-CiNoSafetyProcess -TimeoutSec 10) ('test' + $n + ' left a safety powershell process behind')
        Assert-CiTrue (Wait-CiTaskAbsent -TaskName $script:WatchdogTaskName -TimeoutSec 10) ('test' + $n + ' left PIAConfigTunnelWatchdog behind')
        Assert-CiTrue (@(Get-Phase4PiaTestFirewallRules).Count -eq 0) ('test' + $n + ' left PiaTest firewall rules behind')
        [void](Remove-Phase4PiaTestFirewallRules)
        Write-Host ('[CI] test' + $n + ' passed full stub path: safety task, firewall, result JSON and cleanup')
    }
    Remove-Item Env:\PHASE4_CI_FAKE_TUNNEL -ErrorAction SilentlyContinue

    Write-Host 'PASS: Phase 4 safety task lifecycle (Windows PowerShell 5.1) and test1..test5 full stub path'
}
finally {
    Remove-Item Env:\PHASE4_CI_FAKE_TUNNEL -ErrorAction SilentlyContinue
    try { [void](Stop-Phase4SafetyTask -RunId '') } catch { }
    try { [void](Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/delete', '/tn', $script:WatchdogTaskName, '/f') -TimeoutSec 30) } catch { }
    Stop-CiTempSafetyProcesses -TempRoot $tempRoot
    if (Test-Path -LiteralPath (Join-Path $tempRoot 'stub\PiaConfig.exe')) {
        Stop-CiStubProcesses -StubExe (Join-Path $tempRoot 'stub\PiaConfig.exe')
    }
    try {
        foreach ($rid in $runIds) {
            foreach ($p in @(Get-Phase4SafetyProcesses -RunId $rid)) {
                try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
            }
        }
    } catch { }
    try { [void](Remove-Phase4PiaTestFirewallRules) } catch { }
    try { if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue } } catch { }
    try {
        if ($createdDataDir -and (Test-Path -LiteralPath $dataDir)) {
            Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue
        } elseif ($createdCredFile -and (Test-Path -LiteralPath $credPath)) {
            Remove-Item -LiteralPath $credPath -Force -ErrorAction SilentlyContinue
        }
    } catch { }
}
