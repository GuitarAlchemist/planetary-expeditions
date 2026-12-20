# Turns the sun from east to west and checks that the rock's shadow changes sides on the ground.
# The app must be built first. The window stays hidden; captures are the frames it presents.
param(
    [string]$App = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.exe'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/shadow')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $App)) { throw "Build the app first: $App not found" }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
Get-ChildItem -LiteralPath $OutputDirectory -Filter '0?-*.png' | Remove-Item
Add-Type -AssemblyName System.Drawing

$scene = Join-Path $OutputDirectory 'scene.json'
$log = Join-Path $OutputDirectory 'app.log'
$errors = Join-Path $OutputDirectory 'app.err.log'
function Save-Sun([double]$Azimuth) {
    @{ Schema = 1; Sun = @{ Azimuth = $Azimuth; Elevation = 25 }; Marker = @{ East = 0; North = 0 } } | ConvertTo-Json | Set-Content -LiteralPath "$scene.tmp"
    Move-Item -LiteralPath "$scene.tmp" -Destination $scene -Force
}
function Wait-Capture([int]$Count) {
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline -and -not $process.HasExited) {
        $lines = @(Get-Content -LiteralPath $log | Where-Object { $_ -match '^RELOAD Applied' })
        if ($lines.Count -ge $Count -and $lines[$Count - 1] -match '; camera <(?<camera>[^>]+)>; capture (?<path>.+\.png)$') {
            return [pscustomobject]@{ Camera = $Matches.camera; Path = $Matches.path }
        }
        Start-Sleep -Milliseconds 50
    }
    throw "No capture $Count. App output: $(Get-Content -Raw $log) $(Get-Content -Raw $errors)"
}

Save-Sun 90
$process = Start-Process -FilePath $App -ArgumentList "`"$scene`" --seconds 30 --hidden --capture-dir `"$OutputDirectory`"" -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $errors
try {
    $east = Wait-Capture 1
    Save-Sun 270
    $west = Wait-Capture 2
}
finally {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
}
if ($east.Camera -ne $west.Camera) { throw 'The camera moved' }

# Ground points beside the rock, which stands 3 m east and 5 m north: 2.4 to 3.4 m from its centre, beyond its faces
# and within the shadow a 25 degree sun gives it. Found in the image with the app's camera.
$eye = [System.Numerics.Vector3]::new([float[]]($east.Camera -split ',\s*'))
$view = [System.Numerics.Matrix4x4]::CreateLookAt($eye, [System.Numerics.Vector3]::new(0, 0.5, 0), [System.Numerics.Vector3]::UnitY)
function Get-GroundBrightness($Image, [int]$Side) {
    $scale = $Image.Height / 2 / [math]::Tan([math]::PI / 8)
    $sum = 0.0; $count = 0
    foreach ($distance in 2.4, 2.9, 3.4) {
        foreach ($north in 4.7, 5.0, 5.3) {
            $p = [System.Numerics.Vector3]::Transform([System.Numerics.Vector3]::new(3 + $Side * $distance, 0, -$north), $view)
            $pixel = $Image.GetPixel([int]($Image.Width / 2 + $scale * $p.X / -$p.Z), [int]($Image.Height / 2 - $scale * $p.Y / -$p.Z))
            $sum += [math]::Pow($pixel.G / 255, 2.2); $count++
        }
    }
    $sum / $count
}
$ground = @{}
foreach ($sun in 'east', 'west') {
    $image = [System.Drawing.Bitmap]::new((Get-Variable $sun -ValueOnly).Path)
    try { $ground[$sun] = @{ West = Get-GroundBrightness $image -1; East = Get-GroundBrightness $image 1 } } finally { $image.Dispose() }
    Write-Output ('Sun in the {0}: ground brightness {1:F3} west of the rock, {2:F3} east of it' -f $sun, $ground[$sun].West, $ground[$sun].East)
}
# Slopes and the checker change the brightness by less than half. Only a shadow takes the sun away.
if ($ground.east.East -lt 2.5 * $ground.east.West) { throw 'No shadow west of the rock with the sun in the east' }
if ($ground.west.West -lt 2.5 * $ground.west.East) { throw 'No shadow east of the rock with the sun in the west' }
Write-Output "PASS the cast shadow changes sides with the sun. Captures: $OutputDirectory"
