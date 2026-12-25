# No screenshots: GPU spans and host event/queue-submit intervals are different measurements.
param(
  [Parameter(Mandatory)][string]$Executable,
  [Parameter(Mandatory)][string]$AssetCache,
  [Parameter(Mandatory)][string]$TerrainCache,
  [Parameter(Mandatory)][string]$OutDir,
  [ValidateSet('AA','ABBA','BAAB','All')][string]$Sequence='All',
  [ValidateSet('Lean','Fast')][string]$Compare='Lean'
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../scripts/WalkWindow.ps1')
. (Join-Path $PSScriptRoot '../../scripts/HiddenPilotWindow.ps1')
. (Join-Path $PSScriptRoot 'VisualTimingReceipt.ps1')
if(Test-Path -LiteralPath $OutDir){throw 'Use a new result directory'}
$null=New-Item -ItemType Directory $OutDir
$out=(Resolve-Path -LiteralPath $OutDir).Path
$cache=(Resolve-Path -LiteralPath $TerrainCache).Path
$asset=(Resolve-Path -LiteralPath $AssetCache).Path
$exe=(Resolve-Path -LiteralPath $Executable).Path

function Tap([IntPtr]$window,[int]$vk,[int]$scan) {
    [WalkWindow]::Key($window,$vk,$scan,$true);Start-Sleep -Milliseconds 80
    [WalkWindow]::Key($window,$vk,$scan,$false);Start-Sleep -Milliseconds 400
}
function Switch-Mode([IntPtr]$window,$state,[string]$target){
    $cycle=@('Configured','Lean','Fast')
    while($cycle[$state.Index] -ne $target){
        Tap $window 0x78 0x43
        $state.Index=($state.Index+1)%$cycle.Count
        $state.Expected.Add($cycle[$state.Index])
    }
}
function Wait-Block($process,[int]$seconds){
    for($i=0;$i -lt $seconds;$i++){
        if($process.HasExited){throw 'Pilot exited before a settled block'}
        Start-Sleep -Seconds 1
    }
}
function Dist($values) {
    $x=@($values|Sort-Object);$n=$x.Count
    if(!$n){throw 'NOT_MEASURED: empty metric'}
    $m=[int][Math]::Floor($n/2);$median=if($n%2){$x[$m]}else{($x[$m-1]+$x[$m])/2}
    [pscustomobject]@{MedianMs=$median;P95Ms=$x[[int][Math]::Ceiling(0.95*$n)-1]}
}
function Run([string]$name){
    $hostCsv=Join-Path $out "$name-host.csv";$gpuCsv=Join-Path $out "$name-gpu.csv"
    $start=[Diagnostics.ProcessStartInfo]::new($exe)
    $start.UseShellExecute=$false;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    foreach($a in (Join-Path $PSScriptRoot 'scenes/sol46-illustration.json'),'--terrain',"$cache/jezero-landing.json",
      '--neighbor',"$cache/jezero-landing-south.json",'--distant',"$cache/jezero-ctx-distant.json",'--hidden','--seconds','210'){$start.ArgumentList.Add($a)}
    $vars=@{PLANETARY_ROBOT_ASSETS=$asset;PLANETARY_ROBOT_VIEW='drone';PLANETARY_LOCAL_SOIL='1';PLANETARY_SKY_STUDY='1';
      PLANETARY_FOREGROUND_ROCKS='1';PLANETARY_ROCK_PATCH='sol4';PLANETARY_RELIEF_PEBBLES='1';PLANETARY_PEBBLE_SHAPES='families';
      PLANETARY_PEBBLE_BLOCKS='1';PLANETARY_GRAVEL_PROTOTYPE='2';PLANETARY_ATMOSPHERE='1';PLANETARY_MARS_CLOUDS='1';
      PLANETARY_MARS_DUST_DEVIL='1';PLANETARY_MARS_WEATHER_MOTION='1';PLANETARY_MARS_WEATHER_SECOND='18.5';PLANETARY_MSAA='2';
      PLANETARY_SOLAR_DISC='1';PLANETARY_FLIGHT_INSTANCED='1';PLANETARY_ROBOT_HUD='1';
      PLANETARY_MOON_DESTINATION_SMOKE='0';PLANETARY_DRONE_SMOKE='0';PLANETARY_DRONE_RECIPE='0';
      PLANETARY_VISUAL_TIMES=$hostCsv;PLANETARY_GPU_TIMES=$gpuCsv}
    foreach($key in $vars.Keys){$start.Environment[$key]=$vars[$key]}
    $process=[Diagnostics.Process]::Start($start)
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    try {
        $deadline=[DateTime]::UtcNow.AddSeconds(60)
        do {
            if($process.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Hidden pilot window unavailable'}
            Start-Sleep -Milliseconds 250
            $window=[HiddenWindow]::Of($process.Id)
        } while($window -eq [IntPtr]::Zero -or !(Test-Path -LiteralPath $hostCsv))
        if([HiddenWindow]::IsWindowVisible($window)){throw 'Refusing to target visible window'}
        $modeState=[pscustomobject]@{Index=0;Expected=[Collections.Generic.List[string]]::new()}
        switch($name){
            AA { Wait-Block $process 31; $expected=@('Configured','Configured') }
            ABBA {
                Wait-Block $process 17;Switch-Mode $window $modeState $Compare;Wait-Block $process 29
                Switch-Mode $window $modeState 'Configured';Wait-Block $process 17
                $expected=@('Configured',$Compare,$Compare,'Configured')
            }
            BAAB {
                Wait-Block $process 9;Switch-Mode $window $modeState $Compare;Wait-Block $process 17
                Switch-Mode $window $modeState 'Configured';Wait-Block $process 29
                Switch-Mode $window $modeState $Compare;Wait-Block $process 17
                $expected=@($Compare,'Configured','Configured',$Compare)
            }
        }
        $modes=@($modeState.Expected)
        Tap $window 0x1B 0x01;Start-Sleep -Milliseconds 200;Tap $window 0x0D 0x1C # Escape asks, Enter quits
        if(!$process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Pilot did not exit normally'}
    } finally {
        if(!$process.HasExited){$process.Kill()};$process.WaitForExit()
        [IO.File]::WriteAllText((Join-Path $out "$name.log"),$stdout.Result+$stderr.Result)
    }
    $receipt=Read-VisualTimingReceipt $hostCsv $gpuCsv
    if(($receipt.Transitions.Mode -join ',') -ne ($modes -join ',')){throw "NOT_MEASURED: unexpected actual $name mode sequence"}
    $blocks=@(Get-VisualBlocks $receipt $expected | ForEach-Object {
        [pscustomobject]@{Mode=$_.Mode;First=$_.First;Last=$_.Last;Count=$_.Count;Shadow=(Dist $_.Rows.ShadowMs);Picture=(Dist $_.Rows.PictureMs);Gpu=(Dist $_.Rows.GpuMs)}
    })
    [pscustomobject]@{Run=$name;Comparison=$Compare;Submits=$receipt.Submits;MissingTail=$receipt.MissingTail;Blocks=$blocks;Transitions=$receipt.Transitions}
}
$seq=if($Sequence -eq 'All'){@('AA','ABBA','BAAB')}else{@($Sequence)}
$results=@(foreach($name in $seq){$result=Run $name; $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out "$name-summary.json");$result})
$results | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'summary.json')
$results | ConvertTo-Json -Depth 6
