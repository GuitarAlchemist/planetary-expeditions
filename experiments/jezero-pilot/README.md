# Jezero pilot (optional)
The standard Jezero scene remains independent of these caches. This pilot combines measured HiRISE/CTX elevation with illustrative robot placement, flight, materials and sky. The moons' selectable viewpoints do not reconstruct historical sites or assume a calibrated camera/exposure. Never add downloads, baked asset binaries, or captures to Git.

## Run with existing caches
From repository root (PowerShell), build the project as usual, then use the integrated executable, existing pilot asset directory and existing terrain cache:
```powershell
pwsh -File experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable $exe -AssetCache $robotAssets -TerrainCache $terrainCache -Mode Drone
```
`$robotAssets` is the original pilot's `assets` directory or a rebuilt cache. `$terrainCache` is the distant-terrain experiment's `data/cache` directory containing `jezero-landing.json`, `jezero-landing-south.json`, `jezero-ctx-distant.json`, and their referenced float rasters. Leave the existing caches in place; the launcher reads them by explicit argument.
## Visit the moons and look back at Mars

With .NET Release built and the existing terrain/robot caches above, prepare the additional assets (existing Go and Python 3, no additional packages):

```powershell
$shapes = & ./experiments/jezero-pilot/Get-MoonShapes.ps1 -CacheDir data/cache/jezero-pilot/moons
$mars = & ./experiments/jezero-pilot/Get-MarsTexture.ps1 -CacheDir data/cache/jezero-pilot/mars
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable $exe -AssetCache $robotAssets -TerrainCache $terrainCache -Mode Destinations -MarsTexture $mars -MoonShapes $shapes
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable $exe -AssetCache $robotAssets -TerrainCache $terrainCache -Mode Telescope -Moon phobos -MoonShapes $shapes
```

