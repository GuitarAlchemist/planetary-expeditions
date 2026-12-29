# The ordinary Jezero scene with the list of places on F5. Nothing is installed or changed; the settings last as long as the app.
# What this script can set it also clears: nothing left over from an earlier run decides for it, and all of it is put back at the end.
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

# Every setting named here is decided here. One that is not wanted is cleared, so that the app does not inherit it.
$known = @(
    'PLANETARY_SITES', 'PLANETARY_REAL_TEXT', 'PLANETARY_TEXT_LANG', 'PLANETARY_ATMOSPHERE', 'PLANETARY_SITE_BRICKS', 'PLANETARY_SITE_BRICKS_LIVE', 'PLANETARY_SITE_BRICKS_STEP'
    'PLANETARY_MARS_GLOBE_HUD', 'PLANETARY_LOCATION_DETAILS', 'PLANETARY_JEZERO_PLACES', 'PLANETARY_SITES_TOUR'
    'PLANETARY_SOLID_ROCKS', 'PLANETARY_ROCK_CONTACT', 'PLANETARY_DRONE_ROCKS', 'PLANETARY_WALK_ROCKS', 'PLANETARY_ROVER_CLIMB', 'PLANETARY_ROVER_ROLL', 'PLANETARY_ROVER_STEER'
)
$forgotten = @($settings.Keys | Where-Object { $_ -notin $known })
if ($forgotten) { throw "Not in the list of known settings: $forgotten" }

# PowerShell hands an empty text to .NET where it is told nothing, and an empty setting is still a setting: so take it away instead.
function Set-Setting([string]$Name, $Value) {
    if ($null -eq $Value) { Remove-Item "env:$Name" -ErrorAction Ignore } else { [Environment]::SetEnvironmentVariable($Name, $Value) }
}

$before = @{}
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($name in $known) { $before[$name] = [Environment]::GetEnvironmentVariable($name); Set-Setting $name $settings[$name] }
    dotnet run --project src/PlanetaryExpeditions -c Release -- @arguments
    exit $LASTEXITCODE
}
finally {
    foreach ($name in $before.Keys) { Set-Setting $name $before[$name] }
    Pop-Location
}
