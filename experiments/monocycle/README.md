# Fictional civilian Mars monowheel — procedural visual prototype

An original civilian exploration concept, not an asset from a game, actual NASA rover,
or feasible vehicle design. No imported assets, textures, armament, real-time controls,
or physical gyro/traction/energy/gravity simulation. A 2.96m outer-diameter annular
wheel (0.54m max width), independent upright pressure capsule, metallic rails, ceramic
panels, opaque blue glossy canopy proxy, civil indicator lamps and sparse near-ground
visual dust. The capsule is held upright kinematically; a real dynamic model could
later take the planet's `Stage.Gravity` (present Jezero stage value 3.73 m/s²; not
used to simulate the vehicle). No claim of physical operation at 3.71m/s².

## Opt-in and capture

`PLANETARY_MONOCYCLE=1` starts only in a normal anchored live Jezero scene with
known gentle native terrain. The placement tries deterministic short loops in front
of the opening camera, keeping distance from the parked source actors. Motion is
fixed-tick (60Hz, 720 ticks per loop), 2.5m loop radius; ground-profile clearance is
checked before animation, wheel phase follows accumulated center distance / radius,
not a repeating texture. The mesh is uploaded once per run, pose transforms are
passed through the existing push ABI, and wheel/cabin share the same pose in color
and shadow. Unknown or steep ground refuses the loop. Moving actors are not physically
simulated, and no robot-robot collision model is claimed. Dust is a sparse, low proxy
only where the sampled wake's ground is supported; no weather or ballistic model.

`PLANETARY_MONOCYCLE_CAPTURE=1` additionally opens **one explicit hidden capture**
with the same flag and ordinary terrain, new empty `--capture-dir`, no other replays,
fixed tick 180 and a three-quarter close camera 6.7m away. It writes
`monocycle-concept.png` and exits before the regular frame loop. It checks success
of the actual draw and file but is not executed in CPU tests. Previous hidden/NASA
captures do not enable the object even if the ordinary interactive flag was inherited.

Example (PowerShell; use explicit source paths and only on the free GPU):

```powershell
$env:PLANETARY_MONOCYCLE='1'
$env:PLANETARY_MONOCYCLE_CAPTURE='1'
$env:PLANETARY_ATMOSPHERE='1'
$env:PLANETARY_GRAIN_EXPERIMENT='1'
$env:PLANETARY_REAL_TEXT='1'
& $exe ./experiments/monocycle/capture.scene.json --terrain $landing --view $currentIllustrativeView --hidden --capture-dir $newEmptyDirectory
```

No new external transport, GPU background process, or auto-launch. The dedicated shader
uses standard GGX direct response, Fresnel, same shadow lookup, explicit linear base,
metallic and roughness factors generated from one C# palette; neutral synthetic isotropic
fill stays rotation-invariant. The canopy is shaded glossy opaque, not refraction or
transmission. Lamps emit color only, not light. No HDR environment measurement,
calibrated reflectance, photorealism or performance claim. Wireframe suppresses the
concept in both color and shadow rather than display material IDs as terrain colors.

## CPU evidence before review (no GPU)

```powershell
dotnet run --project experiments/walk-camera -c Release -- --monocycle-check $landing $neighbor $robotAssets $currentIllustrativeView
dotnet run --project experiments/shader-check -c Release
dotnet build src/PlanetaryExpeditions -c Release
```

The independent contact oracle tests actual transformed wheel vertices at sampled
poses, including a full loop on flat and existing HiRISE terrain, not just the
planner's contact samples. Baseline known December private scene artifact:
actual joined native loop 15.73m / 12s; max penetration ≈5.4mm, max positive clearance
≈0.6mm across 121 poses; low proxy dust admitted at 16/121 poses. Unknown, steep and
parked actor intrusion negative controls. The exact scene and camera remain an
illustrative viewpoint. CPU check covers annular fit, normal validity and winding,
fixed camera repeatability, native mesh color/shadow binding and material contract.

Integration seams: four small files in the existing scene pipeline: `Program.cs`
startup opt-in (plus a fixed hidden capture before its frame loop and a time update),
`VulkanRenderer.cs` two calls for DrawMeshes/Dispose, `PilotShaderSources.cs` one
shader compiler function, `VulkanRenderer.Monocycle.cs` isolated drawing/lifecycle.
`Exploration/Monocycle/` holds standalone concept/route; `monocycle.frag` is separate.
CPU checks and project includes are isolated. Existing other actors are untouched.

