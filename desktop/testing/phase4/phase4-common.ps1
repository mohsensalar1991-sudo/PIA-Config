# Shared helpers for phase 4 real-tunnel test scripts. ASCII only.
# Dot-source from test scripts after setting $script:Phase4Dir = $PSScriptRoot.

if (-not $script:Phase4Dir) { $script:Phase4Dir = $PSScriptRoot }
. (Join-Path (Split-Path -Parent $script:Phase4Dir) 'safe-process.ps1')
$script:PiaConfigExeDefault = Join-Path $env:ProgramFiles 'PiaConfig\PiaConfig.exe'
$script:DataDir = Join-Path $env:ProgramData 'PiaConfig'
$script:LogPath = Join-Path $script:DataDir 'logs\pia-config.log'
$script:StatePath = Join-Path $script:DataDir 'state.json'
$script:LeasePath = Join-Path $script:DataDir 'tunnel-lease.json'
$script:WatchdogStatePath = Join-Path $script:DataDir 'watchdog-state.json'
$script:CredentialsPath = Join-Path $script:DataDir 'credentials.dat'
$script:DefaultResultsDir = 'C:\PiaTest\results'
$script:DefaultRegion = 'us_california'
$script:SafetyTaskName = 'PiaTest-SafetySentinel'
$script:SafetyScriptPath = Join-Path $script:Phase4Dir 'safety-restore.ps1'
$script:TunnelSafetyWatchdogPath = Join-Path (Split-Path -Parent $script:Phase4Dir) 'tunnel-safety-watchdog.ps1'
$script:WatchdogTaskName = 'PIAConfigTunnelWatchdog'

function Get-Phase4UtcIso {
    return (Get-Date).ToUniversalTime().ToString('o')
}

function Get-Phase4Token([string]$value) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($value.ToLowerInvariant()))
        return ([BitConverter]::ToString($bytes)).Replace('-', '').Substring(0, 8).ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

