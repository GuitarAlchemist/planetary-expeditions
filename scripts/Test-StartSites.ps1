# What Start-Sites.ps1 hands to the app, without the app: a dotnet of our own only notes the settings it was given.
$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'Start-Sites.ps1'
$places = Join-Path ([IO.Path]::GetTempPath()) ('planetary-start-sites-' + [guid]::NewGuid().ToString('N'))
$rocks = 'PLANETARY_SOLID_ROCKS', 'PLANETARY_ROCK_CONTACT', 'PLANETARY_DRONE_ROCKS', 'PLANETARY_WALK_ROCKS', 'PLANETARY_ROVER_CLIMB', 'PLANETARY_ROVER_ROLL', 'PLANETARY_ROVER_STEER', 'PLANETARY_DUNE_CONTACT'
$others = 'PLANETARY_SITES_TOUR', 'PLANETARY_SITE_BRICKS_STEP', 'PLANETARY_SITE_BRICKS_LIVE', 'PLANETARY_MARS_GLOBE_HUD', 'PLANETARY_LOCATION_DETAILS', 'PLANETARY_JEZERO_PLACES', 'PLANETARY_MEASURED_GROUND_DETAIL'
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

function Assert-Verified([string]$What, [int]$Code, [string]$Says) {
    $global:PlanetaryGiven = @{}
    $said = & $script -Places $places -Verifier -List $sums 6>&1 | Out-String
    if ($LASTEXITCODE -ne $Code -or -not $said.Contains($Says) -or $global:PlanetaryGiven.Count) { throw "-Verifier, ${What}: ended with $LASTEXITCODE and said: $said" }
    Write-Host "PASS -Verifier, $What"
}

New-Item -ItemType Directory $places | Out-Null
try {
    $list = 'PLANETARY_SITE_BRICKS_LIVE', 'PLANETARY_MARS_GLOBE_HUD', 'PLANETARY_LOCATION_DETAILS', 'PLANETARY_JEZERO_PLACES'
    Assert-Given 'the list alone: no rock setting is inherited' (Start-WithLeftovers @{}) $list ($rocks + 'PLANETARY_SITES_TOUR', 'PLANETARY_SITE_BRICKS_STEP', 'PLANETARY_MEASURED_GROUND_DETAIL')
    Assert-Given 'solid rocks: the one switch, and nothing older beside it' (Start-WithLeftovers @{ SolidRocks = $true }) ($list + 'PLANETARY_SOLID_ROCKS') ($rocks[1..7] + 'PLANETARY_SITES_TOUR')
    Assert-Given 'the detail of sol 709: only when asked, and no rock with it' (Start-WithLeftovers @{ MeasuredDetail = $true }) ($list + 'PLANETARY_MEASURED_GROUND_DETAIL') ($rocks + 'PLANETARY_SITES_TOUR')
    Assert-Given 'the tour: neither rocks nor what the list adds' (Start-WithLeftovers @{ Tour = $true }) @('PLANETARY_SITES_TOUR') ($rocks + $list + 'PLANETARY_MEASURED_GROUND_DETAIL')
    Assert-Given 'a demonstration: only whole places' (Start-WithLeftovers @{ Whole = $true }) ($list + 'PLANETARY_SITES_WHOLE') ($rocks + 'PLANETARY_SITES_TOUR')

    # -Verifier: a made-up place of two folders and three files. It never starts the app.
    New-Item -ItemType Directory (Join-Path $places 'here/look') | Out-Null
    $files = 'here/relief.f32', 'here/look/a.txt', 'here/look/b.txt'
    foreach ($file in $files) { Set-Content -LiteralPath (Join-Path $places $file) "made up $file" }
    $sums = Join-Path $places 'made-up.sha256'
    $files | ForEach-Object { "$((Get-FileHash -LiteralPath (Join-Path $places $_) -Algorithm SHA256).Hash.ToLowerInvariant())  $_" } | Set-Content -LiteralPath $sums
    $look, $aside = (Join-Path $places 'here/look'), (Join-Path $places 'aside')
    Assert-Verified 'all there' 0 'OK    here, 3 files'
    Move-Item $look $aside
    Assert-Verified 'a folder taken away' 1 'no folder here/look (2 files)'
    Move-Item $aside $look
    Assert-Verified 'the folder put back' 0 '3 of 3 files'
    Set-Content -LiteralPath (Join-Path $look 'a.txt') 'changed'
    Assert-Verified 'a changed file' 1 'another file than listed: here/look/a.txt'
    Remove-Item (Join-Path $look 'a.txt')
    Assert-Verified 'a file taken away' 1 'no file here/look/a.txt'
}
finally {
    Remove-Item function:global:dotnet
    Remove-Item $places -Recurse # the folder made above, with its made-up place
}
