# Fixes "Case mismatch ... Textures ... stored as ... textures" warnings in optiWaR.
# Close Godot first, then run from the project folder:
#   powershell -ExecutionPolicy Bypass -File .\fix-texture-case.ps1

param(
    [string]$Root = "C:\Users\georg\OneDrive\Postgraduate Studies\Phd\Source Code\optiWaR",
    [string]$Folder = "assets\models\town"
)

$ErrorActionPreference = "Stop"

if (Get-Process -Name "Godot*" -ErrorAction SilentlyContinue) {
    Write-Host "Please close Godot first, then run this again." -ForegroundColor Yellow
    exit 1
}

$target = Join-Path $Root $Folder
if (-not (Test-Path $target)) { Write-Host "Not found: $target" -ForegroundColor Red; exit 1 }

# Latin-1 keeps every byte as-is, so binary .glb files stay valid
# ("Textures" -> "textures" doesn't change the length).
$latin1 = [System.Text.Encoding]::GetEncoding(28591)
$types = "*.gltf", "*.glb", "*.tscn", "*.tres", "*.import", "*.mtl", "*.material"
$changed = 0
foreach ($file in Get-ChildItem $target -Recurse -File -Include $types) {
    $text = [System.IO.File]::ReadAllText($file.FullName, $latin1)
    $fixed = $text.Replace("/Textures/", "/textures/").Replace('"Textures/', '"textures/').Replace("'Textures/", "'textures/")
    if ($fixed -cne $text) {
        [System.IO.File]::WriteAllText($file.FullName, $fixed, $latin1)
        $changed++
        Write-Host "  fixed: $($file.FullName.Substring($Root.Length + 1))"
    }
}
Write-Host "$changed file(s) updated." -ForegroundColor Green

# Clear Godot's file cache and imported copies so it re-imports with the new name.
foreach ($cache in ".godot\editor", ".godot\imported") {
    $p = Join-Path $Root $cache
    if (Test-Path $p) { Remove-Item $p -Recurse -Force; Write-Host "  cleared $cache" }
}
Write-Host "Done. Open the project in Godot; the first import takes a minute." -ForegroundColor Cyan
