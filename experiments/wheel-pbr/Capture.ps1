# Root-owned hidden Vulkan A/B. No concurrent GPU renderer.
param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Assets,
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$ManifestSha,
    [Parameter(Mandatory)][string]$TerrainCache,
    [Parameter(Mandatory)][string]$WideView,
    [Parameter(Mandatory)][string]$NearView,
    [Parameter(Mandatory)][string]$Hud,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('wheel','body')][string]$Target='wheel',
    [switch]$ReflectionOnly,
    [string]$FixedWheelPayload,
    [string]$FixedWheelManifestSha,
    [ValidateSet('wide','near','absent')][string[]]$Views=@('near','wide','absent'),
    [ValidateSet('low','high')][string[]]$Suns=@('high','low')
)
$ErrorActionPreference='Stop'
$repo=(Resolve-Path "$PSScriptRoot\..\..").Path
$exe=(Resolve-Path -LiteralPath $Executable).Path
$assets=(Resolve-Path -LiteralPath $Assets).Path
$payload=(Resolve-Path -LiteralPath $Payload).Path
$tiles=(Resolve-Path -LiteralPath $TerrainCache).Path
$hud=(Resolve-Path -LiteralPath $Hud).Path
if((Get-FileHash "$payload/perseverance-$Target-materials.json").Hash -ne $ManifestSha){throw 'Wrong immutable material receipt'}
if($FixedWheelPayload -and $Target -ne 'body'){throw 'Fixed wheel payload is only for a Body-only A/B'}
if($FixedWheelPayload){
    $FixedWheelPayload=(Resolve-Path -LiteralPath $FixedWheelPayload).Path
    if(!$FixedWheelManifestSha -or (Get-FileHash "$FixedWheelPayload/perseverance-wheel-materials.json").Hash -ne $FixedWheelManifestSha){throw 'Wrong fixed wheel material receipt'}
}
if($ReflectionOnly -and $Target -ne 'wheel'){throw 'ReflectionOnly requires the wheel target'}
if(Test-Path -LiteralPath $Out){throw 'Use a fresh capture folder'}
if(Get-Process PlanetaryExpeditions -ErrorAction SilentlyContinue){throw 'Planetary GPU owner present; do not interrupt'}
$out=(New-Item -ItemType Directory -Path $Out).FullName
Copy-Item -LiteralPath $WideView -Destination "$out/wide.json"
Copy-Item -LiteralPath $NearView -Destination "$out/near.json"
$flags=@{
    PLANETARY_ROBOT_ASSETS=$assets
    PLANETARY_ROBOT_VIEW='pair'
    PLANETARY_ROBOT_HUD='1'
    PLANETARY_HUD_LOCALIZED=$hud
    PLANETARY_ROBOT_MATERIALS='scene-env'
    PLANETARY_REAL_TEXT='1'
    PLANETARY_LOCAL_SOIL='1'
    PLANETARY_FOREGROUND_ROCKS='1'
    PLANETARY_ROCK_PATCH='sol4'
    PLANETARY_RELIEF_PEBBLES='1'
    PLANETARY_PEBBLE_SHAPES='families'
    PLANETARY_FINE_SHADOW_MAP='0'
    PLANETARY_ATMOSPHERE='1'
    PLANETARY_SKY_STUDY='0'
    PLANETARY_SOLAR_DISC='1'
    PLANETARY_MSAA='1'
}
foreach($view in $Views){
    foreach($sun in $Suns){
        $modes=if($view -eq 'absent'){@('off','on')}else{@('off','on','ids','values')}
        foreach($mode in $modes){
            if(Get-Process PlanetaryExpeditions -ErrorAction SilentlyContinue){throw 'GPU owner present.'}
            $dir=(New-Item -ItemType Directory -Path "$out/$view-$sun-$mode").FullName
            $camera=if($view -eq 'wide'){"$out/wide.json"}else{"$out/near.json"}
            $start=[Diagnostics.ProcessStartInfo]::new($exe)
            $start.UseShellExecute=$false
            $start.CreateNoWindow=$true
            $start.RedirectStandardOutput=$true
            $start.RedirectStandardError=$true
            foreach($key in @($start.Environment.Keys|Where-Object{$_ -like 'PLANETARY_*'})){$null=$start.Environment.Remove($key)}
            foreach($key in $flags.Keys){$start.Environment[$key]=$flags[$key]}
            if($FixedWheelPayload){$start.Environment['PLANETARY_ROVER_WHEEL_PBR_DIR']=$FixedWheelPayload}
            $upperTarget=$Target.ToUpperInvariant()
            if($ReflectionOnly){$start.Environment['PLANETARY_ROVER_WHEEL_REFLECTION']=if($mode -eq 'on'){'1'}else{'0'}}
            if($ReflectionOnly -or $mode -ne 'off'){$start.Environment["PLANETARY_ROVER_${upperTarget}_PBR_DIR"]=$payload}
            if($mode -in @('ids','values')){$start.Environment["PLANETARY_ROVER_${upperTarget}_PBR_PROBE"]=$mode}
            $start.Environment['PLANETARY_ROVER_VISIBLE']=if($view -eq 'absent'){'0'}else{'1'}
            $argv=@("$repo/experiments/mars-atmosphere/suns/$sun.json",'--terrain',"$tiles/jezero-landing.json",
                '--neighbor',"$tiles/jezero-landing-south.json",'--distant',"$tiles/jezero-ctx-distant.json",
                '--view',$camera,'--hidden','--seconds','1.5','--capture-dir',$dir)
            foreach($arg in $argv){$start.ArgumentList.Add($arg)}
            $process=[Diagnostics.Process]::Start($start)
            $stdout=$process.StandardOutput.ReadToEndAsync()
            $stderr=$process.StandardError.ReadToEndAsync()
            try{
                if(!$process.WaitForExit(60000)){throw 'Capture timed out.'}
                if($process.ExitCode -ne 0){throw "Capture exit $($process.ExitCode)."}
            }finally{
                if(!$process.HasExited){$process.Kill()}
                $process.WaitForExit()
                [IO.File]::WriteAllText("$dir/log.txt",$stdout.Result+$stderr.Result)
            }
            if(!(Test-Path "$dir/01-applied.png")){throw 'Initial capture missing'}
            $log=Get-Content -Raw "$dir/log.txt"
            $loaded=$log -match "ROVER $upperTarget MATERIALS:"
            if($loaded -ne (($ReflectionOnly -or $mode -ne 'off') -and $view -ne 'absent')){throw 'Unexpected material load state'}
            if($ReflectionOnly -and $loaded -and (($log -match 'prefilteredReflection=True') -ne ($mode -eq 'on'))){throw 'Reflection state disagrees with capture'}
            "$view/$sun/$mode PNG"
        }
    }
}
