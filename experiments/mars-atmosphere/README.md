# Dust haze and the blue glow around a low sun

An opt-in look at Mars's dusty air for Jezero. It is off by default; off, every picture is the same as before, byte for byte.

```powershell
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable $exe -AssetCache $robotAssets -TerrainCache $terrainCache -Atmosphere
```

Without the launcher, set `PLANETARY_ATMOSPHERE=1`. It draws its own sky, so `PLANETARY_SKY_STUDY` is not needed, and it takes the place of the older `PLANETARY_DUST_EXPERIMENT`.

## What it does

- **Haze:** distant ground fades towards the sky behind it. About 4% of its light is lost after 1 km and 37% after 10 km. Ground at the feet does not change.
- **Glow:** the sky turns pale blue around a low sun and stays warm elsewhere. It weakens as the sun climbs, and goes out with the dusk.
- **One sun:** both read the sun's direction from the scene, the same one that casts the shadows. Move the sun and the glow moves.
- **Light and ground stay apart:** the haze is added after the ground is lit. It does not touch the ground's color, slope or shadow.
- **No air on the moons:** Phobos and Deimos are drawn by the shader without it.

The code is [mars-atmosphere.glsl](../../src/PlanetaryExpeditions/shaders/pilot/mars-atmosphere.glsl). It continues the earlier directional twilight prototype, which colored only the sky.

## What it is based on

NASA explains that [fine dust makes the blue near the sun more prominent](https://science.nasa.gov/solar-system/planets/mars/what-does-a-sunrise-sunset-look-like-on-mars/): blue light goes through slightly better, and once scattered it stays closer to the sun's direction, while yellow and red spread over the whole sky.

The page gives no size for the glow, no amount of dust and no sky colors in numbers. These are therefore **assumed**: the optical depth of 0.5, the 11 km scale height, how strongly each color scatters forward, the strength of the glow and the sky colors.

## Check it

```powershell
./experiments/mars-atmosphere/Capture.ps1 -Executable $exe -TerrainCache $terrainCache -ValleyCache $valleyCache -OutDir artifacts/mars-atmosphere/pictures
go run experiments/mars-atmosphere/check.go artifacts/mars-atmosphere/pictures
./experiments/mars-atmosphere/Measure.ps1 -Executable $exe -TerrainCache $terrainCache -OutDir artifacts/mars-atmosphere/gpu
```

`Capture.ps1` takes four views (towards the sun, away from it, the ground close by, and optionally Neretva Vallis) with the sun at 2 and 20 degrees, off and on. `check.go` checks that near ground and labels keep their color, haze grows with distance, the glow sits on the sun and follows it, and the opposite sky stays warm. `Measure.ps1` needs the GPU to itself. The windows are hidden; use a fresh output directory. The declared `required-views.txt` ensures a missing capture is not silently skipped.

On one RTX 5080 at 2560 x 1440, the post-shadow picture pass took 0.649 ms at the median with and without it; the 95th percentile was 0.659 ms with it and 0.655 ms without. The runs differ among themselves by more than that. The GPU was at low clocks, so these numbers compare the two settings and nothing else.

`PLANETARY_GPU_TIMES=<file.csv>` records per-rendered-frame GPU stamps (frame_id, shadow_ms, picture_ms, gpu_ms), where gpu_ms is shadow plus post-shadow picture, not wall-clock or input latency. Final in-flight slots are not sampled. Do not join to image numbers by row position.

## Limits

- No photo was matched, and no color or brightness was calibrated.
- The sun's disc is a separate opt-in, `PLANETARY_SOLAR_DISC=1`: see [the disc experiment](../solar-disc/README.md). There is no lens flare. The glow does not brighten the ground, and hills do not cut shadows through the haze.
- Direct sunlight is not dimmed or tinted by the dust.
- The dusk ends with the sun 12 degrees down, like the existing sky. NASA describes a glow lasting up to two hours, which is longer.
- The haze has the same density at every height. That is fine for ground a few hundred metres high, not for an orbital view.
- Phobos and Deimos seen from Jezero are not dimmed by it.
- Ice clouds are a separate opt-in prototype on top of this sky, `PLANETARY_MARS_CLOUDS=1`: see [the cloud experiment](../mars-clouds/README.md). So is one small dust devil, `PLANETARY_MARS_DUST_DEVIL=1`: see [its page](../mars-dust-devil/README.md).
