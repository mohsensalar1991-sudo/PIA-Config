param(
  [string]$Name = 'US-Texas',
  [switch]$NoPause
)

$ErrorActionPreference = 'Stop'
$gui = 'C:\Program Files\AmneziaWG\amneziawg.exe'
$awg = 'C:\Program Files\AmneziaWG\awg.exe'
$base = Join-Path (Split-Path -Parent $PSScriptRoot) 'AWG\presets'
$resultFile = Join-Path $env:TEMP 'awg-connect-result.txt'

function Save-Result([string]$text) {
  [IO.File]::WriteAllText($resultFile, $text, (New-Object System.Text.UTF8Encoding($false)))
}

function Get-PublicIpRaw {
  try {
    $raw = & curl.exe -sS --max-time 10 https://ipinfo.io/json 2>$null | Out-String
    $t = ($raw -replace '\s+', ' ').Trim()
    if ($t -match '"ip"\s*:\s*"') { return $t }
  } catch { }
  try {
    $raw = & curl.exe -sS --max-time 10 http://ip-api.com/json 2>$null | Out-String
    return ($raw -replace '\s+', ' ').Trim()
  } catch { return '' }
}

function Get-IpFromRaw([string]$raw) {
  if ($raw -match '"ip"\s*:\s*"([^"]+)"') { return $Matches[1] }
  if ($raw -match '"status"\s*:\s*"success"' -and $raw -match '"query"\s*:\s*"([^"]+)"') { return $Matches[1] }
  return $null
}

function Test-AwgHandshake {
  # $true / $false, or $null when awg.exe is unavailable.
  if (-not (Test-Path -LiteralPath $awg)) { return $null }
  try {
    $show = & $awg show 2>$null | Out-String
  } catch { return $false }
  foreach ($line in ($show -split "`n")) {
    if ($line -match 'latest handshake:\s*(.+)') {
      if ($Matches[1] -notmatch 'none') { return $true }
    }
    if ($line -match 'transfer:\s*([0-9]+(?:\.[0-9]+)?)\s*[A-Za-z]*\s*received') {
      if ([double]$Matches[1] -gt 0) { return $true }
    }
  }
  return $false
}

try {
  $id = [Security.Principal.WindowsIdentity]::GetCurrent()
  $pr = New-Object Security.Principal.WindowsPrincipal($id)
  if (-not $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Please run as administrator (use the .cmd file).'
    exit 1
  }
  if (-not (Test-Path -LiteralPath $gui)) {
    Write-Host 'AmneziaWG client not found at C:\Program Files\AmneziaWG'
    Save-Result "state=NoClient"
    exit 1
  }
  $conf = Join-Path $base ($Name + '.conf')
  if (-not (Test-Path -LiteralPath $conf)) {
    Write-Host "Config not found: $conf"
    Save-Result "state=NoConfig name=$Name"
    exit 1
  }

  Write-Host "Connecting AWG tunnel: $Name"

  # stop any existing AWG tunnels
  $existing = Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'AmneziaWGTunnel$*' }
  foreach ($s in $existing) {
    $n = $s.Name.Substring('AmneziaWGTunnel$'.Length)
    Write-Host "  stopping tunnel: $n"
    Start-Process -FilePath $gui -ArgumentList '/uninstalltunnelservice', $n -Wait -WindowStyle Hidden | Out-Null
  }
  if ($existing) { Start-Sleep -Seconds 2 }

  $beforeRaw = Get-PublicIpRaw
  $beforeIp = Get-IpFromRaw $beforeRaw
  if ($beforeIp) { Write-Host ("  public IP before: " + $beforeIp) }

  $p = Start-Process -FilePath $gui -ArgumentList '/installtunnelservice', "`"$conf`"" -PassThru -Wait -WindowStyle Hidden
  Write-Host ("  install exit=" + $p.ExitCode)

  $connected = $false
  $reason = 'connection not verified'
  $raw = ''
  $afterIp = $null
  for ($i = 1; $i -le 12; $i++) {
    Start-Sleep -Seconds 2
    $svc = Get-Service -Name "AmneziaWGTunnel`$$Name" -ErrorAction SilentlyContinue
    $running = ($null -ne $svc) -and ($svc.Status -eq 'Running')
    $hs = Test-AwgHandshake
    $raw = Get-PublicIpRaw
    $afterIp = Get-IpFromRaw $raw
    $ipChanged = ($beforeIp -and $afterIp -and ($afterIp -ne $beforeIp))
    if ($running) {
      if ($null -ne $hs) { $connected = [bool]$hs }
      else { $connected = [bool]$ipChanged }
    } else {
      $connected = $false
    }
    if ($connected) { break }
    if (-not $running) { $reason = 'tunnel service not running' }
    elseif ($hs -eq $false) { $reason = 'no AWG handshake' }
    elseif ($null -eq $hs -and -not $ipChanged) { $reason = 'public IP did not change' }
    else { $reason = 'waiting for tunnel' }
  }

  $svc = Get-Service -Name "AmneziaWGTunnel`$$Name" -ErrorAction SilentlyContinue
  if ($svc) { Write-Host ("  service: " + $svc.Status) } else { Write-Host '  service: not found' }
  if ($afterIp) { Write-Host ("  public IP after: " + $afterIp) }

  if ($connected) {
    Write-Host ("CONNECTED. " + $raw)
    Save-Result ("name=$Name state=Connected ip=$afterIp " + $raw)
  } else {
    Write-Host ("NOT CONNECTED. reason=" + $reason + " " + $raw)
    Write-Host 'Run AWG-Disconnect.cmd to remove the tunnel if needed.'
    Save-Result ("name=$Name state=Failed reason=$reason " + $raw)
  }
} catch {
  Write-Host ("ERROR: " + $_.Exception.Message)
  Save-Result ("name=$Name state=Error " + $_.Exception.Message)
}

if (-not $NoPause) { Read-Host 'Press Enter to close' }
