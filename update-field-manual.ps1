# Copies the game rules into the field manual website (docs/index.html) so its unit cards,
# damage calculator, veterancy and tech trees match the game. Run after editing data/rules.json.
# Optional: refresh the unit portraits too (needs Godot on PATH or -Godot "path\to\Godot...exe"):
#   ./update-field-manual.ps1 -Portraits
param([switch]$Portraits, [string]$Godot = "godot")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$rules = Get-Content "data/rules.json" -Raw | ConvertFrom-Json
# The page doesn't need model paths.
foreach ($e in $rules.entities) {
    foreach ($k in "glb", "glbYaw", "glbSink", "model", "altitude", "hover") { $e.PSObject.Properties.Remove($k) }
}
$json = $rules | ConvertTo-Json -Depth 20 -Compress

$page = Get-Content "docs/index.html" -Raw -Encoding UTF8
$start = "/*RULES_JSON_START*/"; $end = "/*RULES_JSON_END*/"
$i = $page.IndexOf($start); $j = $page.IndexOf($end)
if ($i -lt 0 -or $j -lt $i) { throw "Markers not found in docs/index.html" }
$page = $page.Substring(0, $i + $start.Length) + $json + $page.Substring($j)
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot "docs/index.html"), $page, (New-Object System.Text.UTF8Encoding $false))
Write-Host "Field manual updated from data/rules.json ($($rules.entities.Count) entities)." -ForegroundColor Green

if ($Portraits) {
    $out = Join-Path $PSScriptRoot "docs/media/units"
    Write-Host "Rendering portraits to $out ..." -ForegroundColor Cyan
    & $Godot --path . res://scenes/Main.tscn -- "--export-icons=$out" "--quality=2"
}
