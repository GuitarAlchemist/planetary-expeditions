# Captures the landing view with a low sun in the west, then in the east, with and without shadows, and compares the
# shadows the real ground casts on itself with the raw tile. Build the app and import the tile first. No window shows.
param(
    [string]$App = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.exe'),
    [string]$Tile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'data/cache/jezero-landing.json'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/terrain-shadow'),
    [double]$Elevation = 3
)
$ErrorActionPreference = 'Stop'
foreach ($needed in $App, $Tile) { if (-not (Test-Path -LiteralPath $needed)) { throw "$needed not found: build the app and import the tile first" } }
$checks = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/checks'
$runs = foreach ($sun in @('west', 270), @('east', 90)) {
    foreach ($shadows in 'on', 'off') {
        $directory = Join-Path $OutputDirectory "$($sun[0])-$shadows"
        New-Item -ItemType Directory -Force $directory | Out-Null
        Get-ChildItem -LiteralPath $directory -Filter '01-applied.png' | Remove-Item
        @{ Schema = 1; Sun = @{ Azimuth = $sun[1]; Elevation = $Elevation }; Marker = @{ East = 0; North = 0 } } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory 'scene.json')
        $off = if ($shadows -eq 'off') { '--no-shadows' }
        $process = Start-Process -FilePath $App -ArgumentList "`"$directory\scene.json`" --terrain `"$Tile`" $off --hidden --seconds 1 --capture-dir `"$directory`"" -PassThru -NoNewWindow -RedirectStandardOutput "$directory\app.log" -RedirectStandardError "$directory\app.err.log"
        [pscustomobject]@{ Sun = $sun[0]; Azimuth = $sun[1]; Directory = $directory; Process = $process }
    }
}
$views = foreach ($run in $runs) {
    if (-not $run.Process.WaitForExit(20000)) { $run.Process.Kill(); throw "$($run.Directory): the app did not stop" }
    if ((Get-Content -Raw "$($run.Directory)\app.log") -notmatch 'RELOAD Applied.*; looking (?<look><[^>]+>); camera (?<camera><[^>]+>); capture .+\.png') { throw "$($run.Directory): no capture" }
    "$($Matches.camera)|$($Matches.look)"
}
if (@($views | Select-Object -Unique).Count -ne 1) { throw 'The camera moved between captures' }
$camera, $look = $views[0] -split '\|'
Write-Output "Same camera $camera, looking $look. The app has no automatic exposure."
foreach ($sun in @('west', 270), @('east', 90)) {
    & go run (Join-Path $checks 'check_terrain_shadow.go') (Join-Path $checks 'terrain.go') "$OutputDirectory\$($sun[0])-on\01-applied.png" "$OutputDirectory\$($sun[0])-off\01-applied.png" $Tile $camera $look $sun[1] $Elevation
    if ($LASTEXITCODE -ne 0) { throw "Sun in the $($sun[0]): the shadows do not match the raw tile" }
}
Write-Output "PASS the shadows on the real ground match the raw tile. Captures: $OutputDirectory"