## Optional Blender-authored premium concept

Blender 5.2.2 headless script `build_blender.py` writes editable
`monocycle-details.blend` and deterministic triangle-soup `monocycle-details.bin`.
No external assets. The original 2.96m wheel and upright cabin remain intact;
beveled segmented shoulder shoes, rim fasteners, guide roller sleeves, fairings,
service hatches, vents, narrow marker lights, sensors, sill rails, graphite ceramic,
satin titanium and restrained copper trim provide a premium cruiser visual direction.
The .blend contains editable base envelopes for context and a hidden separate
interior design collection with seat and panoramic unpowered display concept.
The display is not a functional video texture; actual cockpit feed belongs to the
separate gameplay prototype. Opaque tinted canopy is still a proxy, not transparent glass.

Enable by pointing to the original local export file, in addition to the existing flags:

```powershell
$env:PLANETARY_MONOCYCLE_BLENDER_DETAILS=(Resolve-Path ./experiments/monocycle/monocycle-details.bin).Path
```

Without this variable, original mesh and palette remain unchanged. Loader validates
magic, bounded count, finite normalized normals, materials, winding and radial/width
bounds, then appends geometry (no implicit external file discovery). Original wheel
contact/dust and route are kept. Actual expanded mesh: 51,456 wheel, 20,984 cabin,
576 dust triangles. Same contact oracle measured flat max air 0.78mm, joined terrain
max penetration 5.4mm and positive clearance 0.6mm. CPU build passed; visual and
performance judgements still await a single controlled GPU capture by the owner.

Do not enable both deterministic fictional robot and monocycle capture flags at once;
the CLI rejects this before opening a renderer. Live exhibit flags remain independent.
No robot-robot collision model claimed.

### Faceted cruiser redesign (MONOLOD2)

The next visual candidate replaces the rounded cabin entirely with an original
faceted satin-titanium/graphite passenger pod, sloping opaque glazing, separate
roof, body hatches, forward nav camera optics, thin civil lights, copper pinstripe,
stationary carrier braces and bearings. A wide angular tread carcass, staggered
96 chamfered tread shoes, machined rim, copper annulus and dark bore rail surround
the original exact rolling geometry. This design was inspired by an original
locally generated concept-image board; no source image was copied as a texture or
mesh and no third-party assets are present.

`build_cruiser.py` generates `monocycle-cruiser.blend` and `monocycle-cruiser.bin`.
The .blend contains an editable hidden interior design reference, including a
panoramic unpowered display enclosure. Functional cockpit feedback must come from
the gameplay implementation; glass and nav optics are opaque material proxies.
Select this variant by the same opt-in asset variable, pointing at the new file:

```powershell
$env:PLANETARY_MONOCYCLE_BLENDER_DETAILS=(Resolve-Path ./experiments/monocycle/monocycle-cruiser.bin).Path
```

The original `MONOLOD1` detail variant remains supported, and ordinary mode is
unchanged. `MONOLOD2` retains the exact stock wheel triangle prefix and dust,
replaces the cabin, then independently validates radial, axial and PBR material
bounds before upload. No route or pilot movement change. No additional physical
dynamics, lighting calibration or transparent transmission is claimed.

CPU evidence: 43,008 total wheel triangles (including the original 6,720),
8,620 new cabin triangles, 576 unchanged dust triangles. The first wide-tread
iteration raised native penetration to 18.1mm; tapering the tread shoulder
restored the actual contact oracle to baseline 5.4mm penetration / 0.6mm
clearance across all 121 sampled native poses. Flat contact unchanged 0.78mm
max air; cabin radial bound 0.8992m versus bore 1.010m. Fourteen CPU checks
passed; Release application and walk-check builds both passed. No GPU capture
or dynamic/physical engineering claim was made.

### Character redesign / Mars-oriented material coupon (MONOLOD3)