function Mask-Phase4Value([string]$value) {
    if ($null -eq $value) { return '' }
    $s = [string]$value
    $profileDir = [string]$env:USERPROFILE
    if ($profileDir) {
        $s = [regex]::Replace($s, [regex]::Escape($profileDir), '%USERPROFILE%', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    $s = [regex]::Replace($s, '(?i)[A-Z]:\\Users\\[^\\\s"]+', 'C:\Users\<user>')
    if ($env:USERNAME) {
        $s = [regex]::Replace($s, [regex]::Escape([string]$env:USERNAME), '<user>', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    $sb = New-Object System.Text.StringBuilder
    $pos = 0
    foreach ($m in [regex]::Matches($s, '(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])')) {
        [void]$sb.Append($s.Substring($pos, $m.Index - $pos))
        [void]$sb.Append('ip-' + (Get-Phase4Token $m.Value))
        $pos = $m.Index + $m.Length
    }
    [void]$sb.Append($s.Substring($pos))
    $s = $sb.ToString()
    $sb6 = New-Object System.Text.StringBuilder
    $pos6 = 0
    $ipv6Pattern = '(?i)(?<![0-9a-f:])(?:[0-9a-f]{1,4}:){3,7}[0-9a-f]{0,4}(?![0-9a-f:])|(?<![0-9a-f:])(?:[0-9a-f]{1,4}:){1,7}:(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){0,6})?(?![0-9a-f:])'
    foreach ($m in [regex]::Matches($s, $ipv6Pattern)) {
        [void]$sb6.Append($s.Substring($pos6, $m.Index - $pos6))
        [void]$sb6.Append('ip6-' + (Get-Phase4Token $m.Value))
        $pos6 = $m.Index + $m.Length
    }
    [void]$sb6.Append($s.Substring($pos6))
    return $sb6.ToString()
}

function Copy-Phase4Masked($value) {
    if ($null -eq $value) { return $null }
    if ($value -is [string]) { return (Mask-Phase4Value $value) }
    if ($value -is [System.Collections.IDictionary]) {
        $out = [ordered]@{}
        foreach ($k in $value.Keys) { $out[[string]$k] = Copy-Phase4Masked $value[$k] }
        return ,$out
    }
    if ($value -is [pscustomobject]) {
        $out = [ordered]@{}
        foreach ($p in $value.PSObject.Properties) { $out[$p.Name] = Copy-Phase4Masked $p.Value }
        return ,$out
    }
    if ($value -is [System.Collections.IEnumerable]) {
        $arr = @()
        foreach ($item in $value) { $arr += ,(Copy-Phase4Masked $item) }
        return ,$arr
    }
    return $value
}

function Write-Phase4Result {
    param(
        [string]$ResultsDir,
        [string]$TestId,
        $Data
    )
    if (-not $ResultsDir) { $ResultsDir = $script:DefaultResultsDir }
    if (-not (Test-Path -LiteralPath $ResultsDir)) {
        New-Item -ItemType Directory -Path $ResultsDir -Force | Out-Null
    }
    $masked = Copy-Phase4Masked $Data
    $json = $masked | ConvertTo-Json -Depth 12
    $path = Join-Path $ResultsDir ('phase4-' + $TestId + '.json')
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    [IO.File]::WriteAllText($path, $json, $utf8)
    return $path
}

function Test-Phase4ScheduledTaskExists {
    param([string]$TaskName = '')
    if (-not $TaskName) { $TaskName = $script:WatchdogTaskName }
    $r = Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/query', '/tn', $TaskName) -TimeoutSec 30
    return [bool]$r.ok
}

function Get-Phase4EnvironmentInfo {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    $watchdogTaskPresent = $false
    try {
        $watchdogTaskPresent = (Test-Phase4ScheduledTaskExists -TaskName $script:WatchdogTaskName)
    } catch { }
    $info = [ordered]@{
        is_system = [bool]$identity.IsSystem
        is_admin = [bool]$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        exe_present = [bool](Test-Path -LiteralPath $script:PiaConfigExeDefault)
        credentials_present = [bool](Test-Path -LiteralPath $script:CredentialsPath)
        log_present = [bool](Test-Path -LiteralPath $script:LogPath)
        watchdog_task_present = $watchdogTaskPresent
    }
    return ,$info
}

function Assert-Phase4Preflight {
    param([string]$ExePath = '')
    if (-not $ExePath) { $ExePath = $script:PiaConfigExeDefault }
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ($identity.IsSystem) {
        throw 'run this test as the logged-in elevated user (Highest), not as SYSTEM'
    }
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'run this test from an elevated (Administrator, Highest) PowerShell'
    }
    if (-not (Test-Path -LiteralPath $ExePath)) {
        throw 'PiaConfig.exe not found at the installed path'
    }
    if (-not (Test-Path -LiteralPath $script:CredentialsPath)) {
        throw 'no stored login for this user; run PiaConfig.exe login once as this elevated user'
    }
}

function Get-Phase4LogText {
    if (-not (Test-Path -LiteralPath $script:LogPath)) { return '' }
    $text = ''
    try {
        $fs = [IO.File]::Open($script:LogPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try {
            $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
            try { $text = $sr.ReadToEnd() } finally { $sr.Dispose() }
        } finally {
            $fs.Dispose()
        }
    } catch { }
    return $text
}

function Get-Phase4AppendedLog {
    param([string]$Before)
    $now = Get-Phase4LogText
    if ($Before -and $now.StartsWith($Before, [StringComparison]::Ordinal)) {
        return $now.Substring($Before.Length)
    }
    return $now
}

function Get-Phase4CodeCount {
    param([string]$Text, [string]$Code)
    if (-not $Text) { return 0 }
    return [regex]::Matches($Text, '\[' + [regex]::Escape($Code) + '\]').Count
}

function Get-Phase4CodeMessages {
    param([string]$Text, [string]$Code, [int]$Max = 20)
    $out = @()
    if (-not $Text) { return $out }
    $pattern = '\[' + [regex]::Escape($Code) + '\]'
    foreach ($line in ($Text -split "`r?`n")) {
        if ($line -match $pattern) {
            $out += (Mask-Phase4Value $line)
            if ($out.Count -ge $Max) { break }
        }
    }
    return $out
}

function Get-Phase4FieldCounts {
    param([string]$Text, [string]$Field)
    $counts = @{}
    if ($Text -and $Field) {
        $pattern = '(?i)\b' + [regex]::Escape($Field) + '=([A-Za-z0-9_-]+)'
        foreach ($m in [regex]::Matches($Text, $pattern)) {
            $key = $m.Groups[1].Value.ToLowerInvariant()
            if (-not $counts.ContainsKey($key)) { $counts[$key] = 0 }
            $counts[$key] = [int]$counts[$key] + 1
        }
    }
    $ordered = [ordered]@{}
    foreach ($k in ($counts.Keys | Sort-Object)) { $ordered[$k] = [int]$counts[$k] }
    return ,$ordered
}

function Get-Phase4LivenessSummary {
    param([string]$Text)
    $livenessLines = @()
    if ($Text) {
        foreach ($line in ($Text -split "`r?`n")) {
            if ($line -match '\[PC-8240\]') { $livenessLines += $line }
        }
    }
    $livenessText = ($livenessLines -join "`n")
    $maxChecks = 0
    $checkPattern = '(?i)\bchecks=(\d+)/(\d+)'
    foreach ($m in [regex]::Matches($livenessText, $checkPattern)) {
        $v = [int]$m.Groups[1].Value
        if ($v -gt $maxChecks) { $maxChecks = $v }
    }
    $statsUnavailable = 0
    foreach ($m in [regex]::Matches($livenessText, '(?i)\bstats_available=False\b')) { $statsUnavailable++ }
    $physicalFalse = 0
    foreach ($m in [regex]::Matches($livenessText, '(?i)\bphysical_internet=False\b')) { $physicalFalse++ }
    $resumeSettle = 0
    foreach ($m in [regex]::Matches($livenessText, '(?i)\bresume_settle=True\b')) { $resumeSettle++ }
    $activeTrue = 0
    foreach ($m in [regex]::Matches($livenessText, '(?i)\bactive_ok=True\b')) { $activeTrue++ }
    $summary = [ordered]@{
        pc8240_count = $livenessLines.Count
        pc8241_count = (Get-Phase4CodeCount $Text 'PC-8241')
        verdict_counts = (Get-Phase4FieldCounts $livenessText 'verdict')
        action_counts = (Get-Phase4FieldCounts $livenessText 'action')
        max_dead_checks = $maxChecks
        stats_unavailable_ticks = $statsUnavailable
        physical_internet_false_ticks = $physicalFalse
        resume_settle_ticks = $resumeSettle
        active_ok_true_ticks = $activeTrue
    }
    return ,$summary
}

function Get-Phase4ShortText {
    param([string]$Text, [int]$Max = 300)
    if (-not $Text) { return '' }
    $t = [regex]::Replace([string]$Text, '\s+', ' ').Trim()
    $t = Mask-Phase4Value $t
    if ($t.Length -gt $Max) { $t = $t.Substring(0, $Max) }
    return $t
}

function Get-Phase4ChecksLine {
    param([string]$Output)
    if (-not $Output) { return '' }
    $m = [regex]::Match($Output, '(?im)^\s*Checks:\s*(.+)$')
    if ($m.Success) { return $m.Groups[1].Value.Trim() }
    return ''
}

function Invoke-Phase4Cli {
    param(
        [string]$ExePath,
        [string[]]$AppArgs,
        [int]$TimeoutSec = 90
    )
    return (Invoke-TestingProcess -FilePath $ExePath -Arguments $AppArgs -TimeoutSec $TimeoutSec)
}

function Get-Phase4StateJson {
    for ($i = 0; $i -lt 5; $i++) {
        try {
            if (-not (Test-Path -LiteralPath $script:StatePath)) { return $null }
            $txt = [IO.File]::ReadAllText($script:StatePath)
            return ($txt | ConvertFrom-Json)
        } catch {
            Start-Sleep -Milliseconds 150
        }
    }
    return $null
}

function Get-Phase4LeaseJson {
    for ($i = 0; $i -lt 5; $i++) {
        try {
            if (-not (Test-Path -LiteralPath $script:LeasePath)) { return $null }
            $txt = [IO.File]::ReadAllText($script:LeasePath)
            return ($txt | ConvertFrom-Json)
        } catch {
            Start-Sleep -Milliseconds 150
        }
    }
    return $null
}

function Test-Phase4Ipv4 {
    param([string]$Value)
    if (-not $Value) { return $false }
    return ($Value -match '^((25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])\.){3}(25[0-5]|2[0-4][0-9]|1?[0-9]?[0-9])$')
}

function Get-Phase4EndpointIp {
    $state = Get-Phase4StateJson
    if ($null -ne $state) {
        foreach ($name in @('serverIp', 'endpointIp')) {
            $prop = $state.PSObject.Properties[$name]
            if ($prop -and (Test-Phase4Ipv4 ([string]$prop.Value))) {
                return [string]$prop.Value
            }
        }
    }
    $lease = Get-Phase4LeaseJson
    if ($null -ne $lease) {
        $prop = $lease.PSObject.Properties['endpointIp']
        if ($prop -and (Test-Phase4Ipv4 ([string]$prop.Value))) {
            return [string]$prop.Value
        }
    }
    return ''
}

function Test-Phase4FakeTunnelMode {
    return ([string]$env:PHASE4_CI_FAKE_TUNNEL -eq '1')
}

function Test-Phase4ServiceExists {
    if (Test-Phase4FakeTunnelMode) {
        return (Test-Path -LiteralPath (Join-Path $script:DataDir 'ci-fake-service.flag'))
    }
    return [bool](Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue)
}

function Test-Phase4ServiceRunning {
    if (Test-Phase4FakeTunnelMode) {
        return (Test-Phase4ServiceExists)
    }
    $svc = Get-Service -Name 'PIAConfigTunnel' -ErrorAction SilentlyContinue
    return ($null -ne $svc -and [string]$svc.Status -eq 'Running')
}

function Test-Phase4AdapterExists {
    if (Test-Phase4FakeTunnelMode) {
        return (Test-Path -LiteralPath (Join-Path $script:DataDir 'ci-fake-adapter.flag'))
    }
    $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -ieq 'PIAConfigTunnel' })
    return ($ad.Count -gt 0)
}

function Test-Phase4AdapterUp {
    if (Test-Phase4FakeTunnelMode) {
        return (Test-Phase4AdapterExists)
    }
    $ad = @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -ieq 'PIAConfigTunnel' -and [string]$_.Status -ieq 'Up' })
    return ($ad.Count -gt 0)
}

