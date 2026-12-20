# Walks from the landing site across the join with the southern tile and back, in the app's real window. Three more
# windows do the same walk with a southern tile that is missing, altered, or has a strip without data.
# Build the app and import both tiles first; Go checks the result. Four windows show for about a minute, or two if one
# of them has the focus. Keys are posted to those windows only.
param(
    [string]$App = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.exe'),
    [string]$Tile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'data/cache/jezero-landing.json'),
    [string]$Neighbor = (Join-Path (Split-Path -Parent $PSScriptRoot) 'data/cache/jezero-landing-south.json'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/join')
)
$ErrorActionPreference = 'Stop'
foreach ($needed in $App, $Tile, $Neighbor) { if (-not (Test-Path -LiteralPath $needed)) { throw "$needed not found: build the app and import both tiles first" } }
. (Join-Path $PSScriptRoot 'WalkWindow.ps1')
$checks = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/checks'
$names = 'joined', 'missing', 'altered', 'hole'
foreach ($name in $names) {
    New-Item -ItemType Directory -Force (Join-Path $OutputDirectory $name) | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $OutputDirectory $name) -File | Where-Object Name -Match '^(\d\d-.*\.png|trace\.csv)$' | Remove-Item
}
function Assert([bool]$Condition, [string]$Problem) { if (-not $Condition) { throw $Problem } }

# Broken copies of the real neighbor. The altered one has one byte changed. The hole is three rows without data that
# start 2 m beyond the join; its description is valid.
$description = Get-Content -Raw -LiteralPath $Neighbor | ConvertFrom-Json
$samples = [IO.File]::ReadAllBytes([IO.Path]::ChangeExtension($Neighbor, '.f32'))
$altered = [byte[]]$samples.Clone(); $altered[1000000] = $altered[1000000] -bxor 1
[IO.File]::WriteAllBytes((Join-Path $OutputDirectory 'altered/tile.f32'), $altered)
Copy-Item -LiteralPath $Neighbor -Destination (Join-Path $OutputDirectory 'altered/tile.json') -Force
$hole = [byte[]]$samples.Clone(); $none = [BitConverter]::GetBytes([float]$description.noData)
for ($i = 2 * $description.columns; $i -lt 5 * $description.columns; $i++) { [Array]::Copy($none, 0, $hole, 4 * $i, 4) }
[IO.File]::WriteAllBytes((Join-Path $OutputDirectory 'hole/tile.f32'), $hole)
$description.sha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($hole)).ToLowerInvariant()
$description.noDataPixels = 3 * $description.columns
$description | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'hole/tile.json')
$neighbors = @{ joined = $Neighbor; missing = (Join-Path $OutputDirectory 'missing/tile.json'); altered = (Join-Path $OutputDirectory 'altered/tile.json'); hole = (Join-Path $OutputDirectory 'hole/tile.json') }
Assert (-not (Test-Path -LiteralPath $neighbors.missing)) "$($neighbors.missing) should not exist"