Select `monocycle-character.bin` with the same explicit asset variable.
`build_character.py` and editable `monocycle-character.blend` author a more
assertive faceted pod: starboard shaped deep radiator surround with visible
steel vanes, asymmetrical protective port hatch, broad copper slashes, alloy
nose, wide continuous warm-white/amber civil strip, chrome fasteners, graphite
roof guards and strengthened copper rim. 43,008 total wheel and 12,096 cabin
triangles; coordinate, pilot and contact contracts are unchanged.

Materials are original procedural illustrative values, not measured alloy BRDFs.
The solid segmented airless traction shoe is an invented resilient alloy concept,
not a terrestrial pneumatic tyre, NiTi qualification, NASA part, or copied spring
patent. NASA's actual aluminium/titanium Perseverance wheels and experimental
non-pneumatic alloy tire are engineering inspiration only:
https://www.jpl.nasa.gov/news/nasas-perseverance-mars-rover-gets-its-wheels-and-air-brakes/
https://www.nasa.gov/technology/nasa-sets-sights-on-mars-terrain-with-revolutionary-tire-tech/

V3 uses distinguishable polished chrome in small hardware, satin titanium,
brushed steel, copper, matte graphite, and carbon-composite panel weave. A dark
coating is illustrative, not a claim of graphene composition or unique graphene
appearance. No generated external textures or ComfyUI assets. Blender material
roles are editable; the runtime shader adds separated spatial base-colour, roughness,
conductor dust coverage (bounded at 7.5 percent) and micro-normal proxy signals,
with derivative fading for brush, weave and airless tread abrasion. These are
procedural surface fields, not photograph-derived PBR maps or measured scratch
geometry. Light bands emit colour only, not light cast onto the environment.

The dedicated character colour pass transports local world-up using the three
otherwise-unused shared push floats; vertex ABI and shadow pass stay unchanged,
and original frame constants are restored. Analytic bounded sky/ground reflected
radiance follows world-up through wheel rotation; this is not sampled atmosphere
HDR or calibrated IBL. Ordinary and V1/V2 SPIR-V matched the archived pre-V3
shader exactly in two binary checks. CPU tested 180 rotating world-up poses,
202 SPIR-V conductor coverage samples, bounded environmental reflection and
roughness convergence. Geometry 16 checks passed; baseline contact 5.4mm native
penetration / 0.6mm clearance unchanged, 0.78mm flat air. No GPU or physical
vehicle validation performed.

## Dedicated virtual pilot (opt-in)

With the prior concept flag, add `PLANETARY_MONOCYCLE_PILOT=1` to start a
separate **Monocycle Pilot** session on the original native landing tile.
No normal walk/drone/rover/mailbox/Cast event handlers are installed; parked
NASA actors can render if their original assets are explicitly supplied.
M enters/exits, W/Z or Up drives forward, S/Down reverses, A/Q or Left and
D/Right steer, V toggles cockpit/chase, Escape exits the pilot then closes.
Focus loss clears input and brakes. Fixed 60 Hz ticks, no long stall jump,
forward 4 m/s, reverse 1.5 m/s, acceleration 2 m/s²; illustrative upright
kinematics, not real vehicle design or traction/energy/balance/gravity physics.
The Martian 3.71 m/s² value is displayed for context only.

The cockpit is a **live Vulkan perspective feed** from a forward external lens
whose pose is transformed with the vehicle. A screen bezel and true-font HUD
show speed and heading. The centre of the screen is the actual 3D environment
as the driver moves and turns; not a texture, photograph, pre-rendered film,
transparent physical canopy, or render-to-texture inside the cabin. The original
vehicle still casts its shadow; its visible mesh is suppressed in cockpit.
V shows the vehicle again in a chase view (forward lens fallback if no known
ground under chase camera). Tire contact uses existing native ground witness
samples and parked actor 3m keepout; unknown/steep ground refuses each proposed
increment. This is not collision with every decorative pebble or distant backdrop.

Hidden visual witness: explicitly add `PLANETARY_MONOCYCLE_PILOT_CAPTURE=1`, use
`--hidden --capture-dir <new empty folder>`, and do **not** set the original
`PLANETARY_MONOCYCLE_CAPTURE`. The sequence enters, drives 45 deterministic
ticks (with steering), changes view, parks, and exits after five exact captures.
It requires original native Jezero and rejects simultaneous other replays.
The CPU check exercises the same input model and actual native tire vertices;
GPU capture has to be run separately.

    dotnet run --project experiments/walk-camera -c Release -- --monocycle-pilot-check <landing.json> <robot-assets> <view.json>

