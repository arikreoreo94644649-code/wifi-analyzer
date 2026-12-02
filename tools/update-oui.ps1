# Generates the MAC vendor table (oui.txt) from the public IEEE MA-L registry.
# Output format: one "AABBCC<TAB>Organization Name" per line, UTF-8 without BOM.
# Used by both the Windows build (windows/src/oui.txt) and the Android app (app/src/main/assets/oui.txt).
param(
    [string]$Url = "https://standards-oui.ieee.org/oui/oui.csv"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$csv = Join-Path ([System.IO.Path]::GetTempPath()) ("ieee-oui-" + [guid]::NewGuid() + ".csv")

Write-Host "Downloading $Url"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Invoke-WebRequest -Uri $Url -OutFile $csv -UseBasicParsing -UserAgent "Mozilla/5.0 (compatible; oui-table-builder)"

$map = @{}
foreach ($r in Import-Csv $csv) {
    $hex = ($r.Assignment).Trim().ToUpperInvariant()
    if ($hex -notmatch '^[0-9A-F]{6}$') { continue }
    $name = (($r.'Organization Name') -replace '\s+', ' ').Trim()
    if ($name.Length -eq 0) { continue }
    if ($name.Length -gt 48) { $name = $name.Substring(0, 48).Trim() }
    $map[$hex] = $name
}
Remove-Item $csv -Force

$lines = $map.Keys | Sort-Object | ForEach-Object { "$_`t$($map[$_])" }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$targets = @(
    (Join-Path $root "windows\src\oui.txt"),
    (Join-Path $root "app\src\main\assets\oui.txt")
)
foreach ($t in $targets) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $t) | Out-Null
    [System.IO.File]::WriteAllLines($t, [string[]]$lines, $utf8)
    Write-Host ("Wrote {0} entries to {1}" -f $lines.Count, $t)
}
