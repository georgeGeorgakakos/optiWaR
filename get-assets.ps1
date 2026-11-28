# optiWaR asset installer
# 1) Downloads the Poly Haven ground textures and sky straight into the project.
# 2) Finds model-pack zips in your Downloads folder and extracts each into the right place.
# Run from PowerShell:   powershell -ExecutionPolicy Bypass -File .\get-assets.ps1

param(
    [string]$Root = "C:\Users\georg\OneDrive\Postgraduate Studies\Phd\Source Code\optiWaR",
    [string]$Downloads = (Join-Path $env:USERPROFILE "Downloads")
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"   # makes Invoke-WebRequest much faster

if (-not (Test-Path (Join-Path $Root "project.godot"))) {
    Write-Host "Project not found at $Root" -ForegroundColor Red
    exit 1
}

function Get-File($url, $dest) {
    if (Test-Path $dest) { Write-Host "  already there: $(Split-Path $dest -Leaf)"; return }
    try {
        Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
        Write-Host "  downloaded:    $(Split-Path $dest -Leaf)" -ForegroundColor Green
    } catch {
        Write-Host "  FAILED:        $url" -ForegroundColor Red
    }
}

# ---------------------------------------------------------------- 1. Poly Haven
$tex = Join-Path $Root "assets\textures\terrain"
$sky = Join-Path $Root "assets\sky"
New-Item -ItemType Directory -Force $tex, $sky | Out-Null

Write-Host "`nGround textures (Poly Haven, CC0)" -ForegroundColor Cyan
$layers = "leafy_grass", "forrest_ground_01", "coast_sand_01", "aerial_ground_rock", "concrete_rock_path", "burned_ground_01"
foreach ($name in $layers) {
    foreach ($map in "diff", "nor_gl") {
        $file = "${name}_${map}_2k.jpg"
        Get-File "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/$name/$file" (Join-Path $tex $file)
    }
}

Write-Host "`nSky (Poly Haven, CC0)" -ForegroundColor Cyan
$hdr = "kloofendal_48d_partly_cloudy_puresky_2k.hdr"
Get-File "https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/2k/$hdr" (Join-Path $sky $hdr)

# ---------------------------------------------------------------- 2. Model packs
# Pattern in the zip's file name  ->  folder inside the project
$packs = [ordered]@{
    "*downtown*"           = "assets\models\town"
    "*city-kit-industrial*" = "assets\models\industrial"
    "*voxel*"              = "assets\models\units\voxel"
    "*military*free*"      = "assets\models\units\ithappy"
    "*tank*"               = "assets\models\units\mreliptik"
    "*wwii*"               = "assets\models\units\icecube"
}

Write-Host "`nModel packs (looking for zips in $Downloads)" -ForegroundColor Cyan
$zips = Get-ChildItem $Downloads -Filter *.zip -ErrorAction SilentlyContinue
$used = @{}
foreach ($pattern in $packs.Keys) {
    $zip = $zips | Where-Object { $_.Name -like $pattern -and -not $used.ContainsKey($_.FullName) } |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $target = Join-Path $Root $packs[$pattern]
    if ($null -eq $zip) {
        Write-Host "  not downloaded yet: $($packs[$pattern])" -ForegroundColor DarkGray
        continue
    }
    $used[$zip.FullName] = $true
    New-Item -ItemType Directory -Force $target | Out-Null
    Expand-Archive -Path $zip.FullName -DestinationPath $target -Force
    Write-Host "  extracted: $($zip.Name)  ->  $($packs[$pattern])" -ForegroundColor Green
}

Write-Host "`nDone. Open the project in Godot, let it import, then press Play." -ForegroundColor Cyan
