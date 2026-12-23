# The recorder only claims FRAMES_EMITTED. This separate verifier decodes every frame and verifies the encoded stream.
param([Parameter(Mandatory)][string]$CaptureDir)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $CaptureDir).Path
$folder=Join-Path $root 'video-frames'
$final=Join-Path $root 'ingenuity-demo.mp4'
$temp=Join-Path $root 'ingenuity-demo.part.mp4'
$receipt=Join-Path $root 'video-encode-receipt.json'
if((Test-Path $final) -or (Test-Path $temp) -or (Test-Path $receipt)){throw 'Use a new capture directory; no video artifacts are overwritten.'}
function Save-Receipt($data){$data|ConvertTo-Json -Depth 6|Set-Content -LiteralPath $receipt}
Save-Receipt @{status='NOT_MEASURED';reason='verification has not finished'}
try {
    $manifestPath=Join-Path $folder 'manifest.json'
    $m=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
    if($m.Status -ne 'FRAMES_EMITTED' -or $m.Fps -notin 15,30 -or $m.TicksPerSecond -ne 120 -or $m.TicksPerFrame -ne 120/$m.Fps -or $m.LastSimulatedTick -lt 0 -or $m.LastSimulatedTick -gt 3480){throw 'Incomplete or invalid frame manifest.'}
    $n=[int]$m.FrameCount
    if($n -ne [math]::Floor(($m.LastSimulatedTick+120)/$m.TicksPerFrame)+1 -or @($m.Frames).Count -ne $n -or @(Get-ChildItem -LiteralPath $folder -Filter '*.png' -File).Count -ne $n){throw 'Frame count differs from the fixed timeline.'}
    if($m.Width -le 0 -or $m.Height -le 0 -or $m.Width%2 -ne 0 -or $m.Height%2 -ne 0 -or [long]$m.Width*$m.Height -gt 33554432){throw 'Invalid encoded resolution.'}
    $sum=0L
    for($i=0;$i -lt $n;$i++) {
        $f=$m.Frames[$i];$name='frame-{0:D5}.png' -f $i;$tick=$i*$m.TicksPerFrame
        if($f.FrameId -ne $i -or $f.Tick -ne $tick -or $f.File -cne $name -or $f.Held -ne ($tick -gt $m.LastSimulatedTick)){throw "Invalid timeline at frame $i"}
        $path=Join-Path $folder $name
        $item=Get-Item -LiteralPath $path
        if($item.Length -ne $f.Bytes -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $f.Sha256){throw "Frame $i changed or is incomplete"}
        $sum+=$item.Length
    }
    if($sum -ne $m.Bytes -or $sum -gt 2GB){throw 'Frame byte budget or receipt mismatch.'}
    $ffmpeg=(Get-Command ffmpeg -ErrorAction Stop).Source
    $ffprobe=(Get-Command ffprobe -ErrorAction Stop).Source
    # FFmpeg reads and decodes the whole contiguous sequence; errors are fatal, not skipped. No network input.
    & $ffmpeg -n -v error -xerror -err_detect explode -framerate $m.Fps -start_number 0 -i (Join-Path $folder 'frame-%05d.png') -frames:v $n -an -c:v libx264 -crf 20 -pix_fmt yuv420p -movflags +faststart $temp
    if($LASTEXITCODE){throw "FFmpeg failed: $LASTEXITCODE"}
    $raw=& $ffprobe -v error -count_frames -select_streams v:0 -show_entries stream=codec_name,width,height,avg_frame_rate,nb_read_frames -of json $temp
    if($LASTEXITCODE){throw "FFprobe failed: $LASTEXITCODE"}
    $streams=@(($raw -join "`n"|ConvertFrom-Json).streams)
    if($streams.Count -ne 1){throw 'Expected exactly one video stream.'}
    $s=$streams[0];$rate=$s.avg_frame_rate -split '/'
    if($s.codec_name -ne 'h264' -or [int]$s.nb_read_frames -ne $n -or $s.width -ne $m.Width -or $s.height -ne $m.Height -or $rate.Count -ne 2 -or [double]$rate[1] -eq 0 -or [double]$rate[0]/[double]$rate[1] -ne $m.Fps){throw 'Encoded stream does not match the captured sequence.'}
    if(Test-Path -LiteralPath $final){throw 'Final video already exists.'}
    Move-Item -LiteralPath $temp -Destination $final
    Save-Receipt @{status='PASS';file='ingenuity-demo.mp4';frames=$n;fps=$m.Fps;width=$s.width;height=$s.height;duration_seconds=$n/$m.Fps;sha256=(Get-FileHash -LiteralPath $final).Hash;manifest_sha256=(Get-FileHash -LiteralPath $manifestPath).Hash}
    Get-Content -LiteralPath $receipt
} catch {
    Save-Receipt @{status='NOT_MEASURED';reason=$_.Exception.Message}
    throw
}