function Save-Sun($Run, [double]$Azimuth) {
    $scene = Join-Path $Run.Directory 'scene.json'
    @{ Schema = 1; Sun = @{ Azimuth = $Azimuth; Elevation = 20 }; Marker = @{ East = 0; North = 0 } } | ConvertTo-Json | Set-Content -LiteralPath "$scene.tmp"
    Move-Item -LiteralPath "$scene.tmp" -Destination $scene -Force
}
function Read-Shared([string]$Path) {
    $stream = [IO.FileStream]::new($Path, 'Open', 'Read', 'ReadWrite')
    try { [IO.StreamReader]::new($stream).ReadToEnd() } finally { $stream.Dispose() }
}
function Get-Lines($Run, [string]$Pattern) { @((Read-Shared $Run.Log) -split '\r?\n' | Where-Object { $_ -match "^$Pattern" }) }
# The last line that starts with the pattern, once there are more than $Seen of them: lines from before do not count.
function Wait-Line($Run, [string]$Pattern, [int]$Seen = 0) {
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and -not $Run.Process.HasExited) {
        $lines = @(Get-Lines $Run $Pattern)
        if ($lines.Count -gt $Seen) { return $lines[-1] }
        Start-Sleep -Milliseconds 50
    }
    throw "$($Run.Name): no '$Pattern'. App output: $(Read-Shared $Run.Log) $(Read-Shared $Run.Errors)"
}
# A capture where the camera now stands: a sun reload takes one, and 0.001 degrees do not show.
function Save-View($Run) {
    $Run.Reloads++
    Save-Sun $Run (280 + 0.001 * $Run.Reloads)
    $line = Wait-Line $Run "RELOAD Applied\($($Run.Reloads + 1)\)"
    Assert ($line -match '; looking (?<look><[^>]+>); camera (?<camera><[^>]+>); capture (?<path>.+\.png)$') "$($Run.Name): $line"
    [pscustomobject]@{ Look = $Matches.look; Camera = $Matches.camera; Path = $Matches.path }
}
function Get-North($Run) {
    $stream = [IO.FileStream]::new($Run.Trace, 'Open', 'Read', 'ReadWrite')
    try {
        [void]$stream.Seek([math]::Max(0, $stream.Length - 400), 'Begin')
        $lines = [IO.StreamReader]::new($stream).ReadToEnd() -split '\r?\n'
        -[double]::Parse(($lines[-2] -split ',')[3], [cultureinfo]::InvariantCulture) # the last whole line
    }
    finally { $stream.Dispose() }
}
$keys = @{ W = 0x57, 0x11; Shift = 0x10, 0x2A; R = 0x52, 0x13; F3 = 0x72, 0x3D; F4 = 0x73, 0x3E }
function Set-Key($Run, [string]$Key, [bool]$Down) { [WalkWindow]::Key($Run.Window, $keys[$Key][0], $keys[$Key][1], $Down) }
# Presses a debug key and returns the capture it takes, from where the camera stands.
# It waits for a new VIEW line: the same view may have been shown before, as F3 twice brings it back.
function Switch-View($Run, [string]$Key, [string]$Expected) {
    $seen = @(Get-Lines $Run 'VIEW ').Count
    Set-Key $Run $Key $true; Set-Key $Run $Key $false
    $line = Wait-Line $Run 'VIEW ' $seen
    Assert ($line -match "^VIEW $Expected;") "$($Run.Name): after $Key, $($line -replace ';.*') instead of VIEW $Expected"
    Assert ($line -match '; camera (?<camera><[^>]+>); capture (?<path>.+\.png)$') "$($Run.Name): $line"
    [pscustomobject]@{ Camera = $Matches.camera; Path = $Matches.path }
}
# GLFW drops a posted Shift in the window that has the focus, so if a test window takes it, that one walks at walking
# pace. The log says which; the walk gives it more time rather than taking the focus back.
$focusNoted = @{}
function Note-Focus {
    $front = [WalkWindow]::Focused()
    foreach ($run in $runs.Values) {
        if ($run.Window -eq $front -and -not $focusNoted[$run.Name]) { $focusNoted[$run.Name] = $true; Write-Host "$($run.Name) has the focus: it walks without Shift" }
    }
}
# Holds W in each window until its own condition on the camera's place north holds. Past $Seconds, the walk goes on
# for up to $Slack more seconds while some window still moves at least a metre every two seconds.
function Walk-Until([hashtable]$Until, [bool]$Fast, [double]$Seconds, [double]$Slack = 0) {
    $walking = [Collections.ArrayList]@($Until.Keys)
    $deadline = (Get-Date).AddSeconds($Seconds); $end = $deadline.AddSeconds($Slack)
    $marks = @{}; $nextMark = Get-Date
    while ($walking.Count -gt 0 -and (Get-Date) -lt $end) {
        Note-Focus
        if ((Get-Date) -ge $nextMark) {
            $norths = @{}; foreach ($name in $walking) { $norths[$name] = Get-North $runs[$name] }
            $moving = @($walking | Where-Object { $marks.ContainsKey($_) -and [math]::Abs($norths[$_] - $marks[$_]) -gt 1 })
            if ((Get-Date) -ge $deadline -and $moving.Count -eq 0) { break }
            $marks = $norths; $nextMark = (Get-Date).AddSeconds(2)
        }
        foreach ($name in @($walking)) {
            $run = $runs[$name]
            Assert (-not $run.Process.HasExited) "$name stopped: $(Read-Shared $run.Errors)"
            if (& $Until[$name] (Get-North $run)) { Set-Key $run W $false; Set-Key $run Shift $false; $walking.Remove($name) }
            else { if ($Fast) { Set-Key $run Shift $true }; Set-Key $run W $true } # again, in case the window lost the focus
        }
        Start-Sleep -Milliseconds 30
    }
    foreach ($name in $walking) { Set-Key $runs[$name] W $false; Set-Key $runs[$name] Shift $false }
    Start-Sleep -Milliseconds 100
    $walking
}