CPU evidence: 15 checks passed on canonical native landing fixture, 45 driven
ticks moved 0.575m, independent actual wheel vertices max penetration 2.2mm
and max bottom clearance 0.7mm; HUD 25,704 vertices at 640x360 through 1920x1080.
No claim of full physical support between finite contact witnesses. No GPU
test was run by the implementation agent.

### Camera-local cabin trim

The forward feed now has a dashboard inspired by the concept board: perspective-
projected 3D roof, raked graphite/titanium pillars, warm accent strips,
armrest silhouettes and three lower instruments. The live aperture remains the
same direct Vulkan forward-camera render, **not** render-to-texture; the cabin
trim is conceptual seat-camera-relative metre-space geometry projected through
the feed's 58° perspective and composited on the fence-owned HUD. It is not an
exact geometric reconstruction of the exterior capsule. The lower local map
samples native Ground only (13 x 9, 2m spacing, north up, dark unknown cells),
recentered by 1m travel buckets; no invented terrain or route. Motion, wheel
contact and keepout policies remain unchanged.

Independent CPU tests raster-sample the four silhouette facets for all six
aspect ratios, reject the original strip-order mutation, and test the whole
aperture against every emitted triangle with known/unknown map data. Visual
verification still requires the explicit hidden capture; no GPU in CPU checks.

### Deterministic locomotion film

Set the existing hidden pilot flags plus `PLANETARY_MONOCYCLE_PILOT_FILM=chase`
(or `cockpit` for the same separately captured motion). Use a new empty
capture directory, ordinary native landing terrain and the validated
illustrative view; no original monocycle capture/replay flags. It writes exactly
120 `frame-0000.png` … `frame-0119.png` images, 15fps with four 60Hz input ticks
per frame (frame 0 before movement), native ground-preflighted acceleration,
gentle turn, braking and a stopped hold. No interpolated motion or music.
The input profile is selected from eight fixed candidates; unsupported native
ground or chase position refuses the film, never substitutes extrapolated ground.
Each successful PNG is bound by SHA256 to a tick/pose/speed row in
`frames.jsonl`; `film-complete.json` exists only after all 120 captures and
confirmed stop. The frame sequence is ready for an external silent video mux.

CPU on canonical native fixture: turn direction -1, throttle 210 ticks, turn
60–107 ticks, max 4m/s, 14.009m total; 81 of 120 frames moving, independent
rendered tire vertices max penetration 5.2mm and float 0.8mm. Final tick 476
with speed zero; repeated state and camera exactly identical. Negative control
refuses a ground boundary too narrow for any of the eight programs.

### High-tech instrument panel V2

The same direct forward scene now sits above a single chamfered graphite console
with restrained titanium/copper trim: a speed arc and needle bound to actual
signed virtual velocity, a wrap-safe heading tape, signed travelled-wheel
distance, and the actual virtual camera elevation indicator (world-up view,
no fabricated roll or vehicle dynamics). A perspective local DTM display
triangulates only complete four-sample cells; missing samples never create a
surface. It displays the true sample elevation range Δh; relative vertical
scale is adjusted only to fit the instrument, not a metric slope reconstruction.
The lens, terrain contact and 120-frame motion sequence are unchanged.

English is default; use `PLANETARY_REAL_TEXT=1` and
`PLANETARY_TEXT_LANG=fr` for French cockpit captions. True font glyphs, 6
aspect ratios, full aperture, complete/unknown DTM topology, compass wrap,
speed scale and actual camera pitch are covered by CPU checks; no GPU was
launched by the implementation agent. Reuse the existing hidden cockpit
five-image witness or 120-frame cockpit film flags for the visual comparison.

### Experimental offroad mode: bounded native-ground motocross

