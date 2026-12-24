# Observed-only Mastcam-Z reference zones

This opt-in, fixed-camera Brutal/Vulkan diagnostic recognizes two native Mars 2020 Mastcam-Z products:
Sol 15 (2021-03-06T03:32:22.675Z) and Sol 16 (2021-03-07T03:56:53.367Z). A local directory
must contain the matching pinned `rad.xml`, `xyr.xml`, `xyr.IMG` and `browse.png`. All four are
SHA256-checked against the source table in `ObservedStereoZone.cs`; the browse photograph is
verified for identity, **never sampled or used as a texture**. No data products are distributed here.

This mode does not alter the playable world. It subtracts the source optical centre from the native
XYZ positions, then rotates them into SITE_FRAME (metres). The camera is a centred rectified pinhole
at 1648 × 1200; field of view, optical axis and roll derive from the source CAHVOR model. Compare
against the same rectification of the source photograph, not raw unrectified pixels. Supply a
scene JSON with the source Sun azimuth/elevation in SITE_FRAME (Sol 15: 201.281°/75.9686°;
Sol 16: 186.605°/76.9911°). Photometric calibration and radiance rectification are separate analysis,
not supplied or claimed by this runtime.

Build in Release, then run the application:

    PlanetaryExpeditions --observed-zone-selftest
    PlanetaryExpeditions --observed-zone <local-pinned-source-dir> --observed-zone-check
    PlanetaryExpeditions <reference-sun.json> --observed-zone <local-pinned-source-dir> --hidden --seconds 2 --capture-dir <private-output-dir>
    PlanetaryExpeditions <reference-sun.json> --observed-zone <local-pinned-source-dir> --observed-zone-provenance --hidden --seconds 2 --capture-dir <private-provenance-dir>

The first two commands need neither GPU nor a display; the first uses only synthetic geometry
and is part of CI. Rendering requires hidden mode and a capture directory. Clear inherited
PLANETARY_* overrides in the launching shell only, except optional PLANETARY_GPU_TIMES; never
mix another terrain, neighbor, distant terrain or view override with these sources.

The mesh connects only adjacent observed pixels in a native 2×2 grid. A triangle may not exceed
3.3 mm on its longest edge or be more than 80° edge-on. Missing pixels remain holes; nothing
is extrapolated or registered to geographic terrain. Triangles approximate surfaces **between**
samples, not new observations. Color is illustrative, not measured albedo; provenance paints
the same geometry green. This is a geometry and camera diagnostic, not a photorealism verdict.

Expected local CPU checks (using the pinned products):

| Source | Valid samples | Triangles | Vertex-buffer SHA256 |
| --- | ---: | ---: | --- |
| Sol 15 | 1,257,738 | 2,482,642 | b9fef1a884fcb73f32997c2add2c4e5f6d8830fe7da3b20a91e6f2eb8dba251d |
| Sol 16 | 1,484,896 | 2,933,641 | 16ff0253be20580ded37c36dacf5bf95265dd2896cd7cfc6291db6095f101487 |

These are local deterministic geometry witnesses, not independent triangulation or a guarantee of
visual fidelity. Keep source products, rectified photographs, derived data and captures outside Git.

## Opt-in source-specific appearance recipes

These two separate adjustments are **not** calibrated albedo. Sol16 may enable both; Sol15
may enable pigment only. Neither is compatible with the provenance mode or external terrain
and visual overrides. No change to source support, triangles, positions, camera, or default mesh.

- `--observed-zone-smooth` (Sol16 only): one normal-only smoothing pass over a maximum
  two-pixel neighborhood and 1.5 mm world-space radius; preserve a 45° crease bound.
- `--observed-zone-pigment` (Sol15 or Sol16): two illustrative pigments blended by
  height relative to the source-specific geometry-only fitted plane (8–25 mm transition).
  Never copy a source photo pixel into the scene. Sol15 uses only its own coefficients.

Reproduce the NumPy-only offline derivation using the matching **original** PDS signed
big-endian spectral RAD image (not the browse image):

    python experiments/observed-stereo-zone/derive-pigment.py --sol 15 --source <pinned-source-dir> --rad <original-private-RAD.IMG> --out <new-private-receipt.json>

Repeat with --sol 16 and its corresponding source. The script checks every input SHA256.
Geometry determines the plane; 160×160 native-pixel checkerboard blocks reserve held-out
radiance measurements. The fit uses full measured geometry, but no held-out radiance
coefficients. Calibration/holdout apparent raised-to-soil channel ratios:

| Sol | Calibration | Holdout |
| --- | --- | --- |
| 15 | 1.518 / 1.557 / 1.540 | 1.517 / 1.559 / 1.538 |
| 16 | 1.425 / 1.644 / 1.738 | 1.396 / 1.597 / 1.675 |

These are relative apparent radiances, not material reflectance or independent transfer tests.
Known direct Sun does not separate local incidence, atmospheric scattering and exposure.
The two output families are an illustrative rendering recipe, not a material classification map.

CPU verification and rendering (append --observed-zone-pigment for the Sol15-only mode,
or both flags for the combined Sol16 mode):

    PlanetaryExpeditions --observed-zone <pinned-Sol16-dir> --observed-zone-check --observed-zone-smooth --observed-zone-pigment
    PlanetaryExpeditions <reference-sun.json> --observed-zone <pinned-Sol16-dir> --observed-zone-smooth --observed-zone-pigment --hidden --seconds 2 --capture-dir <private-output-dir>

Local CPU evidence preserves the stock mesh SHA256 values above. All 8,800,923 Sol16
positions and colors match stock for smoothing; 8,800,750 normals changed (minimum
normal dot 0.8444713). Its combined pigment patch changes 2,018,744 colors with positions
and smoothed normals identical. Sol15 pigment changes 1,972,793 colors with all 7,447,926
positions and normals identical. Synthetic CI tests include crease and gap exclusion,
per-source pigment endpoints and midpoint, and incompatible-mode refusal. Real GPU and
motion validation are separate; neither recipe is enabled in the playable scene.

## Shared-site placement (CPU prototype; not a terrain registration)

Sol15 (drive 110, pose 4) and Sol16 (drive 386, pose 8) reference SITE_FRAME 3 in their pinned XYR and RAD labels. Both use the Forward ROVER_NAV_FRAME quaternion and Vector_Origin_Offset in metres. Compute the camera centre in the site frame as **T + Q C**, where C is the calibrated optical centre in rover coordinates. The measured mesh is already rotated into site-oriented renderer axes and centred on C, so there is no second rotation: place it by adding only the corresponding camera displacement relative to the chosen anchor.

The independent native-label matrix oracle obtains camera positions (north,east,down):
- Sol15 [-4.2374341466, 3.8001563300, -2.0413563955] m
- Sol16 [30.7580218592, 8.9747587028, -1.5355992419] m