function Test-Phase4NoTunnel {
    return ((-not (Test-Phase4ServiceExists)) -and (-not (Test-Phase4AdapterExists)))
}

function Get-Phase4TunnelInfo {
    $state = Get-Phase4StateJson
    $lease = Get-Phase4LeaseJson
    $stateStatus = ''
    if ($null -ne $state) {
        $p = $state.PSObject.Properties['status']
        if ($p) { $stateStatus = [string]$p.Value }
    }
    $leaseMode = ''
    if ($null -ne $lease) {
        $p = $lease.PSObject.Properties['mode']
        if ($p) { $leaseMode = [string]$p.Value }
    }
    $info = [ordered]@{
        service_exists = (Test-Phase4ServiceExists)
        service_running = (Test-Phase4ServiceRunning)
        adapter_exists = (Test-Phase4AdapterExists)
        adapter_up = (Test-Phase4AdapterUp)
        state_exists = [bool](Test-Path -LiteralPath $script:StatePath)
        state_status = $stateStatus
        lease_exists = [bool](Test-Path -LiteralPath $script:LeasePath)
        lease_mode = $leaseMode
        connected = ((Test-Phase4ServiceRunning) -and (Test-Phase4AdapterUp) -and ($stateStatus -ieq 'connected'))
    }
    return ,$info
}

