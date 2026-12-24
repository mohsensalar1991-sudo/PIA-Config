param(
  [string]$Profile = 'Japan',
  [string]$Region = '',
  [string]$SS = '',
  [int]$Attempts = 3,
  [int]$WaitSec = 150,
  [switch]$NoPause
)

$ErrorActionPreference = 'Stop'
$resultFile = Join-Path $env:TEMP 'pia-config-result.txt'

$profiles = @{
  'Japan'       = @{ Region = 'japan';        SS = 'japan' }
  'Netherlands' = @{ Region = 'nl_amsterdam'; SS = 'nl_amsterdam' }
  'US'          = @{ Region = 'us_south_west'; SS = 'us_south_west' }
}

if ($Profile -and $profiles.ContainsKey($Profile)) {
  $Region = $profiles[$Profile].Region
  $SS     = $profiles[$Profile].SS
}
if (-not $Region -or -not $SS) {
  Write-Host "Unknown profile '$Profile'. Use Japan, Netherlands or US."
  exit 1
}

$pia = 'C:\Program Files\Private Internet Access'
$exe = Join-Path $pia 'piactl.exe'

function Save-Result([string]$text) {
  [IO.File]::WriteAllText($resultFile, $text, (New-Object System.Text.UTF8Encoding($false)))
}

try {
  if (-not (Test-Path -LiteralPath $exe)) {
    Write-Host "PIA not found at $pia"
    Save-Result "profile=$Profile state=NoPIA"
    exit 1
  }

  $id = [Security.Principal.WindowsIdentity]::GetCurrent()
  $pr = New-Object Security.Principal.WindowsPrincipal($id)
  if (-not $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Please run as administrator (use the .cmd file of the profile).'
    exit 1
  }

  $dir  = Join-Path $pia 'data'
  $file = Join-Path $dir 'settings.json'

  Write-Host "Applying profile: $Profile"
  Write-Host "  VPN region       : $Region"
  Write-Host "  Shadowsocks relay: $SS"

  Get-Process -Name 'pia-client' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 800
  Stop-Service -Name 'PrivateInternetAccessService' -Force -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 1200

  $j = [IO.File]::ReadAllText($file) | ConvertFrom-Json
  $j.method = 'openvpn'
  $j.protocol = 'tcp'
  $j.proxyEnabled = $true
  $j.proxyType = 'shadowsocks'
  $j.proxyShadowsocksLocation = $SS
  $j.location = $Region
  $j.remotePortTCP = 0
  $j.splitTunnelEnabled = $false
  $json = $j | ConvertTo-Json -Depth 12 -Compress
  [IO.File]::WriteAllText($file, $json, (New-Object System.Text.UTF8Encoding($false)))

  Start-Service -Name 'PrivateInternetAccessService'
  Start-Sleep -Milliseconds 1500
  $chk = [IO.File]::ReadAllText($file) | ConvertFrom-Json
  Write-Host ("  applied: method={0} protocol={1} region={2} shadowsocks={3} proxyEnabled={4}" -f $chk.method, $chk.protocol, $chk.location, $chk.proxyShadowsocksLocation, $chk.proxyEnabled)

  Start-Process -FilePath (Join-Path $pia 'pia-client.exe')
  Start-Sleep -Seconds 8

  $state = ''
  $success = $false
  for ($a = 1; $a -le $Attempts; $a++) {
    Write-Host "Attempt $a of $Attempts ..."
    & $exe connect 2>&1 | Out-Null
    for ($i = 0; $i -lt [int]($WaitSec / 3); $i++) {
      Start-Sleep -Seconds 3
      $state = (& $exe get connectionstate 2>&1 | Out-String).Trim()
      if (($i % 5) -eq 0) { Write-Host ("  {0} state={1}" -f (Get-Date -Format HH:mm:ss), $state) }
      if ($state -eq 'Connected' -or $state -eq 'Disconnected') { break }
    }
    if ($state -eq 'Connected') { $success = $true; break }
    & $exe disconnect 2>&1 | Out-Null
    Start-Sleep -Seconds 3
  }

  if ($success) {
    $ipinfo = (& curl.exe -sS --max-time 10 https://ipinfo.io/json 2>&1 | Out-String) -replace '\s+', ' '
    Write-Host "CONNECTED. ipinfo: $ipinfo"
    Save-Result ("profile=$Profile state=Connected ipinfo=$ipinfo time=" + (Get-Date -Format 'HH:mm:ss'))
  } else {
    Write-Host "FAILED to connect after $Attempts attempt(s). State=$state"
    Save-Result ("profile=$Profile state=$state time=" + (Get-Date -Format 'HH:mm:ss'))
  }
} catch {
  Write-Host ("ERROR: " + $_.Exception.Message)
  Save-Result ("profile=$Profile state=Error error=" + $_.Exception.Message)
}

if (-not $NoPause) { Read-Host 'Press Enter to close' }
