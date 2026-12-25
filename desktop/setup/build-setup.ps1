param(
    [Parameter(Mandatory = $true)][string]$PublishDir,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [string]$Version = '',
    [string]$IsccPath = ''
)

$ErrorActionPreference = 'Stop'
$setupDir = $PSScriptRoot
$repoRoot = Split-Path -Parent (Split-Path -Parent $setupDir)

function Get-Sha256([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

if (-not $Version) {
    $csproj = Join-Path $repoRoot 'desktop\src\PiaConfig\PiaConfig.csproj'
    [xml]$proj = Get-Content -LiteralPath $csproj -Raw
    $vg = @($proj.Project.PropertyGroup | Where-Object { $_.Version })
    if ($vg.Count -eq 0) { throw 'Version property not found in PiaConfig.csproj' }
    $Version = ([string]$vg[0].Version).Trim()
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw ('unexpected version: ' + $Version) }

$publishFull = (Resolve-Path -LiteralPath $PublishDir).Path
$required = @('PiaConfig.exe', 'tunnel.dll', 'wintun.dll', 'wireproxy-awg.exe', 'ca.rsa.4096.crt')
foreach ($f in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $publishFull $f))) { throw ('missing in publish dir: ' + $f) }
}

$expectedThirdParty = [ordered]@{
    'tunnel.dll' = 'e1ea685c311bb62f72b2a9a1974fd64925b92fd89f76b0f5759c688ff14cc552'
    'wintun.dll' = 'e5da8447dc2c320edc0fc52fa01885c103de8c118481f683643cacc3220dafce'
    'wireproxy-awg.exe' = '3e59b2c518cf2402f8d858caf977205dfa9277703eddb266a34395c93674bbec'
}
foreach ($name in $expectedThirdParty.Keys) {
    $got = Get-Sha256 (Join-Path $publishFull $name)
    if ($got -ne $expectedThirdParty[$name]) {
        throw ('third-party hash mismatch for ' + $name + ': got ' + $got + ', expected ' + $expectedThirdParty[$name])
    }
}
$caRepo = Join-Path $repoRoot 'desktop\phase0\ca.rsa.4096.crt'
if (-not (Test-Path -LiteralPath $caRepo)) { throw 'repository CA certificate is missing' }
if ((Get-Sha256 (Join-Path $publishFull 'ca.rsa.4096.crt')) -ne (Get-Sha256 $caRepo)) {
    throw 'publish ca.rsa.4096.crt does not match desktop/phase0/ca.rsa.4096.crt'
}

$pdb = @(Get-ChildItem -LiteralPath $publishFull -Recurse -File -Filter '*.pdb' -ErrorAction SilentlyContinue)
if ($pdb.Count -gt 0) { throw ('publish dir contains debug symbols: ' + ($pdb | ForEach-Object { $_.Name } | Out-String)) }
$conf = @(Get-ChildItem -LiteralPath $publishFull -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -eq '.conf' -or $_.Name -in @('account.json', 'credentials.dat', 'session.conf', 'token.dat') })
if ($conf.Count -gt 0) { throw ('publish dir contains credential-like files: ' + ($conf | ForEach-Object { $_.Name } | Out-String)) }

