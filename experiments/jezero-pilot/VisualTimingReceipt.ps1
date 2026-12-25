# A submit event is a host queue-submit receipt, not display latency.
. (Join-Path $PSScriptRoot '../mars-atmosphere/GpuTimeReceipt.ps1')

function Read-VisualTimingReceipt([string]$HostCsv, [string]$GpuCsv) {
    $rows = @(Import-Csv -LiteralPath $HostCsv)
    $gpu = @(Read-GpuTimeRows $GpuCsv -WarmupFrames 0 -MinimumFrames 1)
    if (!$rows.Count) { throw 'NOT_MEASURED: no host events' }
    $submits = [Collections.Generic.List[object]]::new()
    $events = [Collections.Generic.List[object]]::new()
    $prior = -1.0
    $mode = 'Configured'
    $pending = $null
    $culture = [Globalization.CultureInfo]::InvariantCulture
    foreach ($row in $rows) {
        $id=0; $time=0.0
        if ($row.PSObject.Properties.Name -notcontains 'frame_id' -or
            $row.PSObject.Properties.Name -notcontains 'kind' -or
            $row.PSObject.Properties.Name -notcontains 'host_ms' -or
            $row.PSObject.Properties.Name -notcontains 'mode' -or
            $row.PSObject.Properties.Name -notcontains 'capture' -or
            ![int]::TryParse($row.frame_id,[ref]$id) -or $id -ne $submits.Count -or
            ![double]::TryParse($row.host_ms,[Globalization.NumberStyles]::Float,$culture,[ref]$time) -or
            ![double]::IsFinite($time) -or $time -lt 0 -or $time -lt $prior -or
            $row.mode -notin @('Configured','Lean','Fast','Custom') -or $row.capture -ne '0') {
            throw "NOT_MEASURED: invalid event, frame mapping, or capture readback at $($row.frame_id)"
        }
        $prior = $time
        if ($row.kind -in @('F9','F4')) {
            if ($null -ne $pending) { throw "NOT_MEASURED: two mode events before submit $id" }
            $mode=$row.mode
            $pending=[pscustomobject]@{FrameId=$id; Kind=$row.kind; HostMs=$time; Mode=$mode}
        } elseif ($row.kind -eq 'Submit') {
            if ($row.mode -ne $mode) { throw "NOT_MEASURED: unobserved mode change at $id" }
            $submits.Add([pscustomobject]@{FrameId=$id; HostMs=$time; Mode=$mode})
            if ($null -ne $pending) { $events.Add($pending); $pending=$null }
        } else { throw "NOT_MEASURED: unknown event kind $($row.kind)" }
    }
    if ($null -ne $pending -or $gpu.Count -gt $submits.Count -or $submits.Count-$gpu.Count -gt 2) {
        throw 'NOT_MEASURED: incomplete host/GPU receipt (only final two fence slots may be absent)'
    }
    $transitions=@(foreach ($event in $events) {
        $i=$event.FrameId
        if ($i -lt 1 -or $i+10 -ge $submits.Count) { throw "NOT_MEASURED: insufficient transition context $i" }
        $gaps=@(for($j=$i+1;$j -le $i+10;$j++){$submits[$j].HostMs-$submits[$j-1].HostMs})
        [pscustomobject]@{
            FrameId=$i; Kind=$event.Kind; Mode=$event.Mode
            EventToSubmitMs=$submits[$i].HostMs-$event.HostMs
            EventFrameGapMs=$submits[$i].HostMs-$submits[$i-1].HostMs
            Next10WorstGapMs=($gaps|Measure-Object -Maximum).Maximum
        }
    })
    # Both sequences were individually validated contiguous, so index is the proven frame ID.
    $joined=@(foreach($row in $gpu){
        if($submits[$row.FrameId].FrameId -ne $row.FrameId){throw 'NOT_MEASURED: frame mismatch'}
        [pscustomobject]@{FrameId=$row.FrameId;Mode=$submits[$row.FrameId].Mode;ShadowMs=$row.ShadowMs;PictureMs=$row.PictureMs;GpuMs=$row.GpuMs}
    })
    [pscustomobject]@{Submits=$submits.Count;MissingTail=$submits.Count-$gpu.Count;Frames=$joined;Transitions=$transitions}
}

function Get-VisualBlocks($Receipt,[string[]]$Expected,[int]$WarmupFrames=120,[int]$BlockFrames=200){
    # Consecutive same-mode blocks are taken from one contiguous segment, never pooled across a transition.
    $segments = [Collections.Generic.List[object]]::new()
    foreach($row in $Receipt.Frames){
        if(!$segments.Count -or $segments[-1].Mode -ne $row.Mode){
            $segments.Add([pscustomobject]@{Mode=$row.Mode;Rows=[Collections.Generic.List[object]]::new()})
        }
        $segments[-1].Rows.Add($row)
    }
    $segmentIndex=0; $offset=$WarmupFrames; $result=@()
    foreach($wanted in $Expected){
        while($segmentIndex -lt $segments.Count -and $segments[$segmentIndex].Mode -ne $wanted){
            $segmentIndex++; $offset=$WarmupFrames
        }
        if($segmentIndex -ge $segments.Count -or $segments[$segmentIndex].Rows.Count -lt $offset+$BlockFrames){
            throw "NOT_MEASURED: insufficient contiguous $wanted frames"
        }
        $block=@($segments[$segmentIndex].Rows.GetRange($offset,$BlockFrames))
        $result+= [pscustomobject]@{Mode=$wanted;First=$block[0].FrameId;Last=$block[-1].FrameId;Count=$block.Count;Rows=$block}
        $offset+=$BlockFrames
    }
    $result
}
