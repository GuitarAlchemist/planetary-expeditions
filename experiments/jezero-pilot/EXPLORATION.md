# Jezero exploration wheel

With the existing robot pilot running (see [README](README.md)):

- **Mouse wheel up** while grounded on Jezero opens the telescope immediately.
  Inside the telescope, both scroll directions control the existing optical
  zoom; **O** or **Escape** returns to the exact prior walking pose.
- **Mouse wheel down** (or any vertical scroll on a moon) opens the radial
  exploration wheel. Hold **Tab**, aim and release to select, or tap Tab with
  a neutral selection to latch the menu. Once open, the pointer chooses a
  sector, or scroll steps through sectors and click selects. Escape and a
  second Tab cancel. The visible inner disc is neutral and loss of window
  focus cancels without selecting.
- On a moon, the radial choices are **Jezero** and the other available moon.
  The wheel cannot open in flight or during a hop. Flight controls are unchanged.

Walking input pauses while the wheel is open. Available actions depend on the
scene and installed pilot assets.

- **Walk** restores the original walking pose.
- **Orbit** circles Perseverance where it now stands, while **Sweep** takes a low
  side-to-side shot facing it. Escape returns to the exact previous eye and
  aim without closing the app. The render settings are not changed.
- **Scope**, **Phobos**, **Deimos**, and **Drone** dispatch to the existing
  scene actions. Direct **O**, **F6–F8**, and **F** remain available.
- The menu does not open inside the telescope or during virtual flight. It is a desktop keyboard/mouse prototype, not a touch menu.
- **Space** hops 0.1 m straight up while walking, at Jezero and on the moons.
  Only the time changes with gravity: 0.46 s on Mars (3.73 m/s²), 11.8 s on
  Phobos (0.005773) and 17.9 s on Deimos (0.002503). There is no steering in
  the air. In flight, Space still makes Ingenuity climb. The wheel, the
  telescope and the drone wait until the hop has landed.

## Drive Perseverance

**G** while walking starts to drive the virtual rover, and **G** or **Escape**
returns to the exact walking view. The rover stays where you leave it.

| Key | Action |
|---|---|
| W, S or up, down | Drive forward, back, 0.5 m/s |
| A, D or left, right | Turn left, right, 20 degrees a second, also on the spot |
| Right mouse button, held | Look around the rover |

Letters go by their place on the keyboard: on AZERTY, use Z, Q, S, D.

The rover stops, and the window's title says why, before ground without data,
before ground where a wheel would hang more than 8 cm (the parked rover's own
limit), on slopes over 25 degrees and 2.6 m from the helicopter. The speed is
illustrative, about ten times the real rover's. The wheels do not spin or steer,
and drawn rocks do not stop it. The drone still keeps away from where the rover
was parked first, not from where it is now.

**Escape** ends one mode at a time: menu, shot, moon, telescope, drone, rover.
While walking it only asks, in the window's title: **Enter** within 5 seconds
quits, a second Escape or any other key does not. The window's close button
works as before.

## Limits of the shots

Cinematic paths use the same measured ground lookup as walking. Missing
terrain cancels the shot. The four line samples help with local clearance;
they do not prove continuous collision avoidance, foreground rock occlusion,
or photo registration.

## Replay

CPU: `dotnet run --project experiments/explore-check`. With the robot assets and
a terrain tile, `dotnet run --project experiments/walk-camera -- --rover <assets folder> <jezero-landing.json>`
drives the real wheels over the real ground.

GPU: set `PLANETARY_EXPLORE_SMOKE=1`, run the existing robot pilot scene with
`--hidden --capture-dir <directory>`, and compare `explore-0-walk.png` and
`explore-4-restored.png`. The smoke also records the wheel, orbit and sweep.
It calls the same selection handlers and draws actual Vulkan frames; it does
not simulate native input events. The menu uses the existing screen-space
labels and FreeType text, and adds no assets, shader code, or dependency.

### Telescope close-ups

`-TelescopeReplay` draws nine fixed close-ups with the live telescope's optics, to compare two builds: the highest
`-Sol4Rocks` cobble, the soil between the pebbles, and the front of the parked rover, each at 12x, 71.5x and 1000x.

```powershell
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable $exe -AssetCache $robotAssets -TerrainCache $terrainCache -Mode Drone -Sol4Rocks -ReliefPebbles -VariedPebbles -Hidden -Seconds 120 -CaptureDir artifacts/telescope-replay/a -TelescopeReplay
```

It writes `telescope-<nn>-<aim>-<zoom>.png` and `poses.csv`: the exact pose and field of view, and which surface the
centre of the picture shows at what distance. Two builds are comparable if the columns from `name` to `lookZ` are equal;
`surfaceMetres` and `fieldHeightMetres` may change with the geometry. The app refuses to draw, with exit code 2, if an
aim shows another surface, for instance without the rocks. It uses the GPU: close other instances first.

