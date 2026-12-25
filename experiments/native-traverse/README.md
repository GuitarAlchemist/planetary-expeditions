# Native, regional Jezero routes (CPU prototype)

No GPU, route authority, or runtime changes. The original USGS CTX 20 m DTM
(DOI 10.5066/P906QQT8) is SHA-256 pinned to
`16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b`.
The existing blended/curved visual-only cache is rejected, **never** sampled.
The raw GeoTIFF's native tiepoint, Mars 2000 equirectangular sphere and pixel
centres are independently decoded into the Jezero local frame. Near 1 m
HiRISE samples are pinned by hash and checked for matching full shared row.

A bounded deterministic eight-neighbour A* searches native **cell centres**.
Each cell must have all four finite posts and both actual triangle gradients
<= .28 (an illustrative prototype threshold, not a safe rover/astronaut
limit). Diagonal moves also require both side cells, avoiding corner-cutting.
Adjacent cell transitions share native posts, hence the CTX-only mesh is C0.
The replay samples each returned path segment at <=1m intervals as a further
support/grade check. Missing or steep cells are excluded without filling.
The 400,000-expansion limit returns an explicit refusal, not a fabricated
route. Route elevations are **absolute source elevation**, not engine Y;
follow the native triangular height at every EN pose, not linear Y between
route nodes. No near/far stitch is certified by this test.

## Real, pinned local-product observation

The NASA Sol 434 coordinate is from `scenes/mars/jezero/control-points.json`.
Neretva Sol 1155 camera site52 drive2644 is the coordinate documented in
`experiments/terrain-zones/README.md`. The southwest ridge is the **provisional**
source post (399,1210) from `experiments/ridge-stop/receipt.json`, not a
registered match of the mountain a user sees. No route is a historical rover
trajectory or proves centimetre-safe terrain.

| Destination | Direct | CTX path | Elev. gain net | Max grade | 1.4 m/s walking | 30 m/s virtual sightseeing |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Sol 434, western fan | 2442.3 m | 2625.2 m | 21.2 m | .115 | 31m15s | 1m28s |
| Neretva site vicinity | 8182.8 m | 8888.1 m | 209.6 m | .276 | 1h46m | 4m56s |
| Provisional SW ridge | 11732.7 m | 12821.3 m | 767.5 m | .271 | 2h33m | 7m07s |

The route is valid **within the native CTX mode**, not in the current
near/visual-only live scene. At the first exact exit from the joined HiRISE
rectangle, the native CTX height differs from current near-ground by:

- Sol 434: -0.374542m at E -243.079601, N +9.126780m.
- Neretva: -0.557595m at E -243.079601, N +69.126780m.
- SW ridge: +1.262317m at E -243.079601, N -237.624073m.

This falsifies a naive direct handoff. A future C0 transition strip must
match rendered and collision triangles, remain explicitly modeled, and
preserve both native surfaces outside the narrow overlap. Alternatively a
continuous elevated camera path can follow a separate native CTX terrain
mode without claiming continuous walking between the two meshes. Sol 434
is the recommended first nearby destination; its path uses native cell
columns 734..859, rows 791..818, within the existing 128x128 ridge patch
limit if extracted as a 127x29 source-post crop. Longer trips need an
explicit tiled/streamed regional stage, not a second copy of the world.

## Reproduce (Go stdlib only; local private artifacts)

```powershell
$tif=(Get-ChildItem C:\PlanetaryLocalData\Planetary-CTX-Overlap-Pilot-20261220 -Filter *.tif).FullName
$near='C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache'
$env:PLANETARY_NATIVE_CTX_TEST=$tif
# From this experiment directory; use a fresh output filename.
go test -count=1 -v ./...
go vet ./...
go run . $tif "$near\jezero-landing.json" "$near\jezero-landing-south.json" ../../artifacts/native-traverse/route.json
```

The receipt contains exact EN and absolute elevation for each A* waypoint,
source identities, bounds, distances, grade and the observed seam difference.
The original TIFF, HiRISE tiles, and generated point lists are not committed.

## Sol 434: modeled C0 interface (CPU only)

Pass a second, fresh output filename `sol434-transition.json` to the CLI
(after `route.json`), and set `PLANETARY_NATIVE_NEAR_TEST` to the near-data
folder to enable the actual mixed-route test. The original regional-only
receipt is still identical. The first coarse approach failed the finer
HiRISE grade gate (.299 > .28). We replan the near segment on the exact
joined 1 m native grid, then keep the regional tail.

