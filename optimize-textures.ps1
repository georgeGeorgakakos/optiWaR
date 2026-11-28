# optiWaR: switch existing textures to compressed (GPU) format with mipmaps.
# Godot only applies the new import defaults to files it hasn't imported yet, so this
# deletes the old import settings of image files; Godot re-imports them on next open.
# Close Godot first, then run from the project folder:
#   powershell -ExecutionPolicy Bypass -File .\optimize-textures.ps1

param([string]$Root = "C:\Users\georg\OneDrive\Postgraduate Studies\Phd\Source Code\optiWaR")

if (Get-Process -Name "Godot*" -ErrorAction SilentlyContinue) {
    Write-Host "Please close Godot first, then run this again." -ForegroundColor Yellow
    exit 1
}

$count = 0
foreach ($folder in "assets\textures", "assets\models") {
    $path = Join-Path $Root $folder
    if (-not (Test-Path $path)) { continue }
    Get-ChildItem $path -Recurse -File -Include *.png.import, *.jpg.import, *.jpeg.import, *.webp.import, *.tga.import |
        ForEach-Object { Remove-Item $_.FullName -Force; $count++ }
}
Write-Host "Reset $count texture import file(s)." -ForegroundColor Green
Write-Host "Open the project in Godot; it re-imports them (this can take a few minutes the first time)." -ForegroundColor Cyan
