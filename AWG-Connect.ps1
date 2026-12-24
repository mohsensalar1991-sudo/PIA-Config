param(
  [string]$Name = 'US-Texas',
  [switch]$NoPause
)

$ErrorActionPreference = 'Stop'
$gui = 'C:\Program Files\AmneziaWG\amneziawg.exe'
$base = 'C:\Users\MoEtE\OneDrive\Desktop\ChannelList\PIA-Config\AWG\presets'
$resultFile = Join-Path $env:TEMP 'awg-connect-result.txt'

function Save-Result([string]$text) {
  [IO.File]::WriteAllText($resultFile, $text, (New-Object System.Text.UTF8Encoding($false)))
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

  $p = Start-Process -FilePath $gui -ArgumentList '/installtunnelservice', "`"$conf`"" -PassThru -Wait -WindowStyle Hidden
  Write-Host ("  install exit=" + $p.ExitCode)
  Start-Sleep -Seconds 8

  $svc = Get-Service -Name "AmneziaWGTunnel`$$Name" -ErrorAction SilentlyContinue
  if ($svc) { Write-Host ("  service: " + $svc.Status) } else { Write-Host '  service: not found' }

  $raw = & curl.exe -sS --max-time 12 http://ip-api.com/json 2>&1 | Out-String
  $t = ($raw -replace '\s+', ' ').Trim()
  if ($t -match '"status":"success"') {
    Write-Host ("CONNECTED. " + $t)
    Save-Result ("name=$Name state=Connected " + $t)
  } else {
    Write-Host ("NOT CONNECTED. " + $t)
    Write-Host 'Run AWG-Disconnect.cmd to remove the tunnel if needed.'
    Save-Result ("name=$Name state=Failed " + $t)
  }
} catch {
  Write-Host ("ERROR: " + $_.Exception.Message)
  Save-Result ("name=$Name state=Error " + $_.Exception.Message)
}

if (-not $NoPause) { Read-Host 'Press Enter to close' }