The strip extends 22.054826 m west of the exact HiRISE boundary to a native
CTX post column, N -40.873220..59.126780. It includes 106 rows containing
every breakpoint on both source edges. Each cross strip interval is drawn
as two triangles with an outer-low to inner-high diagonal. Source surfaces
remain identical outside it. The interior is explicitly MODELED, not an
observation; no fill if either boundary lacks a complete native cell, no
extension outside its north bounds. C0 matches both native edges by
construction and sampled midpoint/endpoint replay: max 4.55e-13 m residual.
Actual strip max grade .07494. Full replanned Sol434 route: 2625.777755 m,
5681 samples at <=0.5 m (782 native HiRISE / 45 modeled strip / 4854 native
CTX), preflight max grade .24147, max adjacent height step .11096 m. Native
1m route search expanded 3640 cells. No physical safety, no photorealism,
no GPU evidence, and no active route launch: **HOLD runtime integration**.
The rest of the near/CTX perimeter is not stitched; it needs its own
validated transition or remains unsupported for collision.

## Regional expedition stage integration adapter (CPU checked)

For a third optional output, supply a fresh bundle directory. The exporter
crops only actual source posts: 290x132 native 1m near, 116x37 raw native
CTX regional, and the 106 strip rows above. In the real witness the app
constructs 83,998 native triangles plus 210 modeled triangles (84,208 total).
This avoids loading the 30km mosaic at near resolution or using the existing
blended distant texture as ground. Derived data remain private artifacts.

```powershell
# still inside experiments/native-traverse, fresh outputs
go run . $tif "$near\jezero-landing.json" "$near\jezero-landing-south.json" ../../artifacts/native-traverse/route-bundle.json ../../artifacts/native-traverse/transition-bundle.json ../../artifacts/native-traverse/sol434-bundle
# at worktree root; no GPU or window
dotnet run --project experiments/walk-camera -c Release -- --regional-expedition-check artifacts/native-traverse/sol434-bundle
```

The separate `RegionalExpeditionStage.Load(bundleFolder)` adapter provides
`Stage` and `TrySample(travelledMetres)`; it does not hook the normal Jezero
renderer or launch any scene. `Stage.BuildMesh` and `Stage.Ground` share
native float triangle geometry and precisely the modeled strip's diagonal.
The existing `TerrainTile` behavior remains unchanged; two new explicitly
regional methods read only native terrain. For a future **opt-in** virtual
sightseeing mode, the app can construct the Stage once and sample its camera
at `min(Distance, elapsedSeconds * ScenicSpeed)`; speed 30m/s, clearance 8m,
87.526 s. At 60Hz, 5,251 actual CPU sample steps yielded max XYZ motion
0.513356m; real end EN (-2377.86,+557.45953)m, no jump. 34 independent
triangle-intersection points over the output mesh, including both C0 edges,
witnessed max ground residual 9.5e-7 m. Side portals and out-of-crop queries
refuse support. This is a virtual camera, not an Ingenuity flight or a
historical/physically qualified rover route.

**Remaining HOLD**: actual Vulkan captures, visual-only nonoverlapping
regional backdrop and scenic camera framing, runtime launch controls and
route continuity from whichever pose is currently live. No proof of
photorealism or performance; the stage currently begins at landing anchor
and cannot seamlessly switch from arbitrary local positions or cover the
whole perimeter. No GPU evaluation or live scene mutation was performed.

## Manual regional scenic CLI (not launched during implementation)

Build Release, then from a clean process without inherited `PLANETARY_*`
settings:

```bat
src\PlanetaryExpeditions\bin\Release\net11.0\PlanetaryExpeditions.exe --regional-expedition-check artifacts\native-traverse\sol91-sol434-bundle --regional-backdrop artifacts\native-traverse\native-backdrop\backdrop.json
src\PlanetaryExpeditions\bin\Release\net11.0\PlanetaryExpeditions.exe --regional-expedition artifacts\native-traverse\sol91-sol434-bundle --regional-backdrop artifacts\native-traverse\native-backdrop\backdrop.json --capture-dir artifacts\regional-first-show
```

