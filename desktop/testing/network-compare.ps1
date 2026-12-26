# Compares two masked snapshots produced by network-snapshot.ps1 and prints/writes the diff.
# Output contains only masked values. Exit 0 when identical, 1 when differences exist. ASCII only.
param(
    [Parameter(Mandatory = $true)][string]$Before,
    [Parameter(Mandatory = $true)][string]$After,
    [string]$ReportPath = ''
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-Snapshot([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { throw ('snapshot file not found') }
    return (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json)
}

function Convert-Items([object]$items) {
    $result = @()
    foreach ($item in @($items)) {
        $result += [string]($item | ConvertTo-Json -Compress -Depth 6)
    }
    return @($result | Sort-Object)
}

function Compare-Category([string]$name, [object]$beforeItems, [object]$afterItems) {
    $left = @(Convert-Items $beforeItems)
    $right = @(Convert-Items $afterItems)
    $removed = @($left | Where-Object { $right -notcontains $_ })
    $added = @($right | Where-Object { $left -notcontains $_ })
    return [ordered]@{
        category = $name
        unchanged = (($removed.Count -eq 0) -and ($added.Count -eq 0))
        before_count = $left.Count
        after_count = $right.Count
        removed = $removed
        added = $added
    }
}

$b = Read-Snapshot $Before
$a = Read-Snapshot $After
$results = @(
    Compare-Category 'adapters' $b.adapters $a.adapters
    Compare-Category 'routes' $b.routes $a.routes
    Compare-Category 'dns' $b.dns $a.dns
    Compare-Category 'services' $b.services $a.services
)
$allEqual = $true
foreach ($r in $results) {
    if (-not $r.unchanged) { $allEqual = $false }
    $state = if ($r.unchanged) { 'UNCHANGED' } else { 'DIFF' }
    Write-Host ($r.category + ': ' + $state + ' (before=' + $r.before_count + ' after=' + $r.after_count + ' removed=' + $r.removed.Count + ' added=' + $r.added.Count + ')')
    foreach ($x in $r.removed) { Write-Host ('  - ' + $x) }
    foreach ($x in $r.added) { Write-Host ('  + ' + $x) }
}
$report = [ordered]@{
    compared_at_utc = (Get-Date).ToUniversalTime().ToString('o')
    masked = $true
    unchanged = $allEqual
    categories = $results
}
if ($ReportPath) {
    $dir = Split-Path -Parent $ReportPath
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($ReportPath, ($report | ConvertTo-Json -Depth 8), $utf8)
    Write-Host 'comparison report written'
}
if ($allEqual) { exit 0 }
exit 1