Set `PLANETARY_MONOCYCLE_OFFROAD=1` in the existing dedicated pilot. Ordinary
pilot and its 4 m/s cap, input/receipt schema and old capture remain unchanged.
WASD/ZQSD/arrows control the virtual monowheel with 9 m/s forward cap
(32.4 km/h), 4 m/s² acceleration and speed-reduced yaw rate; reverse is still
1.5 m/s. **Space** requests exactly one jump. It needs positive speed >=4.5 m/s,
no concurrent steering, measured terrain/actor support for its entire bounded
flight and a descending acceptable landing; unknown terrain, a wall, an
actor or unavailable landing refuses the jump. This is fictional game motion,
not a real vehicle dynamics/engineering/traction/balance simulation.

On launch, constant horizontal speed/heading is preserved over a simple
vertical ballistic trajectory `y(t) = y(0) + 2.4*t - 3.71*t*t/2` in metres,
seconds and nominal Mars gravity. (3.71 m/s² was previously context only.)
Contacts at each full and half 60Hz tick, the existing tire footprint, 3 m
actor keepout, bounded support/grade and forward camera support all must be
known. The 120-tick maximum is a hard preflight bound. The cabin remains
upright, the wheel spins continuously, and the procedural ground wake is
hidden while airborne. Landing can make a bounded sub-tick vertical correction
(max 9 cm, descending only); no horizontal teleport or invented ground.
Focus/exit while airborne is queued until the preflighted landing, not a
midair freeze or snap to the terrain. A changed/unknown support is fail-closed
at the last valid pose. This is not exact continuous collision with every
rendered decorative pebble; independent emitted wheel-vertex samples below
quantify the error rather than claiming zero penetration.

CPU validation, same native Jezero landing tile, same authored dune-camera
fixture as the ordinary 14.009 m film, same robot exclusion anchors:

| Witness | Legacy | Offroad |
|---|---:|---:|
| Maximum speed | 4.00 m/s | 9.00 m/s |
| 120-frame travel | 14.009 m | 38.260 m |
| Airborne frames | 0 | 20 |
| Maximum tire penetration (sampled mesh vertices) | 5.2 mm | 5.6 mm |
| Grounded bottom gap (max) | 0.8 mm | 0.7 mm |
| Airborne bottom clearance (max) | — | 0.811 m |
| Native sampled relief range | not compared | 0.419 m |
| Final state | tick 476, stopped | tick 476, landed and stopped |

Independent flat ballistic oracle: 77 airborne ticks, maximum rise 0.776 m,
maximum position error 1.97 µm, maximum tick displacement 0.155 m. Analytical
convex hill is a separate **synthetic test**, not the live Jezero terrain:
23 airborne frames, 0.649 m ground variation and 1.197 m maximum bottom gap.
Wall, missing ground, actor and standing-jump negatives refuse the launch.
No artificial hill is inserted into the native demo.

To reproduce CPU-only plan and receipt:

```powershell
dotnet run --project experiments/walk-camera -c Release -- --monocycle-offroad-check <landing.json> <robot-assets> <view.json> <fresh-output-dir>
```

`planned-frames.jsonl` is a deterministic set of 120 native pose/camera rows,
not PNGs, marked `NOT_MEASURED`. `plan.json` includes the selected input
profile, source hashes and CPU results; no proof of Vulkan visibility.

For a real film, keep the existing isolated hidden pilot capture flags and
add `PLANETARY_MONOCYCLE_OFFROAD=1` + `PLANETARY_MONOCYCLE_PILOT_FILM=chase`
(or `cockpit`). The canonical CPU profile throttles for 255 ticks, goes
straight, and requests jump on input tick 155. The code preflights up to a
finite 36 profiles against the same actual ground, without moving the start
or substituting synthetic terrain. All 120 sampled PNGs and SHA-bound poses
are required before `planetary.monocycle-offroad-film.v1` completion; it
records air/vertical state, jump and landing. This CPU plan does not prove a
GPU capture; use one idle GPU for verification. Rollback: unset the opt-in.

### Translucent forward sensor HUD

Opt in with `PLANETARY_MONOCYCLE_FORWARD_HUD=1` in either ordinary cockpit
or the explicit hidden capture/film. English remains the default; French
uses the existing real-text language flag. The forward aperture is still the
live direct-camera scene, not a rendered texture. The HUD is a **real
premultiplied alpha** overlay in a separate veil draw range of the existing
fence-owned vertex buffer; it writes no depth. The actual SPIR-V fragment
was checked against six numerical alpha vectors, with a 0.88 maximum alpha.

