# Native CTX ridge-stop CPU witness (HOLD)

This is a **provisional** destination vicinity, sampled along the Sol 4 skyline
candidate bearing (228.2 degrees), not a registered match of Stef's mountain.
No new route, flight, GPU feature, or destination-wheel binding is provided.

The original USGS CTX DTM TIFF (DOI 10.5066/P906QQT8, pinned source SHA
16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b) contains
20m posts in the equirectangular product coordinate system. The local east
sample spacing is 18.972589m after the reference-latitude cosine correction.
The extraction checks the actual source SHA, sample format/shape, native
GeoTIFF pixel step, tiepoint, NoData and independently derived local grid
against the existing visual cache metadata. It copies unmodified float32
native heights; the visual-only cache's curvature/blending never feeds ground.
This is measured terrain at survey resolution, not measured near-field detail.

## Reproduce from existing assets (no downloads)

Run in the worktree root; use a fresh output folder.

```powershell
$tif = (Get-ChildItem C:\PlanetaryLocalData\Planetary-CTX-Overlap-Pilot-20261220 -Filter *.tif).FullName
$meta = 'C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache\jezero-ctx-distant.json'
python experiments/ridge-stop/extract.py $tif $meta artifacts/ridge-native-replay
dotnet run --project experiments/walk-camera -c Release -- --ridge artifacts/ridge-native-replay/ridge.json
```

Python is an offline data extraction helper using the already installed PIL
and NumPy. The engine and walk/ground checks are C# and need neither.

Candidate: source post (row 1210, col 399), E -8745.88185 m / N -7820.87322 m,
distance 11732.71 m from landing, latitude approximately 18.312757 N and
longitude 77.295262 E, source elevation -1799.6698 m. 41x41 native float
samples, all 1681 valid, 1600 cells, SHA
9d8ea071f44abfcb5d1cdce0b69d260542f3b8939a78240ba4a18b2345d48c67.
Pad search was +/-12 posts from the candidate, accepting a full 41x41
patch and five-by-five maximum axis grade <= .28. Chosen grade .234
(axis maximum, not full vector slope). Coordinates are local approximation;
the source native row/column is authoritative. Location is not the exact
skyline crest, nor is the path from Jezero playable.

## Boundaries

The ridge stage uses the native triangle mesh and its drawn-height ground
delegate, not the bilinear near-tile path; it refuses the distant scenery
metadata and a missing pad. No existing Jezero behavior changes. No
procedural foreground added: seeded rocks could later decorate it, with
separate provenance. The coarse sample spacing cannot establish centimetre
scale rock safety. Camera walk/reset is a CPU witness; departure/return
from the existing wheel, skyline view, context rendering, HUD and GPU
captures still need a separate real application integration.

## Observed CPU results

Two independent extractions produced the identical native patch SHA.
`--ridge artifacts/ridge-native-v2/ridge.json` returned ten PASS, exit 0:
two opposite saddle fixtures reproduce the mesh height 4 m and 0 m rather
than the bilinear 2 m; stride-2 bridges center NoData but the native stage
refuses it; a walk stops before the native NoData cell; visual-only metadata
is refused; all measured 1600 cells draw 3200 triangles; the real ridge
walk covers 29.88 m in 10 s, sampled eye offsets agree with independent
ray/triangle interpolation to <0.01 m, walking back returns exactly in this
replay, and reset returns exactly. No window was opened.

Mutation runs: changing the ridge ground delegate to bilinear Height fails
the first saddle (ground=2, mesh=4); replacing missing-pad refusal with 0
fails native NoData witness. Both exits -532462766; original source restored
byte-identically and all ten PASS rerun. Logs in artifacts/ridge-native-v2.

Promotion requires actual Vulkan destination arrival, walk in context and
return to original Jezero state, with no flight at the ridge. HOLD.

## Alternate app startup, still HOLD pending Vulkan verification

`--ridge artifacts/ridge-native-v2/ridge.json` opens the native patch centered
at its measured pad, using normal Mars rendering, walking and R reset. It is
not a destination-wheel teleport. The existing Jezero startup is unchanged.
Conflicting near/distant/view/neighbor options and robot/moon/flight/dust
mission settings are explicitly refused; no fake rover or flight origin.
The small patch has exposed edges, no distant context yet. F2 captures the
current ridge pose if --capture-dir is supplied; R captures the reset.