$runs = @{}
$focused = [WalkWindow]::Focused()
try {
    foreach ($name in $names) {
        $directory = Join-Path $OutputDirectory $name
        $run = [pscustomobject]@{ Name = $name; Directory = $directory; Log = (Join-Path $directory 'app.log'); Errors = (Join-Path $directory 'app.err.log'); Trace = (Join-Path $directory 'trace.csv'); Reloads = 0; Process = $null; Window = [IntPtr]::Zero }
        Save-Sun $run 280
        $run.Process = Start-Process -FilePath $App -ArgumentList "`"$directory\scene.json`" --terrain `"$Tile`" --neighbor `"$($neighbors[$name])`" --trace `"$($run.Trace)`" --seconds 100 --capture-dir `"$directory`"" -PassThru -NoNewWindow -RedirectStandardOutput $run.Log -RedirectStandardError $run.Errors
        $runs[$name] = $run
    }
    foreach ($name in $names) {
        $line = Wait-Line $runs[$name] 'NEIGHBOR (Applied|Rejected)'
        if ($name -eq 'joined') { $first = $line }
        Write-Output "${name}: $($line -replace '; looking.*')"
        Assert (($line -match 'Applied') -eq ($name -in 'joined', 'hole')) "${name}: unexpected outcome"
        $runs[$name].Process.Refresh(); $runs[$name].Window = $runs[$name].Process.MainWindowHandle
        Assert ($runs[$name].Window -ne [IntPtr]::Zero) "$name has no visible window"
        $titles = @{ joined = 'the real pair'; missing = 'no neighbor, ends at the edge on purpose'; altered = 'altered neighbor, ends at the edge on purpose'; hole = 'a gap in the ground on purpose' }
        [WalkWindow]::SetTitle($runs[$name].Window, "Planetary Expeditions - TEST: $($titles[$name])")
    }
    Start-Sleep -Milliseconds 500
    if ($focused -ne [IntPtr]::Zero -and -not [WalkWindow]::GiveFocusBack($focused)) { Write-Output 'The focus could not be given back: one window may walk slowly' }

    # Out: fast to 18 m before the join, then at walking pace to 8 m before it.
    $frame = (Get-Content -Raw -LiteralPath $Tile | ConvertFrom-Json)
    $edge = $frame.localFrame.firstPixelNorth + ($frame.rows - 1) * $frame.localFrame.northPerRow # the shared row
    $near = @{}; $names | ForEach-Object { $near[$_] = { param($north) $north -lt $edge + 18 } }
    Assert (-not (Walk-Until $near $true 45 60)) 'Some window did not get near the join'
    $names | ForEach-Object { $near[$_] = { param($north) $north -lt $edge + 8 } }
    Assert (-not (Walk-Until $near $false 10)) 'Some window did not get to the join'
    $before = Save-View $runs.joined
    $holeView = Save-View $runs.hole
    $edgeView = Save-View $runs.missing

    # The same view without shadows, then as triangle edges. Anything dark that shadows do not explain would stay.
    foreach ($item in @('joined', $before), @('hole', $holeView)) {
        $run = $runs[$item[0]]
        $unshadowed = Switch-View $run F4 'wireframe off, shadows off'
        $wires = Switch-View $run F3 'wireframe on, shadows off'
        [void](Switch-View $run F3 'wireframe off, shadows off')
        $restored = Switch-View $run F4 'wireframe off, shadows on'
        Assert ($item[1].Camera -eq $unshadowed.Camera -and $wires.Camera -eq $restored.Camera -and $wires.Camera -eq $unshadowed.Camera) "$($item[0]): a debug key moved the camera"
        Assert ((Get-FileHash -LiteralPath $restored.Path).Hash -eq (Get-FileHash -LiteralPath $item[1].Path).Hash) "$($item[0]): the debug keys left a trace in the normal view"
        $same = (Get-FileHash -LiteralPath $unshadowed.Path).Hash -eq (Get-FileHash -LiteralPath $item[1].Path).Hash
        Write-Output "$($item[0]), at the join: the image without shadows is $(if ($same) { 'identical' } else { 'different' }): $($unshadowed.Path); wireframe: $($wires.Path)"
    }

    # Across: 8 m beyond it. The others push against the end of their ground for as long.
    $across = @{ joined = { param($north) $north -lt $edge - 8 } }
    foreach ($name in 'missing', 'altered', 'hole') { $across[$name] = { $false } }
    $stuck = Walk-Until $across $false 7
    Assert ('joined' -notin $stuck) 'The walk did not cross the join'
    $after = Save-View $runs.joined
    $north = @{}; foreach ($name in $names) { $north[$name] = Get-North $runs[$name]; Write-Output ('{0}: stands at {1:F3} m north, the join is at {2:F3}' -f $name, $north[$name], $edge) }
    foreach ($name in 'missing', 'altered') { Assert ($north[$name] -gt $edge - 0.001 -and $north[$name] -lt $edge + 0.2) "$name did not stop at the loaded tile's edge" }
    Assert ($north.hole -gt $edge - 1.001 -and $north.hole -lt $edge - 0.8) 'hole did not stop at the last ground before the missing data'

    # Back: half a turn with the mouse, a look at the join from the south, and 8 m beyond it again.
    [WalkWindow]::RightDrag($runs.joined.Window, 100, 300, 1147, 300, 1147, 300); Start-Sleep -Milliseconds 100
    $south = Save-View $runs.joined
    Assert (-not (Walk-Until @{ joined = { param($north) $north -gt $edge + 8 } } $false 10)) 'The walk did not come back'
    $back = Save-View $runs.joined
    Set-Key $runs.joined R $true; Set-Key $runs.joined R $false; Start-Sleep -Milliseconds 200
    $reset = Save-View $runs.joined
}
finally {
    foreach ($run in $runs.Values) { if ($run.Process -and -not $run.Process.HasExited) { $run.Process.Kill(); $run.Process.WaitForExit() } }
}