- The station is where the robot staging view stands, not where a screenshot was taken. The player's camera is not read.
- The rover aim points at the middle of its body, so the picture shows whatever hardware is in front of it.
- At 1000x a picture is about 5 mm high. A flat facet or plain soil there can be correct: judge shapes at 12x and 71.5x.

CPU: `dotnet run --project experiments/walk-camera -c Release -- --telescope-replay [<robot assets folder> <jezero-landing.json>]`.
Without the two caches, a slope and a box stand in for the terrain and the rover.

## Observatory reference and deliberate differences

Source actually inspected: [learn, commit 89abc5f, curio_wheel.gd](https://github.com/GuitarAlchemist/learn/blob/89abc5f076b05ba968d597960006753554f23ebc/code/observatory/project/scripts/curio_wheel.gd),
on branch claude/observatory-rtx-0.3.2. The radial geometry uses its outer ratio
(0.36 landscape / 0.44 portrait), inner/outer ratio 0.44, 0.025 rad angular gaps,
12 segments per arc and lacquer/gilt palette. Planetary draws opaque
sectors and real text instead of copied icons, dimming, time dilation or
Godot's animations, because its current overlay is an opaque label pipeline.

The matching commit of [telescope.gd](https://github.com/GuitarAlchemist/learn/blob/89abc5f076b05ba968d597960006753554f23ebc/code/observatory/project/scripts/telescope.gd)
uses O to enter and scroll to zoom when active. Planetary intentionally adds
scroll-up entry from walking as Stef requested; it does not also apply the
entering scroll event as an extra zoom step. This prototype does not claim
pixel identity or GPU-verified parity with Observatory.

### Moving rover / virtual flight integration

In an ordinary supported Jezero terrain, driving Perseverance leaves it in
the new position when G or Escape returns to walking. Ingenuity's exclusion
zone is refreshed from that position on each subsequent takeoff, including
both direct F and the exploration wheel. A too-close or invalid rover
position refuses takeoff. Rover and flight modes remain mutually exclusive,
so the exclusion center does not move during that virtual flight. The
bundled scripted replay preserves its original positions if the rover has
not moved. This is not a continuous collision proof or a hardware control
system.

Rover driving is intentionally unavailable in the stereo-sector mode:
the coarse wheel and footprint samples are insufficient for the measured
sector's millimetre holes. Walking there continues to use the existing
point-foot swept contact. Neither implementation claims arbitrary mesh
body collision.

Use the CPU experiments in demo-dsl, explore-check and walk-camera --rover
to reproduce the control transitions and the local support witness. GPU
rendering and actual interactive input still require separate validation.

### Extended telescope comparison for the original Ingenuity solar panel

Set the existing replay environment value to `closeup-robots-v1` instead of
`closeup-v1` in the isolated hidden capture process. The original nine
rock/ground/rover shots are unchanged (same names, optical direction,
power, eye and first-hit triangle/distance). The extended preset appends:

- `10-ingenuity-solar-modest` (12x, nearby fixed station);
- `11-ingenuity-solar-high` (71.5256x, exactly the same station and aim).

For the local full-scene A/B launcher, use separately owned output dirs,
the same default robot view (`drone`), terrain/rock flags, Sun, weather
clock, resolution/MSAA, and `PLANETARY_FLIGHT_INSTANCED=1`. Keep
`PLANETARY_ROBOT_MATERIALS=scene-env` fixed in both variants; change only
`PLANETARY_INGENUITY_FLIGHT_PBR` between 0 and 1. The direct app arguments
are the existing hidden telescope replay arguments with no `--view` or
`--sector`. The original `-TelescopeReplay` launcher switch still selects
the nine-shot preset. Verify `poses.csv` exact equality before comparing
images. No automatic GPU run is part of this change.

CPU ray checks use the actual parked mesh, not an aim inferred from the
rendered image. The layer-7 source UV stream must match the hit triangle
position and normal on all three vertices; missing helicopter or absent
source material is a refusal. With current local NASA assets and Jezero
terrain, both center rays hit the same original chopper_sp triangle
(first vertex 5430, 2.965 m); a sparse 5x5 grid gives 32% panel hits at 12x
and 100% at 71.5x. The grid is a coverage witness, not full pixel evidence.

With PBR enabled while parked, the renderer skips the original
vertex-colour helicopter in its colour pass and draws the source-material
exhibit once; shadows still use the original geometry. The telescope
replay takes no flight steps. A real GPU comparison is needed to verify
actual texture visibility and absence of rendering artifacts.
