param([string]$Root = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$scene = Get-Content -Raw -LiteralPath (Join-Path $Root 'scenes/mars/jezero/scene.json') | ConvertFrom-Json
if ($scene.schemaVersion -ne 1 -or $scene.id -ne 'mars-jezero' -or $scene.body -ne 'Mars') { throw 'Unexpected scene header' }
$position = $scene.landingReference
if ($null -eq $position.latitudeDeg -or $null -eq $position.longitudeDegEast -or [math]::Abs($position.latitudeDeg) -gt 90 -or $position.longitudeDegEast -lt 0 -or $position.longitudeDegEast -ge 360) { throw 'Invalid coordinates' }
if ($position.kind -ne 'historical-landing-site') { throw 'Not a historical landing reference' }
foreach ($source in @($position.source, $scene.sources.missionMap, $scene.sources.terrainCandidate.catalog)) {
    if ([string]::IsNullOrWhiteSpace($source) -or ([uri]$source).Scheme -ne 'https') { throw 'Missing HTTPS provenance' }
}
Write-Output 'Jezero scaffold: manifest and provenance OK.'
