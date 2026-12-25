# PIA23727 Sol 4 — reversible image-space decomposition

**DIAGNOSTIC_ONLY.** A first measurable Lego brick for inverse rendering,
not an intrinsic image, material recovery, fractal dimension estimate, or
camera registration. CPU only; no AI/model service or GPU.

## Input and fixed masks

Local NASA PIA23727 Sol 4 JPEG, already processed for display, 2083×1250.
Source SHA256 d8a31a47e47fd2bd2957135889b27a65ac603445ad0586906285a42af37881b4.
The manual square masks (six soil, six rock) were copied from the existing
Planetary-Nasa-Color-20261221/echantillons-couleur.csv: all 12/12 coordinates,
radii and translated labels verified by comparing the actual CSV rows.
That CSV SHA256 is ffd9f7af2b39cc67d61515b49f52d6e3ce5baa27c9558790ffa16211b6371b1.
Plan SHA256 9ffc76f83d52953e3475907ecdfd17adbb9a5d90f13d03cf95aff31516dd43ca.
The masks are prior manual hypotheses, not semantic ground truth.

## Reversible, integer scale bands

Three undecimated separable binomial filters ([1,4,6,4,1]/16), with
sequential dilations 1,4,16 pixels, clamped boundaries, integer rounding
after each horizontal/vertical pass. Cumulative support radius 2,10,42 px.
Fine = original−L1, intermediate = L1−L2, coarse = L2−L3, base = L3.
The signed difference telescope reconstructs every decoded RGB8 pixel.
Stored coefficient PNGs use exact opaque RGB16 code = 32768 + signed value.
The contrast-enhanced RGB8 previews are NOT the stored coefficients.

The bands overlap spectrally and their squared energies cannot be added
as an orthogonal energy partition. Measurements are in processed display
RGB code units, not photons, material albedo, actual rock roughness,
scene-linear radiance or metres. In particular, even a pure illumination
step has high-frequency content.

## Verified result

- Five Go tests pass: constant field, pure shadow step, fine checkerboard,
  empty/label/extent mask negatives, persisted coefficient tamper rejection.
- Synthetic illumination step RMS coarse/intermediate/fine =
  11.05/24.29/16.88 display luma codes; one cannot label fine as material.
- Actual image reconstructed from the four stored coefficient PNGs,
  separately invoking recompose without the JPEG. Zero RGB pixels changed,
  zero maximum error. Decoded RGB8 digest for both
  253fd34333255865d68997b32329a0185b7ef9a76c9fe0973a3e148726dab56d.
  Source and independently recomposed PNG SHA256
  a91c292585ce7ded7b8e1a73740fb2716bc5077076dce9a28533c275a496dcc1.
- Aggregate RMS of display luma detail in the fixed ROIs:

| Region | Coarse | Intermediate | Fine |
|---|---:|---:|---:|
| Soil | 1.69 | 2.68 | 2.39 |
| Rock | 37.16 | 23.37 | 9.27 |

These are **local filter responses** at the ROI centers, not pure
within-class texture statistics. A 42px coarse support exceeds the
small manually chosen squares and can sample their surroundings, including
shadows, other material and rock outlines. The actual contact sheet makes
the contour and shadow bleeding explicit.

## Artifacts and reproduction

From this directory:

```powershell
$env:GOMAXPROCS='1'
go test -count=1 -v ./...
go run . C:\PlanetaryLocalData\Planetary-Nasa-Color-20261221\Sol4-PIA23727.jpg sol4-plan.json ../../artifacts/NEW-sol4-decomposition
go run . recompose ../../artifacts/NEW-sol4-decomposition ../../artifacts/NEW-sol4-decomposition/recomposed-independent.png
# Optional presentation only: existing Pillow + Segoe UI, no coefficient computations.
python board.py ../../artifacts/NEW-sol4-decomposition
```

Actual output directory (local):
`C:\PlanetaryLocalData\Planetary-Weather-Motion-20261223\artifacts\evening-sol4-decomposition`.
Contains recipe.json with input/plan, all coefficient SHA256 digests,
metrics per fixed ROI, aggregate metrics, algorithm and limitations;
four exact coefficient PNGs; source and recomposed PNGs; display previews;
contact-sheet.png (SHA256 f490d1e78ea5caf5c619b7899aa4f3247a9a2bd18b76c30bba6a0edcdf44e8d1).
No input photo copied or published to Git.

