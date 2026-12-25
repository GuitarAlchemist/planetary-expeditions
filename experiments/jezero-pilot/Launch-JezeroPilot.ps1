param(
  [Parameter(Mandatory)][string]$Executable,
  [Parameter(Mandatory)][string]$AssetCache,
  [Parameter(Mandatory)][string]$TerrainCache,
  [ValidateSet('Drone','Destinations','Telescope','Materials')][string]$Mode='Drone',
  [ValidateSet('phobos','deimos')][string]$Moon='phobos',
  [string]$MoonFixture,[string]$MoonShapes,[string]$MarsTexture,[switch]$Sol4Rocks,[switch]$Sol4View,[switch]$SceneReflections,[switch]$ReliefPebbles,[switch]$VariedPebbles,[switch]$Atmosphere,[switch]$Clouds,[switch]$MoonRegolith,[switch]$LowMoonSun,[switch]$DustDevil,[ValidateRange(0,21)][double]$DustDevilSecond,
  [int]$Seconds=43200,[switch]$Hidden,[string]$CaptureDir,[switch]$DroneRecipe,[switch]$TelescopeReplay,
  [ValidateSet(15,30)][int]$VideoFps,
  [switch]$RealText,[ValidateSet('en','fr')][string]$TextLanguage,
  [ValidateSet(1,2)][int]$Msaa,[switch]$SolarDisc,[switch]$WeatherMotion,[ValidateRange(0,86400)][double]$WeatherSecond,
  [string]$SectorTiles,[string]$SectorPoints,[switch]$SectorBeauty,[switch]$SectorProvenance,[switch]$SectorMargin
)
$ErrorActionPreference='Stop'
if(($SectorBeauty -or $SectorProvenance -or $SectorMargin) -and !$SectorTiles){throw '-SectorBeauty, -SectorProvenance or -SectorMargin requires -SectorTiles and -SectorPoints.'}
if([bool]$SectorTiles -ne [bool]$SectorPoints){throw "-SectorTiles and -SectorPoints go together. See experiments/sol3-coupon/README.md."}
if($SectorTiles -and ($Mode -eq 'Materials' -or $Sol4View)){throw "The Sol 3 sector has no fixed view: not with -Mode Materials or -Sol4View."}
if($Clouds -and !$Atmosphere){throw "-Clouds requires -Atmosphere."}
if($DustDevil -and (!$Atmosphere -or $Mode -eq 'Telescope')){throw "-DustDevil requires -Atmosphere and a ground scene."}
if($PSBoundParameters.ContainsKey('DustDevilSecond') -and !$DustDevil){throw "-DustDevilSecond requires -DustDevil."}
if($WeatherMotion -and !($Clouds -or $DustDevil)){throw "-WeatherMotion requires -Clouds or -DustDevil."}
if($WeatherMotion -and $PSBoundParameters.ContainsKey("DustDevilSecond")){throw "-WeatherMotion uses -WeatherSecond, not -DustDevilSecond."}
if($PSBoundParameters.ContainsKey("WeatherSecond") -and !$WeatherMotion){throw "-WeatherSecond requires -WeatherMotion."}
$exe=(Resolve-Path -LiteralPath $Executable).Path
$asset=(Resolve-Path -LiteralPath $AssetCache).Path
$elevation=(Resolve-Path -LiteralPath $TerrainCache).Path
$scene=Join-Path $PSScriptRoot 'scenes/sol46-illustration.json'
$view=$null
if($Mode -eq 'Telescope'){
  if(!$MoonFixture){$MoonFixture=Join-Path $PSScriptRoot "scenes/moon-$Moon.json"}
  if(!$MoonShapes){throw 'Use -MoonShapes with the measured NAIF model cache. See MEASURED-MOONS.md.'}
  $scene=Join-Path $PSScriptRoot "scenes/moon-$Moon-scene.json"
}elseif($Mode -eq 'Materials'){
  $scene=Join-Path $PSScriptRoot 'scenes/material-aligned-scene.json'
  $view=Join-Path $PSScriptRoot 'scenes/material-aligned-view.json'
}elseif($Mode -eq 'Destinations' -and !$MarsTexture) {
  throw 'Use -MarsTexture with the NASA Viking texture cache. See README.md.'
}elseif($Mode -eq 'Destinations' -and !$MoonShapes) {
  throw 'Use -MoonShapes with the measured NAIF model cache. See MEASURED-MOONS.md.'
}
if($Sol4View -and $Mode -eq 'Destinations'){
  $view=Join-Path $PSScriptRoot 'scenes/sol4-foreground-view.json'
  $Sol4Rocks=$true
}
$argv=@($scene,'--terrain',(Resolve-Path -LiteralPath "$elevation/jezero-landing.json").Path,
 '--neighbor',(Resolve-Path -LiteralPath "$elevation/jezero-landing-south.json").Path,
 '--distant',(Resolve-Path -LiteralPath "$elevation/jezero-ctx-distant.json").Path,'--seconds',"$Seconds")
