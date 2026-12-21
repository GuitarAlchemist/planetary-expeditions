param([Parameter(Mandatory)][string]$AssetCache,[string]$SeedCache)
$ErrorActionPreference='Stop'
$null=New-Item -Force -ItemType Directory $AssetCache
$models=@(
 @{Name='perseverance.glb';Slug='mars-2020-perseverance-rover';File='Mars%202020%20Perseverance%20Rover.glb';SHA='10DB7C03A5E63A5A3B3E7BAA6243AA4918BA045FA8FF0A731D0217491ADC727F'},
 @{Name='ingenuity.glb';Slug='ingenuity-mars-helicopter';File='Ingenuity%20Mars%20Helicopter.glb';SHA='9E5A5398AB335EAE7D46335085301CE46FB7DE052300B645DEBE8BAC6D39F2B5'}
)
foreach($m in $models){
 $path=Join-Path $AssetCache $m.Name
 if(!(Test-Path -LiteralPath $path)){
  $staging="$path.download"
  try {
   if($SeedCache){Copy-Item -LiteralPath (Join-Path $SeedCache $m.Name) -Destination $staging}
   else {
    $uri="https://assets.science.nasa.gov/content/dam/science/cds/3d/resources/model/$($m.Slug)/$($m.File)"
    Invoke-WebRequest -Uri $uri -TimeoutSec 90 -OutFile $staging
   }
   if(!(Test-Path -LiteralPath $staging) -or (Get-FileHash -LiteralPath $staging).Hash -ne $m.SHA){throw "No pinned model matched $($m.Name). Download the Original GLB from NASA to SeedCache and retry."}
   Move-Item -LiteralPath $staging -Destination $path
  } finally {if(Test-Path -LiteralPath $staging){Remove-Item -LiteralPath $staging}}
 }
 if((Get-FileHash -LiteralPath $path).Hash -ne $m.SHA){throw "Wrong hash: $path"}
 Write-Output "Verified $($m.Name) $($m.SHA)"
}