`--ridge-check` follows the real application's startup path including shader
source check, scene and tile load, stage creation, georeference and generation
of its actual 3200 native triangles, then exits before GLFW. This is an
explicit CPU diagnostic, not evidence of GPU execution.

```powershell
$exe = "$PWD/src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe"
$patch = "$PWD/artifacts/ridge-native-v2/ridge.json"
& experiments/ridge-stop/Test-RidgeStartup.ps1 -Executable $exe -Patch $patch -OutDir artifacts/ridge-startup-replay
# Only run the following when the coordinator owns the GPU slot:
& experiments/ridge-stop/Test-RidgeWalk.ps1 -Executable $exe -Patch $patch -OutDir artifacts/ridge-vulkan-replay
```

Observed CPU: Release app build 0 warnings/0 errors, 11 ground/camera checks
including the actual startup pad, eight real CLI preflight controls (valid
native, missing path/argument, checksum-matched NoData pad, conflicting
near/distant, duplicate ridge, robot flag refusal), all exit codes match.
GPU witness script prepared but intentionally not run by this lane. It uses
only its own hidden window, no inherited PLANETARY flags, actual Mars
atmosphere/solar disc/MSAA 2, W movement, F2 capture, R exact camera/png
restoration and Escape. It does not promise full terrain streaming, a
continuously reachable ridge, or validated mission return.

## Native CTX context ring (separate opt-in)

