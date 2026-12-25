param(
 [Parameter(Mandatory)][string]$Executable,
 [Parameter(Mandatory)][string]$Patch,
 [Parameter(Mandatory)][string]$OutDir,
 [string]$Context,
 [Nullable[int]]$RockSeed
)
# Real Vulkan witness: ONLY run when the coordinator owns the GPU slot.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../scripts/WalkWindow.ps1')
. (Join-Path $PSScriptRoot '../../scripts/HiddenPilotWindow.ps1')
if(Test-Path -LiteralPath $OutDir){throw 'Use a fresh result directory'}
$null=New-Item -ItemType Directory $OutDir
$out=(Resolve-Path -LiteralPath $OutDir).Path
$trace="$out\trace.csv"
$psi=[Diagnostics.ProcessStartInfo]::new((Resolve-Path -LiteralPath $Executable).Path)
$psi.UseShellExecute=$false;$psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true
foreach($key in @($psi.Environment.Keys)){if($key.StartsWith('PLANETARY_')){$psi.Environment.Remove($key)|Out-Null}}
$psi.Environment['PLANETARY_ATMOSPHERE']='1'
$psi.Environment['PLANETARY_SKY_STUDY']='1'
$psi.Environment['PLANETARY_SOLAR_DISC']='1'
$psi.Environment['PLANETARY_MSAA']='2'
foreach($a in @((Join-Path $PSScriptRoot '../jezero-pilot/scenes/sol46-illustration.json'),'--ridge',(Resolve-Path -LiteralPath $Patch).Path,'--hidden','--seconds','40','--trace',$trace,'--capture-dir',$out)){
  $psi.ArgumentList.Add($a)
}
if($Context){$psi.ArgumentList.Add('--ridge-context');$psi.ArgumentList.Add((Resolve-Path -LiteralPath $Context).Path)}
if($null -ne $RockSeed){$psi.ArgumentList.Add('--ridge-rocks');$psi.ArgumentList.Add("$RockSeed")}
$proc=[Diagnostics.Process]::Start($psi)
$stdout=$proc.StandardOutput.ReadToEndAsync();$stderr=$proc.StandardError.ReadToEndAsync()
function Rows {
  $f=[IO.File]::Open($trace,'Open','Read','ReadWrite,Delete');$r=[IO.StreamReader]::new($f)
  try{$lines=$r.ReadToEnd().Split("`n")}finally{$r.Dispose()}
  foreach($line in $lines[1..($lines.Count-2)]){ $c=$line.Trim().Split(',');if($c.Count -eq 8){[pscustomobject]@{X=[float]$c[1];Y=[float]$c[2];Z=[float]$c[3];View=($c[1..6]-join ',')}}}
}
function Pose{@(Rows)[-1]}
function Image([string]$suffix){@(Get-ChildItem -LiteralPath $out -Filter "*-$suffix.png" -File | Sort-Object Name)[-1].FullName}
function Tap([int]$vk,[int]$scan){[WalkWindow]::Key($window,$vk,$scan,$true);Start-Sleep -Milliseconds 80;[WalkWindow]::Key($window,$vk,$scan,$false)}
function WaitShot([int]$count,[string]$suffix){
  $deadline=[DateTime]::UtcNow.AddSeconds(8)
  while(@(Get-ChildItem -LiteralPath $out -Filter "*-$suffix.png").Count -lt $count){
    if($proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "Missing $suffix capture $count"}
    Start-Sleep -Milliseconds 100
  }
  Start-Sleep -Milliseconds 500
  return (Image $suffix)
}
function Check([string]$name,[bool]$ok,[string]$detail){if(!$ok){throw "FAIL $name : $detail"};Write-Output "PASS $name : $detail"}
try {
  $until=[DateTime]::UtcNow.AddSeconds(25)
  do {
    if($proc.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Pilot failed to create a hidden window'}
    Start-Sleep -Milliseconds 200
    $window=[HiddenWindow]::Of($proc.Id)
  } while($window -eq [IntPtr]::Zero -or !(Test-Path -LiteralPath $trace) -or @(Rows).Count -lt 30)
  if([HiddenWindow]::IsWindowVisible($window)){throw 'Refusing visible window'}
  $first=WaitShot 1 'applied';$homePose=Pose
  [WalkWindow]::Key($window,0x57,0x11,$true);Start-Sleep -Seconds 3;[WalkWindow]::Key($window,0x57,0x11,$false)
  Start-Sleep -Milliseconds 300
  Tap 0x71 0x3C # F2
  $second=WaitShot 1 'view';$moved=Pose
  $dist=[math]::Sqrt([math]::Pow($moved.X-$homePose.X,2)+[math]::Pow($moved.Z-$homePose.Z,2))
  Check 'walk moved camera' ($dist -gt 3 -and $dist -lt 15 -and $moved.Y -ne $homePose.Y) "$dist m"
  Check 'walk changed rendered image' ((Get-FileHash $first).Hash -ne (Get-FileHash $second).Hash) 'different'
  Tap 0x52 0x13 # R
  $restored=WaitShot 2 'view';$back=Pose
  Check 'R resets exact six-component pose' ($back.View -eq $homePose.View) $back.View
  Check 'R restores exact PNG' ((Get-FileHash $first).Hash -eq (Get-FileHash $restored).Hash) (Get-FileHash $restored).Hash
  Tap 0x1B 0x01 # Escape asks
  Start-Sleep -Milliseconds 300
  Check 'Escape alone does not exit' (!$proc.HasExited) 'still running'
  Tap 0x0D 0x1C # Enter confirms
  Check 'Escape then Enter exits normally'($proc.WaitForExit(5000) -and $proc.ExitCode -eq 0) 'exit 0'
}finally{
  if(!$proc.HasExited){$proc.Kill()};$proc.WaitForExit()
  [IO.File]::WriteAllText("$out\ridge.log",$stdout.Result+$stderr.Result)
}
