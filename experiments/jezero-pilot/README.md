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
