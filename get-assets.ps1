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
# Every texture named in data\terrain_textures.json (base layers plus each map theme's set).
$cfg = Get-Content (Join-Path $Root "data\terrain_textures.json") -Raw
$layers = [regex]::Matches($cfg, '"name"\s*:\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
Write-Host "  $($layers.Count) texture sets (about 8 MB each)"
# Poly Haven names the colour map differently on some textures (_diff, _diffuse or _col),
# so try each name in turn until one downloads.
function Get-ColourMap($name) {
    $names = "diff", "diffuse", "col", "color"
    foreach ($map in $names) {
        $dest = Join-Path $tex "${name}_${map}_2k.jpg"
        if (Test-Path $dest) { Write-Host "  already there: $(Split-Path $dest -Leaf)"; return }
    }
    foreach ($map in $names) {
        $file = "${name}_${map}_2k.jpg"
        try {
            Invoke-WebRequest -Uri "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/$name/$file" -OutFile (Join-Path $tex $file) -UseBasicParsing
            Write-Host "  downloaded:    $file" -ForegroundColor Green
            return
        } catch { }
    }
    Write-Host "  FAILED:        colour map for $name (tried _diff, _diffuse, _col, _color)" -ForegroundColor Red
}

foreach ($name in $layers) {
    Get-ColourMap $name
    $file = "${name}_nor_gl_2k.jpg"
    Get-File "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/$name/$file" (Join-Path $tex $file)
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
    $installed = (Test-Path $target) -and (Get-ChildItem $target -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne ".gdignore" } | Select-Object -First 1)
    if ($null -eq $zip) {
        if ($installed) { Write-Host "  already there: $($packs[$pattern])" }
        else { Write-Host "  not downloaded (optional): $($packs[$pattern])" -ForegroundColor DarkGray }
        continue
    }
    if ($installed) { Write-Host "  already there: $($packs[$pattern])"; continue }
    $used[$zip.FullName] = $true
    New-Item -ItemType Directory -Force $target | Out-Null
    Expand-Archive -Path $zip.FullName -DestinationPath $target -Force
    Write-Host "  extracted: $($zip.Name)  ->  $($packs[$pattern])" -ForegroundColor Green
}

Write-Host "`nDone. Open the project in Godot, let it import, then press Play." -ForegroundColor Cyan