if($view){$argv+=@('--view',$view)}
if($SectorTiles){$argv+=@('--sector',(Resolve-Path -LiteralPath $SectorTiles).Path,(Resolve-Path -LiteralPath $SectorPoints).Path)}
if($SectorBeauty){$argv+='--sector-beauty'}
if($SectorMargin){if(!$SectorBeauty){throw '-SectorMargin requires -SectorBeauty.'};$argv+='--sector-margin'}
if($SectorProvenance){$argv+='--sector-provenance'}
if($Hidden){$argv+='--hidden'}
if($CaptureDir){$null=New-Item -Force -ItemType Directory $CaptureDir;$argv+=@('--capture-dir',(Resolve-Path -LiteralPath $CaptureDir).Path)}
$replay=$Hidden -and $CaptureDir
if($DroneRecipe -and (!$replay -or $Mode -ne "Drone")){throw "DroneRecipe requires -Hidden -CaptureDir and -Mode Drone."}
if($VideoFps -and !$DroneRecipe){throw "VideoFps requires -DroneRecipe."}
if($TelescopeReplay -and (!$replay -or $Mode -ne 'Drone' -or $DroneRecipe -or !$Sol4Rocks -or $SectorTiles)){throw "TelescopeReplay requires -Hidden -CaptureDir -Sol4Rocks and -Mode Drone, without -DroneRecipe or a sector."}
$assetMode=if($Mode -eq 'Telescope'){$null}else{$asset}
$modeName=switch($Mode){'Telescope'{'pair'}'Materials'{'material-ref'} 'Destinations'{if($SceneReflections){'pair'}else{'drone'}} default{'drone'}}
$vars=@{
  PLANETARY_FOREGROUND_ROCKS=$(if($Sol4Rocks){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_FOREGROUND_ROCKS')});
  PLANETARY_ROCK_PATCH=$(if($Sol4Rocks){'sol4'}else{[Environment]::GetEnvironmentVariable('PLANETARY_ROCK_PATCH')});
  PLANETARY_RELIEF_PEBBLES=([int]($ReliefPebbles -or $VariedPebbles)).ToString();
  PLANETARY_PEBBLE_SHAPES=$(if($VariedPebbles){'families'});
  PLANETARY_ATMOSPHERE=$(if($Atmosphere){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_ATMOSPHERE')});
  PLANETARY_MARS_WEATHER_MOTION=$(if($WeatherMotion){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_MARS_WEATHER_MOTION')});
  PLANETARY_MARS_WEATHER_SECOND=$(if($PSBoundParameters.ContainsKey('WeatherSecond')){$WeatherSecond.ToString('R',[Globalization.CultureInfo]::InvariantCulture)}else{[Environment]::GetEnvironmentVariable('PLANETARY_MARS_WEATHER_SECOND')});
  PLANETARY_MARS_CLOUDS=$(if($Clouds){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_MARS_CLOUDS')});
  PLANETARY_MARS_DUST_DEVIL=$(if($DustDevil){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_MARS_DUST_DEVIL')});
  PLANETARY_MARS_DUST_DEVIL_SECONDS=$(if($PSBoundParameters.ContainsKey('DustDevilSecond') -and $DustDevil){$DustDevilSecond.ToString('R',[Globalization.CultureInfo]::InvariantCulture)}else{[Environment]::GetEnvironmentVariable('PLANETARY_MARS_DUST_DEVIL_SECONDS')});
  PLANETARY_REAL_TEXT=$(if($RealText){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_REAL_TEXT')});
  PLANETARY_TEXT_LANG=$(if($TextLanguage){$TextLanguage}else{[Environment]::GetEnvironmentVariable('PLANETARY_TEXT_LANG')});
  PLANETARY_MSAA=$(if($Msaa){"$Msaa"}else{[Environment]::GetEnvironmentVariable('PLANETARY_MSAA')});
  PLANETARY_SOLAR_DISC=$(if($SolarDisc){'1'}else{[Environment]::GetEnvironmentVariable('PLANETARY_SOLAR_DISC')});
  PLANETARY_ROBOT_ASSETS=$assetMode; PLANETARY_ROBOT_VIEW=$modeName;
  PLANETARY_MOON_DESTINATIONS=([int]($Mode -eq 'Destinations')).ToString();
  PLANETARY_MOON_REGOLITH=$(if($MoonRegolith){'1'}); PLANETARY_MOON_LOW_SUN=$(if($LowMoonSun){'1'});
  PLANETARY_MOON_FIXTURE=$(if($MoonFixture){(Resolve-Path -LiteralPath $MoonFixture).Path});
  PLANETARY_MOON_SHAPES=$(if($MoonShapes){(Resolve-Path -LiteralPath $MoonShapes).Path});
  PLANETARY_MARS_TEXTURE=$(if($MarsTexture){(Resolve-Path -LiteralPath $MarsTexture).Path});
  PLANETARY_ROBOT_MATERIALS=$(if($Mode -eq 'Materials'){'env'}elseif($Mode -eq 'Destinations' -and $SceneReflections){'scene-env'}else{'0'});
  PLANETARY_LOCAL_SOIL='1'; PLANETARY_SKY_STUDY='1'; PLANETARY_ROBOT_HUD=$(if($Mode -eq 'Materials' -or $TelescopeReplay){'0'}else{'1'});
  PLANETARY_DRONE_RECIPE=([int]$DroneRecipe.IsPresent).ToString();
  PLANETARY_DRONE_VIDEO_FPS=$(if($VideoFps){"$VideoFps"});
  PLANETARY_TELESCOPE_REPLAY=$(if($TelescopeReplay){'closeup-v1'});
  PLANETARY_DRONE_SMOKE=([int]($replay -and $Mode -eq 'Drone' -and !$DroneRecipe -and !$TelescopeReplay)).ToString();
  PLANETARY_MOON_DESTINATION_SMOKE=([int]($replay -and $Mode -eq 'Destinations')).ToString();
}
$before=@{}
try{
  foreach($k in $vars.Keys){$before[$k]=[Environment]::GetEnvironmentVariable($k,'Process');if($null -eq $vars[$k]){Remove-Item -LiteralPath "Env:$k" -ErrorAction SilentlyContinue}else{[Environment]::SetEnvironmentVariable($k,$vars[$k],'Process')}}
  & $exe @argv
  if($LASTEXITCODE){throw "Pilot exited $LASTEXITCODE"}
}finally{foreach($k in $before.Keys){if($null -eq $before[$k]){Remove-Item -LiteralPath "Env:$k" -ErrorAction SilentlyContinue}else{[Environment]::SetEnvironmentVariable($k,$before[$k],'Process')}}}
