param([Parameter(Mandatory)][string]$Destination, [switch]$ReplaceGitHubPlaceholder)
$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($Destination)
$files = [ordered]@{
    'README.md' = @'
# Planetary Expeditions

Explore real planetary landscapes and robotic missions. The first expedition is **Mars Expedition: Jezero**, a future orbit-to-ground scene around Perseverance's historical landing site.

`scenes/mars/jezero/scene.json` records the [NASA landing reference](https://psg.gsfc.nasa.gov/apps/mars/), the [NASA mission map](https://science.nasa.gov/mission/mars-2020-perseverance/location-map/), and a [candidate HiRISE terrain product](https://www.uahirise.org/dtm/ESP_048842_1985) (NASA/JPL-Caltech/UArizona). Terrain coverage at the anchor is not yet verified. This repository contains no imagery, rover model, imported Brutal source, or renderer today.

## Validate the scaffold

```powershell
pwsh -NoProfile -File ./scripts/Test-Scaffold.ps1
```

For a fresh copy of the project skeleton, run `pwsh -NoProfile -File ./scripts/New-ExpeditionScaffold.ps1 -Destination <new-directory>`. It refuses to overwrite a differing file.

See [the first milestone](docs/first-milestone.md) and [the Claude Code kickoff](docs/claude-kickoff.md).
'@
    '.gitignore' = @'
/data/cache/
/artifacts/
/bin/
/obj/
*.user
'@
    'scenes/mars/jezero/scene.json' = @'
{
  "schemaVersion": 1,
  "id": "mars-jezero",
  "body": "Mars",
  "mission": "Mars 2020",
  "vehicle": "Perseverance",
  "landingReference": {
    "kind": "historical-landing-site",
    "earthDate": "2021-02-18",
    "latitudeDeg": 18.4447,
    "longitudeDegEast": 77.4508,
    "source": "https://psg.gsfc.nasa.gov/apps/mars/"
  },
  "sources": {
    "missionMap": "https://science.nasa.gov/mission/mars-2020-perseverance/location-map/",
    "terrainCandidate": {
      "catalog": "https://www.uahirise.org/dtm/ESP_048842_1985",
      "productId": "DTEEC_048842_1985_048908_1985_U01",
      "metersPerPixel": 1,
      "coverageVerified": false
    }
  },
  "reconstruction": {
    "mesh": "not-built",
    "roverModel": "not-selected",
    "surfaceDetails": "not-built"
  }
}
'@
    'docs/first-milestone.md' = @'
# Mars Expedition: Jezero

1. Check the DTM label, datum, longitude convention, footprint and no-data coverage against the NASA landing reference. Do not assume that a map center proves coverage.
2. Import a small terrain tile. Keep source coordinates and convert to a local east/north/up frame in metres, with a round-trip check and a test for swapped axes. If the anchor falls in a no-data cell, stop and choose a verified product.
3. Produce one repeatable preview with a clearly labeled landing marker and a ground-level camera. Compare the visible relief against orbital imagery. Keep measured terrain and mission locations separate from reconstructed rocks, dust and lighting.
4. Only then evaluate which interfaces from Brutal to reuse. Keep Brutal unchanged; no vendoring without reviewing licensing. Keep large inputs and generated meshes out of Git; retain product identifiers, source credits and reproducibility metadata.

A checked terrain tile and preview are the first milestone. A rover model, orbit-to-ground animation and additional missions come later.
'@
    'docs/claude-kickoff.md' = @'
# Claude Code kickoff

Work in Planetary Expeditions only. Do not edit Brutal, add paid services, push branches, or publish changes unless Stef asks.

Start with the first two items in docs/first-milestone.md. Verify the exact product footprint and coordinate reference before importing terrain. Use public primary sources, retain provenance, and build the smallest useful terrain check. Report the actual product ID, observed coordinate convention, one repeatable command, and a deliberately invalid input that the check rejects. Do not claim the scene is photorealistic or the rover geolocated until the evidence supports it.
'@
    'scripts/Test-Scaffold.ps1' = @'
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
'@
}
$files['scripts/New-ExpeditionScaffold.ps1'] = Get-Content -Raw -LiteralPath $PSCommandPath
foreach ($entry in $files.GetEnumerator()) {
    $path = Join-Path $root $entry.Key
    if (Test-Path -LiteralPath $path) {
        $existing = (Get-Content -Raw -LiteralPath $path).Replace("`r`n","`n").TrimEnd("`r","`n")
        $expected = $entry.Value.Replace("`r`n","`n").TrimEnd("`r","`n")
        $placeholder = $ReplaceGitHubPlaceholder -and $entry.Key -eq 'README.md' -and $existing -match '(?s)^# planetary-expeditions(?:\nExplore real planetary landscapes and robotic missions\. First expedition: Jezero crater, Mars\.)?$'
        if ($existing -cne $expected -and -not $placeholder) { throw "Refusing to overwrite $path" }
    }
}
foreach ($entry in $files.GetEnumerator()) {
    $path = Join-Path $root $entry.Key
    [IO.Directory]::CreateDirectory((Split-Path -Parent $path)) | Out-Null
    $desired = $entry.Value.Replace("`r`n","`n").TrimEnd("`r","`n") + "`n"
    if (-not (Test-Path -LiteralPath $path) -or (Get-Content -Raw -LiteralPath $path).Replace("`r`n","`n") -cne $desired) {
        [IO.File]::WriteAllText($path, $desired)
    }
}
