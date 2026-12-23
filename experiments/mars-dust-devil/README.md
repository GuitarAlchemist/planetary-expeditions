# Small dust devil prototype

An opt-in, faint column of dust on the measured ground near Perseverance's landing reference. **It is an illustration.** It is not weather, not a live event, and not a replay of a recorded dust devil. It is off by default.

| Setting | Values |
|---|---|
| `PLANETARY_MARS_DUST_DEVIL` | `1` draws it, `probe` marks the pixels it may change, unset or `0` is off. Anything else stops the app. |
| `PLANETARY_MARS_DUST_DEVIL_SECONDS` | The simulated second, from 0 to 21. The default is 10.5. Anything else stops the app. |

The second is fixed for the whole run: no clock moves the column. Use `PLANETARY_ATMOSPHERE=1` with it. Without a sky the background is almost black, and the column looks far too bright.

## Measured, reported and made up

| What | Value | Where it comes from |
|---|---|---|
| Ground height under the foot | HiRISE tile | Measured, read from the loaded tile |
| Speed over the ground | 5.3 m/s | Reported for a real one |
| Most optical depth | 0.12, so 0.887 of the light gets through | Reported for a real one |
| Visible width | 3 m at the ground, 8 m at the top | Chosen inside the 2 to 11 m reported as visible. The roughly 25 m reported is the fitted wind vortex, not the visible dust. |
| Path, height (40 m), turning, rising, bend, wisps, color | | Made up |