## Next narrow comparison interface

Reuse the same decomposition/measure core while keeping the input adapter
and recipe separate. An optional renderer input should be its verified
PNG rather than JPEG, with its own content SHA, render commit/scene/camera,
Sun/exposure/tone-map/AA settings, and a prior independently generated
soil/rock mask with IDs and provenance. Existing starting point:
Planetary-Nasa-Color-20261221/echantillons-couleur.csv contains six soil
and six rock samples labeled "Rendu Jezero" for
Planetary-Mars-MC01-20261221/artifacts/gravel-prototype/close1-v2.png,
if that file/hash is still present. The renderer's own mask and ROI plan
must be separately validated; do not apply the reference's pixel
coordinates to the generated scene.

For each ROI, carry footprint in ground metres/pixel plus its source
(registered camera/terrain intersection and uncertainty). Where unknown,
declare scale_unknown: only image-space diagnostics, no physical
comparison. If both footprints are reliable, choose a common coarser
pixel footprint and prefilter before resampling, then apply the same
dilation recipe at matched spatial scale. Keep near/mid/far strata separate
and reject large footprint variation in a patch; do not infer absolute
scale from rough visual agreement. Avoid image upsampling as evidence.
For within-class texture measures, erode separately validated material
masks by each complete filter support radius; missing eligible support
gives NOT_MEASURED (the existing small point squares are neighborhood
responses). Keep geometry/shadow-boundary measures separate.

Compare **distributions** of per-ROI signed-band means, RMS and
quantiles by region/scale/orientation, with matching image-processing
conditions and explicit uncertainty, not pixel-to-pixel NASA/render
differences. Objective measures do not assign band energy to albedo or
light. An independent matched stereo/relief/light witness is required
before narrowing the physical inverse problem.

## Sparse real stereo extension

This second brick imports the independently measured Sol4 calibrated browse pair
from `fdc8f5b6cde485cc65a2529dd4439d4e93a6ef66`. The two witness PNGs contain
green marker overlays; never measure them. The small export adapter imports and
hash-checks the existing CAHVOR witness, which in turn checks the four original
NASA file hashes. It regenerates the same 820x600 gray samples (no annotations)
and records explicit valid-sampling alpha, **not** a material mask. The
unchanged 276302 valid stereo-overlap count matches the source receipt. Direct
comparison with the marked witnesses found zero RGB changes outside the three
7x7 marker boxes per eye (491853 tested pixels per eye). The export manifest
records the PNG hashes; it is a provenance record, not a signed attestation.

Reproduce locally with the existing NumPy/Pillow install and Go stdlib:

```powershell
$ray='C:\PlanetaryLocalData\Planetary-HybridRayContact-20261223'
$ref='C:\PlanetaryLocalData\Planetary-Jezero-Photo-Reference-20261220'
$receipt="$ray/artifacts/sol4-stereo-witness-final/receipt.json"
$out='../../artifacts/sol4-stereo-photo-bands-new'
python stereo_export.py --witness "$ray/experiments/stereo-depth-witness/actual-cahvor-witness.py" --receipt $receipt --left-label "$ray/artifacts/sol4-stereo-pair/left.xml" --left-image "$ray/artifacts/sol4-stereo-pair/left.png" --right-label "$ref/Sol4-RAD.xml" --right-image "$ref/Sol4-RAD.png" --out $out
go test -count=1 -v ./...
go vet ./...
go run . stereo $receipt $out "$out/paired-bands.json"
```

Pinned stereo receipt SHA256:
`919d2037746d53a4e0fffc216b49af9b1fa9067284b7ac11c1d02e722bdbcfe7`.
Pinned witness script SHA256:
`da4bcc5e8bc3859e7be4e428d5eb7d8d98566e0f3ea9a7eb5732509023708b25`.
Actual output under `artifacts/sol4-stereo-photo-bands`: `export.json`,
`left-unmarked.png`, `right-unmarked.png`, `paired-bands.json`,
`paired-bands-repeat.json`. Identical repeated report SHA256:
`404415671b343934661190e04b1af2c753a0c3fb21e3bf9563eeda173a714b7b`.
The only source Markdown and code are committed; inputs and outputs remain local.

