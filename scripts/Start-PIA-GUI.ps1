# Find a working Python 3 and launch the local PIA panel (GUI\PIA-GUI.py).
# ASCII only (PowerShell 5.1 safe). Called by PIA-GUI.cmd.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$script = Join-Path $root 'GUI\PIA-GUI.py'
if (-not (Test-Path -LiteralPath $script)) {
  Write-Host 'GUI\PIA-GUI.py not found.'
  Start-Sleep -Seconds 5
  exit 1
}

function Test-Python([string]$path) {
  if (-not $path) { return $false }
  if ($path -like '*\WindowsApps\*') { return $false }
  try {
    $null = & $path -c 'import sys' 2>$null
    return ($LASTEXITCODE -eq 0)
  } catch { return $false }
}

$py = $null
foreach ($name in @('pythonw.exe', 'python.exe')) {
  $g = Get-Command $name -ErrorAction SilentlyContinue
  if ($g -and (Test-Python $g.Source)) { $py = $g.Source; break }
}
if (-not $py) {
  foreach ($name in @('pyw.exe', 'py.exe')) {
    $g = Get-Command $name -ErrorAction SilentlyContinue
    if ($g -and (Test-Python $g.Source)) { $py = $g.Source; break }
  }
}
if (-not $py) {
  Write-Host 'Python 3 not found. Install Python 3.12 from python.org and try again.'
  Start-Sleep -Seconds 5
  exit 1
}
Start-Process -FilePath $py -ArgumentList ('"' + $script + '"') -WindowStyle Hidden