The physical values come from the Sol 215 event in the [MEDA article](https://pmc.ncbi.nlm.nih.gov/articles/PMC9747922/) (Table 1, reported speed 5.3 ± 0.3 m/s). [NASA's photojournal](https://science.nasa.gov/photojournal/nasas-perseverance-records-a-martian-dust-devil/) is an illustrative visual reference; it is not the camera or path used here.

**The place is not the event's.** The recorded place, 18.43378510 N, 77.44212095 E, is outside the near tile. The column instead follows a made-up straight line of 111 m: from 154.7 m east and 24.8 m north of the landing reference (second 0) to 135.3 m east and 84.8 m south (second 21). If any part of that line has no ground, the app refuses to start.

## How it is drawn

One upright card, two triangles, turned to face the eye. No ray marching, texture or new dependency.

- **Time and place** are in [DustDevil.cs](../../src/PlanetaryExpeditions/Atmosphere/DustDevil.cs), **shape and dust** in [dust-devil.glsl](../../src/PlanetaryExpeditions/shaders/pilot/dust-devil.glsl). The push block shared with C# does not change: the second and the seed travel in the vertices.
- **Optical depth** falls off as a bell curve from the axis. That is exactly what a straight look through a round column with bell-curve dust gives. Two layers of seeded noise, on the near and far side, make it uneven; they only take dust away.
- **Opacity** is `1 - exp(-optical depth)`, at most 0.113. Below 0.001 nothing is drawn, so those pixels keep their exact bits.
- **Blending** is `dust light x opacity + (1 - opacity) x picture`, in linear light. The dust is darker than the day's horizon and lighter than lit ground.
- **Depth** is tested but not written, after everything solid: ground, rocks and robots in front hide it. It casts no shadow and changes no ground.
- **World, not screen:** the card depends on where the eye is, not on where it looks. The wisps belong to compass directions around the column, so walking around it shows its other sides.
- **Moons:** it is never drawn on Phobos or Deimos. It refuses to start together with the moons in Jezero's sky (`PLANETARY_MOON_FIXTURE`), so nothing is laid over them.

## Check it without a GPU

```powershell
dotnet run --project experiments/shader-check
dotnet run --project experiments/walk-camera -- $terrainCache/jezero-landing.json $terrainCache/jezero-landing-south.json
```

The first runs the compiled shader functions on the CPU against separate calculations, checks both stages' connections with C#, and refuses eight wrong formulas and two moved connections. The second checks the settings, the speed, the refusals and, with the tiles, that the column stands on measured ground in sight of the fixed camera.

Set `PLANETARY_DUST_DEVIL_PREVIEW=<file.png>` for the first to save the opacity at seconds 4, 10.5 and 17. That picture has its contrast raised about nine times. It comes from the CPU and is not evidence of what the app draws.

## Check it on a GPU

**Not run yet.** The prototype was written without access to the GPU. `$exe` is a fresh build, `$base` a build of b3b7212, `$terrainCache` the folder with the three tiles. Start with no other `PLANETARY_*` variable set, and give the GPU to one run at a time.

```powershell
function Shot($exe, $name, $devil, $second) {
  $env:PLANETARY_ATMOSPHERE = '1'
  $env:PLANETARY_MARS_DUST_DEVIL = $devil            # $null removes it
  $env:PLANETARY_MARS_DUST_DEVIL_SECONDS = $second
  & $exe experiments/mars-atmosphere/suns/high.json --terrain "$terrainCache/jezero-landing.json" `
    --neighbor "$terrainCache/jezero-landing-south.json" --distant "$terrainCache/jezero-ctx-distant.json" `
    --view experiments/mars-atmosphere/views/away.json --hidden --seconds 1.5 --capture-dir "artifacts/mars-dust-devil/$name"
  if ($LASTEXITCODE) { throw "$name failed" }
}
Shot $base base  $null  $null
Shot $exe  off   $null  $null
Shot $exe  on4   '1'    '4'
Shot $exe  on4b  '1'    '4'
Shot $exe  on17  '1'    '17'
Shot $exe  probe4  'probe' '4'
Shot $exe  probe17 'probe' '17'
```

Compare the `*-neighbor.png` of each folder with the [render scope comparator](../render-scope/README.md):

| Check | Kind | Expected |
|---|---|---|
| `base` and `off` | exact | Same RGB |
| `on4` and `on4b` | exact | Same RGB |
| `off` and `on4`, diagnostic `probe4` | masked | Changed inside the mask, nothing outside |
| `off` and `on17`, diagnostic `probe17` | masked | The same, further right |

`away.json` opens a 1280 x 720 window. Worked out on the CPU from the real tile, in pixels from the top left:

| Second | Foot | Top | Card to each side | Hidden by the ground in front |
|---|---|---|---|---|
| 4 | 388, 371 | 388, 77 | 64 | lowest 0.6 m, about 4 pixels |
| 17 | 894, 368 | 894, 74 | 64 | lowest 1.5 m, about 11 pixels |

The dust is narrower than its card. A mask that reaches well below the foot means the depth test does not work. The change on screen should be at most about 7 of 255 on lit ground and 4 on the horizon.

**Robots.** Repeat OFF, ON and probe with a robot between the camera and the column. The robot's pixels must not change.

**Moons.** Run `Launch-JezeroPilot.ps1 -Mode Destinations -Atmosphere -Hidden -CaptureDir <new folder>` with its usual caches, once with `PLANETARY_MARS_DUST_DEVIL` unset and once with `1`. Every `phobos*` and `deimos*` picture must be the same in both, and `jezero-returned` must equal `jezero-before` within each run.

## Limits

- A flat card has no volume. It fades out between 20 and 10 m from the eye, and from high above it gets thin instead of showing a ring.
- It meets the ground in a line, without the dust skirt or the track of a real one.
- It has no shadow, is not shaded by hills, and the haze is not added in front of it (about 0.6% at this distance).
- The light is even over the column and does not depend on the direction to the sun, only on its height.
- One second per run. Nothing moves on screen; a sequence needs one run per second.
- Actual GPU captures validate a narrow scoped composition; the faint result is not a calibrated weather or realism claim.

## Witnesses on RTX 5080 (2026-12-23)

- Seven real 720p runs: older baseline and new OFF exactly equal; 4 s ON exact repeat; 4 s/17 s both stay inside their diagnostic masks (7,648/7,685 changed pixels, zero outside). The actual beauty is very faint: median changed channel 1 and max 3 display levels. It is deliberately not a default effect.
- Independent robot occlusion: use `high.json`, provisional eye ENU (-8,-3.65,0.4) and axis (0.99875,0.05,0), 2560x1440 view input (1280x720 output), second 4, atmosphere/local soil and baked robot assets on, HUD/heli off, `--no-shadows`, `--hidden`. Capture `01-applied.png` for five runs with rover OFF/ON and dust OFF/ON/probe, keeping the camera fixed. Rover pixel mask from OFF/OFF vs ON/OFF independently overlaps 7,991 unoccluded probe pixels; zero changed robot pixels under effect or probe, 1,701 changed outside. An earlier camera at 1.5 m gave zero overlap, so it was correctly NOT_MEASURED. The reusable `render-scope` occlusion comparator keeps the two witnesses separate.
- Destinations with atmosphere, clouds, low moon sun and regolith: 16 lunar PNGs byte-identical OFF/ON; Jezero before/return exact within each run.
- 1440p alternating OFF/ON/ON/OFF, 423 timestamped frames each. GPU p50 0.932992 / 0.935584 / 0.935552 / 0.933184 ms; p95 0.936000 / 0.939680 / 0.938048 / 0.936000 ms. The measured difference is small; no interactive FPS or high-resolution weather claim.
- ShaderCheck refuses a nonfinite dust light mutant as well as the original formula/interface mutations. Resource disposal destroys the pipeline even if upload failed.
Launcher shorthand: `-Atmosphere -DustDevil -DustDevilSecond 4` (optional, illustrative, stationary sample). The launcher rejects this switch without atmosphere or in telescope mode. Existing direct environment-variable probes remain available for the harness.
