# Captures a masked snapshot of routes, DNS, adapters and services for before/after comparison.
# IPs, usernames and personal profile paths are masked deterministically (equal inputs -> equal
# tokens), so comparisons work without exposing them. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Get-Token([string]$value) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($value.ToLowerInvariant()))
        return ([BitConverter]::ToString($bytes)).Replace('-', '').Substring(0, 8).ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

function Mask-Value([string]$value) {
    if ($null -eq $value) { return '' }
    $s = [string]$value
    $profileDir = [string]$env:USERPROFILE
    if ($profileDir) { $s = [regex]::Replace($s, [regex]::Escape($profileDir), '%USERPROFILE%', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) }
    $s = [regex]::Replace($s, '(?i)[A-Z]:\\Users\\[^\\\s"]+', 'C:\Users\<user>')
    if ($env:USERNAME) { $s = [regex]::Replace($s, [regex]::Escape([string]$env:USERNAME), '<user>', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) }
    $sb = New-Object System.Text.StringBuilder
    $pos = 0
    foreach ($m in [regex]::Matches($s, '(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])')) {
        [void]$sb.Append($s.Substring($pos, $m.Index - $pos))
        [void]$sb.Append('ip-' + (Get-Token $m.Value))
        $pos = $m.Index + $m.Length
    }
    [void]$sb.Append($s.Substring($pos))
    $s = $sb.ToString()
    $sb6 = New-Object System.Text.StringBuilder
    $pos6 = 0
    foreach ($m in [regex]::Matches($s, '(?i)(?<![0-9a-f:])(?:[0-9a-f]{0,4}:){2,7}[0-9a-f]{0,4}(?![0-9a-f:])')) {
        [void]$sb6.Append($s.Substring($pos6, $m.Index - $pos6))
        [void]$sb6.Append('ip6-' + (Get-Token $m.Value))
        $pos6 = $m.Index + $m.Length
    }
    [void]$sb6.Append($s.Substring($pos6))
    $s = $sb6.ToString()
    $s = [regex]::Replace($s, '\b([0-9A-Fa-f]{2}[-:]){5}[0-9A-Fa-f]{2}\b', 'mac-<masked>')
    return $s
}

$adapters = @()
foreach ($a in @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Sort-Object ifIndex, Name)) {
    $adapters += [ordered]@{
        name = Mask-Value ([string]$a.Name)
        description = Mask-Value ([string]$a.InterfaceDescription)
        status = [string]$a.Status
        ifIndex = [int]$a.ifIndex
        mac = Mask-Value ([string]$a.MacAddress)
    }
}

$routes = @()
foreach ($r in @(Get-NetRoute -AddressFamily IPv4 -ErrorAction SilentlyContinue | Sort-Object DestinationPrefix, InterfaceIndex)) {
    $routes += ('v4|' + (Mask-Value ([string]$r.DestinationPrefix)) + '|' + (Mask-Value ([string]$r.NextHop)) + '|' + [int]$r.InterfaceIndex + '|' + [int]$r.RouteMetric)
}
foreach ($r in @(Get-NetRoute -AddressFamily IPv6 -ErrorAction SilentlyContinue | Sort-Object DestinationPrefix, InterfaceIndex)) {
    $routes += ('v6|' + (Mask-Value ([string]$r.DestinationPrefix)) + '|' + (Mask-Value ([string]$r.NextHop)) + '|' + [int]$r.InterfaceIndex + '|' + [int]$r.RouteMetric)
}
$routes = @($routes | Sort-Object)

$dns = @()
foreach ($d in @(Get-DnsClientServerAddress -ErrorAction SilentlyContinue | Sort-Object InterfaceIndex, AddressFamily)) {
    $servers = @($d.ServerAddresses | ForEach-Object { Mask-Value ([string]$_) })
    $dns += [ordered]@{
        ifIndex = [int]$d.InterfaceIndex
        family = [int]$d.AddressFamily
        servers = ($servers -join ',')
    }
}

$services = @()
foreach ($s in @(Get-Service -ErrorAction SilentlyContinue | Sort-Object Name)) {
    $services += [ordered]@{
        name = Mask-Value ([string]$s.Name)
        status = [string]$s.Status
    }
}

$piaAdapter = @($adapters | Where-Object { $_.name -ieq 'PIAConfigTunnel' }) | Select-Object -First 1
$piaService = @($services | Where-Object { $_.name -ieq 'PIAConfigTunnel' }) | Select-Object -First 1

$snapshot = [ordered]@{
    captured_at_utc = (Get-Date).ToUniversalTime().ToString('o')
    masked = $true
    masking = 'IPv4/IPv6/IP hashed with SHA-256 token; C:\Users\<name> and username replaced; MAC replaced'
    pia_tunnel = [ordered]@{
        service_present = ($null -ne $piaService)
        service_status = $(if ($piaService) { [string]$piaService.status } else { '' })
        adapter_present = ($null -ne $piaAdapter)
        adapter_status = $(if ($piaAdapter) { [string]$piaAdapter.status } else { '' })
        adapter_ifIndex = $(if ($piaAdapter) { [int]$piaAdapter.ifIndex } else { 0 })
    }
    adapters = $adapters
    routes = $routes
    dns = $dns
    services = $services
}

$dir = Split-Path -Parent $OutputPath
if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
[IO.File]::WriteAllText($OutputPath, ($snapshot | ConvertTo-Json -Depth 8), $utf8)
Write-Host ('snapshot written: adapters=' + $adapters.Count + ' routes=' + $routes.Count + ' dns=' + $dns.Count + ' services=' + $services.Count)
