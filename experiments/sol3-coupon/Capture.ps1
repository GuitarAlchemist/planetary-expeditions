<#
Hidden captures of the Sol 3 ground coupon, one GPU run at a time, then the receipt. About a minute.
Run it alone: another GPU job would spoil the times. The output folder must be new, under artifacts/.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$OutDir,
    # An executable built from the commit before this mode: its ordinary picture must not change.
    [string]$StockExecutable,
    # The shape mask and the illustrative material, off and on, instead of the three levels.
    [switch]$Shape,
    # The folder with the stereo points: draws the surface from them beside the 1 mm grid, instead of the levels.
    [string]$Stereo,
    # The folder with witness.json for the same surface, copied into the receipt.
    [string]$Witness
)
$ErrorActionPreference = 'Stop'
if (Test-Path $OutDir) { throw "Output folder already exists: $OutDir" }
$OutDir = (New-Item -ItemType Directory $OutDir).FullName

function Invoke-Capture([string]$Name, [string]$Exe, [string[]]$Extra) {
    $folder = (New-Item -ItemType Directory (Join-Path $OutDir $Name)).FullName
    $env:PLANETARY_GPU_TIMES = Join-Path $folder 'gpu.csv'
    try { & $Exe @Extra --hidden --seconds 3 --capture-dir $folder *> (Join-Path $folder 'log.txt') }
    finally { $env:PLANETARY_GPU_TIMES = $null }
    if ($LASTEXITCODE -ne 0) { throw "$Name failed: $(Get-Content (Join-Path $folder 'log.txt') -Raw)" }
}

if ($Stereo) {
    foreach ($view in 'rover', 'close', 'side') {
        $same = @('--coupon', $Source, '--coupon-view', $view)
        Invoke-Capture "$view-grid" $Executable ($same + '--coupon-material')
        Invoke-Capture "$view-stereo" $Executable ($same + '--coupon-material', '--coupon-stereo', $Stereo)
        Invoke-Capture "$view-provenance" $Executable ($same + '--coupon-provenance', '--coupon-stereo', $Stereo)
    }
} elseif ($Shape) {
    foreach ($view in 'rover', 'close') {
        foreach ($step in 1, 2) {
            $same = @('--coupon', $Source, '--coupon-lod', $step, '--coupon-view', $view)
            Invoke-Capture "$view-$step-off" $Executable $same
            Invoke-Capture "$view-$step-on" $Executable ($same + '--coupon-material')
        }
        Invoke-Capture "$view-1-mask" $Executable @('--coupon', $Source, '--coupon-view', $view, '--coupon-mask')
    }
} else {
foreach ($view in 'rover', 'close') {
    foreach ($step in 1, 2, 4) { Invoke-Capture "$view-$step" $Executable @('--coupon', $Source, '--coupon-lod', $step, '--coupon-view', $view) }
}
Invoke-Capture 'provenance-1' $Executable @('--coupon', $Source, '--coupon-provenance')
# The same again in the other order, so drift shows up beside any difference between levels.
foreach ($step in 4, 2, 1) { Invoke-Capture "again-$step" $Executable @('--coupon', $Source, '--coupon-lod', $step) }
}
Invoke-Capture 'stock-now' $Executable @()
if ($StockExecutable) { Invoke-Capture 'stock-before' $StockExecutable @() }

go -C $PSScriptRoot run . -captures $OutDir -exe (Resolve-Path $Executable).Path -source (Resolve-Path $Source).Path "-shape=$Shape" -stereo $Stereo -witnessed $Witness
if ($LASTEXITCODE -ne 0) { throw 'The receipt was not written.' }
