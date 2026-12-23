# Presses the real keys on a hidden window and reads the camera's trace: F6, F7, F8, walking and hopping. About 90 seconds.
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
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class HiddenWindow
{
    delegate bool Each(IntPtr w, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder text, int most);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);

    // The app's window has the expedition's name; GLFW's helper window does not.
    public static IntPtr Of(int process)
    {
        var found = IntPtr.Zero;
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var owner);
            var text = new StringBuilder(200);
            if (owner == process && GetWindowText(w, text, 200) > 0 && text.ToString().StartsWith("Planetary Expeditions")) found = w;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        return found;
    }
}
'@
$null=New-Item -Force -ItemType Directory $OutDir
$out=(Resolve-Path -LiteralPath $OutDir).Path
$cache=(Resolve-Path -LiteralPath $TerrainCache).Path
$keys=@{F6=0x75,0x40;F7=0x76,0x41;F8=0x77,0x42;W=0x57,0x11;R=0x52,0x13;F=0x46,0x21;O=0x4F,0x18;Space=0x20,0x39;Escape=0x1B,0x01}
$script:passed=0

function Test-Pilot([string]$Name,[string]$Shapes,[scriptblock]$Steps){
  $script:trace=Join-Path $out "$Name-trace.csv"; $script:log=Join-Path $out "$Name.log"
  $start=[Diagnostics.ProcessStartInfo]::new((Resolve-Path -LiteralPath $Executable).Path)
  $start.UseShellExecute=$false; $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
  foreach($a in (Join-Path $PSScriptRoot 'scenes/sol46-illustration.json'),'--terrain',"$cache/jezero-landing.json",'--neighbor',"$cache/jezero-landing-south.json",
    '--distant',"$cache/jezero-ctx-distant.json",'--seconds','150','--hidden','--trace',$script:trace,'--capture-dir',$out){$start.ArgumentList.Add($a)}
  $vars=@{PLANETARY_ROBOT_ASSETS=(Resolve-Path -LiteralPath $AssetCache).Path;PLANETARY_ROBOT_VIEW='drone';PLANETARY_MOON_DESTINATIONS='1';PLANETARY_TELESCOPE='1'
    PLANETARY_MARS_TEXTURE=(Resolve-Path -LiteralPath $MarsTexture).Path;PLANETARY_LOCAL_SOIL='1';PLANETARY_SKY_STUDY='1';PLANETARY_ROBOT_HUD='1';PLANETARY_MOON_SHAPES=$Shapes}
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
    if(!$script:app.HasExited){$script:app.Kill()}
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
function Walked($From,$To){[Math]::Sqrt([Math]::Pow($To.X-$From.X,2)+[Math]::Pow($To.Z-$From.Z,2))}
# Hops with W held for part of it, then reads when the eye left the ground and came back.
function Test-Hop([string]$Place,[double]$Theory){
  $from=Now; Send Space; if($Theory -gt 5){Send W 1}
  Start-Sleep -Seconds ($Theory+1)
  $rows=@(Rows|Where-Object T -gt $from.T); $air=@($rows|Where-Object Y -gt $from.Y); $end=$rows[-1]
  if(!$air){throw "FAIL $Place, hop: the eye never rose"}
  $first=@($rows|Where-Object T -lt $air[0].T)[-1]; $last=@($rows|Where-Object T -gt $air[-1].T)[0]
  $high=($air.Y|Measure-Object -Maximum).Maximum-$from.Y; $time=($first ?? $from).T; $time=$last.T-$time
  $slip=($air|ForEach-Object{Walked $from $_}|Measure-Object -Maximum).Maximum
  $places=($air.Place|Select-Object -Unique) -join '+'
  Check "$Place, hop" ($high -gt .095 -and $high -lt .1005 -and [Math]::Abs($time-$Theory) -lt .1 -and $slip -eq 0 -and $end.Y -eq $from.Y) `
    ('{0:F4} m high, down after {1:F2} s (theory {2:F2} s), {3:F3} m sideways, back at the same height' -f $high,$time,$Theory,$slip)
}

Test-Pilot 'moons' (Resolve-Path -LiteralPath $MoonShapes).Path {
  $home0=Now
  Test-Hop 'jezero' .463
  Send W 1; $jezero=Now
  Check 'jezero, W walks' ((Walked $home0 $jezero) -gt 2) ('{0:F2} m' -f (Walked $home0 $jezero))
  foreach($moon in @(,@('F6','Phobos',11.772))+@(,@('F7','Deimos',17.878))){
    $key,$place,$time=$moon
    Send $key; $arrived=Now
    Check "$place, $key arrives" ($arrived.Place -eq $place) "$($arrived.View)"
    Send W 2; $walked=Now
    Check "$place, W walks on the slope" ((Walked $arrived $walked) -gt 5 -and $walked.Y -ne $arrived.Y) ('{0:F2} m, eye {1:F2} m lower' -f (Walked $arrived $walked),($arrived.Y-$walked.Y))
    Test-Hop $place $time
    Send R; $reset=Now
    Check "$place, R returns to its arrival view" ($reset.View -eq $arrived.View) 'exact'
  }
  Send F8; $back=Now
  Check 'F8 restores the Jezero view' ($back.View -eq $jezero.View -and $back.Place -eq '1') "exact: $($back.View)"
  # Space belongs to Ingenuity in flight, and does nothing through the telescope.
  Send O; $scope=Now; Send Space; Start-Sleep -Milliseconds 300
  $heights=@(Rows|Where-Object T -ge $scope.T).Y|Select-Object -Unique
  Check 'telescope, Space does not hop' (@($heights).Count -eq 1) "eye height $heights"
  Send O; Check 'telescope, closing restores the view' ((Now).View -eq $jezero.View) 'exact'
  Send F; Start-Sleep -Seconds 8; $low=Now; Send Space 2; $high=Now
  Check 'in flight, Space climbs' ($high.Y-$low.Y -gt 1) ('{0:F2} m' -f ($high.Y-$low.Y))
  Send F6; Check 'in flight, F6 is refused' ((Now).Place -eq '1') 'still at Jezero'
}
$said=Get-Content (Join-Path $out 'moons.log')
Check 'arrivals are reported' (@($said -match '^OBSERVATION at (phobos|deimos|jezero)').Count -eq 3) (($said -match '^OBSERVATION at') -replace '; looking.*' -join ', ')
Check 'the refusal in flight is reported' (@($said -match 'Land before changing').Count -eq 1) 'one line'

Test-Pilot 'no-shapes' '' {
  $before=Now; Send F6; Send F7; Send F8; $after=Now
  Check 'without the measured shapes, F6 to F8 stay at Jezero' ($after.View -eq $before.View -and $after.Place -eq $before.Place) 'same view'
}
$said=@((Get-Content (Join-Path $out 'no-shapes.log')) -match 'unavailable')
Check 'and say why' ($said.Count -eq 2) $said[0]
Write-Output "$script:passed checks passed"