- **Destinations:** F6 visits Phobos, F7 visits Deimos, F8 returns to Jezero as it was left. You stand on the [measured shape](MEASURED-MOONS.md#standing-on-them) of each moon, walk as at Jezero and hop with Space. The place is illustrative, not a landing site. The globe, mapped with the [NASA Viking/USGS Mars mosaic](https://science.nasa.gov/3d-resources/mars/), has its real apparent size but not its real direction or orientation. Without the measured shapes, F6 and F7 say so and stay at Jezero.
- **Telescope:** choose `-Moon phobos` or `-Moon deimos`. O toggles the view and the mouse wheel changes magnification (up to 1000×). The selected fixture determines apparent size, direction and phase at Jezero; the silhouette comes from the [measured lunar meshes](MEASURED-MOONS.md). The body orientation is illustrative, not a solved ephemeris.
- **Replay:** append `-Hidden -Seconds 12 -CaptureDir artifacts/jezero-pilot` for a short diagnostic. No GPU validation runs on standard CI; it compiles the optional shader variants and runs CPU checks. Generated assets are excluded from the public repository.

## Explore the scene

Hold **Tab**, point at a card, and release to choose. **Orbit** and **Sweep**
frame the parked rover; **Escape** returns to the preceding view. See
[wheel controls and tests](EXPLORATION.md).

With `-Mode Destinations`, add `-SceneReflections` for scene-aware reflections on
parked Ingenuity (this mode does not fly), and `-Sol4View` to open at a wider
study camera aimed at the rocks. Both switches are optional; the default
flight and telescope entry points are unchanged. See the
[reflection experiment](REFLECTIONS.md) for limits.

Add `-Atmosphere` for dust haze over distant ground and a bluish glow around a low sun.
It is optional and never applies on the moons. See the [Mars atmosphere study](../mars-atmosphere/README.md).

Add `-Msaa 2` for smoother outlines of rocks, robots and hills. It is off by default, and the app refuses to
start if the GPU cannot do it. See the [MSAA experiment](../msaa-check/README.md) for checks and limits.

## Sol 4 foreground study

Add `-Sol4Rocks` to the Jezero pilot launcher to enable a small deterministic
patch of low fractured slabs, angular stones and clustered gravel. The patch is
inspired by Mastcam-Z, not a map of surveyed rocks. It does not alter measured
terrain or collision. The best view is toward the southwest near the landing
site; some of the patch is outside the default robot framing. Leave the switch
off for the existing baseline. Fixed-camera GPU tests confirmed the result; the
cost and temporal stability during movement have not been measured.

## Rebuild optional assets locally
```powershell
$robotAssets = 'data/cache/jezero-pilot/assets'
pwsh -File experiments/jezero-pilot/Get-RobotSources.ps1 -AssetCache $robotAssets
pwsh -File experiments/jezero-pilot/Bake-Robots.ps1 -AssetCache $robotAssets -Blender $blenderExecutable
```
The downloader verifies both SHA-256 values before promoting files into the cache. Use `-SeedCache` to copy-and-verify already-downloaded originals without network. The bake runs offline using an existing Blender. For additional textures or HUD, supply `-WithMaterials` or `-WithHud` plus an existing Python executable with Pillow (and NumPy for materials); the scripts do not install anything. HUD recipe uses installed Windows Segoe UI font files and does not redistribute them. Missing baked content may reduce visual fidelity; an existing complete pilot cache is preferred for comparing screenshots. Baked materials are illustrative, not NASA-calibrated imagery.

## Credits
- [Perseverance](https://science.nasa.gov/3d-resources/mars-2020-perseverance-rover/): NASA/Jet Propulsion Laboratory.
- [Ingenuity](https://science.nasa.gov/3d-resources/ingenuity-mars-helicopter/): NASA/Brian E. Kumanchik.
- Robot staging inspired by [NASA's WATSON selfie](https://science.nasa.gov/photojournal/perseverances-selfie-with-ingenuity/); not a reconstruction. NASA assets are fetched separately; respect [NASA media guidelines](https://www.nasa.gov/nasa-brand-center/images-and-media/). Existing BRUTAL and third-party notices remain in the parent project.


**Deimos ground shading experiment:** set `PLANETARY_DEIMOS_SMOOTH_NORMALS=1` to replace the coarse survey facet's lighting slope with a field interpolated from its measured vertices near the starting site. The crater/soil gradient stays; no positions, collision heights, triangle order or material colours change. This does not round the real mesh horizon or change Phobos. Off by default. CPU witnesses: `dotnet run --project experiments/walk-camera -c Release -- --deimos-normals` (synthetic); append the measured moon shapes cache directory for Thomas/Viking.

Actual RTX 5080 low-Sun (`12°`, azimuth `100°`) A/B on one identical DLL SHA-256 `AFB0ABEEFEB6000EAB4F4C6EF280C87BD7C6095E0364F0DA9988AB8C7CDF6C5B`. Two independent fixed 10×10 pixel patches on either side of the source facet seam (x600/680, y430) have RGB mean-distance 27.14 → 0.92 levels, about 96.6% lower. All 10 Phobos/Jezero views byte-identical. Terrain shape and collision are not changed; the visible slope and some shading detail remain, and this is not a NASA-calibrated ground realism score. The 14 CPU controls include actual Thomas/Viking geometry with two seeds. GPU timing not measured for this prototype yet.


### Experimental instanced visual flight (OFF by default)

Set `$env:PLANETARY_FLIGHT_INSTANCED='1'` before launching `-Mode Drone` or `-Mode Destinations` with the normal robot assets. Do not enable this option for production until a controlled Vulkan A/B has passed. The CPU flight controller, input/physics, camera and parked PBR exhibit are unchanged. The diagnostic fixed-fictional `HelicopterMesh` capture path and OFF path remain unchanged.

Three local mesh streams (body/legs, top and bottom rotor) are uploaded once. At each rendered frame the CPU samples one virtual flight state. After the renderer waits for that frame slot's own fence, it writes just three 16-byte position/angle records to coherent, persistent buffers; subsequent color and shadow draws use the same records and GLSL placement function. Static helicopter drawing is suppressed once a flight pose exists, including after landing. No device-wide wait, buffer recreation, or transformed vertex uploads are used by the instanced flight pose path. Other features/captures may still synchronize the device.

The new renderer samples the two opposing visual rotor angles at a nominal 2537 rpm (NASA early-flight setpoint, [NASA Ingenuity analysis](https://science.nasa.gov/blog/what-were-learning-about-ingenuitys-flight-control-and-aerodynamic-performance/)). This is an illustrative animation rate, not a physical flight model. With two blades, the visual pattern repeats at 84.57 Hz; even a correct angular rate can look reversed, slow, or stationary at ordinary frame rates. The local rotor motion-blur/coverage approximation needs a separate measured visual experiment. No global camera blur has been added.

CPU gates: `dotnet run --project experiments/demo-dsl -c Release` (3,000 transform witnesses and 600 per-frame state samples; actual CPU flight path), `dotnet run --project experiments/shader-check -c Release` (both flight vertex interfaces and pose-location mutation checked). Next GPU gate: identical initial parked frame OFF/ON, low and high sun, same fixed flight recipe and non-rotor mesh mask; test shadow/body alignment, landing, wireframe and re-entry to both moons. Hold rotor blur for a separate comparison. Measure full interactive frame p95/p99 and GPU pass timings with no captures or competing workloads; no performance result follows merely from the smaller updates.

### Optional deterministic weather motion (prototype)

Add `-WeatherMotion -Atmosphere -Clouds -DustDevil` to an existing visible Jezero launcher invocation.
High-altitude clouds slowly advect at an assumed ~15 m/s. The existing blue haze and shell sunlight geometry do not move with the pattern.
The small dust column passes on the existing illustrative, terrain-validated path at 5.3 m/s, from scene second 8 to 29,
then repeats every 150 s with a two-second smooth fade in and out. No particle emitter, no moving rocks, no weather on the moons.
The timing, dimensions and wind are illustrative, not a live or historical meteorological record. NASA references for qualitative
appearance: [Curiosity Views Twilight Clouds](https://science.nasa.gov/photojournal/curiosity-views-twilight-clouds/) and
[Dusty Differences Between Mars and Earth](https://science.nasa.gov/earth/earth-observatory/dusty-differences-between-mars-and-earth-149926/).

For replay, add `-WeatherSecond 18.5`; hidden/capture runs require a fixed second instead of measuring wall time.
Do not combine this with `-DustDevilSecond` (the older static snapshot path still works independently).
The mode is deliberately opt-in. Movement uses only the existing cloud sky and dust veil passes; no shader push block expansion,
no mesh replacement in the frame loop. Dust suppresses itself if the sampled terrain is unavailable.
The weather clock is supplied by the scene, independent of flight simulation. Visual realism, temporal stability and GPU cost are not
yet measured; CPU shader checks do not certify these.

### Live raster quality (F9)

F9 cycles only the loaded raster resources, with the window title and console
showing the resulting mode and the actual state of its effects:

- Configured: the launch settings, no new effects are allocated.
- Lean: hide optional ice clouds and dust devil (if loaded), preserve the blue
  atmospheric tint and cast shadows.
- Fast: additionally stop drawing cast shadows. The shadow map still clears,
  and its receivers still shade facing slopes.
- F4 remains the separate cast-shadow debugging toggle; the title reports
  Custom if it differs from the chosen preset. F3 remains wireframe debug.

The mode list skips redundant states for missing resources and on airless
moons. The mode is not a validated performance ranking. There is no live
MSAA switch: its framebuffer images, attachments, render pass and pipelines
have a fixed sample count, selected at launch with -Msaa 1/2. Likewise the
atmosphere shader variant is compiled at startup. No ray tracing or DLSS
button is presented because those paths do not exist here; the existing
device creates only VK_KHR_swapchain.
The F9 hotkey is a Planetary prototype, not a claim of exact Delta binding.

Real references inspected: Observatory's learn commit 89abc5f,
quality.gd (automatic six-level ladder; shadows go late; fixed
--quality=N on launch; F5 is catalogue refresh, not quality);
the Delta demo in learn@e5b150ac describes Max out as path tracing + DLSS
Ray Reconstruction in brickyard, whose source was not found locally.
No Delta shortcut was inferred. This prototype uses one fixed raster
selection state, not a separate menu or an adaptive FPS controller.

### Interactive raster quality QA (Windows)

Use `Test-VisualQuality.ps1` with the same executable, asset cache, terrain cache,
Mars texture and moon shapes as `Test-MoonGround.ps1` and a fresh `-OutDir`.
It posts real F9/F4 keys only to its own hidden GLFW window, freezes the weather,
and verifies the six camera-pose components, changes when weather/shadows are
removed, exact restoration on Jezero and both moons, and F4 custom-mode recovery.
It is a correctness check with PNG readbacks, not a performance test.

### Raster-quality timing (Windows, opt-in)

`Measure-VisualQuality.ps1` uses the real hidden window with freeze-frame
weather, no PNG readbacks, and exact frame-ID joins between the existing GPU
timestamps and an opt-in `PLANETARY_VISUAL_TIMES` host event/submit stream.
It runs A/A then ABBA/BAAB of Configured and Lean, with 120-frame warmup and
200-frame contiguous blocks. A host event-to-queue-submit interval is not
display latency. Fast is traversed, not settled/timed in this comparison.
Missing final fenced slots are unmeasured, never zero. Run
`Test-VisualTimingReceipt.ps1 -OutDir <fresh-directory>` for the synthetic
negative cases. Use a quiet machine, no parallel GPU workload or captures.
See `VISUAL-TIMING-RECEIPT.md` for measured pilot results.

Use `-Compare Fast` to measure the shadow-disabled mode instead of Lean.
The scripts validate the actual complete key-event sequence; do not infer
mode from the planned order if the receipt disagrees.
