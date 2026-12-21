param([string]$CacheDir,[string]$Go='go')
$ErrorActionPreference='Stop'
if(!$CacheDir){$CacheDir=Join-Path $PSScriptRoot '../../data/cache/jezero-pilot/mars'}
$CacheDir=(New-Item -ItemType Directory -Path $CacheDir -Force).FullName
$jpg=Join-Path $CacheDir 'Mars.jpg'
if(!(Test-Path -LiteralPath $jpg)){
 Invoke-WebRequest -Uri 'https://assets.science.nasa.gov/content/dam/science/cds/3d/resources/image/mars/Mars.jpg' -OutFile $jpg
}
if((Get-FileHash -LiteralPath $jpg).Hash -ne '12EC6BF02EBD42A246EDC778CB2CE8C595B4D9F0892BADF0BFFF8ABB2303C780'){
 throw 'NASA Viking JPEG changed; review the new source before replacing the pinned asset.'
}
Push-Location $CacheDir
try{
 & $Go run (Join-Path $PSScriptRoot 'bake/prepare-mars-texture.go')
 if($LASTEXITCODE){throw 'Mars conversion failed.'}
 if((Get-FileHash -LiteralPath 'mars-viking-1024x512.rgba').Hash -ne 'D3656989ABDA6827D3172EF5EAF3A6594898C0C1E3F18CF7A6C04444E5B2EA29'){
  throw 'Unexpected Mars texture output.'
 }
 (Resolve-Path -LiteralPath 'mars-viking-1024x512.rgba').Path
}finally{Pop-Location}
