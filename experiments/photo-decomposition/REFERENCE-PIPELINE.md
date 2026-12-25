# Sol 4 reference recipe: inverse-rendering tracer

This is the current small, reproducible composition of existing experiment
recipes, not a new image generator, workflow engine, weighted realism score
or an automatic material reconstruction. Each result retains an input
identity, its own units and a separate validity status. Make one change
at a time and retain the old evidence.

| Brick | Inputs / reproducible recipe | What it observes | Current scope |
| --- | --- | --- | --- |
| Spatial-scale decomposition | [PIA23727 plan](sol4-plan.json), [Go tool](README.md) | Reversible base and three bands, per-ROI display-code statistics | DIAGNOSTIC_ONLY: exact decoded-pixel recomposition, not intrinsic material |
| Stereo geometry | [actual Sol4 recipe](../stereo-depth-witness/ACTUAL-SOL4.md), both official PDS labels and browse images | Calibrated ray correspondence, metric camera-baseline depth estimates | OBSERVED: three of 525 strict matches; no independent XYZ |
| Stereo-conditioned detail bands | [same-patch adapter](README.md), sparse calibrated correspondences and unannotated rectified images | Location-dependent frontoparallel pixel footprint and paired image-space band statistics | OBSERVED: 10/12 valid band/base pairs; 0.81–1.02 cm/px estimates, not true sloped-surface scale |
| Camera-to-scene registration | [registration gate](../stereo-depth-witness/REGISTRATION-GATE.md) | Rigid transform and held-out skyline/landmark consistency | NOT_MEASURED: existing independent skyline check fails |
| Material under multiple lights | Same independently registered surface observed under known, distinct illuminations | Material/lighting separation with ambiguity and uncertainty | NOT_MEASURED: do not label the low/high-frequency bands as albedo, shadows or roughness |
| Render QA comparison | Existing [render-scope](../render-scope/README.md) and [evidence](../render-evidence/README.md) | Same physical footprint, independent region masks, separate shape/light/material measurements | NOT_MEASURED for registered Sol4; do not compare raw pixel positions |

The Lego composition is deliberately asymmetric: observed shape constrains
the renderer; the image-space bands give scale-dependent visual evidence;
unknown positioning, illumination or material remains unknown. The
photos are not textures to blindly project onto the scene. A camera-only
fit must be checked on independent features, and a material proposal
cannot cause the geometry, another region or the time budget to regress.

The common-support detail bands have now been measured around three calibrated stereo witnesses. The paired-bands.json receipt SHA256 is 404415671b343934661190e04b1af2c753a0c3fb21e3bf9563eeda173a714b7b; a repeat is byte-identical. The third coarse/base measurement is correctly NOT_MEASURED because its full filter support crosses invalid pixels. The estimated frontoparallel footprint intervals include only disparity quantization, not total calibration or slope uncertainty.
Next obtain an independent rover-to-site-to-world registration and more
than one illumination before attempting physical intrinsic decomposition.
No automatic promotion.

## Local integrated harness result (2026-12-23 evening)

The reference-only tools were added in the existing Render Harness / Photo
Reference solution folder. Full locked restore/build/Test-CI.ps1 exit 0:
797 log lines containing PASS (prior same count 778; not unique test count).
Portable Go test suites and optional NumPy/Pillow synthetic camera controls
ran locally; actual external NASA images are not needed in CI. No app,
game shader, renderer, asset-loader, or default deployment path changed in
this integration. Actual source/receipt hashes are carried in the linked
experiments; the 15-card Rune lab verifies the bound inverse recipe
snapshots without changing HOLD. No external publication.

## Corroboration using scientific RAD input

The exact Sol 4 paired exposures also have calibrated signed 16-bit RAD
products. The frozen NCC matcher returns the same three disparities on
that representation (24, 27, 30 px); greater numerical contrast does not
increase coverage. The alternate Census descriptor fails two known-positive
synthetic controls and is not run on actual data. See the linked
[matcher result](../stereo-depth-witness/MATCHER-RESULT.md) and
[science diagnostic](../stereo-depth-witness/SCIENCE-RESULT.md).
This is corroboration of the same exposures, not independent XYZ ground
truth. Material decomposition and global scene registration remain
NOT_MEASURED. CI exercises the six baseline matcher and five RAD parser /
matching synthetic controls only, without fetching any source imagery.

## Independent NASA/JPL operational geometry brick

The exact official JPL XYR product for those two exposures is now in hand.
See [XYZ result](../stereo-depth-witness/XYZ-RESULT.md). 271,488 finite
nonzero points reproject at less than 1px. The three sparse witness
locations are missing from XYR; independently checked depth is still
NOT_MEASURED. The valid map provides observed local coordinate/footprint
support for future scale decomposition, without filling holes or implying
world registration. The next reference brick is the aligned UVW surface
normal map; it is geometry, not albedo or radiometric illumination.

## Same-capture normal and solar bricks

The bound rover-frame UVW normal product provides 81,031 unit normals.
64,616 central XYR tangents compare at 4.06 deg median, 26.31 deg P95;
this is numerical estimator agreement, not independent surveyed accuracy.
See [UVW result](../stereo-depth-witness/UVW-RESULT.md).
The distinct SITE-frame UVS product has 271,488 valid unit normals. Its
archived SPICE solar azimuth/elevation and RAD label agree, avoiding a
rover quaternion transform. 270,297 samples support a direct-only
radiance/cosine proxy, which does not reduce variation and is not intrinsic
albedo. See [solar result](../stereo-depth-witness/SOLAR-PROXY-RESULT.md).
The independent layers now directly constrain geometry and incident light;
material remains unknown. Recompose only those observed terms, preserve
all masks, and seek same registered surfaces under another lighting or
closer, independently calibrated stereo geometry. Nothing changes the
runtime renderer or candidate promotion gates.

## Second, near-ground reference

The [Sol 3 near-ground profile](../stereo-depth-witness/SOL3-NEAR-RESULT.md)
is a much denser geometry anchor: 1.51M supported points around 2.5 m from
camera, sub-mm adjacent spatial sampling. Four fixed photo-selected regions
provide 5/11/31-pixel local plane residual profiles and measured support
spans; rock-dominant and soil-dominant observations are not pure material
masks and have unequal support. This is a procedural recipe input, not
promotion criteria. Preserve both acquisitions as separate raw grids.

The [Lego reconstruction graph](LEGO-GRAPH.md) now binds the Sol 3 reference
geometry and scale receipts to one typed, versioned, deterministic F# recipe.
It is a sidecar to the original Lego scene tree. Unknown material and world
position remain explicit, HOLD, no render or scene integration.