All paired measurements use the original 11x11 center patches (121 pixels).
Reusing the prior undecimated decomposition avoids a second filter
implementation. Full square filter supports must be valid in both eyes;
a missing base/coarse support cannot be silently padded into a measurement.
Metres per pixel are **fronto-parallel at the matched center**, Z/f
with disparity-only +/-1px uncertainty; diameter and radius are projected
footprints, not inferred actual sloped surface dimensions.

| Pair | Depth m | cm/px nominal [quantization bracket] | 11px width cm bracket |
|---|---:|---|---|
| 1 | 76.14 | 1.015 [0.975,1.059] | 10.72-11.65 |
| 2 | 67.68 | 0.902 [0.870,0.937] | 9.57-10.31 |
| 3 | 60.91 | 0.812 [0.786,0.840] | 8.65-9.24 |

| Pair | Mean gray L/R | Coarse RMS L/R | Intermediate RMS L/R | Fine RMS L/R |
|---|---|---|---|---|
| 1 | 24.01 / 16.40 | 11.89 / 6.53 | 11.13 / 7.17 | 3.38 / 3.24 |
| 2 | 20.43 / 15.59 | 17.92 / 10.61 | 6.36 / 4.40 | 1.23 / 1.86 |
| 3 | 13.26 / 9.65 | not measured | 10.67 / 6.81 | 2.27 / 2.19 |

10/12 band/patch rows have valid support. Pair 3 base and coarse are
NOT_MEASURED, not zero. Mean-normalized RMS reduces some coarse/intermediate
left/right discrepancies (pair 1 intermediate .464/.437; pair 2 intermediate
.311/.282), but fine relative contrast has stronger disagreement (pair 2
.060/.120). Means are systematically brighter in the left eye. No exposure
calibration is inferred: browse encoding, distortion/interpolation, pointing,
occlusion, differing local structure, and the 5.993s acquisition separation
can all contribute. The center match constrains only the extracted patch,
not correspondence of the entire 2/10/42px filter supports. No dense material
annotation, true scene-linear radiance, or single realism score. Evidence is
sufficient to attach approximate physical scale to sparse spatial detail
diagnostics, not to promote a material/lighting fit.

Three new CPU controls reject non-grayscale annotation, geometry
inconsistency, and invalid support at the farthest coarse boundary while
preserving measured shorter bands. Eight tests total, no GPU or engine change.

## Mission archive batch: multilevel pixel bricks (2026-12-25)

Reuse exactly the existing Go binomial decomposition, signed RGB16 storage
and saved-coefficient `recompose` path. This is an **inventory/diagnostic**
entry point, not a material classifier and not an image downloader:

```powershell
go run . batch '<local-batch-manifest.json>' `
  '<local-NASA-reference-folder>' `
  ../../artifacts/NEW-mission-lego-batch
# For any one successfully supplied source:
go run . recompose ../../artifacts/NEW-mission-lego-batch/sol434-navcam-terrain `
  ../../artifacts/NEW-mission-lego-batch/sol434-navcam-terrain/independent.png
