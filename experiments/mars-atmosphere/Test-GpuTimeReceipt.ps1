# CPU-only mutation controls for the timestamp receipt reader.
$ErrorActionPreference='Stop'
. "$PSScriptRoot/GpuTimeReceipt.ps1"
$temp=Join-Path ([IO.Path]::GetTempPath()) ("planetary-timing-"+[guid]::NewGuid().ToString('N')+'.csv')
$header='frame_id,shadow_ms,picture_ms,gpu_ms'
function Check([string]$name,[string[]]$lines,[bool]$valid) {
    $lines|Set-Content -LiteralPath $temp
    $accepted=$false
    try { $rows=@(Read-GpuTimeRows $temp 0 2); $accepted=($rows.Count -eq 2) } catch { if ($_.Exception.Message -notlike '*NOT_MEASURED*') { throw } }
    if ($accepted -ne $valid) { throw "FAIL $name" }; "PASS $name"
}
try {
    Check 'complete keyed receipt' @($header,'0,0.1,0.2,0.3','1,0.2,0.3,0.5') $true
    Check 'missing middle frame' @($header,'0,0.1,0.2,0.3','2,0.2,0.3,0.5') $false
    Check 'duplicate frame' @($header,'0,0.1,0.2,0.3','0,0.2,0.3,0.5') $false
    Check 'inconsistent total' @($header,'0,0.1,0.2,0.4','1,0.2,0.3,0.5') $false
    Check 'nonfinite sample' @($header,'0,NaN,0.2,0.3','1,0.2,0.3,0.5') $false
    Check 'old schema refused' @('shadow_ms,picture_ms','0.1,0.2','0.2,0.3') $false
    Check 'too few samples' @($header,'0,0.1,0.2,0.3') $false
} finally { if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp} }