function Get-Phase4TrayProcesses {
    $list = @()
    foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='PiaConfig.exe'" -ErrorAction SilentlyContinue)) {
        $cmd = [string]$p.CommandLine
        if ($cmd -and ($cmd.Trim() -match '(?i)PiaConfig\.exe"?\s*$')) {
            $list += $p
        }
    }
    return $list
}

function Stop-ExistingPhase4TrayApps {
    $stopped = 0
    foreach ($p in @(Get-Phase4TrayProcesses)) {
        try {
            Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue
            $stopped++
        } catch { }
    }
    if ($stopped -gt 0) { Start-Sleep -Milliseconds 800 }
    return $stopped
}

function Start-Phase4TrayApp {
    param([string]$ExePath)
    $p = Start-Process -FilePath $ExePath -PassThru
    Start-Sleep -Seconds 2
    return $p
}

function Stop-Phase4TrayApp {
    param($Process)
    if ($null -eq $Process) { return $false }
    try {
        $p = Get-Process -Id ([int]$Process.Id) -ErrorAction SilentlyContinue
        if ($null -ne $p) {
            Stop-Process -Id ([int]$Process.Id) -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 700
            return $true
        }
    } catch { }
    return $false
}

function Test-Phase4ProcessAlive {
    param($Process)
    if ($null -eq $Process) { return $false }
    try {
        return [bool](Get-Process -Id ([int]$Process.Id) -ErrorAction SilentlyContinue)
    } catch {
        return $false
    }
}

