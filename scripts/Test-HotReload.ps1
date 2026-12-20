# Runs the app once, edits its scene file while it renders, and compares the frames it captured.
# The app must be built first. The window stays hidden; captures are the frames it presents.
param(
    [string]$App = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.exe'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/hot-reload')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $App)) { throw "Build the app first: $App not found" }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
Get-ChildItem -LiteralPath $OutputDirectory -Filter '0?-*.png' | Remove-Item

$scene = Join-Path $OutputDirectory 'scene.json'
$log = Join-Path $OutputDirectory 'app.log'
$errors = Join-Path $OutputDirectory 'app.err.log'
# Replaces the file in one step, so the app can't read a half-written save this test didn't intend.
function Save-Text([string]$Text) {
    Set-Content -LiteralPath "$scene.tmp" -Value $Text
    Move-Item -LiteralPath "$scene.tmp" -Destination $scene -Force
}
function Save-Scene([double]$Azimuth) {
    Save-Text (@{ Schema = 1; Sun = @{ Azimuth = $Azimuth; Elevation = 25 }; Marker = @{ East = 0; North = 0 } } | ConvertTo-Json)
}
function Wait-Report([int]$Count) {
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $reports = @(Get-Content -LiteralPath $log | Where-Object { $_ -like 'RELOAD *' })
        if ($reports.Count -ge $Count) { return $reports[$Count - 1] }
        if ($process.HasExited) { break }
        Start-Sleep -Milliseconds 50
    }
    throw "No report $Count. App output: $(Get-Content -Raw $log) $(Get-Content -Raw $errors)"
}
function Assert-Report([string]$Report, [string]$Expected) {
    if ($Report -notlike "RELOAD $Expected*") { throw "Expected '$Expected', got '$Report'" }
    Write-Output $Report
}

Save-Scene 85
$process = Start-Process -FilePath $App -ArgumentList "`"$scene`" --seconds 40 --hidden --capture-dir `"$OutputDirectory`"" -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $errors
try {
    Assert-Report (Wait-Report 1) 'Applied(1); showing sun azimuth 85,'
    Save-Scene 270
    Assert-Report (Wait-Report 2) 'Applied(2); showing sun azimuth 270,'
    Save-Text '{ "Schema": 1, "Sun": {'
    Assert-Report (Wait-Report 3) 'Rejected(malformed JSON); showing sun azimuth 270,'
    Save-Scene 999
    Assert-Report (Wait-Report 4) 'Rejected(sun or marker out of range); showing sun azimuth 270,'
    Save-Scene 85
    Assert-Report (Wait-Report 5) 'Applied(3); showing sun azimuth 85,'
    if ($process.HasExited) { throw 'The app stopped during the test' }
    Write-Output "One process throughout: $($process.Id)"
}
finally {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
}

$hash = @{}
foreach ($file in Get-ChildItem -LiteralPath $OutputDirectory -Filter '0?-*.png') { $hash[$file.Name.Substring(0, 2)] = (Get-FileHash -LiteralPath $file.FullName).Hash }
if ($hash.Count -ne 5) { throw "Expected 5 captures, got $($hash.Count)" }
if ($hash['01'] -eq $hash['02']) { throw 'The new sun did not change the image' }
if ($hash['02'] -ne $hash['03'] -or $hash['02'] -ne $hash['04']) { throw 'A rejected save changed the image' }
if ($hash['01'] -ne $hash['05']) { throw 'Restoring the sun did not restore the image: something else moved' }
Write-Output "PASS sun change visible, rejected saves keep the last valid image, restored sun gives the first image back. Captures: $OutputDirectory"