The Sol16 displacement relative to Sol15 in the engine (east,up,south) is [5.1746023728, -0.5057571536, -34.9954560058] m, separation 35.3795737831 m. The patches contain disjoint observed surfaces, not a continuous walkable route; no ground, collision, interpolated gaps or cross-site placement is introduced. These are telemetry estimates valid in their named site, not surveyed global coordinates nor millimetre absolute accuracy. NASA [PLACES](https://pds-geosciences.wustl.edu/missions/mars2020/places.htm) best-interp coordinates are a different localization estimate. They must be explicitly selected and reconciled before any absolute Jezero tile registration. Never silently mix them with label telemetry.

CPU-only invocation (no scene file, no Vulkan):
```powershell
$exe = 'path/to/PlanetaryExpeditions.exe'
& $exe --observed-site-check "$source15" "$source16" > private-site-check.log
python experiments/observed-stereo-zone/check-common-site.py --sol15 "$source15" --sol16 "$source16" --check-log private-site-check.log --out private-site-receipt.json
```
The C# witness loads the pinned sources through the renderer loader, validates RAD/XYR pose equality, rejects different SITE_FRAME domains, checks inverse and offset algebra, then translates both full meshes while retaining normals, colours and triangle count. The independent NumPy double-precision quaternion-matrix oracle samples native points directly and checks reprojection invariance and C# camera positions; mutation checks omit T or conjugate Q and require detectable disagreement. Neither is a survey of true Mars coordinates.

Observed on pinned sources: 16,248,849 translated vertices, no new triangles, maximum round-trip vertex error 1.97 micrometres, largest checked edge change 3.91 micrometres; independent sampled reprojection invariance <2.1e-11 pixels on 55,841 native points. C# camera position agrees with independent double calculation within 0.37 micrometres, offset within 1.01 micrometres. Those are numerical errors only, not source or telemetry accuracy.

The reusable ObservedCommonSite.Place stage adapter accepts a pinned source and a same-site camera anchor, retaining its source camera, FOV, normals, shadow centre and the supplied scene lighting; it is intentionally not wired into default terrain or gameplay. Until tested on the GPU, continue to use the existing camera-relative capture commands with each acquisition's own sun.json. The next render seam is a separate opt-in site survey stage with per-patch source identity and camera bookmarks; it needs an explicit coverage/walkability contract for any terrain outside the measured triangles and independent registration to the coarse Jezero terrain. The 35 m gap is not observed terrain.

### Opt-in survey renderer and fixed camera bookmarks

The separate diagnostic renderer path is now wired (no change to default terrain). Supply both pinned folders and one explicit bookmark:
```powershell
& $exe "$sun15" --observed-zone "$source15" --observed-site "$source16" --observed-site-view sol15 --hidden --seconds 2 --capture-dir "$capture15"
& $exe "$sun16" --observed-zone "$source15" --observed-site "$source16" --observed-site-view sol16 --hidden --seconds 2 --capture-dir "$capture16"
& $exe "$sun15" --observed-zone "$source15" --observed-site "$source16" --observed-site-view survey --hidden --seconds 2 --capture-dir "$captureSurvey"
```
Here sun15 and sun16 are generated from the respective pinned RAD references as previously documented. Both source camera bookmarks draw only the selected measured patch (no distant second patch contaminates the comparison). Each now returns the exact original camera-local stage, with its own optical centre as render origin, original FOV, basis, shadow centre and identical mesh bytes. Shared SITE3 placement is retained separately and printed in SITE_BOOKMARK_ORIGIN. This origin rebasing avoids subtracting large nearly equal float positions in source comparisons. The startup check enforces each source's labelled Sun angles; keep the supplied reference scene file immutable while capturing. Native rectified crop remains the same and may clip mesh at the edges. CPU byte identity is not a GPU capture guarantee; rerun actual PNG parity.

The survey alone renders both measured meshes simultaneously in SITE3, anchored at the Sol15 camera centre. Its top-down camera is illustrative, not a NASA camera. Both patches use the *same chosen scene illumination* for the survey, not a simultaneous historical observation. No ground is synthesized between them. The optional existing --observed-zone-provenance colouring shows measured-only surface in green. Appearance variants (pigment, smoothing) are deliberately excluded from this combined diagnostic. Input folder order does not change the canonical anchor. Interactive free flight is not provided by the existing no-ground camera; bookmarks remain fixed rather than adding fake walkable contact.

For CPU-only tests, replace the capture switches in any command above with --observed-zone-check. Actual renderer-startup stage construction, the same mesh callback and the camera model execute before GLFW. The three checks report respectively 7,447,926, 8,800,923, and 16,248,849 vertices; no artificial ground, links, or new triangles. Survey camera looks down from 43.39m above the patch-centre midpoint with the baseline horizontal. Its measured vertices fit with maximum absolute NDC 0.736 horizontally, 0.029 vertically, demonstrating both tiny islands are in frame at their genuine relative scale. This necessarily makes details small in the survey. The original prototype rejected six bad invocations before rendering: wrong Sun, duplicate acquisition, missing view, missing second site input, invalid view and incompatible pigment. The two original CPU stock mesh receipts remained byte-identical. GPU output and device cost remain unverified at this step.

#### Precision regression and camera-local rendering

The first GPU survey succeeded, but translating Sol16 into the shared survey frame before rendering the source camera changed 102,212 / 1,977,600 pixels relative to the original (MAE 0.047, RMSE 0.833 on 8-bit pixels, max 158). This is a numeric-coordinate regression, not an improvement to geology. The source-camera bookmark now returns the original Stage without translation; only the survey uses the common anchor. Source CPU tests check exact Stage-record equality (all fields except comparing delegates for identity) and pinned original SHA256 of the entire vertex byte span. Both pass:
- Sol15: b9fef1a884fcb73f32997c2add2c4e5f6d8830fe7da3b20a91e6f2eb8dba251d.
- Sol16: 16ff0253be20580ded37c36dacf5bf95265dd2896cd7cfc6291db6095f101487.

The survey still renders 16,248,849 vertices in the shared frame. A direct separate stock-source iteration checks every translated position, normal, colour and count; the survey SHA256 is cc3d3351b7fc80194285fe2a7ef44aa94802458eb231b4ff34ee04748dd5eb5f. Survey camera and projected bounds remain identical to the pre-rebase CPU receipt. No changes to shared placement calculation, source data, lighting, or survey shader. Public-branch Vulkan validation returned the exact private prototype PNG hashes for all three bookmarks: Sol15 `8baa07225cf403282fbeb95aff41446a103b6b7cc9a7b6a9f3a76303f9dea1fb`, Sol16 `c838c8e202b1f72294ef7d6c8b1f6bb20fb3505340967f82e79bb7e141a72dee`, survey `a5115bd9748a0e920c5d576688068326aec0ac067691e8e4a6f75a7e5fc6cd7f`. No source files or captures are distributed.
