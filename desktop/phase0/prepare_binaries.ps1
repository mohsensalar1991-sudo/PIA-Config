# Phase 0: build tunnel.dll from the pinned amneziawg-windows commit and fetch
# wireproxy-awg. ASCII only. Runs on windows-latest (PowerShell 7).
param(
    [Parameter(Mandatory = $true)][string]$WorkDir
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$binDir = Join-Path $WorkDir 'bin'
New-Item -ItemType Directory -Path $binDir -Force | Out-Null
$meta = [ordered]@{
    amneziawg_windows_repo = 'https://github.com/amnezia-vpn/amneziawg-windows'
    amneziawg_windows_commit = 'e90531d15802cb976773f3b63443bc281f738ca3'
    amneziawg_windows_license = 'MIT (README in repo)'
    wintun_version = '0.14.1'
    llvm_mingw = 'llvm-mingw-20201020-msvcrt-x86_64'
    wireproxy_repo = 'https://github.com/artem-russkikh/wireproxy-awg'
    wireproxy_version = 'v1.0.18'
    wireproxy_commit = '84f4795ea76f9c3168a61e478d0fe0e5c3238308'
    wireproxy_license = 'ISC'
    go_version_pinned = 'go1.25.0'
    go_download_url = 'https://go.dev/dl/go1.25.0.windows-amd64.zip'
    go_download_sha256 = '89efb4f9b30812eee083cc1770fdd2913c14d301064f6454851428f9707d190b'
    tunnel_dll_expected_sha256 = 'e1ea685c311bb62f72b2a9a1974fd64925b92fd89f76b0f5759c688ff14cc552'
    wintun_dll_expected_sha256 = 'e5da8447dc2c320edc0fc52fa01885c103de8c118481f683643cacc3220dafce'
    wireproxy_expected_sha256 = '3e59b2c518cf2402f8d858caf977205dfa9277703eddb266a34395c93674bbec'
    errors = @()
}

function Get-Sha256([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Download-Verified([string]$url, [string]$dest, [string]$sha) {
    if (-not (Test-Path -LiteralPath $dest)) {
        Write-Host ("downloading " + $url)
        & curl.exe -fsSL --max-time 600 -o $dest $url
        if ($LASTEXITCODE -ne 0) { throw ("download failed: " + $url) }
    }
    $got = Get-Sha256 $dest
    if ($got -ne $sha) { throw ("sha256 mismatch for " + $dest + ": " + $got) }
}

try {
    $deps = Join-Path $WorkDir 'deps'
    New-Item -ItemType Directory -Path $deps -Force | Out-Null
    $goZip = Join-Path $deps 'go1.25.0.windows-amd64.zip'
    Download-Verified $meta.go_download_url $goZip $meta.go_download_sha256
    $goDir = Join-Path $deps 'go1.25.0'
    $goExe = Join-Path $goDir 'go\bin\go.exe'
    if (-not (Test-Path -LiteralPath $goExe)) { Expand-Archive -LiteralPath $goZip -DestinationPath $goDir -Force }
    if (-not (Test-Path -LiteralPath $goExe)) { throw 'go.exe not found in pinned Go archive' }
    $goInfo = (& $goExe version) 2>&1 | Out-String
    $meta.go_version = $goInfo.Trim()
    Write-Host ("go: " + $meta.go_version)
    if ($meta.go_version -notmatch 'go1\.25\.0') { throw ('unexpected Go version: ' + $meta.go_version) }

    $src = Join-Path $WorkDir 'amneziawg-windows'
    if (-not (Test-Path -LiteralPath $src)) {
        & git clone --no-checkout $meta.amneziawg_windows_repo $src
        if ($LASTEXITCODE -ne 0) { throw 'git clone amneziawg-windows failed' }
    }
    & git -C $src checkout --detach $meta.amneziawg_windows_commit
    if ($LASTEXITCODE -ne 0) { throw 'git checkout pinned commit failed' }
    $head = (& git -C $src rev-parse HEAD | Out-String).Trim()
    if ($head -ne $meta.amneziawg_windows_commit) { throw ('unexpected commit ' + $head) }

    $llvmZip = Join-Path $deps 'llvm-mingw-msvcrt.zip'
    $wintunZip = Join-Path $deps 'wintun.zip'
    Download-Verified 'https://download.wireguard.com/windows-toolchain/distfiles/llvm-mingw-20201020-msvcrt-x86_64.zip' $llvmZip '2e46593245090df96d15e360e092f0b62b97e93866e0162dca7f93b16722b844'
    Download-Verified 'https://www.wintun.net/builds/wintun-0.14.1.zip' $wintunZip '07c256185d6ee3652e09fa55c0b673e2624b565e02c4b9091c79ca7d2f24ef51'

    $llvmDir = Join-Path $deps 'llvm'
    if (-not (Test-Path -LiteralPath $llvmDir)) { Expand-Archive -LiteralPath $llvmZip -DestinationPath $llvmDir -Force }
    $gcc = Get-ChildItem -LiteralPath $llvmDir -Recurse -Filter 'x86_64-w64-mingw32-gcc.exe' | Select-Object -First 1
    if (-not $gcc) { throw 'x86_64-w64-mingw32-gcc.exe not found in llvm-mingw' }
    $env:PATH = (Split-Path -Parent $goExe) + ';' + (Split-Path -Parent $gcc.FullName) + ';' + $env:PATH

    $wintunDir = Join-Path $deps 'wintun'
    if (-not (Test-Path -LiteralPath $wintunDir)) { Expand-Archive -LiteralPath $wintunZip -DestinationPath $wintunDir -Force }
    $wintun = Get-ChildItem -LiteralPath $wintunDir -Recurse -Filter 'wintun.dll' | Where-Object { $_.FullName -match 'amd64' } | Select-Object -First 1
    if (-not $wintun) { throw 'amd64 wintun.dll not found' }
    Copy-Item -LiteralPath $wintun.FullName -Destination (Join-Path $binDir 'wintun.dll') -Force

    $tunnelDll = Join-Path $binDir 'tunnel.dll'
    $env:GOOS = 'windows'
    $env:GOARCH = 'amd64'
    $env:CGO_ENABLED = '1'
    $env:CC = 'x86_64-w64-mingw32-gcc'
    $env:CGO_CFLAGS = '-O3 -Wall -Wno-unused-function -Wno-switch -std=gnu11 -DWINVER=0x0601'
    $env:CGO_LDFLAGS = '-Wl,--dynamicbase -Wl,--nxcompat -Wl,--export-all-symbols -Wl,--high-entropy-va'
    Push-Location $src
    try {
        Write-Host 'building tunnel.dll ...'
        & $goExe build -buildmode c-shared -ldflags '-w -s' -trimpath -o $tunnelDll .
        if ($LASTEXITCODE -ne 0) { throw ('go build failed exit=' + $LASTEXITCODE) }
    } finally {
        Pop-Location
    }
    if (-not (Test-Path -LiteralPath $tunnelDll)) { throw 'tunnel.dll not produced' }
    $meta.tunnel_dll_sha256 = Get-Sha256 $tunnelDll
    $meta.wintun_dll_sha256 = Get-Sha256 (Join-Path $binDir 'wintun.dll')
    if ($meta.tunnel_dll_sha256 -ne $meta.tunnel_dll_expected_sha256) {
        throw ('tunnel.dll sha256 mismatch: got ' + $meta.tunnel_dll_sha256 + ', expected ' + $meta.tunnel_dll_expected_sha256)
    }
    if ($meta.wintun_dll_sha256 -ne $meta.wintun_dll_expected_sha256) {
        throw ('wintun.dll sha256 mismatch: got ' + $meta.wintun_dll_sha256 + ', expected ' + $meta.wintun_dll_expected_sha256)
    }

    # tiny C# service stub that calls the exported WireGuardTunnelService(conf, name)
    $stubSrc = Join-Path $repoRoot 'desktop\phase0\TunnelStub.cs'
    $stubExe = Join-Path $binDir 'PIAConfigTunnelStub.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw ('csc.exe not found at ' + $csc) }
    & $csc /nologo /target:exe ("/out:" + $stubExe) $stubSrc
    if ($LASTEXITCODE -ne 0) { throw ('csc failed exit=' + $LASTEXITCODE) }
    $meta.stub_exe_sha256 = Get-Sha256 $stubExe

    # wireproxy-awg official windows amd64 release
    $wpTgz = Join-Path $deps 'wireproxy_windows_amd64.tar.gz'
    Download-Verified 'https://github.com/artem-russkikh/wireproxy-awg/releases/download/v1.0.18/wireproxy_windows_amd64.tar.gz' $wpTgz '0b7c5e72930196b2b3e0c1d79068fad706148e4b5bbe44c8ee6374caf2c3b8b7'
    $wpDir = Join-Path $deps 'wireproxy'
    New-Item -ItemType Directory -Path $wpDir -Force | Out-Null
    & tar.exe -xzf $wpTgz -C $wpDir
    if ($LASTEXITCODE -ne 0) { throw 'tar extract wireproxy failed' }
    $wpExeSrc = Get-ChildItem -LiteralPath $wpDir -Recurse -Filter 'wireproxy.exe' | Select-Object -First 1
    if (-not $wpExeSrc) { throw 'wireproxy.exe not found in archive' }
    $wpExe = Join-Path $binDir 'wireproxy-awg.exe'
    Copy-Item -LiteralPath $wpExeSrc.FullName -Destination $wpExe -Force
    $meta.wireproxy_sha256 = Get-Sha256 $wpExe
    if ($meta.wireproxy_sha256 -ne $meta.wireproxy_expected_sha256) {
        throw ('wireproxy-awg.exe sha256 mismatch: got ' + $meta.wireproxy_sha256 + ', expected ' + $meta.wireproxy_expected_sha256)
    }
    $meta.wireproxy_reported_version = ((& $wpExe --version) 2>&1 | Out-String).Trim()

    Write-Host ('tunnel.dll sha256=' + $meta.tunnel_dll_sha256)
    Write-Host ('wireproxy sha256=' + $meta.wireproxy_sha256)
    $meta.status = 'passed'
} catch {
    $meta.status = 'failed'
    $meta.errors += $_.Exception.Message
    Write-Host ('prepare_binaries error: ' + $_.Exception.Message)
} finally {
    $json = $meta | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText((Join-Path $WorkDir 'binaries.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
}
if ($meta.status -ne 'passed') { exit 1 }
