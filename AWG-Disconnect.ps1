param([switch]$NoPause)

$ErrorActionPreference = 'Stop'
$gui = 'C:\Program Files\AmneziaWG\amneziawg.exe'
$resultFile = Join-Path $env:TEMP 'awg-connect-result.txt'

function Save-Result([string]$text) {
  [IO.File]::WriteAllText($resultFile, $text, (New-Object System.Text.UTF8Encoding($false)))
}

try {
  $id = [Security.Principal.WindowsIdentity]::GetCurrent()
  $pr = New-Object Security.Principal.WindowsPrincipal($id)
  if (-not $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Please run as administrator (use AWG-Disconnect.cmd).'
    exit 1
  }

  $existing = Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'AmneziaWGTunnel$*' }
  if (-not $existing) {
    Write-Host 'No AWG tunnel is installed.'
  } elseif (-not (Test-Path -LiteralPath $gui)) {
    Write-Host 'AmneziaWG client not found at C:\Program Files\AmneziaWG'
    Save-Result "state=NoClient"
    exit 1
  }
  foreach ($s in $existing) {
    $n = $s.Name.Substring('AmneziaWGTunnel$'.Length)
    Write-Host "Disconnecting tunnel: $n"
    Start-Process -FilePath $gui -ArgumentList '/uninstalltunnelservice', $n -Wait -WindowStyle Hidden | Out-Null
  }
  Start-Sleep -Seconds 2
  $g = & curl.exe -sS --max-time 8 -o NUL -w '%{http_code}' https://www.google.com 2>&1 | Out-String
  Write-Host ("Internet check (google): " + $g.Trim())
  Save-Result ("state=Disconnected google=" + $g.Trim())
} catch {
  Write-Host ("ERROR: " + $_.Exception.Message)
  Save-Result ("state=Error " + $_.Exception.Message)
}

if (-not $NoPause) { Read-Host 'Press Enter to close' }
