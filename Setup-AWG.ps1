param([switch]$Rebuild, [switch]$NoPause)

# One-click setup for a fresh Windows install.
#  1) installs AmneziaWG (from installer\amneziawg-amd64-3.1.0.msi, or downloads it and checks SHA-256)
#  2) requires PIA to be installed + logged in (data\account.json with token)
#  3) builds AWG configs for all regions (tools\awg_build_all.py) + finalizes manifest
#  4) creates presets (AWG\presets\US-Texas.conf, US-California.conf, Greenland.conf)
#  5) tells you to run PIA-GUI.cmd
# ASCII only (PowerShell 5.1 safe). Run elevated (Setup.cmd does that).

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$msiName = 'amneziawg-amd64-3.1.0.msi'
$msiUrl = 'https://github.com/amnezia-vpn/amneziawg-windows-client/releases/download/3.1.0/amneziawg-amd64-3.1.0.msi'
$msiSha = 'A1B48EA8699CD347832A3691D832004574EF8AD65BCF887611AC8ACB99B7DE8B'
$guiExe = 'C:\Program Files\AmneziaWG\amneziawg.exe'
$account = 'C:\Program Files\Private Internet Access\data\account.json'

function Say($m) { Write-Host $m }

try {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $pr = New-Object Security.Principal.WindowsPrincipal($id)
    if (-not $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Say 'Please run as administrator (use Setup.cmd).'
        exit 1
    }

    # --- 1. AmneziaWG client
    if (-not (Test-Path -LiteralPath $guiExe)) {
        $msi = Join-Path $root ('installer\' + $msiName)
        if (-not (Test-Path -LiteralPath $msi)) {
            Say 'AmneziaWG installer not found locally; downloading from GitHub ...'
            New-Item -ItemType Directory -Path (Join-Path $root 'installer') -Force | Out-Null
            & curl.exe -L -sS --max-time 300 -o $msi $msiUrl | Out-Null
        }
        $hash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash
        if ($hash -ne $msiSha) { throw ('AmneziaWG installer SHA-256 mismatch: ' + $hash) }
        Say 'Installing AmneziaWG client ...'
        $p = Start-Process -FilePath 'msiexec.exe' -ArgumentList '/i', ('"' + $msi + '"'), '/qn', '/norestart' -Wait -PassThru
        Say ('  msiexec exit=' + $p.ExitCode)
        if (-not (Test-Path -LiteralPath $guiExe)) { throw 'AmneziaWG installation failed.' }
    } else {
        Say 'AmneziaWG client already installed.'
    }

    # --- 2. PIA login (token)
    if (-not (Test-Path -LiteralPath $account)) {
        Say 'PIA account file not found: ' + $account
        Say 'Install PIA VPN, log in once, then run Setup again.'
        exit 1
    }

    # --- 3. Python
    $py = $null
    foreach ($name in @('python.exe', 'python3.exe')) {
        $cmd = Get-Command $name -ErrorAction SilentlyContinue
        if ($cmd) { $py = $cmd.Source; break }
    }
    if (-not $py) {
        $pyLauncher = Get-Command py.exe -ErrorAction SilentlyContinue
        if ($pyLauncher) {
            try {
                $resolved = & $pyLauncher.Source -3 -c 'import sys; print(sys.executable)' 2>$null
                if ($LASTEXITCODE -eq 0 -and $resolved) { $py = ($resolved | Select-Object -First 1).ToString().Trim() }
            } catch { $py = $null }
        }
    }
    if (-not $py) {
        Say 'Python 3 not found. Install Python 3.12 (python.org) and run Setup again.'
        exit 1
    }
    Say ('Python: ' + $py)

    # --- 4. Build configs
    $build = Join-Path $root 'tools\awg_build_all.py'
    $buildArgs = @($build, '--workers', '16')
    if ($Rebuild) { $buildArgs += '--force' }
    Say 'Building AWG configs (this can take 1-3 minutes) ...'
    & $py @buildArgs
    if ($LASTEXITCODE -ne 0) { Say ('build exit=' + $LASTEXITCODE) }

    $fin = Join-Path $root 'tools\finalize_manifest.py'
    if (Test-Path -LiteralPath $fin) { & $py $fin }

    # --- 5. Presets from manifest primary servers
    $manPath = Join-Path $root 'AWG\manifest.json'
    if (Test-Path -LiteralPath $manPath) {
        $man = Get-Content -LiteralPath $manPath -Raw | ConvertFrom-Json
        $map = @{ 'US-Texas' = 'us_south_west'; 'US-California' = 'us_california'; 'Greenland' = 'greenland' }
        $preDir = Join-Path $root 'AWG\presets'
        New-Item -ItemType Directory -Path $preDir -Force | Out-Null
        foreach ($k in $map.Keys) {
            $rid = $map[$k]
            $r = $man.regions | Where-Object { $_.id -eq $rid } | Select-Object -First 1
            if (-not $r) { continue }
            $srv = $r.servers | Where-Object { $_.ip -eq $r.primary } | Select-Object -First 1
            if (-not $srv -or -not $srv.conf) { continue }
            $src = Join-Path $root ('AWG\' + ($srv.conf -replace '/', '\'))
            if (Test-Path -LiteralPath $src) {
                Copy-Item -LiteralPath $src -Destination (Join-Path $preDir ($k + '.conf')) -Force
                Say ('  preset ' + $k + ' <- ' + $srv.ip)
            }
        }
    }

    Say ''
    Say 'Setup finished. Next: double-click PIA-GUI.cmd (or AWG-US-Texas.cmd).'
    Say 'Guide: Guide.html   Docs: TECHNICAL-MANIFEST.md   Progress: PROGRESS.md'
} catch {
    Say ('ERROR: ' + $_.Exception.Message)
}
if (-not $NoPause) { Read-Host 'Press Enter to close' }
