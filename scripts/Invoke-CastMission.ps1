# Finite operator-approved mission, built on the existing local scene mailbox.
# Plan by default. -Apply requires a new runtime and its private mission.scene.json.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Recipe,[switch]$Apply,[string]$Mailbox,[string]$ScenePath,[string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
function Require($ok,[string]$reason){if(!$ok){throw $reason}}
function Shape($value,[string[]]$required,[string[]]$optional=@()){
    Require ($value -is [System.Collections.IDictionary]) 'Expected JSON object.'
    foreach($key in $required){Require ($value.Contains($key)) "Missing $key"}
    foreach($key in $value.Keys){Require ($key -cin ($required+$optional)) "Unknown field $key"}
}
function Number($value,[double]$min,[double]$max){
    Require ($null-ne$value -and $value -isnot [string] -and $value -isnot [bool] -and $value -is [ValueType] -and [double]::IsFinite([double]$value) -and $value-ge$min -and $value-le$max) "Invalid number in [$min,$max]"
}
function Axes($arguments,[string[]]$keys,[int]$max){
    $sum=0
    foreach($key in $keys){Number $arguments[$key] -1 1;Require ($arguments[$key] -in -1,0,1) "Invalid axis";$sum+=[math]::Abs($arguments[$key])}
    Require ($sum-gt0) 'At least one axis required.'
    Number $arguments.Ticks 1 $max;Require ($arguments.Ticks -eq [math]::Truncate($arguments.Ticks)) 'Ticks must be integral.'
}
$r=Get-Content -Raw -LiteralPath $Recipe | ConvertFrom-Json -AsHashtable
Shape $r @('schema','name','initial','stages')
Require ($r.schema-eq1 -and $r.name -is [string] -and $r.name.Length -in 1..120 -and $r.stages.Count -in 1..40) 'Invalid mission.'
$i=$r.initial
Shape $i @('world','sun_azimuth','sun_elevation','fractal_seed','gravel_layout_seed','eye_m','target_m')
Require ($i.world-ceq'Mars') 'Initial Mars state required.'
Number $i.sun_azimuth 0 359.99999;Number $i.sun_elevation -90 90
Require ($i.fractal_seed-eq704051 -and $i.gravel_layout_seed-eq321173) 'Unknown scene seeds.'
foreach($vector in @($i.eye_m,$i.target_m)){Require ($vector.Count-eq3) 'XYZ triplet required.';foreach($v in $vector){Number $v -100000 100000}}
Require ((0..2|ForEach-Object {($i.eye_m[$_]-$i.target_m[$_])*($i.eye_m[$_]-$i.target_m[$_])}|Measure-Object -Sum).Sum -gt .000001) 'Zero view axis.'
$names=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($s in $r.stages){
    Shape $s @('name') @('command','hold_seconds','sun','wait','timeout_seconds','checkpoint')
    Require ($s.name -is [string] -and $s.name.Length -in 1..120 -and $names.Add($s.name)) 'Invalid or duplicate stage name.'
    Require (@('command','hold_seconds','sun'|Where-Object {$s.Contains($_)}).Count-eq1) 'Exactly one stage action.'
    if($s.Contains('checkpoint')){Require ($s.checkpoint -is [bool]) 'Checkpoint must be boolean.'}
    if($s.Contains('timeout_seconds')){Number $s.timeout_seconds 1 120}
    if($s.Contains('hold_seconds')){Number $s.hold_seconds 0 15;Require (!$s.Contains('wait')) 'Hold needs no wait.';continue}
    if($s.Contains('sun')){Shape $s.sun @('azimuth','elevation'); Number $s.sun.azimuth 0 359.99999; Number $s.sun.elevation -90 90;Require (!$s.Contains('wait')) 'Sun implies acknowledgement wait.';continue}
    $c=$s.command;Require ($c.Action -is [string]) 'Missing action.'
    $expected=@();$wait=$null
    switch -CaseSensitive ($c.Action){
        'cinema' {$expected=@('Preset');Require ($c.Preset -cin 'jezero-traverse-v1','moon-panorama-v1','rover-sweep-v1') 'Unknown route.';$wait='cinema'}
        'rover-drive' {$expected=@('Forward','Turn','Ticks');Axes $c @('Forward','Turn') 120;$wait='motion'}
        'drone-fly' {$expected=@('Forward','Side','Up','Turn','Ticks');Axes $c @('Forward','Side','Up','Turn') 240;$wait='motion'}
        'drone-traverse' {$expected=@('HeadingDegrees','DistanceM');Number $c.HeadingDegrees 0 359.99999;Number $c.DistanceM 2 10000}
        'status' {if($s.wait-ceq'traverse'){$wait='traverse'}}
        'drone-view' {$expected=@('View');Require ($c.View -cin 'onboard','chase') 'Unknown view.'}
        'drone-land' {$wait='parked'}
        'scope-aim' {$expected=@('HeadingDegrees','PitchDegrees');Number $c.HeadingDegrees 0 359.99999;Number $c.PitchDegrees -85 85}
        'scope-power' {$expected=@('Power');Number $c.Power 6 1000;$wait='optics'}
        'scope-target' {$expected=@('Target');Require ($c.Target -cin 'phobos','deimos','rover','ingenuity') 'Unknown target.'}
        'world' {$expected=@('Target');Require ($c.Target -cin 'mars','phobos','deimos') 'Unknown world.'}
        {$_ -cin 'rover-enter','rover-leave','drone-launch','scope-open','scope-close'} {}
        default {throw "Unknown action $($c.Action)"}
    }
    Shape $c (@('Action')+$expected)
    Require ($s.wait-ceq$wait) "Incorrect wait for $($c.Action)"
}
$plan=[ordered]@{schema=1;name=$r.name;recipe_sha256=(Get-FileHash -LiteralPath $Recipe -Algorithm SHA256).Hash.ToLowerInvariant();stages=$r.stages.Count;frame_status='NOT_MEASURED';mode='PLAN_ONLY'}
if(!$Apply){$plan|ConvertTo-Json;return}
function LocalPath([string]$path,[bool]$directory){
    Require ([IO.Path]::IsPathFullyQualified($path) -and !$path.StartsWith('\\')) 'Absolute local path required.'
    $info=Get-Item -LiteralPath $path
    Require ($info.PSIsContainer-eq$directory -and ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($info.FullName))).DriveType-eq[IO.DriveType]::Fixed) 'Fixed local path required.'
    for($a=$info;$null-ne$a;$a=if($a -is [IO.FileInfo]){$a.Directory}else{$a.Parent}){Require (!$a.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) 'Reparse point refused.'}
    return $info.FullName
}
$Mailbox=LocalPath $Mailbox $true;$ScenePath=LocalPath $ScenePath $false;$EvidenceDirectory=LocalPath $EvidenceDirectory $true
Require ((Split-Path $ScenePath -Parent)-ceq(Split-Path $Mailbox -Parent) -and (Split-Path $ScenePath -Leaf)-ceq'mission.scene.json') 'Use a copied sibling mission.scene.json, not the normal or live scene.'
Require ($EvidenceDirectory-cne$Mailbox -and @(Get-ChildItem -Force -LiteralPath $EvidenceDirectory).Count-eq0) 'Fresh empty evidence directory required.'
$readyPath=LocalPath (Join-Path $Mailbox 'ready.json') $false
Require ((Get-Item -LiteralPath $readyPath).Length-le4096) 'Invalid ready receipt.'
$ready=Get-Content -Raw -LiteralPath $readyPath|ConvertFrom-Json
Require ($ready.scene_config_path-ceq$ScenePath -and $ready.session-match'^[0-9a-f]{32}$') 'Runtime is not the private mission scene.'
Require (!(Test-Path -LiteralPath (Join-Path $Mailbox 'command.json')) -and !(Test-Path -LiteralPath (Join-Path $Mailbox 'receipt.json'))) 'Mission requires a fresh mailbox with no prior commands.'
$send=Join-Path $PSScriptRoot 'Send-SceneCommand.ps1'
$clock=[Diagnostics.Stopwatch]::StartNew();$last=$null;$counter=0;$armed=$false
function SaveJson([string]$file,$obj){$text=$obj|ConvertTo-Json -Depth 12;[IO.File]::WriteAllText((Join-Path $EvidenceDirectory $file),$text,[Text.UTF8Encoding]::new($false))}
function Send($command,[switch]$Cleanup){
    if(!$Cleanup){CheckStop}
    $response=& $send -Mailbox $Mailbox @command -TimeoutSeconds 7 | ConvertFrom-Json
    Require ($response.session-ceq$ready.session -and $response.request_sha256-match'^[0-9a-f]{64}$' -and $response.frame_status-ceq'NOT_MEASURED') 'Invalid runtime receipt.'
    $script:last=$response;$script:counter++
    SaveJson ('receipt-{0:D4}.json'-f$counter) $response
    if(!$Cleanup){Require ($response.status -cin 'APPLIED','OBSERVED') "Action refused: $($response.reason)"}
    return $response
}
function CheckStop {
    Require ($clock.Elapsed.TotalSeconds-lt600) 'Mission exceeded ten minutes.'
    Require (!(Test-Path -LiteralPath (Join-Path $EvidenceDirectory 'stop.request'))) 'Operator stopped mission.'
}
function WaitFor([scriptblock]$condition,[double]$seconds){
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while($true){CheckStop;if(& $condition $last){return};Require ($timer.Elapsed.TotalSeconds-lt$seconds) 'Stage did not finish by deadline.';Start-Sleep -Milliseconds 300;[void](Send @{Action='status'})}
}
function Norm($v){[math]::Sqrt(($v|ForEach-Object {$_*$_}|Measure-Object -Sum).Sum)}
function Delta($a,$b){@(0..2|ForEach-Object {$a[$_]-$b[$_]})}
function SunMatches($a,$e,$state){$null-ne$state.scene -and [math]::Abs($state.scene.sun_azimuth-$a)-lt.0001 -and [math]::Abs($state.scene.sun_elevation-$e)-lt.0001}
function SetSun($a,$e){
    $before=Get-Content -Raw -LiteralPath $ScenePath|ConvertFrom-Json -AsHashtable
    Require ($before.Schema-eq1 -and $before.Sun -is [System.Collections.IDictionary]) 'Only private schema1 Sun config supported.'
    $before.Sun.Azimuth=$a;$before.Sun.Elevation=$e
    $temp=Join-Path (Split-Path $ScenePath -Parent) ('mission-'+[guid]::NewGuid()+'.tmp')
    try{[IO.File]::WriteAllText($temp,($before|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false));[IO.File]::Move($temp,$ScenePath,$true)}finally{if([IO.File]::Exists($temp)){[IO.File]::Delete($temp)}}
}
$plan.mode='APPLY';SaveJson 'plan.json' $plan
try {
    $initial=Send @{Action='status'}
    $delta=Delta $initial.after.eye_m $i.eye_m
    $actual=Delta $initial.after.target_m $initial.after.eye_m;$target=Delta $i.target_m $i.eye_m
    $actual=@($actual|ForEach-Object {$_/(Norm $actual)});$target=@($target|ForEach-Object {$_/(Norm $target)})
    Require ($initial.world-ceq$i.world -and (Norm $delta)-lt.15 -and (Norm (Delta $actual $target))-lt.005 -and (SunMatches $i.sun_azimuth $i.sun_elevation $initial) -and $initial.scene.fractal_seed-eq$i.fractal_seed -and $initial.scene.gravel_layout_seed-eq$i.gravel_layout_seed -and $initial.robots.rover.mode-ceq'PARKED' -and $initial.robots.ingenuity.mode-ceq'PARKED' -and !$initial.scope.active -and $null-eq$initial.cinema) 'Initial scene does not match mission (pose/Sun/seeds/modes). No motion started.'
    $armed=$true;$index=0
    foreach($s in $r.stages){
        CheckStop
        $paused=[Diagnostics.Stopwatch]::StartNew()
        while(Test-Path -LiteralPath (Join-Path $EvidenceDirectory 'pause.request')){CheckStop;Require ($paused.Elapsed.TotalSeconds-lt120) 'Pause exceeded 120 seconds.';Start-Sleep -Milliseconds 300}
        $index++;$timeout=if($s.Contains('timeout_seconds')){$s.timeout_seconds}else{15}
        Write-Host "MISSION $index/$($r.stages.Count): $($s.name)"
        if($s.Contains('hold_seconds')){$hold=[Diagnostics.Stopwatch]::StartNew();while($hold.Elapsed.TotalSeconds-lt$s.hold_seconds){CheckStop;Start-Sleep -Milliseconds 100};[void](Send @{Action='status'})}
        elseif($s.Contains('sun')){
            SetSun $s.sun.azimuth $s.sun.elevation
            [void](Send @{Action='status'})
            WaitFor {param($state) SunMatches $s.sun.azimuth $s.sun.elevation $state} $timeout
        }else{
            [void](Send $s.command)
            switch($s.wait){
                'cinema' {WaitFor {param($state) if($state.cinema.state-cnotin 'RUNNING','COMPLETED'){throw "Cinema $($state.cinema.state)"};$state.cinema.state-ceq'COMPLETED' -and $state.cinema.tick-eq$state.cinema.total_ticks} $timeout}
                'motion' {WaitFor {param($state) $pulse=$state.robots.pulse;if($pulse.state-cnotin 'RUNNING','COMPLETED'){throw "Robot $($pulse.state)"};$pulse.state-ceq'COMPLETED' -and $pulse.tick-eq$pulse.total_ticks} $timeout;Require ($last.robots.pulse.outcome -cin 'HORIZONTAL_MOTION','VERTICAL_MOTION') 'Pulse executed without visible translation.'}
                'traverse' {WaitFor {param($state) $tour=$state.robots.traverse;if($tour.state-cnotin 'RUNNING','COMPLETED'){throw "Scenic traverse $($tour.state)"};$tour.state-ceq'COMPLETED'} $timeout;Require ($last.robots.traverse.remaining_distance_m-lt.31 -and $last.robots.pulse.horizontal_delta_m-gt($last.robots.traverse.planned_distance_m-.31)) 'Scenic route lacks actual displacement evidence.'}
                'parked' {WaitFor {param($state) $state.robots.ingenuity.mode-ceq'PARKED'} $timeout}
                'optics' {WaitFor {param($state) $state.scope.active -and [math]::Abs($state.scope.effective_power-$s.command.Power)-lt.1} $timeout}
            }
            if($s.command.Action-ceq'world'){Require ($last.world -ieq$s.command.Target) 'World transition not confirmed.'}
            if($s.command.Action-ceq'scope-target'){Require ($last.scope.requested_target-ceq$s.command.Target) 'Optical target not confirmed.'}
        }
        SaveJson ('stage-{0:D2}.json'-f$index) @{name=$s.name;receipt_id=$last.id;status='ACKNOWLEDGED';pose_sha256=$last.after_pose_sha256;world=$last.world;world_provenance=$last.world_provenance;observed_utc=[datetimeoffset]::UtcNow.ToString('O');scene=$last.scene;checkpoint=if($s.checkpoint){'CAPTURE_REQUESTED_NOT_MEASURED'}else{'NONE'};frame_status='NOT_MEASURED'}
    }
    SaveJson 'result.json' @{status='COMPLETED';stage_count=$index;frame_status='NOT_MEASURED';recipe_sha256=$plan.recipe_sha256;session=$ready.session}
}catch{
    $reason=$_.Exception.Message
    if($armed){
        if($last.cinema.state-ceq'RUNNING'){try{[void](Send @{Action='stop'} -Cleanup)}catch{}}
        if($last.robots.ingenuity.mode-cne'PARKED' -or $last.robots.rover.mode-ceq'DRIVING'){try{[void](Send @{Action='robot-stop'} -Cleanup)}catch{}}
        if($last.robots.rover.mode-ceq'DRIVING'){try{[void](Send @{Action='rover-leave'} -Cleanup)}catch{}}
        if($last.scope.active){try{[void](Send @{Action='scope-close'} -Cleanup)}catch{}}
    }
    SaveJson 'result.json' @{status='HALTED';reason=$reason;frame_status='NOT_MEASURED';recipe_sha256=$plan.recipe_sha256;session=$ready.session}
    throw $reason
}
Get-Content -Raw -LiteralPath (Join-Path $EvidenceDirectory 'result.json')
