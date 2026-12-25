param([Parameter(Mandatory)][string]$OutDir)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'VisualTimingReceipt.ps1')
if(Test-Path -LiteralPath $OutDir){throw 'Use a fresh receipt directory'}
$null=New-Item -ItemType Directory $OutDir
$hostCsv=Join-Path $OutDir 'host.csv'; $gpuCsv=Join-Path $OutDir 'gpu.csv'
$rows=[Collections.Generic.List[string]]::new()
$rows.Add('frame_id,kind,host_ms,mode,capture')
$times=[Collections.Generic.List[string]]::new()
$times.Add('frame_id,shadow_ms,picture_ms,gpu_ms')
for($i=0;$i -lt 80;$i++){
    $time=if($i -lt 20){$i*16.7}else{19*16.7+67+($i-20)*16.7}
    $mode=if($i -lt 20 -or $i -ge 60){'Configured'}else{'Lean'}
    if($i -eq 20 -or $i -eq 60){$rows.Add("$i,F9,$(($time-7).ToString('R',[Globalization.CultureInfo]::InvariantCulture)),$mode,0")}
    $rows.Add("$i,Submit,$($time.ToString('R',[Globalization.CultureInfo]::InvariantCulture)),$mode,0")
    if($i -lt 78){$times.Add("$i,0.200000,0.800000,1.000000")}
}
Set-Content -LiteralPath $hostCsv -Value $rows; Set-Content -LiteralPath $gpuCsv -Value $times
function Check($name,[bool]$ok){if(!$ok){throw "FAIL $name"}; Write-Output "PASS $name"}
$receipt=Read-VisualTimingReceipt $hostCsv $gpuCsv
Check 'last two fence slots are missing, not zero' ($receipt.Submits -eq 80 -and $receipt.MissingTail -eq 2 -and $receipt.Frames.Count -eq 78)
$event=$receipt.Transitions[0]
Check 'event-aligned 67ms hitch survives otherwise flat frame intervals' ([math]::Abs($event.EventFrameGapMs-67) -lt .00001 -and [math]::Abs($event.EventToSubmitMs-7) -lt .00001 -and [math]::Abs($event.Next10WorstGapMs-16.7) -lt .00001)
$blocks=@(Get-VisualBlocks $receipt @('Configured','Lean','Lean','Configured') 5 10)
Check 'ABBA uses contiguous, disjoint frame IDs after each warmup' (($blocks.First -join ',') -eq '5,25,35,65' -and ($blocks.Last -join ',') -eq '14,34,44,74')
function Reject($name,[string[]]$hostRows,[string[]]$gpuRows){
    $h=Join-Path $OutDir "$name-host.csv";$g=Join-Path $OutDir "$name-gpu.csv"
    Set-Content -LiteralPath $h -Value $hostRows;Set-Content -LiteralPath $g -Value $gpuRows
    try { $null=Read-VisualTimingReceipt $h $g; throw "FAIL $name accepted" }
    catch { if($_.Exception.Message -notlike 'NOT_MEASURED:*'){throw}; Write-Output "PASS $name rejected" }
}
Reject capture @($rows | ForEach-Object {if($_ -like '5,Submit,*'){$_ -replace ',0$',',1'}else{$_}}) $times
Reject frame-mismatch @($rows | ForEach-Object {if($_ -like '5,Submit,*'){$_ -replace '^5,','6,'}else{$_}}) $times
Reject lost-key @($rows | Where-Object {$_ -notlike '20,F9,*'}) $times
Reject long-tail $rows @($times | Select-Object -First 70)
Reject bad-total $rows @($times|ForEach-Object {if($_ -like '4,*'){'4,0.2,0.8,1.2'}else{$_}})
try { $null=Get-VisualBlocks $receipt @('Configured','Lean') 15 100; throw 'FAIL short block accepted' }
catch {if($_.Exception.Message -notlike 'NOT_MEASURED:*'){throw}; Write-Output 'PASS short block rejected'}