function Get-Phase4RegionServerCount {
    param([string]$ExePath, [string]$Region)
    $r = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('servers') -TimeoutSec 60
    if ($r.exit -ne 0) { return -1 }
    foreach ($line in ($r.out -split "`r?`n")) {
        $parts = @($line -split '\|')
        if ($parts.Length -ge 4 -and $parts[0].Trim() -ieq $Region) {
            $n = 0
            if ([int]::TryParse($parts[3].Trim(), [ref]$n)) { return $n }
        }
    }
    return 0
}

function Initialize-Phase4Environment {
    param(
        [string]$ExePath,
        [string]$ResultsDir
    )
    if ($ResultsDir -and -not (Test-Path -LiteralPath $ResultsDir)) {
        New-Item -ItemType Directory -Path $ResultsDir -Force | Out-Null
    }
    [void](Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/delete', '/tn', $script:SafetyTaskName, '/f') -TimeoutSec 30)
    try {
        foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue)) {
            $cmd = [string]$p.CommandLine
            if ($cmd -and ($cmd -like '*safety-restore.ps1*')) {
                try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
            }
        }
    } catch { }
    $stoppedTray = Stop-ExistingPhase4TrayApps
    $rulesCleaned = Remove-Phase4PiaTestFirewallRules
    $disconnectExit = -1
    $hadResources = ((Test-Phase4ServiceExists) -or (Test-Phase4AdapterExists) -or (Test-Path -LiteralPath $script:StatePath) -or (Test-Path -LiteralPath $script:LeasePath))
    if ($hadResources) {
        $r = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('disconnect') -TimeoutSec 90
        $disconnectExit = $r.exit
    }
    if (-not (Test-Phase4NoTunnel)) {
        if (Test-Path -LiteralPath $script:TunnelSafetyWatchdogPath) {
            $logPath = Join-Path $ResultsDir 'phase4-tunnel-safety-watchdog.log'
            [void](Invoke-TestingProcess -FilePath 'powershell.exe' -Arguments @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script:TunnelSafetyWatchdogPath, '-DelaySec', '1', '-LogPath', $logPath) -TimeoutSec 120)
        }
    }
    $clean = ((Test-Phase4NoTunnel) -and (-not (Test-Path -LiteralPath $script:StatePath)) -and (-not (Test-Path -LiteralPath $script:LeasePath)))
    $info = [ordered]@{
        preexisting_tray_stopped = $stoppedTray
        preexisting_pia_test_rules_removed = $rulesCleaned
        initial_disconnect_exit = $disconnectExit
        initial_clean = $clean
    }
    return ,$info
}

function Get-Phase4PiaTestFirewallRules {
    $rules = @()
    foreach ($r in @(Get-NetFirewallRule -ErrorAction SilentlyContinue)) {
        $name = [string]$r.Name
        $display = [string]$r.DisplayName
        if ($name -like 'PiaTest*' -or $display -like 'PiaTest*') { $rules += $r }
    }
    return $rules
}

function Remove-Phase4PiaTestFirewallRules {
    $removed = 0
    foreach ($r in @(Get-Phase4PiaTestFirewallRules)) {
        try {
            Remove-NetFirewallRule -Name ([string]$r.Name) -ErrorAction SilentlyContinue | Out-Null
            $removed++
        } catch { }
    }
    return $removed
}

function Get-Phase4SafetyProcesses {
    param([string]$RunId)
    $matches = @()
    try {
        foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue)) {
            $cmd = [string]$p.CommandLine
            if (-not $cmd) { continue }
            if ($cmd -notlike '*safety-restore.ps1*') { continue }
            if ($RunId -and ($cmd -notlike ('*' + $RunId + '*'))) { continue }
            $matches += $p
        }
    } catch { }
    return $matches
}

