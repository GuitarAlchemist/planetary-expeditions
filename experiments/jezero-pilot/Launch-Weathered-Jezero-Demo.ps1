# Opt-in, self-contained Jezero demonstration. Never changes the caller's environment or main.
param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Assets,
    [Parameter(Mandatory)][string]$Terrain,
    [Parameter(Mandatory)][string]$Neighbor,
    [Parameter(Mandatory)][string]$Distant,
    [Parameter(Mandatory)][string]$Scene,
    [Parameter(Mandatory)][string]$Output,
    [ValidateSet('Walk','Flight')][string]$Mode='Flight',
    [string]$View,
    [switch]$Interactive
)
$ErrorActionPreference='Stop'
if($Mode -eq 'Walk' -and !$View){throw 'Walk requires a provisional camera view.'}
if($Interactive -and $Mode -ne 'Flight'){throw 'Interactive demo uses the flight controls.'}
if(Get-Process PlanetaryExpeditions -ErrorAction SilentlyContinue){throw 'A PlanetaryExpeditions process already owns the GPU.'}
if(Test-Path -LiteralPath $Output){throw 'Output directory already exists.'}
$exe=(Resolve-Path -LiteralPath $Executable).Path
$start=[Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute=$false
$start.WorkingDirectory=Split-Path -Parent $exe
$start.RedirectStandardOutput=$true
$start.RedirectStandardError=$true
$start.CreateNoWindow=!$Interactive
$dir=(New-Item -ItemType Directory -Path $Output).FullName
$argv=@((Resolve-Path -LiteralPath $Scene).Path,
    '--terrain',(Resolve-Path -LiteralPath $Terrain).Path,
    '--neighbor',(Resolve-Path -LiteralPath $Neighbor).Path,
    '--distant',(Resolve-Path -LiteralPath $Distant).Path,
    '--seconds',$(if($Interactive){'43200'}else{'180'}))
if($View){$argv+=@('--view',(Resolve-Path -LiteralPath $View).Path)}
if(!$Interactive){$argv+=@('--hidden','--capture-dir',$dir)}
foreach($arg in $argv){$start.ArgumentList.Add($arg)}
foreach($key in @($start.Environment.Keys | Where-Object {$_ -like 'PLANETARY_*'})){
    $null=$start.Environment.Remove($key)
}
$vars=@{
    PLANETARY_ROBOT_ASSETS=(Resolve-Path -LiteralPath $Assets).Path
    PLANETARY_ROBOT_VIEW=$(if($Mode -eq 'Walk'){'terrain-walk'}else{'drone'})
    PLANETARY_ROBOT_HUD='0'
    PLANETARY_LOCAL_SOIL='1'
    PLANETARY_SKY_STUDY='1'
    PLANETARY_ATMOSPHERE='1'
    PLANETARY_MARS_CLOUDS='1'
    PLANETARY_SOLAR_DISC='1'
    PLANETARY_FOREGROUND_ROCKS='1'
    PLANETARY_ROCK_PATCH='sol4'
    PLANETARY_RELIEF_PEBBLES='1'
    PLANETARY_PEBBLE_SHAPES='families'
    PLANETARY_ROCK_LOOK='1'
    PLANETARY_ROCK_CAP_STYLE='nonradial'
    PLANETARY_WEATHERED_SIDES='1'
    PLANETARY_MSAA='2'
    PLANETARY_FLIGHT_INSTANCED='1'
}
if(!$Interactive){
    if($Mode -eq 'Walk'){$vars['PLANETARY_SHADOW_WALK']='1'}
    else{$vars['PLANETARY_DRONE_RECIPE']='1';$vars['PLANETARY_DRONE_VIDEO_FPS']='15'}
}
foreach($k in $vars.Keys){$start.Environment[$k]=$vars[$k]}
@{Executable=$exe;Arguments=$argv;Environment=$vars;Mode=$Mode;Experimental=$true}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath "$dir/launch.json"
$process=[Diagnostics.Process]::Start($start)
$stdout=$process.StandardOutput.ReadToEndAsync()
$stderr=$process.StandardError.ReadToEndAsync()
try{
    if($Interactive){$process.WaitForExit()}
    elseif(!$process.WaitForExit(210000)){throw 'Demo capture timed out.'}
    if($process.ExitCode -ne 0){throw "Demo exited $($process.ExitCode)"}
}finally{
    if(!$process.HasExited){$process.Kill()}
    $process.WaitForExit()
    [IO.File]::WriteAllText("$dir/run.log",$stdout.Result+$stderr.Result)
}
$log=Get-Content -Raw "$dir/run.log"
if($log -notmatch 'GPU type DiscreteGpu' -or $log -notmatch 'MSAA on: 2 samples' -or
    $log -notmatch 'ROCK PATCH SOL4: 36 larger pieces, 258 surface chips, 12157 triangles' -or
    $log -notmatch 'DISTANT Applied'){
    throw 'One or more intended rendering paths were not observed; read run.log.'
}
if(!$Interactive -and $Mode -eq 'Flight' -and $log -notmatch 'DRONE RECIPE completed and landed'){
    throw 'Flight recipe did not finish.'
}
Write-Output "PASS integrated $Mode demo capture: $dir"
