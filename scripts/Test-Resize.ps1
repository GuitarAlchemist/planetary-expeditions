# Resizes, minimizes and restores the app's window, then measures the captured frames.
# The app must be built first. A window shows for a few seconds without taking the focus.
param(
    [string]$App = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.exe'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/resize')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $App)) { throw "Build the app first: $App not found" }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
Get-ChildItem -LiteralPath $OutputDirectory -Filter '*-*.png' | Remove-Item

Add-Type -ReferencedAssemblies System.Drawing.Common, System.Drawing.Primitives, System.Private.Windows.Core, System.Private.Windows.GdiPlus -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class TestWindow
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr w, int command);

    // Sets the drawable size in real pixels, whatever the frame and the display scaling are.
    public static void SetClientSize(IntPtr w, int width, int height)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        GetWindowRect(w, out var outer); GetClientRect(w, out var inner);
        SetWindowPos(w, IntPtr.Zero, 40, 40, width + outer.R - outer.L - inner.R, height + outer.B - outer.T - inner.B, 0x14); // no z-order, no focus
    }

    // The image's size, then the marker post's bounds: left, top, right, bottom. The post is the only orange thing.
    public static int[] Measure(string path)
    {
        using var image = new Bitmap(path);
        int l = int.MaxValue, t = int.MaxValue, r = -1, b = -1;
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                var c = image.GetPixel(x, y);
                if (c.R > 60 && c.R > 1.5 * c.G) { l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x + 1); b = Math.Max(b, y + 1); }
            }
        return new[] { image.Width, image.Height, l, t, r, b };
    }
}
'@

$log = Join-Path $OutputDirectory 'app.log'
$errors = Join-Path $OutputDirectory 'app.err.log'
$scene = Join-Path (Split-Path -Parent $PSScriptRoot) 'scenes/synthetic/hot-reload.json'
$process = Start-Process -FilePath $App -ArgumentList "`"$scene`" --seconds 40 --capture-dir `"$OutputDirectory`"" -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError $errors
$script:seen = 0
function Wait-Capture([string]$Pattern) {
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $lines = @(Get-Content -LiteralPath $log | Where-Object { $_ -match '^(RELOAD|WINDOW) ' })
        for (; $script:seen -lt $lines.Count; $script:seen++) {
            if ($lines[$script:seen] -match "^$Pattern.*; camera (?<camera><[^>]+>); capture (?<path>.+\.png)$") {
                $script:seen++
                return [pscustomobject]@{ Camera = $Matches.camera; Path = $Matches.path }
            }
        }
        if ($process.HasExited) { break }
        Start-Sleep -Milliseconds 50
    }
    throw "No '$Pattern'. App output: $(Get-Content -Raw $log) $(Get-Content -Raw $errors)"
}

$frames = [ordered]@{}
try {
    $frames['start 1280x720'] = Wait-Capture 'RELOAD Applied\(1\)'
    $process.Refresh(); $window = $process.MainWindowHandle
    if ($window -eq [IntPtr]::Zero) { throw 'The app has no visible window' }
    [TestWindow]::SetClientSize($window, 1600, 500); $frames['wide 1600x500'] = Wait-Capture 'WINDOW 1600x500'
    [TestWindow]::SetClientSize($window, 600, 900); $frames['tall 600x900'] = Wait-Capture 'WINDOW 600x900'
    [void][TestWindow]::ShowWindow($window, 7); Start-Sleep -Milliseconds 500   # minimize, leaving the focus alone
    if ($process.HasExited) { throw 'The app stopped when minimized' }
    [void][TestWindow]::ShowWindow($window, 4); $frames['restored 600x900'] = Wait-Capture 'WINDOW 600x900'
    [TestWindow]::SetClientSize($window, 1280, 720); $frames['back 1280x720'] = Wait-Capture 'WINDOW 1280x720'
    # A burst of sizes, as a drag makes, must end on the last one.
    foreach ($step in 1..40) { [TestWindow]::SetClientSize($window, 700 + (13 * $step), 900 - (11 * $step)) }
    $frames['after burst 1220x460'] = Wait-Capture 'WINDOW 1220x460'
    if ($process.HasExited) { throw 'The app stopped during the test' }
    [void]$process.CloseMainWindow()
    if (-not $process.WaitForExit(5000)) { throw 'The app did not close' }
    if ($process.ExitCode -ne 0 -or (Get-Content -Raw $errors)) { throw "Exit code $($process.ExitCode): $(Get-Content -Raw $errors)" }
}
finally {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
}

# With one camera and a constant vertical field of view, everything measured from the image's centre scales with its
# height alone. A stretched projection would change the post's width or place.
$first = $null
foreach ($name in $frames.Keys) {
    $frame = $frames[$name]
    $width, $height, $left, $top, $right, $bottom = [TestWindow]::Measure($frame.Path)
    if ("$($width)x$height" -ne ($name -split ' ')[-1]) { throw "$name captured at $($width)x$height" }
    $post = @((($left - $width / 2) / $height), (($right - $width / 2) / $height), ($top / $height), ($bottom / $height))
    $first ??= @{ Post = $post; Camera = $frame.Camera }
    if ($frame.Camera -ne $first.Camera) { throw "$name moved the camera" }
    $error_ = (0..3 | ForEach-Object { [math]::Abs($post[$_] - $first.Post[$_]) * $height } | Measure-Object -Maximum).Maximum
    if ($error_ -gt 1.5) { throw "$name draws the post $error_ px away from where the camera puts it" }
    Write-Output ('{0,-22} post {1} x {2} px, off by {3:F2} px' -f $name, ($right - $left), ($bottom - $top), $error_)
}
function Get-Hash([string]$Name) { (Get-FileHash -LiteralPath $frames[$Name].Path).Hash }
if ((Get-Hash 'tall 600x900') -ne (Get-Hash 'restored 600x900')) { throw 'Minimizing and restoring changed the image' }
if ((Get-Hash 'start 1280x720') -ne (Get-Hash 'back 1280x720')) { throw 'Resizing back did not give the first image back' }
Write-Output "PASS sizes, projection, camera, minimize and restore. Captures: $OutputDirectory"