function Start-Phase4SafetyTask {
    param(
        [string]$RunId,
        [int]$TimeoutSec,
        [string]$ExePath,
        [string]$ResultsDir
    )
    if (-not (Test-Path -LiteralPath $script:SafetyScriptPath)) { throw 'safety-restore.ps1 is missing' }
    if (-not (Test-Path -LiteralPath $script:TunnelSafetyWatchdogPath)) { throw 'tunnel-safety-watchdog.ps1 is missing' }
    if (-not $RunId) { throw 'Start-Phase4SafetyTask requires a RunId' }
    $effectiveResults = $ResultsDir
    if (-not $effectiveResults) { $effectiveResults = $script:DefaultResultsDir }
    if (-not (Test-Path -LiteralPath $effectiveResults)) {
        New-Item -ItemType Directory -Path $effectiveResults -Force | Out-Null
    }
    [void](Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/delete', '/tn', $script:SafetyTaskName, '/f') -TimeoutSec 30)

    $actionArgs = '-NoProfile -ExecutionPolicy Bypass -File "' + $script:SafetyScriptPath + '"' +
                  ' -DelaySec ' + [Math]::Max(1, $TimeoutSec) +
                  ' -RunId ' + $RunId
    $defaultExe = Join-Path $env:ProgramFiles 'PiaConfig\PiaConfig.exe'
    if ($ExePath -and ($ExePath -ne $defaultExe)) { $actionArgs += ' -ExePath "' + $ExePath + '"' }
    if ($ResultsDir -and ($ResultsDir -ne $script:DefaultResultsDir)) { $actionArgs += ' -ResultsDir "' + $ResultsDir + '"' }

    $escapedArgs = [System.Security.SecurityElement]::Escape($actionArgs)
    $xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>PiaTest safety sentinel (phase 4 tests)</Description>
  </RegistrationInfo>
  <Triggers>
    <TimeTrigger>
      <StartBoundary>2099-12-31T00:00:00</StartBoundary>
      <Enabled>true</Enabled>
    </TimeTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>S-1-5-18</UserId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT1H</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>$escapedArgs</Arguments>
    </Exec>
  </Actions>
</Task>
"@
    $tempDir = [IO.Path]::GetTempPath()
    $xmlPath = Join-Path $tempDir ('PiaTest-safety-' + $RunId + '.xml')
    try {
        [IO.File]::WriteAllText($xmlPath, $xml, [Text.Encoding]::Unicode)
        $create = Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/create', '/tn', $script:SafetyTaskName, '/xml', $xmlPath, '/f') -TimeoutSec 30
        if (-not $create.ok) {
            throw ('failed to register the SYSTEM safety task (exit ' + $create.exit + '): ' + (Mask-Phase4Value ($create.err + ' ' + $create.out)))
        }
    } finally {
        try { if (Test-Path -LiteralPath $xmlPath) { Remove-Item -LiteralPath $xmlPath -Force -ErrorAction SilentlyContinue } } catch { }
    }
    if (-not (Test-Phase4ScheduledTaskExists -TaskName $script:SafetyTaskName)) {
        throw 'SYSTEM safety task was not found after registration'
    }
    $run = Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/run', '/tn', $script:SafetyTaskName) -TimeoutSec 30
    if (-not $run.ok) {
        [void](Stop-Phase4SafetyTask -RunId $RunId)
        throw ('failed to start the SYSTEM safety task (exit ' + $run.exit + '): ' + (Mask-Phase4Value ($run.err + ' ' + $run.out)))
    }

    $logPath = Join-Path $effectiveResults 'phase4-safety.log'
    $armed = $false
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
        try {
            if (Test-Path -LiteralPath $logPath) {
                $text = [IO.File]::ReadAllText($logPath)
                if ($text -and ($text -like ('*armed run=' + $RunId + '*'))) { $armed = $true; break }
            }
        } catch { }
        Start-Sleep -Milliseconds 300
    }
    if (-not $armed) {
        [void](Stop-Phase4SafetyTask -RunId $RunId)
        throw 'SYSTEM safety task did not write its armed line to the safety log'
    }
    return 'PiaTest-SafetySentinel'
}