The coordinator's actual Vulkan test at 45cf7b1 passed all five W/F2/R/Esc
checks, walked 8.987 m, reset all six pose components and the PNG exactly,
and exited 0. In ordinary Jezero, six fixed Drone-replay PNGs were identical
to integration 6bf9992 (coordinator's ridge-default-ab evidence). Those
observations apply to the earlier native patch **without** the context.

The native patch alone looked flat. Rather than reuse the Jezero-only
blended/curved distant grid, the optional context uses 140 more native posts
in every direction from the patch. The extractor verifies the TIFF's
pinned SHA and the exact overlap bytes. The output is a 321x321 crop, all
103041 samples valid. The four disjoint mesh bands have 100800 cells
(201600 triangles), none inside the 1600 playable cells. It is unresampled,
visual-only, and cannot supply collision. Runtime validation checks source
identity, dimensions, anchor, spacing, aligned bounds and every overlapping
native elevation. All cells touching NoData remain holes. No arbitrary
height changes, curvature correction, procedural rocks, flight or rover
are introduced.

```powershell
python experiments/ridge-stop/extract-context.py <native-CTX.tif> artifacts/ridge-native-v2/ridge.json artifacts/ridge-context
dotnet run --project experiments/walk-camera -c Release -- --ridge artifacts/ridge-native-v2/ridge.json artifacts/ridge-context/context.json
& experiments/ridge-stop/Test-RidgeStartup.ps1 -Executable $exe -Patch $patch -Context artifacts/ridge-context/context.json -OutDir artifacts/ridge-context-startup-replay
# Coordinator GPU slot only:
& experiments/ridge-stop/Test-RidgeWalk.ps1 -Executable $exe -Patch $patch -Context artifacts/ridge-context/context.json -OutDir artifacts/ridge-context-vulkan
```

Actual CPU evidence: Release build 0 warnings/errors, 17 checks passed,
including an independent triangle query into the outer band, hole and
pad, native overlap and shifted-georeference negatives, and measured
shared edge agreement within 1 cm. Thirteen CLI preflights passed,
including rejecting the visual context as a playable patch. Receipt:
local ignored output context-receipt.json; generated receipts and assets remain local.

Limitations: the context is ~6 km across in the landing-origin local planar
frame, not a surveyed orthophoto or a global planet solution. The user
mountain remains unidentified; the terrain does not become continuously
walkable and lighting/color/sky are illustrative. Native CTX cannot
establish small-rock geometry. Existing distant pass may exhibit an
apparent shading boundary; the actual visual and cost review is still
pending separate GPU validation, not a claim of improved realism.

## Near-field rock scale study (optional, procedural)

`--ridge-rocks 704` adds a small seeded visual study around the ridge's
actual native start and bearing, independently of `--ridge-context`.
It reuses ForegroundRocks' existing irregular 7-sided mesh and burial,
not the landing-site arrangement. Up to 140 candidate placements range
3–30 m forward, with varied widths/heights, unsurveyed hues and an empty
1 m corridor on either side of the forward walking path. The full native
terrain mesh is an immutable prefix, and every rock base/shoulder/center
must have a native drawn-triangle support. Stones are visible geometry
in the existing terrain/shadow passes, not collision or measured features.

The coordinator's previous context-only Vulkan witness (ca6d1725) passed
all five keyboard/image checks, moved 8.988 m and restored the pose and
PNG exactly. The new rock study needs its own GPU visual/shadow and cost
check; it is not NASA-calibrated and does not promise a better image.

```powershell
& experiments/ridge-stop/Test-RidgeWalk.ps1 -Executable $exe -Patch $patch -Context artifacts/ridge-context/context.json -RockSeed 704 -OutDir artifacts/ridge-rock-vulkan
```

CPU results: 23 walk/camera checks and 17 actual application preflights
passed. Seed 704 yields 103 objects / 2163 triangles; its two meshes are
exactly equal. Seed 705 yields 94 objects / 1974 triangles. An independent
triangle intersection checked all 6489 generated vertices against the
native mesh, including 2163 vertices buried by 8 cm; the full native
3200-triangle prefix and ground heights at every rock vertex are unchanged.
An entirely unsupported ground yields no procedural vertices. Spawn and
the forward corridor remain clear. Release build: 0 warnings, 0 errors.
Logs: artifacts/ridge-rocks. The seed has not been validated across
different .NET runtimes.

## Evening independent Vulkan proof

Context build ca6d1725 and optional seed-704 rocks at 6d9e79e each
passed the actual hidden keyboard witness (5/5), walking 8.988/9.040m
and restoring the six pose components and exact PNG via R. Context
restore SHA 3A494406F8A722A0971F27BD4DDD544C2A0423663D751DAF4503B777677351B4,
rocks restore SHA 56B45FE36C41FC160EA75C8CFC4E311C407C94D14819672ECFFC22AADB64A769.
Screenshots show measured distant terrain and separate angular procedural
stones casting shadows. Terrain look is still coarse/illustrative.
This is alternate walking startup, not continuous traversal, a wheel
destination or a flight. Never describe candidate as the confirmed
mountain. Artifacts ridge-context-vulkan and ridge-rocks-vulkan.

## Startup locality refactor

`Terrain/RidgeVisit.cs` owns the walking-only mission exclusion, measured
data and context loading, stage creation, and the common preflight/context
report. Program retains global CLI parsing, scene lifecycle, error codes
and renderer lifecycle. TerrainTile still owns measured geometry and
collision; no new abstraction for rocks or renderer was introduced.

CPU verification after the refactor: 23/23 walking checks and 17/17 actual
CLI preflights passed, Release build 0 warnings/errors. All 17 CLI logs
matched the pre-refactor logs exactly, allowing only the fresh fixture
directory name to differ. Logs: artifacts/ridge-refactor. No GPU execution
during the refactor; prior Vulkan results are not a new GPU proof.

## Combined local candidate after RidgeVisit separation

The synthetic ridge guards now run in Test-CI (native external data
still explicitly NOT_MEASURED on a cold runner). Full composed CI
exit0, 757 PASS lines. Root repeated 23 native CPU and 17 CLI checks
against the real external patch/context, plus 5 actual Vulkan keyboard
checks at seed704. The integrated camera moved 8.989m and reset to the
same exact PNG SHA56B45FE36C41FC160EA75C8CFC4E311C407C94D14819672ECFFC22AADB64A769.
Normal Jezero replay six of six PNGs byte-identical to prior candidate.
Engineering startup is available as opt-in, while visual calibration,
continuous traversal, wheel access and flight remain outside scope.
