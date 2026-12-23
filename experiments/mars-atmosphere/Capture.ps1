# Takes the same views with the atmosphere off and on, under a low and a higher sun, on hidden windows. About 30 seconds.
# The runs with it on leave the older sky switch off: the atmosphere must draw its own sky.
# Two extra runs per view without distant terrain and without a sky show check.go which pixels are far and which are sky.
param(
  [Parameter(Mandatory)][string]$Executable,
  [Parameter(Mandatory)][string]$TerrainCache,
  [string]$ValleyCache, # the same three tiles around Neretva Vallis; without it that view is left out
  [Parameter(Mandatory)][string]$OutDir
)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Executable).Path
$jezero=(Resolve-Path -LiteralPath $TerrainCache).Path; $valley=if($ValleyCache){(Resolve-Path -LiteralPath $ValleyCache).Path}
if ((Test-Path -LiteralPath $OutDir) -and @(Get-ChildItem -LiteralPath $OutDir -Force).Count -gt 0) { throw "Use a new empty capture directory: $OutDir" }
$null=New-Item -Force -ItemType Directory $OutDir; $out=(Resolve-Path -LiteralPath $OutDir).Path
$views=@('sunward','away','ground')+@(if($valley){'valley'})
$views | Set-Content -LiteralPath "$out/required-views.txt"
$runs=foreach($view in $views){
  foreach($sun in 'low','high'){[pscustomobject]@{View=$view;Sun=$sun;Name='off';Air='0';Sky='1';Far=$true};[pscustomobject]@{View=$view;Sun=$sun;Name='on';Air='1';Sky='0';Far=$true}}
  [pscustomobject]@{View=$view;Sun='high';Name='nosky';Air='0';Sky='0';Far=$true}
  [pscustomobject]@{View=$view;Sun='high';Name='nearonly';Air='0';Sky='1';Far=$false}
}
$runs+=[pscustomobject]@{View='sunward';Sun='turned';Name='on';Air='1';Sky='0';Far=$true} # the glow must follow the sun
# Sequential captures: a single GPU owner.
$runs|ForEach-Object -ThrottleLimit 1 -Parallel {
  $r=$_; $id="$($r.View)-$($r.Sun)-$($r.Name)"; $dir="$using:out/runs/$id"; $null=New-Item -Force -ItemType Directory $dir
  $cache=if($r.View -eq 'valley'){$using:valley}else{$using:jezero}
  $start=[Diagnostics.ProcessStartInfo]::new($using:exe); $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
  $argv=@("$using:PSScriptRoot/suns/$($r.Sun).json",'--terrain',"$cache/jezero-landing.json",'--neighbor',"$cache/jezero-landing-south.json",
    '--view',"$using:PSScriptRoot/views/$($r.View).json",'--hidden','--seconds','1.5','--capture-dir',$dir)
  if($r.Far){$argv+=@('--distant',"$cache/jezero-ctx-distant.json")}
  foreach($a in $argv){$start.ArgumentList.Add($a)}
  $start.Environment['PLANETARY_ATMOSPHERE']=$r.Air; $start.Environment['PLANETARY_SKY_STUDY']=$r.Sky
  if (Get-Process PlanetaryExpeditions -ErrorAction SilentlyContinue) { throw "Planetary is already running; GPU reserved" }
  $app=[Diagnostics.Process]::Start($start); $errors=$app.StandardError.ReadToEndAsync(); $said=$app.StandardOutput.ReadToEnd(); $app.WaitForExit()
  [IO.File]::WriteAllText("$dir/run.log",$said+$errors.Result)
  $pictures=@(Get-ChildItem -LiteralPath $dir -Filter '*-neighbor.png')
  if($app.ExitCode -or $pictures.Count -ne 1){throw "$id failed (exit $($app.ExitCode)); see $dir/run.log"}
  Copy-Item -LiteralPath $pictures[0].FullName "$using:out/$id.png"
}
$found=@($runs|Where-Object{Test-Path "$out/$($_.View)-$($_.Sun)-$($_.Name).png"}).Count
if($found -ne $runs.Count){throw "$found of $($runs.Count) pictures"}
"$found pictures in $out"
