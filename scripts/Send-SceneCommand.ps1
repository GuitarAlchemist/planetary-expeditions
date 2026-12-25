# One command to an explicitly opted-in local Planetary runtime. No desktop input, network or physical device.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Mailbox,
    [Parameter(Mandatory)][ValidateSet('status','look','walk','cinema','stop','rover-enter','rover-drive','rover-leave','drone-launch','drone-fly','drone-traverse','drone-view','drone-land','robot-stop','scope-open','scope-close','scope-aim','scope-power','scope-target','world')][string]$Action,
    [ValidateSet("rover-sweep-v1","jezero-traverse-v1","moon-panorama-v1","jezero-sol91-v1")][string]$Preset,
    [double]$HeadingDegrees,
    [double]$PitchDegrees,
    [double]$Power,
    [double]$DistanceM,
    [ValidateSet("rover","ingenuity","phobos","deimos","mars")][string]$Target,
    [int]$Forward,
    [int]$Right,
    [int]$Side,
    [int]$Up,
    [int]$Turn,
    [ValidateSet("onboard","chase")][string]$View,
    [int]$Ticks,
    [ValidateRange(1,30)][int]$TimeoutSeconds=5
)
$ErrorActionPreference='Stop'
if(![IO.Path]::IsPathFullyQualified($Mailbox) -or $Mailbox.StartsWith('\\')){
    throw 'Mailbox must be an explicit absolute local-disk directory.'
}
$directory=[IO.DirectoryInfo]::new([IO.Path]::GetFullPath($Mailbox))
if(!$directory.Exists -or ([IO.DriveInfo]::new($directory.Root.FullName)).DriveType -ne [IO.DriveType]::Fixed){throw 'Local fixed mailbox directory not found.'}
for($ancestor=$directory;$null -ne $ancestor;$ancestor=$ancestor.Parent){
    if($ancestor.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)){throw 'Reparse point refused.'}
}
$Mailbox=$directory.FullName
function Read-LocalJson([string]$name,[int]$limit) {
    $p=Join-Path $Mailbox $name
    if(![IO.File]::Exists($p)){return $null}
    $info=[IO.FileInfo]::new($p)
    if($info.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)-or $info.Length-gt$limit){throw "Invalid local receipt $name"}
    Get-Content -LiteralPath $p -Raw -Encoding utf8 | ConvertFrom-Json
}
$look= $PSBoundParameters.ContainsKey('HeadingDegrees') -or $PSBoundParameters.ContainsKey('PitchDegrees')
$walk= $PSBoundParameters.ContainsKey('Forward') -or $PSBoundParameters.ContainsKey('Right') -or $PSBoundParameters.ContainsKey('Ticks')
$payload=[ordered]@{schema=1;session='';id=0;action=$Action}
if($Action-ne'drone-traverse'-and$PSBoundParameters.ContainsKey('DistanceM')){throw 'DistanceM only valid for drone-traverse.'}
$robot=$PSBoundParameters.ContainsKey("Side")-or$PSBoundParameters.ContainsKey("Up")-or$PSBoundParameters.ContainsKey("Turn")-or$PSBoundParameters.ContainsKey("View")
$optical=$PSBoundParameters.ContainsKey("Power")-or$PSBoundParameters.ContainsKey("Target")
switch($Action){
    {$_ -in 'status','stop','rover-enter','rover-leave','drone-launch','drone-land','robot-stop','scope-open','scope-close'} {
        if($optical-or$look-or$walk-or$robot-or$PSBoundParameters.ContainsKey('Preset')){throw 'status/stop take no movement fields.'}
    }
    'cinema' {
        if($optical-or$look-or$walk-or$robot-or!$PSBoundParameters.ContainsKey('Preset')){throw 'cinema requires -Preset rover-sweep-v1 or jezero-traverse-v1 and no movement fields.'}
        $payload.preset=$Preset
    }
    'look' {
        if($optical-or$walk-or$robot-or$PSBoundParameters.ContainsKey('Preset')-or!$PSBoundParameters.ContainsKey('HeadingDegrees')-or!$PSBoundParameters.ContainsKey('PitchDegrees')-or
            ![double]::IsFinite($HeadingDegrees)-or![double]::IsFinite($PitchDegrees)-or$HeadingDegrees-lt0-or$HeadingDegrees-ge360-or$PitchDegrees-lt-85-or$PitchDegrees-gt85){
            throw 'look requires heading [0,360) and pitch [-85,85] degrees.'
        }
        $payload.heading_degrees=$HeadingDegrees;$payload.pitch_degrees=$PitchDegrees
    }
    'walk' {
        if($optical-or$look-or$robot-or$PSBoundParameters.ContainsKey('Preset')-or!$PSBoundParameters.ContainsKey('Forward')-or!$PSBoundParameters.ContainsKey('Right')-or!$PSBoundParameters.ContainsKey('Ticks')-or
            $Forward-lt-1-or$Forward-gt1-or$Right-lt-1-or$Right-gt1-or($Forward-eq0-and$Right-eq0)-or$Ticks-lt1-or$Ticks-gt120){
            throw 'walk requires forward/right -1,0,1 (not both zero) and 1-120 fixed 60 Hz ticks.'
        }
        $payload.forward=$Forward;$payload.right=$Right;$payload.ticks=$Ticks
    }
    'rover-drive' {
        if($optical-or$look-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('Right')-or$PSBoundParameters.ContainsKey('Side')-or$PSBoundParameters.ContainsKey('Up')-or$PSBoundParameters.ContainsKey('View')-or
            !$PSBoundParameters.ContainsKey('Forward')-or!$PSBoundParameters.ContainsKey('Turn')-or!$PSBoundParameters.ContainsKey('Ticks')-or$Forward-lt-1-or$Forward-gt1-or$Turn-lt-1-or$Turn-gt1-or($Forward-eq0-and$Turn-eq0)-or$Ticks-lt1-or$Ticks-gt120){throw 'rover-drive requires forward/turn -1,0,1 not both zero and 1-120 ticks.'}
        $payload.forward=$Forward;$payload.turn=$Turn;$payload.ticks=$Ticks
    }
    'drone-fly' {
        if($optical-or$look-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('Right')-or$PSBoundParameters.ContainsKey('View')-or
            !$PSBoundParameters.ContainsKey('Forward')-or!$PSBoundParameters.ContainsKey('Side')-or!$PSBoundParameters.ContainsKey('Up')-or!$PSBoundParameters.ContainsKey('Turn')-or!$PSBoundParameters.ContainsKey('Ticks')-or
            $Forward-lt-1-or$Forward-gt1-or$Side-lt-1-or$Side-gt1-or$Up-lt-1-or$Up-gt1-or$Turn-lt-1-or$Turn-gt1-or($Forward-eq0-and$Side-eq0-and$Up-eq0-and$Turn-eq0)-or$Ticks-lt1-or$Ticks-gt240){throw 'drone-fly requires forward/side/up/turn -1,0,1 not all zero and 1-240 ticks.'}
        $payload.forward=$Forward;$payload.side=$Side;$payload.up=$Up;$payload.turn=$Turn;$payload.ticks=$Ticks
    }
    'drone-traverse' {
        if($walk-or$robot-or$optical-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('PitchDegrees')-or
            !$PSBoundParameters.ContainsKey('HeadingDegrees')-or!$PSBoundParameters.ContainsKey('DistanceM')-or
            ![double]::IsFinite($HeadingDegrees)-or$HeadingDegrees-lt0-or$HeadingDegrees-ge360-or
            ![double]::IsFinite($DistanceM)-or$DistanceM-lt2-or$DistanceM-gt10000){throw 'drone-traverse requires heading [0,360) and requested 2..10000m; route cap 25m, existing radius applies.'}
        $payload.heading_degrees=$HeadingDegrees;$payload.distance_m=$DistanceM
    }
    'drone-view' {
        if($optical-or$look-or$walk-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('Side')-or$PSBoundParameters.ContainsKey('Up')-or$PSBoundParameters.ContainsKey('Turn')-or!$PSBoundParameters.ContainsKey('View')){throw 'drone-view requires -View onboard or chase only.'}
        $payload.view=$View
    }
    'scope-aim' {
        if($walk-or$robot-or$optical-or$PSBoundParameters.ContainsKey('Preset')-or!$PSBoundParameters.ContainsKey('HeadingDegrees')-or!$PSBoundParameters.ContainsKey('PitchDegrees')-or
            ![double]::IsFinite($HeadingDegrees)-or![double]::IsFinite($PitchDegrees)-or$HeadingDegrees-lt0-or$HeadingDegrees-ge360-or$PitchDegrees-lt-89-or$PitchDegrees-gt89){throw 'scope-aim requires heading [0,360) and pitch [-89,89] degrees.'}
        $payload.heading_degrees=$HeadingDegrees;$payload.pitch_degrees=$PitchDegrees
    }
    'scope-power' {
        if($look-or$walk-or$robot-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('Target')-or!$PSBoundParameters.ContainsKey('Power')-or![double]::IsFinite($Power)-or$Power-lt6-or$Power-gt1000){throw 'scope-power requires -Power 6..1000 only.'}
        $payload.power=$Power
    }
    'world' {
        if($look-or$walk-or$robot-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('Power')-or!$PSBoundParameters.ContainsKey('Target')-or$Target -notin 'mars','phobos','deimos'){throw 'world requires -Target mars|phobos|deimos only.'}
        $payload.target=$Target
    }
    'scope-target' {
        if($look-or$walk-or$robot-or$PSBoundParameters.ContainsKey('Preset')-or$PSBoundParameters.ContainsKey('Power')-or!$PSBoundParameters.ContainsKey('Target')-or$Target-eq'mars'){throw 'scope-target requires a known -Target only.'}
        $payload.target=$Target
    }
}
$lock=Join-Path $Mailbox 'writer.lock'
$writer=[IO.File]::Open($lock,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try {
    $ready=Read-LocalJson 'ready.json' 4096
    if($null-eq$ready-or$ready.schema-ne1-or$ready.session-notmatch'^[0-9a-f]{32}$'-or$ready.next_id-ne1){throw 'No valid Planetary mailbox ready receipt.'}
    $receipt=Read-LocalJson 'receipt.json' 16384
    if($null-ne$receipt-and($receipt.schema-ne1-or$receipt.session-cne$ready.session-or$receipt.next_id-lt1-or$receipt.next_id-gt1000000)){throw 'Receipt identity or sequence mismatch.'}
    $command=Join-Path $Mailbox 'command.json'
    if([IO.File]::Exists($command)){
        $info=[IO.FileInfo]::new($command)
        if($info.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)-or$info.Length-gt4096){throw 'Existing command is unsupported; no overwrite.'}
        $existing=(Get-FileHash -LiteralPath $command -Algorithm SHA256).Hash.ToLowerInvariant()
        if($null-eq$receipt-or$receipt.request_sha256-cne$existing){throw 'A command is still awaiting its matching receipt; no overwrite.'}
    }
    $payload.session=$ready.session
    $payload.id=if($null-eq$receipt){1}else{$receipt.next_id}
    $tmp=Join-Path $Mailbox ('command-'+[Guid]::NewGuid().ToString('N')+'.tmp')
    try {
        [IO.File]::WriteAllText($tmp,($payload|ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
        $hash=(Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash.ToLowerInvariant()
        # Windows may transiently deny replacement while the frame thread opens
        # the preceding command. Retry only before publication, with the same
        # pending bytes/ID and unchanged preceding receipt; never resend.
        for($attempt=0;;$attempt++){
            try{[IO.File]::Move($tmp,$command,$true);break}
            catch {
                $cause=$_.Exception.InnerException
                if($attempt-ge9 -or !$([IO.File]::Exists($tmp)) -or
                    ($cause -isnot [IO.IOException] -and $cause -isnot [UnauthorizedAccessException])){throw}
                if([IO.File]::Exists($command)){
                    $unchanged=(Get-FileHash -LiteralPath $command -Algorithm SHA256).Hash.ToLowerInvariant()
                    if($null-eq$receipt -or $receipt.request_sha256-cne$unchanged){throw 'Command changed during pre-publication retry.'}
                }elseif($null-ne$receipt){throw 'Previous command disappeared during retry.'}
                Start-Sleep -Milliseconds 25
            }
        }
    } finally {if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}}
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while($timer.Elapsed.TotalSeconds-lt$TimeoutSeconds){
        $result=Read-LocalJson 'receipt.json' 16384
        if($null-ne$result-and$result.session-ceq$ready.session-and$result.request_sha256-ceq$hash){
            $result|ConvertTo-Json -Depth 8
            return
        }
        Start-Sleep -Milliseconds 100
    }
    throw "No matching receipt by deadline. Do not resend/replace command $($payload.id); inspect the mailbox."
} finally {
    $writer.Dispose()
    [IO.File]::Delete($lock)
}
