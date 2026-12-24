param([switch]$NoPause, [switch]$NoLaunch)

$ErrorActionPreference = 'Stop'
$log = Join-Path $env:TEMP 'pia-reset-result.txt'
$pia = 'C:\Program Files\Private Internet Access'

function Save-Result([string]$text) {
  [IO.File]::WriteAllText($log, $text, (New-Object System.Text.UTF8Encoding($false)))
}

try {
  $id = [Security.Principal.WindowsIdentity]::GetCurrent()
  $pr = New-Object Security.Principal.WindowsPrincipal($id)
  if (-not $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Please run as administrator (use Reset-Defaults.cmd).'
    exit 1
  }

  $dir  = Join-Path $pia 'data'
  $file = Join-Path $dir 'settings.json'
  if (-not (Test-Path -LiteralPath $file)) {
    Write-Host "settings.json not found at $file"
    Save-Result 'reset=NoSettings'
    exit 1
  }

  Write-Host 'Resetting PIA settings to defaults ...'

  $wasRunning = $false
  $proc = Get-Process -Name 'pia-client' -ErrorAction SilentlyContinue
  if ($proc) {
    $wasRunning = $true
    $proc | Stop-Process -Force -ErrorAction SilentlyContinue
  }
  Start-Sleep -Milliseconds 800
  Stop-Service -Name 'PrivateInternetAccessService' -Force -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 1200

  $j = [IO.File]::ReadAllText($file) | ConvertFrom-Json
  $j.method = 'wireguard'
  $j.protocol = 'udp'
  $j.proxyEnabled = $false
  $j.proxyType = 'shadowsocks'
  $j.wireguardObfuscation = $false
  $j.remotePortTCP = 0
  $j.remotePortUDP = 0
  $j.location = 'us_washington_dc'
  $j.splitTunnelEnabled = $false
  $j.killswitch = 'auto'

  $json = $j | ConvertTo-Json -Depth 12 -Compress
  $bak = $file + '.bak'
  Copy-Item -LiteralPath $file -Destination $bak -Force
  [IO.File]::WriteAllText($file, $json, (New-Object System.Text.UTF8Encoding($false)))

  Start-Service -Name 'PrivateInternetAccessService'
  Start-Sleep -Milliseconds 1500
  if ($wasRunning -and -not $NoLaunch) {
    Start-Process -FilePath (Join-Path $pia 'pia-client.exe')
    Start-Sleep -Seconds 3
  }

  $chk = [IO.File]::ReadAllText($file) | ConvertFrom-Json
  $line = ("reset: method={0} protocol={1} location={2} proxyEnabled={3} wireguardObfuscation={4} remotePortTCP={5} remotePortUDP={6} splitTunnel={7} killswitch={8}" -f $chk.method, $chk.protocol, $chk.location, $chk.proxyEnabled, $chk.wireguardObfuscation, $chk.remotePortTCP, $chk.remotePortUDP, $chk.splitTunnelEnabled, $chk.killswitch)
  Write-Host $line
  Write-Host ('Backup saved: ' + $bak)
  Write-Host 'Done. PIA is back on its default settings (WireGuard/UDP, no proxy, US Washington DC).'
  Save-Result ($line + " time=" + (Get-Date -Format 'HH:mm:ss'))
} catch {
  Write-Host ("ERROR: " + $_.Exception.Message)
  Save-Result ("reset=Error error=" + $_.Exception.Message)
}

if (-not $NoPause) { Read-Host 'Press Enter to close' }
