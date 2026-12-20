# Walks, looks around and resets in the app's real window, with a sun reload and a resize on the way.
# The app must be built and the Jezero tile imported first. A window shows for a few seconds without taking the focus;
# keys and mouse moves are posted to that window only.
param(
    [string]$App = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.exe'),
    [string]$Tile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'data/cache/jezero-landing.json'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/walk')
)
$ErrorActionPreference = 'Stop'
foreach ($needed in $App, $Tile) { if (-not (Test-Path -LiteralPath $needed)) { throw "$needed not found: build the app and import the tile first" } }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
Get-ChildItem -LiteralPath $OutputDirectory -Filter '*-*.png' | Remove-Item

. (Join-Path $PSScriptRoot 'WalkWindow.ps1')

$scene = Join-Path $OutputDirectory 'scene.json'
$log = Join-Path $OutputDirectory 'app.log'
$errors = Join-Path $OutputDirectory 'app.err.log'
function Save-Sun([double]$Azimuth) {
    @{ Schema = 1; Sun = @{ Azimuth = $Azimuth; Elevation = 20 }; Marker = @{ East = 0; North = 0 } } | ConvertTo-Json | Set-Content -LiteralPath "$scene.tmp"
    Move-Item -LiteralPath "$scene.tmp" -Destination $scene -Force
}
$script:seen = 0
function Wait-Capture([string]$Pattern) {
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline -and -not $process.HasExited) {
        $lines = @(Get-Content -LiteralPath $log | Where-Object { $_ -match '^(RELOAD|WINDOW) ' })
        while ($script:seen -lt $lines.Count) {
            if ($lines[$script:seen++] -match "^$Pattern.*; looking (?<look><[^>]+>); camera (?<camera><[^>]+>); capture (?<path>.+\.png)$") {
                return [pscustomobject]@{ Look = $Matches.look; Camera = $Matches.camera; Path = $Matches.path }
            }
        }
        Start-Sleep -Milliseconds 50
    }
    throw "No '$Pattern'. App output: $(Get-Content -Raw $log) $(Get-Content -Raw $errors)"
}
function Get-Vector([string]$Text) { [System.Numerics.Vector3]::new([float[]]($Text.Trim('<', '>') -split ',\s*')) }
function Assert([bool]$Condition, [string]$Problem) { if (-not $Condition) { throw $Problem } }

Save-Sun 280
$process = Start-Process -FilePath $App -ArgumentList "`"$scene`" --terrain `"$Tile`" --seconds 40 --capture-dir `"$OutputDirectory`"" -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $errors
try {
    $start = Wait-Capture 'RELOAD Applied\(1\)'
    $process.Refresh(); $window = $process.MainWindowHandle
    Assert ($window -ne [IntPtr]::Zero) 'The app has no visible window'

    [WalkWindow]::Key($window, 0x57, 0x11, $true); Start-Sleep -Milliseconds 1000; [WalkWindow]::Key($window, 0x57, 0x11, $false)   # W
    Save-Sun 100; $forward = Wait-Capture 'RELOAD Applied\(2\)'
    [WalkWindow]::Key($window, 0x44, 0x20, $true); Start-Sleep -Milliseconds 700; [WalkWindow]::Key($window, 0x44, 0x20, $false)    # D
    [WalkWindow]::SetClientSize($window, 900, 700); $right = Wait-Capture 'WINDOW 900x700'
    [WalkWindow]::RightDrag($window, 400, 300, 500, 280, 700, 500)
    Save-Sun 280; $looked = Wait-Capture 'RELOAD Applied\(3\)'
    [WalkWindow]::Key($window, 0x52, 0x13, $true); [WalkWindow]::Key($window, 0x52, 0x13, $false)                                   # R
    [WalkWindow]::SetClientSize($window, 1280, 720); $reset = Wait-Capture 'WINDOW 1280x720'
    Assert (-not $process.HasExited) 'The app stopped during the test'
}
finally {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
}

$look = Get-Vector $start.Look
$ahead = [System.Numerics.Vector3]::Normalize([System.Numerics.Vector3]::new($look.X, 0, $look.Z))
$sideways = [System.Numerics.Vector3]::new(-$ahead.Z, 0, $ahead.X)
$walked = (Get-Vector $forward.Camera) - (Get-Vector $start.Camera)
$strafed = (Get-Vector $right.Camera) - (Get-Vector $forward.Camera)
function Get-Part($Move, $Axis) { [System.Numerics.Vector3]::Dot($Move, $Axis) }
Write-Output ('W for about 1 s: {0:F2} m ahead, {1:F2} m sideways' -f (Get-Part $walked $ahead), (Get-Part $walked $sideways))
Write-Output ('D for about 0.7 s: {0:F2} m ahead, {1:F2} m right' -f (Get-Part $strafed $ahead), (Get-Part $strafed $sideways))
Assert ((Get-Part $walked $ahead) -gt 2 -and [math]::Abs((Get-Part $walked $sideways)) -lt 0.01) 'W did not walk straight ahead'
Assert ((Get-Part $strafed $sideways) -gt 1.2 -and [math]::Abs((Get-Part $strafed $ahead)) -lt 0.01) 'D did not strafe right'
Assert ($looked.Camera -eq $right.Camera) 'Looking, a sun reload or a resize moved the camera'
$turn = Get-Vector $looked.Look
$degrees = ([math]::Atan2($turn.X, -$turn.Z) - [math]::Atan2($look.X, -$look.Z)) * 180 / [math]::PI
Write-Output ('Right-drag by 100 px right and 20 px up: turned {0:F2} degrees' -f $degrees)
Assert ([math]::Abs($degrees - 17.19) -lt 0.1) 'The drag did not turn right by 0.3 radians, or moving without the button turned the view'
Assert ($reset.Camera -eq $start.Camera -and $reset.Look -eq $start.Look) 'R did not restore the view'
Assert ((Get-FileHash -LiteralPath $reset.Path).Hash -eq (Get-FileHash -LiteralPath $start.Path).Hash) 'The image after the reset differs from the first one'
Write-Output "PASS walk, strafe, look, reset, and the camera kept through a sun reload and a resize. Captures: $OutputDirectory"
Write-Output "To check a walked frame against the raw tile: go run tools/checks/check_ground_view.go tools/checks/terrain.go `"$($right.Path)`" `"$Tile`" `"$($right.Camera)`" `"$($right.Look)`""
