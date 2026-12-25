# Jezero geology composition port to the combined demo (HOLD)

Base `a83e160`, geometry and material provenance from `5778a6e`, `4842e4f`,
`6879edc`. The standalone soil mode from `4842e4f` is deliberately not
necessary for the existing robot-enabled demo. New assets are not required.

`PLANETARY_GEOLOGY_POCKETS=1` alone adds the earlier composition to the
already enabled native Jezero robot/local-soil/relief pipeline. It refuses
coupon, measured-sector, ridge, hidden sampled-moon capture, material-probe, mask/ID and
ray-diagnostic launches, as well as missing real font, robot assets or relief
pipeline. With the flag absent the current demo path stays unchanged.

12 staggered pockets between 32 and 80 m from the landing anchor, separated
by 3 m axis corridors, 20 deterministic attempts per pocket. Low broad rock
plates and angular pebbles from the existing Sol4 illustrative family envelope;
not identified or surveyed NASA rocks. Both the native source's unknowns and
steep terrain are excluded. They are genuine mesh geometry, visual only:
no collision changes; do not represent these as obstacles to the rover.

Port specifics: add rocks after all current coarse LOD ranges rather than
before the pebbles, verify every pre-existing non-ground coarse and finer
vertex remains inside the reserved convex disk, and preserve old geometry,
LOD indices, native ground and per-pocket streams exactly. The two current
material fade formulas (camera depth and projected optical footprint) each
retain their original value outside the annulus. Over the annulus only the
new stone material remains. This is a deliberately limited existing ABI,
not a new shader/material ID. No evidence yet about pixel shimmer/aliasing
from keeping macro-rock contrast at distant viewpoints. No change to the
moon, distant CTX mesh, robots or camera.

## CPU receipts on both actual joined HiRISE tiles

Run from the repo root with the same existing demo environment (notably
`PLANETARY_FOREGROUND_ROCKS=1`, `PLANETARY_ROCK_PATCH=sol4`,
`PLANETARY_NATURAL_ROCK_FLANKS=1`, `PLANETARY_NATURAL_COBBLE_FACETS=1`,
`PLANETARY_CLOSE_ROCK_EDGES=1`, `PLANETARY_ROCK_LOOK=1`,
`PLANETARY_LOCAL_SOIL=1`, `PLANETARY_RELIEF_PEBBLES=1`,
`PLANETARY_PEBBLE_SHAPES=families`, existing `PLANETARY_ROBOT_ASSETS`),
using the already local original landing/neighbor files:

    dotnet run --project experiments/walk-camera -c Release -- --geology-integration <landing.json> <southern-neighbor.json>
    dotnet run --project experiments/shader-check -c Release

13 geometry checks PASS with demo flags: exact additive 14,238 vertices,
226 rocks (73 slabs + 153 cobbles), 4,746 triangles, all vertex locations
validated against independent raw-data triangle interpolation. 36 existing
close-detail LOD stones unchanged; all finer ranges only shifted by the insert.
Existing maximum non-ground radius 30.065 m. All 2,000 sampled direct-corridor
native ground contacts remain unchanged. Exact OFF replay digest
`7800fd65f6582e26bea549c46678bfbac4b51c44684aeb57e71d0a8be612a7a0`;
ON `6ff08370b104e58d52f0b7e22d796297979eb07571f377d1db395ff60ad04bcb`.

236 shader checks pass, including both actual compiled fade branches (72
radius/blend samples each; zero max error), mutant restoring ground-colored
rocks detected (1.0 max error), original push ABI preserved. All 22 legacy
SPIR-V SHA256 lines exactly identical before/after. Release app builds; an
invalid flag-enabled synthetic startup exits 2 before GLFW. No GPU used.

The prior representative Sol22 LEGO seed bank is NOT used by this geometry.
It can eventually provide a separate calibrated morphological seed port with
explicit physical scale/support and sampling weights; the current islands use
illustrative artistic populations. Actual ON/OFF raster, temporal stability,
shadows and prospective visual fidelity remain NOT_MEASURED. No promotion.

## Interactive sampled moon compatibility

The original hidden photography prototype refused a moon fixture to avoid
changing its photography smoke path. In the combined renderer the **live**
fixture is an independent sky mesh; a fixture is no longer itself a conflict.
The guard retains the hidden `--capture-dir` sampled-sky exclusion because
that dispatches `RunMoonSkySmoke` plus a timestamp/sun-match gate rather than
the normal beauty demo. Actual lunar destination rendering never uses the
Mars geometry or local soil shader: `DrawMeshes` returns before iterating the
Mars mesh when `DrawMoonDestination` draws its independently uploaded mesh.
`DrawMoonSky` uses independent `moonMesh` and `moonPipeline`, draws before
near/distant terrain and clears depth. `DrawTexturedTerrain` is called only
for the primary Mars mesh and only in the color pass.

CPU repeat with `--geology-moon-compat <actual sky fixture> <measured shapes>`
compares the real NAIF/JPL fixture and two lunar destination stages with the
new flag OFF/ON; the shader witness compares six separate sky/airless SPIR-V
modules byte for byte. No GPU image or new astronomical claim.
Actual Salon 2 twilight fixture (2026-12-23 12:20 UTC) and sampled moon
source files: 839,742 sky vertices and the two body directions exact OFF/ON;
Phobos 919,152 vertices and Deimos 815,949 vertices exact, including paint
range, start camera and sampled ground contacts. Six separate compiled modules
exact OFF/ON; 237 overall shader checks PASS, all 22 prior digest lines
unchanged. The full joined Mars geometry checks repeat the previous exact
OFF/ON digests with the fixture environment set. Release build passes and the
real app refuses hidden sky capture before GLFW (exit 2, no capture folder).
