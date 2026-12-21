param([Parameter(Mandatory)][string]$AssetCache,[string]$Blender='blender',[string]$PythonWithPillow,[switch]$WithMaterials,[switch]$WithHud)
$ErrorActionPreference='Stop'
$cache=(Resolve-Path $AssetCache).Path
$cwd=Split-Path $cache -Parent
if((Split-Path $cache -Leaf) -ne 'assets'){throw 'Bake AssetCache must use an assets leaf directory.'}
if(($WithMaterials -or $WithHud) -and !$PythonWithPillow){throw 'Supply an existing Python with Pillow (and NumPy for materials); no prerequisites are installed.'}
function Run-Bake($Stage,$Script){
 $file=Join-Path "$PSScriptRoot/bake" $Script
 if($Stage -eq 'blender'){& $Blender --background --factory-startup --python-exit-code 1 --python $file}else{& $PythonWithPillow $file}
 if($LASTEXITCODE){throw "Bake failed: $Script"}
}
Push-Location $cwd
try{
 Run-Bake blender bake-nasa-robots.py
 Run-Bake blender bake-jezero-soil.py
 Run-Bake blender bake-jezero-environment.py
 if($WithMaterials){Run-Bake python bake-ingenuity-textures.py;Run-Bake blender bake-ingenuity-geometry.py}
 if($WithHud){Run-Bake python bake-robot-hud.py}
}finally{Pop-Location}
