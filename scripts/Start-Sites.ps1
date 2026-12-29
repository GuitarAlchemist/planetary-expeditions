# The ordinary Jezero scene with the list of places on F5. Nothing is installed or changed; the settings last as long as the app.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Places,
    [string]$Terrain = 'data/cache/jezero-landing.json',
    [string]$Neighbor,
    [switch]$Tour,
    [switch]$SolidRocks,
    [string]$Out = 'artifacts/sites-tour'
)

$ErrorActionPreference = 'Stop'
$Places = (Resolve-Path $Places).Path
$settings = @{
    PLANETARY_SITES = $Places
    PLANETARY_REAL_TEXT = '1'
    PLANETARY_TEXT_LANG = 'fr'
    PLANETARY_ATMOSPHERE = '1'
    PLANETARY_SITE_BRICKS = (Join-Path $Places 'jezero-arrivee-roches')
    PLANETARY_SITE_BRICKS_LIVE = '1'
    PLANETARY_MARS_GLOBE_HUD = '1'
    PLANETARY_LOCATION_DETAILS = '1'
    PLANETARY_JEZERO_PLACES = '1'
}
# Rover, drone and walker stop at rocks, the rover climbs and its wheels turn. Off otherwise: not qualified on a real card yet.
if ($SolidRocks) { $settings.PLANETARY_SOLID_ROCKS = '1' }
$arguments = @('scenes/mars/jezero/view.json', '--terrain', $Terrain)
if ($Neighbor) { $arguments += @('--neighbor', $Neighbor) }
if ($Tour) {
    'PLANETARY_SITE_BRICKS_LIVE', 'PLANETARY_MARS_GLOBE_HUD', 'PLANETARY_LOCATION_DETAILS', 'PLANETARY_JEZERO_PLACES' | ForEach-Object { $settings.Remove($_) }
    $settings.PLANETARY_SITES_TOUR = '1'
    $arguments += @('--hidden', '--seconds', '5400', '--capture-dir', $Out)
}

$before = @{}
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($name in $settings.Keys) { $before[$name] = [Environment]::GetEnvironmentVariable($name); [Environment]::SetEnvironmentVariable($name, $settings[$name]) }
    dotnet run --project src/PlanetaryExpeditions -c Release -- @arguments
    exit $LASTEXITCODE
}
finally {
    foreach ($name in $before.Keys) { [Environment]::SetEnvironmentVariable($name, $before[$name]) }
    Pop-Location
}
