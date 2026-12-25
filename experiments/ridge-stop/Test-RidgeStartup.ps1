param(
 [Parameter(Mandatory)][string]$Executable,
 [Parameter(Mandatory)][string]$Patch,
 [Parameter(Mandatory)][string]$OutDir,
 [string]$Context
)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $OutDir){throw 'Use a fresh result directory'}
$null=New-Item -ItemType Directory $OutDir
$out=(Resolve-Path -LiteralPath $OutDir).Path
$patchPath=(Resolve-Path -LiteralPath $Patch).Path
$exe=(Resolve-Path -LiteralPath $Executable).Path
# Recreate the exact patch but remove its center native sample; rehash to avoid confusing a NoData refusal with a bad file.
$description=Get-Content -LiteralPath $patchPath -Raw | ConvertFrom-Json
$bytes=[IO.File]::ReadAllBytes([IO.Path]::ChangeExtension($patchPath,'.f32'))
$index=[int](($description.rows-1)/2)*$description.columns+[int](($description.columns-1)/2)
[BitConverter]::GetBytes([float]$description.noData).CopyTo($bytes,4*$index)
$hole="$out\no-data.json"
$description.sha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
[IO.File]::WriteAllBytes([IO.Path]::ChangeExtension($hole,'.f32'),$bytes)
$description | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $hole
$scene=Join-Path $PSScriptRoot '../jezero-pilot/scenes/sol46-illustration.json'
function Check([string]$Name,[string[]]$Arguments,[int]$Expected,[string]$Message,[string]$RobotAssets=''){
  $psi=[Diagnostics.ProcessStartInfo]::new($exe)
  $psi.UseShellExecute=$false;$psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true
  foreach($key in @($psi.Environment.Keys)){if($key.StartsWith('PLANETARY_')){$psi.Environment.Remove($key)|Out-Null}}
  if($RobotAssets){$psi.Environment['PLANETARY_ROBOT_ASSETS']=$RobotAssets}
  $psi.ArgumentList.Add($scene)
  foreach($a in $Arguments){$psi.ArgumentList.Add($a)}
  $psi.ArgumentList.Add('--ridge-check')
  $proc=[Diagnostics.Process]::Start($psi)
  $stdout=$proc.StandardOutput.ReadToEndAsync();$stderr=$proc.StandardError.ReadToEndAsync()
  if(!$proc.WaitForExit(10000)){$proc.Kill();throw "FAIL $Name timeout"}
  $log=$stdout.Result+$stderr.Result; $log | Set-Content -LiteralPath "$out\$Name.log"
  if($proc.ExitCode -ne $Expected -or $log -notlike "*$Message*"){throw "FAIL $Name exit=$($proc.ExitCode) $log"}
  Write-Output "PASS $Name exit=$Expected ($Message)"
}
Check 'native' @('--ridge',$patchPath) 0 '3200 native triangles, no window'
Check 'missing-path' @('--ridge',"$out\missing.json") 2 'Cannot start: terrain'
Check 'missing-argument' @('--ridge') 2 'Usage:'
Check 'missing-pad' @('--ridge',$hole) 2 'ridge pad has no native support'
Check 'mixed-near' @('--ridge',$patchPath,'--terrain',$patchPath) 2 'Usage:'
Check 'mixed-distant' @('--ridge',$patchPath,'--distant',$patchPath) 2 'Usage:'
Check 'duplicate' @('--ridge',$patchPath,'--ridge',$patchPath) 2 'Usage:'
Check 'robot' @('--ridge',$patchPath) 2 'incompatible with PLANETARY_ROBOT_ASSETS' 'not-an-actual-asset'

if($Context){
  $contextPath=(Resolve-Path -LiteralPath $Context).Path
  Check 'native-context' @('--ridge',$patchPath,'--ridge-context',$contextPath) 0 '201600 visual-only native triangles, no collision'
  Check 'context-no-patch' @('--ridge-context',$contextPath) 2 'Usage:'
  Check 'context-missing' @('--ridge',$patchPath,'--ridge-context',"$out\absent.json") 2 'Cannot start: terrain'
  Check 'context-as-patch' @('--ridge',$contextPath) 2 'distant scenery is not playable'
  Check 'context-is-patch' @('--ridge',$patchPath,'--ridge-context',$patchPath) 2 'visual-only native posts from the same source'
}

Check 'seeded-rocks' @('--ridge',$patchPath,'--ridge-rocks','704') 0 'unmapped, no collision'
Check 'invalid-rock-seed' @('--ridge',$patchPath,'--ridge-rocks','negative') 2 'Usage:'
Check 'rocks-no-patch' @('--ridge-rocks','704') 2 'Usage:'
Check 'duplicate-rock-seed' @('--ridge',$patchPath,'--ridge-rocks','704','--ridge-rocks','705') 2 'Usage:'