```

Manifest includes exact source ID, official archive page, source filename,
local source SHA-256, Sol, camera, expected dimensions, and a **manual
candidate** class (terrain / rover-dominant / flat-field-or-sky / unknown).
No automated material/sky classification or invented six-rock/six-soil
ROIs. Relative files must remain within the explicitly supplied source
root. Check bounds before decoding: PNG8/JPEG only, opaque display RGB8,
24 MiB bytes, 4096 per side and 4,194,304 pixels per source. At most 64
manifest photos and 64,000,000 decoded attempted pixels per batch. Do not
downsample oversized sources silently. JPEG YCbCr->RGB8 uses the prior
upper-8-bit decoding contract, not a new color calibration. PNG's native
8-bit channels remain exact. Byte and decoded-grid duplicate sources skip
with `DuplicateOf`; conflicting bytes for an already recognized source ID
are rejected. Near duplicates remain unclassified. Missing/invalid entries
are explicitly rejected, valid others continue, overall PARTIAL and exit 1.
Existing output directories are refused. An inventory chunk is not a whole
mission coverage count. No download, GPU or paid dependency.

Every source emits the four exact coefficient PNGs, a compatible `recipe.json`,
`recomposed.png`, a hash-bound `bricks.json`, then a batch summary.
Four full-resolution coefficient bands are tiled without overlaps or holes:

| Layer | Tile size | Filter dilation | Complete image support radius |
| --- | ---: | ---: | ---: |
| Base | 256 px | 16 px | 42 px |
| Coarse detail | 128 px | 16 px | 42 px |
| Intermediate detail | 64 px | 4 px | 10 px |
| Fine detail | 32 px | 1 px | 2 px |

The catalog stores source ID and exact coefficient band digest, tile XYWH,
clipped support XYWH, boundary-extension marker, scale/support in pixels,
signed code range, and per-tile display luma RMS. Tail bricks are clipped to
the native image extent. No independent mask is invented; clamp support is
explicit. Each brick is a display image-space coefficient slice, NOT a 3D
reconstructed object, albedo, mineral or geology. Physical metric support
and archive coverage are UNKNOWN. Every physical seed status is NOT_MEASURED;
no physical seed is admitted by the batch even if an image looks like terrain.
A separately qualified stereo/pose match, native support mask, meter/pixel
and uncertainty witness must precede any geometric seed admission. Existing
`stereo` path remains the narrow registered comparison witness, independent
of this batch. Material and light require separate evidence still.

### Four real local source witness

| Source (manual hypothesis) | Pixel bricks | Fine-band RMS display luma |
| --- | ---: | ---: |
| Sol91 Navcam deck (rover dominant) | 1600 | 6.051 |
| Sol91 Navcam traverse (terrain) | 1719 | 6.492 |
| Sol91 Mastcam-Z right (flat-field/sky negative) | 2635 | 4.186 |
| Sol434 Navcam left (terrain) | 1487 | 6.695 |

All four exact local original URLs/digests are pinned by the manifest.
7,441 pixel bricks total; 4/4 processed, zero rejected or duplicates after
JPEG adapter correction, zero changed decoded RGB8 pixels; all independent
saved-coefficient recompositions produced exactly identical output PNG bytes.
Mastcam flat/sky has nonzero texture response, decisively illustrating why
band energy alone must not be interpreted as rock or sand. Zero physical
seeds admitted. No claim of photo-realism, unknown-geometry reconstruction
or semantic coverage. The four source files and derived output are kept
in local ignored artifacts, never committed.

14 Go tests PASS (including existing illumination-step, checkerboard,
coefficient tamper, Rattle pixel contract and stereo support). New tests
include real-format JPEG conversion, each level's exact pixel partition,
independent saved recomposition, exact byte/grid dedup, conflicting source
identity, altered hash, path traversal, transparency and size budget.

For a scalable mission pipeline first inventory the official archive by
Sol/camera with immutable source IDs, exact local checksums, representative
candidate classes (soil-dominant, rover, sky/calibration, mixed, unknown),
then choose controlled representative chunks and log omissions/duplicates.
Compute counts of listed / verified / decomposed / rejected / registered
separately; accumulate geometric coverage ONLY from independently verified
physical support. This witness is only four selected Sol91/434 examples,
not 275 Sol91 entries or the whole mission. The batch reads no remote pages.

Evidence: the final four-source replay compared 29 generated files byte for byte, including report SHA-256 `962c6a148e8ef9a8502170cbf4efeb065ad7300bebd416fa4cb3056476df1d8b`.
The existing independently computed Go convolution/storage oracle and
`../rattle-lego-proof` scalar theorem cover the widened signed RGB8
arithmetic: `c+(b-c)+(a-b)+(src-a)=src` for all codes in [0,255].
The previous Rattle proof is reused as an arithmetic contract; Rattle was
not rerun for this batch, nor does it formally prove the Go batch or PNG
library. `../rattle-lego-admission` independently requires matching body,
frame, units, sources, observation and support before world composition;
none of these are derived here from mere file-hash format or class labels.
The new label mutation checks that candidate classes never change pixel
bricks and rejects a fabricated measured-physical label.