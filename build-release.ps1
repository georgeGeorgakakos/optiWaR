# Builds a release of optiWaR (Windows or Linux) and zips it for a GitHub Release.
#
#   ./build-release.ps1                       Windows
#   ./build-release.ps1 -Platform Linux       Linux (works from Windows too; on Linux run it with pwsh)
#   ./build-release.ps1 -Godot "C:\Tools\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
#
# Needs: Godot 4.7.2 .NET editor and its export templates (Editor > Manage Export Templates),
# and the .NET 8 SDK. Output: build\optiWaR-v<version>-windows.zip or -linux.zip
param(
    [string]$Godot = "",
    [ValidateSet("Windows", "Linux")][string]$Platform = "Windows"
)
$Preset = if ($Platform -eq "Linux") { "Linux" } else { "Windows Desktop" }
$exe = if ($Platform -eq "Linux") { "optiWaR.x86_64" } else { "optiWaR.exe" }
$tag = $Platform.ToLower()
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root

# Version comes from project.godot (config/version).
$version = (Select-String -Path "project.godot" -Pattern 'config/version="([^"]+)"').Matches[0].Groups[1].Value
if (-not $version) { throw "config/version not found in project.godot" }

# Find the Godot .NET editor.
if (-not $Godot) {
    $cmd = Get-Command "godot*" -ErrorAction SilentlyContinue | Where-Object { $_.Name -match "mono|godot" } | Select-Object -First 1
    if ($cmd) { $Godot = $cmd.Source }
}
if (-not $Godot -or -not (Test-Path $Godot)) {
    throw "Godot not found. Run again with -Godot 'C:\path\to\Godot_v4.7.2-stable_mono_win64.exe'"
}

# Retired assets must not end up in the build.
if (Test-Path "_to_delete" -PathType Container) {
    if (-not (Test-Path "_to_delete\.gdignore")) { New-Item "_to_delete\.gdignore" -ItemType File | Out-Null }
}

Write-Host "optiWaR v$version - building C#..." -ForegroundColor Cyan
dotnet build optiWaR.csproj -c ExportRelease
if ($LASTEXITCODE -ne 0) { throw "C# build failed" }

$out = Join-Path $root "build\optiWaR-$tag"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item $out -ItemType Directory | Out-Null

Write-Host "Importing assets (first run can take a few minutes)..." -ForegroundColor Cyan
& $Godot --headless --path $root --import | Out-Host

Write-Host "Exporting '$Preset'..." -ForegroundColor Cyan
& $Godot --headless --path $root --export-release $Preset (Join-Path $out $exe) | Out-Host
if (-not (Test-Path (Join-Path $out $exe))) { throw "Export failed - check the Godot output above (export templates installed?)" }

# Ship the licences and credits with the game.
Copy-Item "README.md", "CHANGELOG.md", "LICENSE", "THIRD_PARTY_NOTICES.md", "data\credits.txt" $out
$lic = Join-Path $out "licenses"
New-Item $lic -ItemType Directory | Out-Null
Get-ChildItem "assets\models" -Recurse -Filter "license.txt" | ForEach-Object {
    $name = $_.Directory.Name
    Copy-Item $_.FullName (Join-Path $lic "$name.txt")
}

$zip = Join-Path $root "build\optiWaR-v$version-$tag.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$out\*" -DestinationPath $zip
$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Done: $zip ($size MB)" -ForegroundColor Green
Write-Host "Upload it as an asset of a new GitHub Release tagged v$version."
