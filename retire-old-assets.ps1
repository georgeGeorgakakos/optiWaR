# Moves retired files out of the project into _to_delete\: cartoon and game-extracted models,
# old prototype data, old screenshots and project-file backups.
# Run once from the project folder (close Godot first), check the game still runs, then delete _to_delete\.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$retired = @(
    # cartoon / voxel / toy-style models
    "assets\models\units\voxel",
    "assets\models\units\mreliptik",
    "assets\models\units\icecube",
    "assets\models\industrial",
    "assets\models\town\Exports",          # Quaternius town models (the town textures stay)
    # models extracted from commercial games - not licensed for redistribution
    "assets\models\units\challenger3",
    "assets\models\units\leclerc",
    "assets\models\units\raam_segol",
    "assets\models\units\rooikat",
    "assets\models\units\erc90_sagaie",
    "assets\models\units\vpm120",
    "assets\models\units\vuh90",
    "assets\models\units\xtp1_beta90",
    "assets\models\units\sky_sabre",
    # v0.1 prototype data the game no longer reads
    "data\maps\proto_valley.json",
    "data\units.json",
    # v0.3 screenshots (cartoon look), replaced by docs\media in v0.5
    "docs\about.png", "docs\base-under-attack.png", "docs\base.png", "docs\battle.png",
    "docs\end-screen.png", "docs\main-menu.png", "docs\naval-battle.png", "docs\pause.png",
    "docs\placement.png", "docs\settings.png", "docs\skirmish-setup.png", "docs\skirmish.png",
    "docs\victory.png",
    # old project-file backups
    "optiWaR.csproj.old", "optiWaR.csproj.old.1", "optiWaR.csproj.old.2",
    "optiWaR.csproj.old.3", "optiWaR.csproj.old.4", "optiWaR.csproj.old.5"
)
New-Item "_to_delete" -ItemType Directory -Force | Out-Null
New-Item "_to_delete\.gdignore" -ItemType File -Force | Out-Null
foreach ($p in $retired) {
    if (-not (Test-Path $p)) { continue }
    $dest = Join-Path "_to_delete" ($p -replace '[\\/]', '_')
    if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
    Move-Item $p $dest
    Write-Host "moved  $p"
}
Write-Host "Done. Open Godot once so it forgets the old files, then delete the _to_delete folder." -ForegroundColor Green
