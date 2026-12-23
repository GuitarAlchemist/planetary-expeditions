# The sun's disc

An opt-in disc of the sun for Jezero, Phobos and Deimos: `PLANETARY_SOLAR_DISC=1`. Unset, empty or `0` draws nothing. Any other value stops the app before a window opens.

**Status 2026-12-23:** compiled shader and actual Vulkan captures checked. See the witness results below.

## What it does

- **Size:** 0.350 degrees wide, the sun at Mars's mean distance of 1.524 AU. The real width varies by about 9% either way over a Martian year.
- **Direction:** read from `LightDepth`, the push constant that shades the ground and casts the shadows. There is no second sun position to keep in step. On the moons that light is the existing illustrative one: no date, no ephemeris.
- **Hidden by solid things:** it is drawn right after the sky, without writing depth. Ground, robots and the Mars globe are drawn later and cover it.
- **Horizon at Jezero:** the part below the level horizon is cut, even where no terrain is loaded. On the moons only the ground hides it.
- **Brightness:** about 107,000 times a white surface in the same sunlight, from the disc's size alone, then cut at white. With the atmosphere on, the dust of `mars-atmosphere.glsl` dims it: still white 2 degrees up, 0.43 of white on the horizon. No glow is added; the glow around the sun belongs to the sky.

It adds one pipeline and one draw of two triangles to the existing pass. No new pass, push constant, texture or package.

Width in the middle of the picture, in pixels:

| Vertical field | 720p | 1080p | 1440p | 2160p |
|---|---:|---:|---:|---:|
| 60 degrees (moons) | 3.81 | 5.71 | 7.61 | 11.42 |
| 57 degrees (drone, onboard) | 4.05 | 6.07 | 8.09 | 12.14 |
| 49 degrees (drone, chase) | 4.82 | 7.23 | 9.64 | 14.46 |
| 45 degrees (Jezero) | 5.30 | 7.96 | 10.61 | 15.91 |
| 38 degrees | 6.38 | 9.57 | 12.76 | 19.14 |
| 4 degrees | 62.92 | 94.37 | 125.83 | 188.75 |

## Check it

On the CPU:

```powershell
dotnet run --project experiments/shader-check
```

This runs the functions of the compiled vertex shader against a separate calculation, and refuses four broken shaders and a light that moved without the disc. The fragment shader is only compiled.

On the GPU, `PLANETARY_SOLAR_DISC_SMOKE=1` replaces the views of the moon destination smoke with 16 of its own: the sun in the open, moved, behind the eye, set, behind Mars and out again. It writes where each disc belongs to `solar-disc-expected.csv`. Take them with the disc off and on, then:

```powershell
go run experiments/solar-disc/check.go <off folder> <on folder>
```

No pixel may change outside the disc, and none at all where the sun is hidden. Views marked `open` need a look. Use existing measured moon caches, `PLANETARY_MOON_DESTINATION_SMOKE=1`, `PLANETARY_SOLAR_DISC_SMOKE=1`, `PLANETARY_MOON_SHAPES=<directory>` and `PLANETARY_MARS_TEXTURE=<Viking RGBA>`. Launch the app with `experiments/mars-atmosphere/suns/high.json --terrain <landing> --neighbor <south> --hidden --seconds 300 --capture-dir <new folder>`, first with disc OFF then ON. The CSV records local sun and camera angles, eye, FOV, actual dimensions and the independent ground-ray witness. `go test experiments/solar-disc/check.go experiments/solar-disc/check_test.go` exercises malformed plans, hidden/visible, one-pixel leak and advisory cases.

## Limits

- Clouds do not dim the disc. Moons seen from Jezero dim nothing either when they are drawn as added light.
- From a height, the real horizon is lower than level: the disc sets up to about a degree early at 500 m.
- Dust dims red, green and blue alike. No color or brightness was calibrated.
- The 16 views do not put the sun behind a hill or a robot at Jezero. That rests on the drawing order.
- Wireframe view leaves the disc out. There is no lens flare.

## Actual RTX 5080 witnesses, 2026-12-23

- OFF is byte-identical to the previous build (`704ec6d`), 18 views without atmosphere and 18 with it.
- First occultation protocol assumed a sun at elevation −10° always hides below an asteroid's horizon. It failed on Phobos and Deimos (16 changed pixels each). The OFF images showed open sky in both cases: the local slopes fall below the horizontal plane. This is a failed test assumption, not an effect brushed away. The new probe uses −40° and independently traces the central ray into the collision ground by at least 0.25m, within 5.00m on Phobos and 4.50m on Deimos.
- Revised actual captures: 13 determinate checks PASS ×3 conditions (no atmosphere, atmosphere, atmosphere+clouds). No pixel changed outside the expected disc. Center error ≤0.19px. Jezero clear disc changes 32 pixels, the moons 16 (720p); the glow stays separate. Moon-ground and Mars-globe full occultation change zero pixels. In each lunar limb example 8 pixels change, an observed partial crescent, not a separately proven fractional occultation. Open three views per condition remain OBSERVED rather than PASS. These are illustrative local sun directions, not a dated sky.
- Projection rejects invalid or vertical test camera, nonfinite shader angle outputs cannot silently pass, and Go rejects wrong/missing/duplicated views, nonfinite dimensions, altered expectations and absent independent near-ground witness. The scope verifies a bounded apparent disc, not calibrated solar photometry or a flare.
Combined branch actual v3: clouds, dust, French real text and lunar regolith enabled, 1× and 2× sample counts. Both OFF/ON sets pass 13 required cases and record 3 OBSERVED limb/open views. Context CSV contains exact eye, solar/look angles, FOV, dimensions and positive independent ground witness; no pixel changes outside expected area. `-SolarDisc` launcher shorthand. Full local CI 413 PASS lines; no shader correctness claim from Rider's alert count. Solar-specific GPU cost remains to be measured.
