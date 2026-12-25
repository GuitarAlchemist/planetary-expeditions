# Produce two known simultaneous-above-horizon observations from existing archived JPL tables.
# No network request, extrapolation, or raw assets copied. Use a fresh output folder.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$IlluminationFolder,[Parameter(Mandatory)][string]$OutputFolder)
$ErrorActionPreference='Stop'
$source=Join-Path $IlluminationFolder 'jezero-moon-illumination.csv'
$sunSource=Join-Path $IlluminationFolder 'horizons-10.txt'
$hashes=@{illumination_sha256=(Get-FileHash $source -Algorithm SHA256).Hash;sun_sha256=(Get-FileHash $sunSource -Algorithm SHA256).Hash}
if($hashes.illumination_sha256-cne'92CBDDB766E751A6950ABC7EDF9D908DFBAA5D7E615AB3C9C388BBA8A53A06AA' -or
    $hashes.sun_sha256-cne'19861B61B955DEAA54039C4E3B117ED850BEB875E07CEA267DBD9F46AD966901'){throw 'Unexpected archived JPL input; re-evaluate before use.'}
if(Test-Path -LiteralPath $OutputFolder){throw 'Fresh output directory required.'}
$rows=Import-Csv -LiteralPath $source
$sunRows=Get-Content -LiteralPath $sunSource
$out=New-Item -ItemType Directory -Path $OutputFolder
$cases=@()
foreach($case in @(@{Name='night';Utc='2026-12-23T11:40:00Z'},@{Name='twilight';Utc='2026-12-23T12:20:00Z'})){
    $samples=@($rows|Where-Object utc -eq $case.Utc|Sort-Object target_id)
    $stamp=[datetimeoffset]::Parse($case.Utc).ToString('yyyy-MMM-dd HH:mm',[Globalization.CultureInfo]::InvariantCulture)
    $sun=@($sunRows|Where-Object {$_.TrimStart().StartsWith($stamp+',')})
    if($sun.Count-ne1){throw 'Sun sample ambiguity.'}
    $parts=$sun[0].Split(',');$az=[double]$parts[3];$el=[double]$parts[4]
    if($samples.Count-ne2 -or $samples[0].target_id-ne401 -or $samples[1].target_id-ne402 -or @($samples|Where-Object {[double]$_.el_deg-le10 -or [math]::Abs([double]$_.sun_el_deg-$el)-gt1e-7}).Count){throw 'Inconsistent same-site sample.'}
    $sky=[ordered]@{utc=$case.Utc;target=401;sunAzimuth=$az;sunElevation=$el;moons=@($samples|ForEach-Object {[ordered]@{id=[int]$_.target_id;azimuth=[double]$_.az_deg;elevation=[double]$_.el_deg;arcseconds=[double]$_.angular_diameter_arcsec;phase=[double]$_.phase_deg;litFraction=[double]$_.disk_lit_fraction;rangeKm=[double]$_.observer_range_km}})}
    $skyPath=Join-Path $out.FullName "$($case.Name).sky.json";$scenePath=Join-Path $out.FullName "$($case.Name).scene.json"
    $sky|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $skyPath -Encoding utf8NoBOM
    [ordered]@{Schema=1;Sun=[ordered]@{Azimuth=$az;Elevation=$el};Marker=[ordered]@{East=0;North=0}}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $scenePath -Encoding utf8NoBOM
    $cases+=@{name=$case.Name;utc=$case.Utc;sky_sha256=(Get-FileHash $skyPath -Algorithm SHA256).Hash;scene_sha256=(Get-FileHash $scenePath -Algorithm SHA256).Hash}
}
@{schema=1;source='NASA/JPL Horizons mar099 archived same-site Jezero samples, fixed reference ellipsoid';observer='77.4508 E,18.4447 planetocentric N,0km reference ellipsoid';source_hashes=$hashes;cases=$cases;limitations='Geometric horizon only; no terrain visibility, eclipse or radiometric inference; measured shape body orientation illustrative.'}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $out.FullName 'provenance.json') -Encoding utf8NoBOM
