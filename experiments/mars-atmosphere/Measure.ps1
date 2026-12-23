# GPU time with the atmosphere off and on, in the order off, on, on, off, so that a slow drift falls on both. About 40 seconds.
# Run it alone: anything else on the GPU changes the numbers. The window is hidden and 2560 x 1440.
param(
  [Parameter(Mandatory)][string]$Executable,
  [Parameter(Mandatory)][string]$TerrainCache,
  [Parameter(Mandatory)][string]$OutDir,
  [int]$Seconds=9
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/GpuTimeReceipt.ps1"
$exe=(Resolve-Path -LiteralPath $Executable).Path; $cache=(Resolve-Path -LiteralPath $TerrainCache).Path
if ((Test-Path -LiteralPath $OutDir) -and @(Get-ChildItem -LiteralPath $OutDir -Force).Count -gt 0) { throw "Use a new empty timing directory: $OutDir" }
$null=New-Item -Force -ItemType Directory $OutDir; $out=(Resolve-Path -LiteralPath $OutDir).Path
$view=Get-Content -Raw "$PSScriptRoot/views/sunward.json"|ConvertFrom-Json
$view.pixel_dimensions=@(5120,2880) # the app opens the window at half this size
$view|ConvertTo-Json|Set-Content -Encoding utf8 "$out/view.json"
$names='PLANETARY_ATMOSPHERE','PLANETARY_SKY_STUDY','PLANETARY_GPU_TIMES'; $before=@{}; foreach($n in $names){$before[$n]=[Environment]::GetEnvironmentVariable($n)}
$all=@{off=[Collections.Generic.List[object]]::new();on=[Collections.Generic.List[object]]::new()}
function Get-At([double[]]$Sorted,[double]$Part){$Sorted[[int][Math]::Floor(($Sorted.Count-1)*$Part)]}
try{
  $env:PLANETARY_SKY_STUDY='1'; $run=0
  foreach($air in 'off','on','on','off'){
    $run++; $csv="$out/$run-$air.csv"; $env:PLANETARY_ATMOSPHERE=if($air -eq 'on'){'1'}else{'0'}; $env:PLANETARY_GPU_TIMES=$csv
    if(Get-Process PlanetaryExpeditions -ErrorAction SilentlyContinue){throw "Planetary is already running; GPU reserved"}
    & $exe "$PSScriptRoot/suns/low.json" --terrain "$cache/jezero-landing.json" --neighbor "$cache/jezero-landing-south.json" --distant "$cache/jezero-ctx-distant.json" --view "$out/view.json" --hidden --seconds $Seconds *> "$out/$run-$air.log"
    if($LASTEXITCODE){throw "run $run failed; see $out/$run-$air.log"}
    $rows=@(Read-GpuTimeRows $csv)
    $all[$air].AddRange([object[]]$rows)
    foreach($metric in 'ShadowMs','PictureMs','GpuMs') {
        $times=@($rows.$metric|Sort-Object)
        'run {0} {1,-3}: {2} frames, {3} p50 {4:F3} ms, p95 {5:F3} ms' -f $run,$air,$times.Count,$metric,(Get-At $times .5),(Get-At $times .95)
    }
  }
}finally{foreach($n in $names){[Environment]::SetEnvironmentVariable($n,$before[$n])}}
foreach($air in 'off','on') {
    foreach($metric in 'ShadowMs','PictureMs','GpuMs') {
        $s=@($all[$air].$metric|Sort-Object)
        '{0} together {1}: p50 {2:F3} ms, p95 {3:F3} ms' -f $air,$metric,(Get-At $s .5),(Get-At $s .95)
    }
}