# The frame on which the neighbor appeared and the frame after the reset show the same view and, but for an invisible
# change of the sun, the same light.
Assert ($first -match '; looking (?<look><[^>]+>); camera (?<camera><[^>]+>); capture (?<path>.+\.png)$' -and $Matches.camera -eq $reset.Camera -and $Matches.look -eq $reset.Look) 'R did not restore the first view'

# Go compares every capture with the raw tiles, and every frame's camera with the raw ground.
$both = "$Tile+$Neighbor"
$build = Join-Path ([IO.Path]::GetTempPath()) "planetary-checks-$PID"
New-Item -ItemType Directory $build | Out-Null
try {
    foreach ($check in 'check_ground_view', 'check_tile_join') {
        & go build -o (Join-Path $build "$check.exe") (Join-Path $checks "$check.go") (Join-Path $checks 'terrain.go')
        Assert ($LASTEXITCODE -eq 0) "go build $check failed"
    }
    $view = Join-Path $build 'check_ground_view.exe'
    foreach ($item in @('before the join', $before), @('after the join', $after), @('looking back over the join', $south), @('back on the first tile', $back), @('after the reset', $reset)) {
        Write-Output "--- $($item[0]): $($item[1].Path), camera $($item[1].Camera), looking $($item[1].Look)"
        & $view $item[1].Path $both $item[1].Camera $item[1].Look
        Assert ($LASTEXITCODE -eq 0) "$($item[0]): the capture does not match the raw tiles"
    }
    # Both checks must be able to fail: the missing tile moves the horizon, and the hole lets the sky through.
    foreach ($item in @('missing neighbor', $edgeView), @('neighbor with a hole', $holeView)) {
        Write-Output "--- control, $($item[0]), must fail: $($item[1].Path)"
        & $view $item[1].Path $both $item[1].Camera $item[1].Look
        Assert ($LASTEXITCODE -eq 1) "$($item[0]): the check cannot tell it from the real pair"
    }
    Write-Output "--- every frame of the walk: $($runs.joined.Trace)"
    & (Join-Path $build 'check_tile_join.exe') $both $runs.joined.Trace
    Assert ($LASTEXITCODE -eq 0) 'The walk does not match the raw tiles'
}
finally { Remove-Item -Recurse -LiteralPath $build }
Write-Output "PASS crossed the join and came back; stopped at the edge without a usable neighbor. Evidence: $OutputDirectory"