$candidates = @()
if ($IsccPath) { $candidates += $IsccPath }
$candidates += (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
$candidates += (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
$cmd = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
if ($cmd) { $candidates += $cmd.Source }
$iscc = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if (-not $iscc) { throw 'ISCC.exe (Inno Setup 6) was not found' }

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$outFull = (Resolve-Path -LiteralPath $OutputDir).Path
$stage = Join-Path $outFull 'stage'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage -Force | Out-Null

# Persian installer text must not contain ZWNJ, Arabic diacritics or Arabic letter forms.
function ConvertTo-CleanPersian([string]$text) {
    if ($null -eq $text) { return '' }
    $clean = [regex]::Replace($text, '[\u200C\u200D]', ' ')
    $clean = [regex]::Replace($clean, '[\u064B-\u065F\u0670]', '')
    $clean = [regex]::Replace($clean, '\u064A', [string][char]0x06CC)
    $clean = [regex]::Replace($clean, '\u0643', [string][char]0x06A9)
    $clean = [regex]::Replace($clean, '\u0629', [string][char]0x0647)
    $clean = [regex]::Replace($clean, '\u0649', [string][char]0x06CC)
    $clean = [regex]::Replace($clean, '\u0623', [string][char]0x0627)
    $clean = [regex]::Replace($clean, '\u0625', [string][char]0x0627)
    $clean = [regex]::Replace($clean, '\u0624', [string][char]0x0648)
    $clean = [regex]::Replace($clean, '\u0626', [string][char]0x06CC)
    $clean = [regex]::Replace($clean, '\u06C0', [string][char]0x0647)
    $clean = [regex]::Replace($clean, '\u0640', '')
    $clean = [regex]::Replace($clean, ' {2,}', ' ')
    return $clean
}

# Inno Setup reads Unicode scripts and language files reliably when they carry a UTF-8 BOM.
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
$issDst = Join-Path $stage 'PiaConfig.iss'
$issText = ConvertTo-CleanPersian ([IO.File]::ReadAllText((Join-Path $setupDir 'PiaConfig.iss'), [Text.Encoding]::UTF8))
[IO.File]::WriteAllText($issDst, $issText, $utf8Bom)
$islText = ConvertTo-CleanPersian ([IO.File]::ReadAllText((Join-Path $setupDir 'Farsi.isl'), [Text.Encoding]::UTF8))
[IO.File]::WriteAllText((Join-Path $stage 'Farsi.isl'), $islText, $utf8Bom)
$iconSource = Join-Path $repoRoot 'desktop\src\PiaConfig\app.ico'
if (-not (Test-Path -LiteralPath $iconSource)) { throw 'app.ico is missing (run desktop/tools/make-icon.ps1)' }
Copy-Item -LiteralPath $iconSource -Destination (Join-Path $stage 'app.ico') -Force
$bannerSource = Join-Path $setupDir 'setup-banner.png'
if (-not (Test-Path -LiteralPath $bannerSource)) { throw 'setup-banner.png is missing (run desktop/tools/make-icon.ps1)' }
Copy-Item -LiteralPath $bannerSource -Destination (Join-Path $stage 'setup-banner.png') -Force
$smallSource = Join-Path $setupDir 'setup-small.png'
if (-not (Test-Path -LiteralPath $smallSource)) { throw 'setup-small.png is missing (run desktop/tools/make-icon.ps1)' }
Copy-Item -LiteralPath $smallSource -Destination (Join-Path $stage 'setup-small.png') -Force

& $iscc '/Q' ('/DAppVersion=' + $Version) ('/DPublishDir=' + $publishFull) ('/DOutputDir=' + $outFull) $issDst
if ($LASTEXITCODE -ne 0) { throw ('ISCC failed with exit code ' + $LASTEXITCODE) }

$setup = Join-Path $outFull 'Setup.exe'
if (-not (Test-Path -LiteralPath $setup)) { throw 'Setup.exe was not produced' }
Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue

$binHashes = [ordered]@{}
foreach ($f in $required) { $binHashes[$f] = Get-Sha256 (Join-Path $publishFull $f) }

$innoVer = ([string](Get-Item -LiteralPath $iscc).VersionInfo.FileVersion).Trim()
if (-not $innoVer -or $innoVer -eq '0.0.0.0') { $innoVer = 'unknown' }

$info = [ordered]@{
    status = 'passed'
    version = $Version
    setup_file = 'Setup.exe'
    setup_sha256 = Get-Sha256 $setup
    setup_size_bytes = (Get-Item -LiteralPath $setup).Length
    inno_setup_version = $innoVer
    built_at_utc = (Get-Date).ToUniversalTime().ToString('o')
    publish_file_count = @(Get-ChildItem -LiteralPath $publishFull -Recurse -File).Count
    binary_sha256 = $binHashes
}
$jsonPath = Join-Path $outFull 'setup-artifact.json'
[IO.File]::WriteAllText($jsonPath, ($info | ConvertTo-Json -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
Write-Host ('Setup.exe sha256=' + $info.setup_sha256)
Write-Host ('Setup.exe size=' + $info.setup_size_bytes)
Write-Host ('Inno Setup version=' + $info.inno_setup_version)
