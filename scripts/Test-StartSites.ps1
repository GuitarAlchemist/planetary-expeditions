# What Start-Sites.ps1 hands to the app, without the app: a dotnet of our own only notes the settings it was given.
$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'Start-Sites.ps1'
$places = Join-Path ([IO.Path]::GetTempPath()) ('planetary-start-sites-' + [guid]::NewGuid().ToString('N'))
$rocks = 'PLANETARY_SOLID_ROCKS', 'PLANETARY_ROCK_CONTACT', 'PLANETARY_DRONE_ROCKS', 'PLANETARY_WALK_ROCKS', 'PLANETARY_ROVER_CLIMB', 'PLANETARY_ROVER_ROLL', 'PLANETARY_ROVER_STEER'
$others = 'PLANETARY_SITES_TOUR', 'PLANETARY_SITE_BRICKS_STEP', 'PLANETARY_SITE_BRICKS_LIVE', 'PLANETARY_MARS_GLOBE_HUD', 'PLANETARY_LOCATION_DETAILS', 'PLANETARY_JEZERO_PLACES'
function global:dotnet { Get-ChildItem env:PLANETARY_* | ForEach-Object { $global:PlanetaryGiven[$_.Name] = $_.Value }; $global:LASTEXITCODE = 0 }

function Start-WithLeftovers([hashtable]$Arguments) {
    $global:PlanetaryGiven = @{}
    $kept = @{ PLANETARY_TEXT_LANG = $env:PLANETARY_TEXT_LANG }
    foreach ($name in $rocks + $others) { $kept[$name] = [Environment]::GetEnvironmentVariable($name); [Environment]::SetEnvironmentVariable($name, 'left over') }
    Remove-Item env:PLANETARY_TEXT_LANG -ErrorAction Ignore
    try {
        & $script -Places $places @Arguments
        if (Test-Path env:PLANETARY_TEXT_LANG) { throw 'A setting that was not there before was left behind.' }
        foreach ($name in $rocks + $others) { if ([Environment]::GetEnvironmentVariable($name) -ne 'left over') { throw "$name was not put back." } }
    }
    finally { foreach ($name in $kept.Keys) { if ($null -eq $kept[$name]) { Remove-Item "env:$name" -ErrorAction Ignore } else { [Environment]::SetEnvironmentVariable($name, $kept[$name]) } } }
    $global:PlanetaryGiven
}

function Assert-Given([string]$What, [hashtable]$Given, [string[]]$Set, [string[]]$Clear) {
    $wrong = @($Set | Where-Object { $Given[$_] -ne '1' }) + @($Clear | Where-Object { $Given.ContainsKey($_) })
    if ($wrong) { throw "${What}: wrong for $($wrong -join ', ')." }
    Write-Host "PASS $What"
}

New-Item -ItemType Directory $places | Out-Null
try {
    $list = 'PLANETARY_SITE_BRICKS_LIVE', 'PLANETARY_MARS_GLOBE_HUD', 'PLANETARY_LOCATION_DETAILS', 'PLANETARY_JEZERO_PLACES'
    Assert-Given 'the list alone: no rock setting is inherited' (Start-WithLeftovers @{}) $list ($rocks + 'PLANETARY_SITES_TOUR', 'PLANETARY_SITE_BRICKS_STEP')
    Assert-Given 'solid rocks: the one switch, and nothing older beside it' (Start-WithLeftovers @{ SolidRocks = $true }) ($list + 'PLANETARY_SOLID_ROCKS') ($rocks[1..6] + 'PLANETARY_SITES_TOUR')
    Assert-Given 'the tour: neither rocks nor what the list adds' (Start-WithLeftovers @{ Tour = $true }) @('PLANETARY_SITES_TOUR') ($rocks + $list)
}
finally {
    Remove-Item function:global:dotnet
    Remove-Item $places # the empty folder made above
}
