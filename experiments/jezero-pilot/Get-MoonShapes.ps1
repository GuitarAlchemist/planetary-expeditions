param([Parameter(Mandatory)][string]$CacheDir, [string]$SeedCache, [string]$Python='python')
$ErrorActionPreference='Stop'
$root=(New-Item -ItemType Directory -Path $CacheDir -Force).FullName
$base='https://naif.jpl.nasa.gov/pub/naif/MEX/kernels/dsk/'
$models=[ordered]@{
  'PHOBOS_K275_DLR_V02.OBJ'='64386cfd6bec67348ce1e597332bbb9295a9607805fdaa377e174c471e9bd1ec'
  'DEIMOS_K005_THO_V02.OBJ'='6a6159393c27be5b9b7d39c8ce9966cc949cd2a4184f867ea49313e0484f95fd'
}
foreach($name in $models.Keys){
  $path=Join-Path $root $name
  if(!(Test-Path -LiteralPath $path)){
    $partial="$path.partial"
    if($SeedCache){Copy-Item -LiteralPath (Join-Path $SeedCache $name) -Destination $partial}
    else{Invoke-WebRequest -Uri "$base$name" -OutFile $partial}
    if((Get-FileHash -LiteralPath $partial).Hash -ne $models[$name]){throw "Checksum mismatch: $name"}
    Move-Item -LiteralPath $partial -Destination $path
  }
  if((Get-FileHash -LiteralPath $path).Hash -ne $models[$name]){throw "Checksum mismatch: $name"}
}
Push-Location $root
try{
  & $Python -E (Join-Path $PSScriptRoot 'bake/convert-moon-shapes.py') | Out-Host
  if($LASTEXITCODE -ne 0){throw 'Moon mesh conversion failed.'}
  $root
}finally{Pop-Location}