The first command is CPU ONLY, the second is an explicit GPU window launch
for later operator use. `--capture-dir` must be a new directory, and saves
actual Vulkan PNGs at exact departure, half-distance and arrival; no raw
capture or HLS proof has been performed. The title contains the real named
endpoints, remaining distance, and accelerated scenic-flight wording; console
records departure/arrival. There is no in-scene HUD yet. Escape closes;
route holds at the arrival with no automatic restart. Frame-present commit
limits movement to .5m per update: if the renderer stalls or misses a frame
the scenic time slows rather than skipping terrain or reporting unshown
progress. Thus 87.5/90.9s is **simulation duration**, wall-clock may be longer.
This mode bypasses ordinary Jezero scene setup, refuses inherited PLANETARY
flags, has no integration with Cast/mailbox/robots/telescope, and starts a
separate window only when explicitly invoked. Missing/invalid bundles or
incompatible backdrop refuse before GLFW. Lighting for Sol91 departure uses
the prior live illustrative azimuth 71.073545915°, elevation 14° (not a dated
ephemeris); original landing route retains illustrative 140°/35°.

For the exact prior Sol91 endpoint, regenerate a second bundle:

```powershell
go run . --sol91 $tif "$near\jezero-landing.json" "$near\jezero-landing-south.json" ../../artifacts/native-traverse/route-sol91.json ../../artifacts/native-traverse/transition-sol91.json ../../artifacts/native-traverse/sol91-sol434-bundle
go run . --backdrop $tif "$near\jezero-landing.json" "$near\jezero-landing-south.json" ../../artifacts/native-traverse/native-backdrop
```

The Sol91 mixed route starts at measured waypoint EN (79.118034,-48.595177)m,
first C# camera XYZ (79.118034,2.6008754,48.595177)m vs prior Sol91 live
(79.118034,2.6010807,48.595177)m: 0.2053mm vertical difference (actual
rendered-scene switch is still untested). Camera clearance smoothly rises
from 2m to 8m in the first 60m and gradually turns from the previous Sol91
looking direction. Replanned route 2725.767m / 90.859s, 111,906 triangles,
5451 presented .5m steps, max XYZ step .512157m; 34 ray/ground witnesses
max residual 1.91e-6m. The new raw visual-only backdrop preserves **all**
original CTX posts in a 1596x1512 local cache, sample SHA
`95e0f863c03c7bfd27d5a9e1a1592770e0e94de6b3e807d03e79c23d01f359fa`.
Its existing far-pass rendering uses stride 4 (~80m visual-only triangles),
300,092 triangles; it has no ground authority. The separately recognized
old visual cache has modeled curvature and near blend, and is not preferred.
The depth-clear far pass lets the small native + modeled corridor remain
authoritative despite visual projection overlap; visual edge seams remain
unmeasured and raw planar backdrop is not a registered physical horizon.
Backdrop is OFF unless explicitly opted in.

## Dedicated regional appearance (post-initial Vulkan witness)

The first separate Vulkan run arrived at the authentic Sol434 waypoint, but
its raw terrain and navy sky were not satisfactory. The regional CLI now
sets the process-local Mars atmospheric sky and procedural ground-grain
variants internally (not the user's inherited settings). It also enables
the existing solar disk. `--regional-soil PINNED_ASSETS` optionally uses
the existing two locally generated 512px Blender dust/basalt textures, after
verifying their exact SHA-256 and sizes. This is a procedural shading study,
not measured NASA albedo; the native/modeled geometry and ground are unchanged.
No local robots, flight, mailbox, Cast or telescope are started.

For later explicit launch, use the second locally prepared visual build
`artifacts/native-traverse/appearance/renderer/PlanetaryExpeditions.exe`
with the prior Sol91 bundle and the following extra option (known local
assets, no downloads):

```bat
--regional-soil C:\PlanetaryLocalData\Planetary-Jezero-Robots-Pilot\assets
```

The `--regional-expedition-check` path now compiles CPU SPIR-V for the exact
atmosphere and optional soil variants and verifies the actual Segoe UI HUD
layout (18,624 vertices in the Sol91 witness, 32,768 budget). No GLFW/GPU is
initialized on that path. The compact mission badge shows both geographical
waypoints, rounded remaining metres, accelerated scenic wording/arrival;
font glyphs use the existing fenced HUD buffer, not per-frame mesh uploads.
The scenic eye follows the same EN route, smoothly rises to 24 m AGL at the
middle (virtual sightseeing only), and returns to 8 m at arrival; Sol91
start remains 2 m. Revised Sol91 CPU max XYZ step .511350m, prior 34-ray
collision/mesh parity unchanged. Both route variants now pass 9 C# CPU
checks; the actual executable preflight compiled the selected shaders and
pinned textures. Actual second-look Vulkan captures remain a separate gate.