The heading tape and split horizon ladder are calculated from the actual
forward camera's perspective and heading, with no fabricated roll or
world destinations. The peripheral speed scale reads the normal or offroad
pilot speed limit; native DTM grade is present only when the four neighbouring
samples exist. The offroad airborne/vertical speed/status is driven by the
actual optional ballistic game controller. The central viewing rectangle
stays empty; cockpit trim and local relief console are unmodified when the
overlay is OFF. There is no opaque HUD background, fake IMU or invented data.
True-font captions use glyph coverage as actual alpha.

The combined opaque + translucent HUD stays below 32,768 vertices for
six aspect ratios and 192 EN/FR speed/heading/status combinations.
The renderer can omit whole captions/lines under exceptional budget pressure,
prioritizing jump/terrain warnings. Same native 120-frame profile persists.
An explicit hidden Vulkan witness is required for actual visual approval.

### Native hill ascent, interior movie

Select `PLANETARY_MONOCYCLE_PILOT_FILM=hill-cockpit` with the existing isolated
hidden pilot flags (`PLANETARY_MONOCYCLE=1`, `PLANETARY_MONOCYCLE_PILOT=1`,
`PLANETARY_MONOCYCLE_PILOT_CAPTURE=1`, `PLANETARY_MONOCYCLE_OFFROAD=1`). Use
`--hidden --capture-dir <new empty folder>` and the original native HiRISE
landing product. Existing other capture conflicts remain refused. There is
no synthetic landscape, ridge substitution, camera teleport, or jump in
this mode. It is an illustrative cockpit ascent over the measured local DTM.

The bounded planner ranks straight 48 m candidates on an 8 m grid in the
existing local tile (16 bearings), requires ≥2 m native rise and little
cumulative descent, then admits only a trajectory preflighted using the actual
pilot, tire/actor/lens support and a measured 6 m terrain chord at each tick.
The cockpit virtual forward sensor follows that actual chord slope. The
existing instrument pitch is the measured-aligned view value, not a fake
camera lift; a missing chord fails the hidden capture. The fictional cabin
remains upright (gyro proxy), not a real traction or balance solver.

The native route selected from the unmodified Jezero landing tile, with real
local NASA robot exclusion anchors:

- Start: 18.44362028° N, 77.44895044° E (ENU -104 m east, -64 m north).
- End: 18.44393018° N, 77.44973908° E.
- Ground rise: **3.986 m** over actual wheel travel **48.195 m**; 12.68%
  maximum measured 6 m grade, 91.9% of moving ticks uphill.
- At 6 m/s maximum (21.6 km/h), 150 frames @ 15 fps / 4 fixed ticks each,
  throttle 480 ticks then coast/brake to rest at tick 596; zero jumps.
- Independently sampled rendered tire vertices: maximum local DTM penetration
  4.8 mm, grounded gap 0.8 mm, continuous maximum frame travel 0.404 m.
- Independent camera pitch vs native chord error 1.91 µdegrees; displayed
  instrument rounds to tenths of a degree. Repeat poses/camera deterministic.

This is a short hill on Mars, not the distant mountains. No GPU/video result
is claimed by the CPU test. On an idle GPU the renderer writes every actual
frame, image SHA, geographic pose, ground rise, pitch and grade; successful
`planetary.monocycle-hill-film.v1` completion receipt requires exact planned
ending elevation, no jump and complete stop. Replay with the same scene,
HiRISE tile, assets and English real text if desired. CPU witness:

```powershell
dotnet run --project experiments/walk-camera -c Release -- --monocycle-hill-check <landing.json> <robot-assets> <new-output-dir>
```

`plan.json` and `planned-frames.jsonl` contain 150 CPU pose rows, explicitly
`NOT_MEASURED` for pixels. If the native gate refuses, report no route rather
than constructing a fake climb.

Publication note: editable `.blend` files are reproducible local outputs,
not versioned here; Blender embeds author-machine paths in its container.
Run the corresponding headless Blender script locally to regenerate them.
The checked-in original runtime triangle bundles contain geometry/material
roles only and do not need Blender to run. No downloaded reference data is included.
