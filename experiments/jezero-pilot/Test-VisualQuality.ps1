# Real hidden-window F9 keyboard check; compares captures and camera poses with frozen weather.
# Keys are posted to that window only. The app is closed at the end; nothing else is touched.
param(
  [Parameter(Mandatory)][string]$Executable,
  [Parameter(Mandatory)][string]$AssetCache,
  [Parameter(Mandatory)][string]$TerrainCache,
  [Parameter(Mandatory)][string]$MarsTexture,
  [Parameter(Mandatory)][string]$MoonShapes,
  [Parameter(Mandatory)][string]$OutDir
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../scripts/WalkWindow.ps1')
. (Join-Path $PSScriptRoot '../../scripts/HiddenPilotWindow.ps1')
if (Test-Path -LiteralPath $OutDir) { throw "Use a new output directory; previous evidence must not be overwritten." }
$null=New-Item -ItemType Directory $OutDir
$out=(Resolve-Path -LiteralPath $OutDir).Path
$cache=(Resolve-Path -LiteralPath $TerrainCache).Path
$keys=@{F9=0x78,0x43;F4=0x73,0x3E;F6=0x75,0x40;F7=0x76,0x41;F8=0x77,0x42;Escape=0x1B,0x01;Enter=0x0D,0x1C}
$script:passed=0

function Test-Pilot([string]$Name,[string]$Shapes,[scriptblock]$Steps){
  $script:trace=Join-Path $out "$Name-trace.csv"; $script:log=Join-Path $out "$Name.log"
  $start=[Diagnostics.ProcessStartInfo]::new((Resolve-Path -LiteralPath $Executable).Path)
  $start.UseShellExecute=$false; $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
  foreach($a in (Join-Path $PSScriptRoot 'scenes/sol46-illustration.json'),'--terrain',"$cache/jezero-landing.json",'--neighbor',"$cache/jezero-landing-south.json",
    '--distant',"$cache/jezero-ctx-distant.json",'--seconds','150','--hidden','--trace',$script:trace,'--capture-dir',$out){$start.ArgumentList.Add($a)}
  $vars=@{PLANETARY_ROBOT_ASSETS=(Resolve-Path -LiteralPath $AssetCache).Path;PLANETARY_ROBOT_VIEW='drone';PLANETARY_MOON_DESTINATIONS='1';PLANETARY_TELESCOPE='1'
    PLANETARY_MARS_TEXTURE=(Resolve-Path -LiteralPath $MarsTexture).Path;PLANETARY_LOCAL_SOIL='1';PLANETARY_SKY_STUDY='1';PLANETARY_ROBOT_HUD='1';PLANETARY_MOON_SHAPES=$Shapes;PLANETARY_ATMOSPHERE='1';PLANETARY_MARS_CLOUDS='1';PLANETARY_MARS_DUST_DEVIL='1';PLANETARY_MARS_WEATHER_MOTION='1';PLANETARY_MARS_WEATHER_SECOND='18.5';PLANETARY_MSAA='2';PLANETARY_FLIGHT_INSTANCED='1';PLANETARY_MOON_DESTINATION_SMOKE='0';PLANETARY_DRONE_SMOKE='0'}
  foreach($k in $vars.Keys){$start.Environment[$k]=$vars[$k]}
  $script:app=[Diagnostics.Process]::Start($start)
  $output=$script:app.StandardOutput.ReadToEndAsync(); $errors=$script:app.StandardError.ReadToEndAsync()
  try{
    $until=[DateTime]::UtcNow.AddSeconds(60)
    while(!(Test-Path $script:trace) -or @(Rows).Count -lt 30){if($script:app.HasExited -or [DateTime]::UtcNow -gt $until){throw "${Name}: the app did not start drawing"};Start-Sleep -Milliseconds 250}
    Start-Sleep -Seconds 3 # the neighbor tile joins
    $script:window=[HiddenWindow]::Of($script:app.Id)
    if($script:window -eq [IntPtr]::Zero -or [HiddenWindow]::IsWindowVisible($script:window)){throw "${Name}: no hidden window"}
    & $Steps
  }finally{
    if(!$script:app.HasExited){$script:app.Kill()} # exact child only
    $script:app.WaitForExit()
    [IO.File]::WriteAllText($script:log,$output.Result+$errors.Result)
  }
}
function Rows{
  $file=[IO.File]::Open($script:trace,'Open','Read','ReadWrite,Delete'); $reader=[IO.StreamReader]::new($file)
  try{$lines=$reader.ReadToEnd().Split("`n")}finally{$reader.Dispose()}
  foreach($line in $lines[1..($lines.Count-2)]){$c=$line.Trim().Split(',');[pscustomobject]@{T=[double]$c[0];X=[float]$c[1];Y=[float]$c[2];Z=[float]$c[3];View=($c[1..6] -join ',');Place=$c[7]}}
}
function Now{(Rows|Select-Object -Last 1)}
function Send([string]$Key,[double]$Hold=0.05){
  $vk,$scan=$keys[$Key]
  [WalkWindow]::Key($script:window,$vk,$scan,$true);Start-Sleep -Milliseconds ($Hold*1000);[WalkWindow]::Key($script:window,$vk,$scan,$false);Start-Sleep -Milliseconds 400
}
function Check([string]$Name,[bool]$Ok,[string]$State){if(!$Ok){throw "FAIL ${Name}: $State"};$script:passed++;Write-Output "PASS ${Name}: $State"}


function Shot([string]$Suffix){$p=@(Get-ChildItem -LiteralPath $out -File -Filter "*-$Suffix.png" | Sort-Object Name); if(!$p){throw "No $Suffix capture"}; return $p[-1].FullName}
function Hash([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash}
function CaptureAfter([string]$Key,[string]$Suffix) {
  $prior=@(Get-ChildItem -LiteralPath $out -File -Filter "*-$Suffix.png").Count
  Send $Key
  $deadline=[DateTime]::UtcNow.AddSeconds(20)
  while(@(Get-ChildItem -LiteralPath $out -File -Filter "*-$Suffix.png").Count -le $prior){if($script:app.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "Missing capture for $Key / $Suffix"}; Start-Sleep -Milliseconds 200}
  Start-Sleep -Milliseconds 600
  return (Shot $Suffix)
}
Test-Pilot 'visual' (Resolve-Path -LiteralPath $MoonShapes).Path {
  $homePose=Now; $baseline=Shot 'neighbor'
  $lean=CaptureAfter F9 'view'; $fast=CaptureAfter F9 'view'; $restored=CaptureAfter F9 'view'
  Check 'Jezero camera unchanged across F9' ((Now).View -eq $homePose.View) 'exact 6 components'
  Check 'weather removal changes pixels' ((Hash $lean) -ne (Hash $baseline)) 'different PNG'
  Check 'shadow removal changes pixels' ((Hash $fast) -ne (Hash $lean)) 'different PNG'
  Check 'configured restored byte exactly' ((Hash $restored) -eq (Hash $baseline)) (Hash $restored)
  foreach($destination in @(@('F6','phobos'),@('F7','deimos'))){
    $key,$place=$destination
    $initial=CaptureAfter $key $place; $moon=Now
    Send F9
    $fastMoon=CaptureAfter $key $place
    Send F9
    $restoredMoon=CaptureAfter $key $place
    Check "$place camera unchanged" ((Now).View -eq $moon.View) 'exact 6 components'
    Check "$place shadows switched" ((Hash $initial) -ne (Hash $fastMoon)) 'different PNG'
    Check "$place configured restored byte exactly" ((Hash $initial) -eq (Hash $restoredMoon)) (Hash $restoredMoon)
  }
  $back=CaptureAfter F8 'jezero'
  Check 'F8 returns to Jezero unchanged' ((Now).View -eq $homePose.View -and (Hash $back) -eq (Hash $baseline)) 'exact pose and PNG'
  $manual=CaptureAfter F4 'view'; $manualRestore=CaptureAfter F4 'view'
  Check 'F4 manual shadow override differs from Fast (weather retained)' ((Hash $manual) -ne (Hash $baseline) -and (Hash $manual) -ne (Hash $fast)) 'different PNG'
  Check 'F4 restores configured byte exactly' ((Hash $manualRestore) -eq (Hash $baseline) -and (Now).View -eq $homePose.View) 'exact pose and PNG'
  Send Escape; Send Enter # Escape only asks
  if(!$script:app.WaitForExit(5000) -or $script:app.ExitCode -ne 0){throw 'Pilot did not exit cleanly.'}
}
$lines=@(Get-Content -LiteralPath (Join-Path $out 'visual.log') | Where-Object {$_ -match '^VISUAL '})
$lines | Write-Output
$modes=@($lines | Where-Object {$_ -match '^VISUAL Raster '} | ForEach-Object {($_ -split ' ')[2]})
$expected='Lean,Fast,Configured,Configured,Fast,Fast,Configured,Configured,Configured,Fast,Fast,Configured,Configured,Configured,Custom,Configured'
Check 'F9 cycles through distinct actual modes; F4 custom and restore' (($modes -join ',') -eq $expected) ($modes -join ',')
Write-Output "$script:passed checks passed"