function Stop-Phase4SafetyTask {
    param([string]$RunId)
    $taskName = $script:SafetyTaskName
    [void](Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/end', '/tn', $taskName) -TimeoutSec 30)
    [void](Invoke-TestingProcess -FilePath 'schtasks.exe' -Arguments @('/delete', '/tn', $taskName, '/f') -TimeoutSec 30)
    if ($RunId) {
        foreach ($p in @(Get-Phase4SafetyProcesses -RunId $RunId)) {
            try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
    $deadline = (Get-Date).AddSeconds(5)
    $taskStill = $true
    $procStill = $false
    while ($true) {
        $taskStill = Test-Phase4ScheduledTaskExists -TaskName $taskName
        $procStill = $false
        if ($RunId) {
            $procStill = (@(Get-Phase4SafetyProcesses -RunId $RunId).Count -gt 0)
            if ($procStill) {
                foreach ($p in @(Get-Phase4SafetyProcesses -RunId $RunId)) {
                    try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
                }
            }
        }
        if ((-not $taskStill) -and (-not $procStill)) { break }
        if ((Get-Date) -ge $deadline) { break }
        Start-Sleep -Milliseconds 300
    }
    return ((-not $taskStill) -and (-not $procStill))
}

function Invoke-Phase4Restore {
    param(
        [string]$ExePath,
        [string]$ResultsDir,
        [string]$RunId,
        $TrayProcess
    )
    $notes = [ordered]@{}
    $notes.tray_stopped = (Stop-Phase4TrayApp $TrayProcess)
    $notes.firewall_rules_removed = (Remove-Phase4PiaTestFirewallRules)
    $notes.disconnect_exit = -1
    if (Test-Path -LiteralPath $ExePath) {
        $r = Invoke-Phase4Cli -ExePath $ExePath -AppArgs @('disconnect') -TimeoutSec 90
        $notes.disconnect_exit = $r.exit
        $notes.disconnect_timed_out = $r.timed_out
    }
    if (-not (Test-Phase4NoTunnel)) {
        if (Test-Path -LiteralPath $script:TunnelSafetyWatchdogPath) {
            $logPath = Join-Path $ResultsDir 'phase4-tunnel-safety-watchdog.log'
            [void](Invoke-TestingProcess -FilePath 'powershell.exe' -Arguments @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script:TunnelSafetyWatchdogPath, '-DelaySec', '1', '-LogPath', $logPath) -TimeoutSec 120)
            $notes.tunnel_safety_watchdog_run = $true
        }
    }
    [void](Remove-Phase4PiaTestFirewallRules)
    $notes.service_gone = (-not (Test-Phase4ServiceExists))
    $notes.adapter_gone = (-not (Test-Phase4AdapterExists))
    $notes.state_gone = (-not (Test-Path -LiteralPath $script:StatePath))
    $notes.lease_gone = (-not (Test-Path -LiteralPath $script:LeasePath))
    $notes.no_tunnel = (Test-Phase4NoTunnel)
    $notes.firewall_rules_remaining = (@(Get-Phase4PiaTestFirewallRules)).Count
    $notes.safety_task_stopped = (Stop-Phase4SafetyTask $RunId)
    return ,$notes
}

function Test-Phase4DirectHttp {
    $probes = [ordered]@{
        neverssl = $false
        cloudflare = $false
    }
    try {
        $r = Invoke-TestingProcess -FilePath 'curl.exe' -Arguments @('-sS', '--max-time', '8', '-o', 'NUL', '-w', '%{http_code}', 'http://neverssl.com') -TimeoutSec 15
        $code = ([string]$r.out).Trim()
        if ($r.ok -and $code -match '^[23][0-9][0-9]$') { $probes.neverssl = $true }
    } catch { }
    try {
        $r = Invoke-TestingProcess -FilePath 'curl.exe' -Arguments @('-sS', '--max-time', '8', '-o', 'NUL', '-w', '%{http_code}', 'http://1.1.1.1') -TimeoutSec 15
        $code = ([string]$r.out).Trim()
        if ($r.ok -and $code -match '^[23][0-9][0-9]$') { $probes.cloudflare = $true }
    } catch { }
    return ,$probes
}

function Test-Phase4DefaultRouteExists {
    try {
        $routes = @(Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Where-Object { $_.NextHop -and $_.NextHop -ne '0.0.0.0' })
        return ($routes.Count -gt 0)
    } catch {
        return $false
    }
}
