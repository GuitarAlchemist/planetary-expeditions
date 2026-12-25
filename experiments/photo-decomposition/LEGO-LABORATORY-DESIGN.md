# Photo → observation → multiscale seed → Lego composition → render QA

This is an incremental extension of the existing F# graph, not another
engine, scene description format or weighted realism score. The original
Lego scene tree places instances; the typed DAG produces evidence and
recipes. IX routes bounded experiments, DuckDB records receipts, Rune
may display them, and Vulkan draws the result.

## Shared concerns, independently measurable

| Concern | Inputs and recursive scale | Output | Forbidden inference |
|---|---|---|---|
| Context / macro | orbital native DTM, orthophoto, world/frame, geological region | terrain extent and topographic family | orbital pixels cannot define individual stones |
| Surface / meso | registered stereo left/right, XYR/mesh, native masks | measured silhouettes, points/triangles, roughness distribution, visible support | hidden backs and overhangs are unknown |
| Geometry grain / micro | complete native windows, local metric plane and signed orthonormal Haar bands | GeometrySeedBank → GeometrySeedEvidence | sample spacing is not absolute precision, amplitude is not grain diameter |
| Appearance / micro | calibrated radiance/photometry with angles; browse as display-only | PhotoContrastRecipe → PhotoContrastEvidence | display contrast, a bright point or a dark hole cannot measure intrinsic material |
| Lighting / atmosphere | known Sun, calibrated observations, separately hypothesized scattering | lighting constraints or explicitly assumed settings | no baked shadows in albedo |
| Synthesis | world-conditioned compatible seed distributions, fixed recipe and seed, explicit inferred cells | candidate scene tree/mesh/material hypotheses | never silently promote inferred to measured |

Hierarchy is physical, not simply 32/64/128 image pixels. Each level
stores footprint metres, native spacing, spectral/range/shape
descriptors, source hashes, support and partition. Haar detail is a
scale decomposition, not proof of fractal dimension. If later data
supports a self-affine/fractal model, compare a two-number power law
against the empirical multiband bank at identical physical footprints;
use the simpler model if it genuinely generalizes. Avoid transferring
Mars dust/weather to airless moons.

## One typed graph, two preserved source identities

The new actual graph is graphs/sol3-supercam-laboratory.json:
    geometry-seed-bank@1 -> seed-bank-audit@1        (GeometrySeedEvidence)
    photo-contrast-recipe@1 -> photo-contrast-audit@1 (PhotoContrastEvidence)
           both -> illustrative-plan@1 (IllustrativePlan)

It is an exploratory cross-capture plan (Sol3 and Sol37), not a registered
surface. It can never emit IntrinsicMaterial or an authorized render.
The adapters verify pinned receipts and actual source-file hashes,
every seed NPZ digest, and the SuperCam recipe/input digests. Runtime
audit checks finite metric spans, unique seed identity, Haar energy
conservation, level support and observed/inferred/exterior accounting,
display contrast scale and assumption status. The F# type provider uses
the same existing registry and refuses a contrast connection to an
IntrinsicMaterialPort. Real geometry/colour evidence stays separately
typed at runtime; a synthetic PASS cannot upgrade material or render.

Actual run: 24 geometry seeds, 32 and 64 sample levels; seven SuperCam
contrast bands 0.051–3.274 mm; all actual source hashes checked. Two
runs produce exact identical plan SHA256
e0f84dd49bd36a7571dabbe8c1ea992a6eac1ba83aa018e64cfbd269e257beac.
Ten negative CI controls and compile-time wrong-contrast refusal pass.
F# 11 type provider build clean; generated handles compile. This binds
the experimental plan, not scientific accuracy, photorealism, rights or
default scene promotion.

## QA gates and feedback loop (existing render-qa; not a new scheduler)

1. Source identity: official IDs, UTC/site/drive/pose, model/camera, units,
   digests, rights. Distinguish stereo reconstruction Y/N and calibrated
   photometry Y/N. Missing evidence = NOT_MEASURED.
2. Decomposition: exact reversible bands on native supported samples;
   conserve energy for orthonormal Haar; report complete window count and
   per-axis metric span. Reject annotations, holes, boundaries, and
   unsupported bins; keep observation/inference mask as separate data.
3. Calibration vs independent transfer: partition by region before fitting,
   hold independent Sol/site out; use matched footprints in both axes,
   same camera/exposure and support metrics where appropriate. Holdout
   scores viewed while selecting variants are retrospective, not blind.
   Compare multiband library against planar, nearest/single-band and
   simple power law. Distributions, coverage and each band are separate;
   no average score may hide a missing category or failed macro band.
4. Recomposition: compare observed-coordinate preservation, support mask,
   geometry/normal/height error, boundary and collision checks; prove
   replay exact. Explicitly label inferred and unknown. Inferred fill
   requires artificial-hole control, never treated as true unseen 3D.
5. Render: measure representative same-view, same-light A/A/B/B stills;
   close/mid/far physical scales, world-point temporal and independent
   mask checks, GPU timing distributions, not beauty-score-only. Keep
   separate human/agent visual critique and measured performance.
6. Promotion: only reviewed candidates from a clean isolated worktree.
   HOLD when any required proof missing, FAIL on genuine contradiction,
   NOT_MEASURED on missing support. Human judgment can reject a numerical
   PASS. Nothing publishes unreconciled source/derived assets. Root owns
   budget, one GPU at a time, no repeated variant without new evidence.

## What the current evidence changes

Sol3: 32/64 sample banks reduce same-acquisition distribution discrepancy
vs a single seed, but 128 is NOT_MEASURED. The independent Astra Sol16
check used the four predeclared photo regions, complete native windows
and physical span matching (0.75–1.25). 32: 39 comparable / 90 attempted,
median eligible-bank error lower than single in each region, but
systematic overprediction for S16A and underprediction in coarse bands
elsewhere. 64: four comparable / sixteen attempted, one coarsest-band
ratio 12.57; wider stride completely abstained. This is a partial
transfer, not a universal library; preserve 64 on HOLD and use 32 only
with support-aware scope. Sol22 is reserved as a different rocky
acquisition before any additional fitting.

SuperCam Hedgehog: seven display-contrast scales, reconstructed with
four bands plus glint layer. 4–9% mean relative error on a different
part of the same rock; independent replay exact; contrasts in a
second stitch changed 16–21%; glint coverage and morphology fail.
No true PBR recovered. Next use calibrated RMI (the actual source
products referenced by the labels) and a different rock. Keep
SuperCam data in the observation branch.

Vulkan: the physical stage validates rendering without stock changes.
Treat dense 1 mm as reference, 2/4 mm as LOD hypotheses, do not promote
a cheaper level that loses fine grain. Next experiment compares coarse
geometry + scale-appropriate normal/displacement vs dense, with temporal
and cost tests. Use deliberate non-colliding detail; no hidden terrain
changes. This is the practical route from fractal Lego to production.

## Reproduce local lab graph

From repo root:
    dotnet fsi experiments/photo-decomposition/lego-reconstruction.fsx --lab-graph experiments/photo-decomposition/graphs/sol3-supercam-laboratory.json artifacts/sol3-lego-seed-garden-dense/receipt.json artifacts/sol3-lego-seed-garden-dense C:\PlanetaryLocalData\Planetary-Sol3-LegoBackup-20261224 C:\PlanetaryLocalData\Planetary-Lego-SuperCam-20261224\artifacts\lego-supercam-hedgehog\receipt.json C:\PlanetaryLocalData\Planetary-Lego-SuperCam-20261224\artifacts\lego-supercam-hedgehog\recipe.json artifacts/supercam-hedgehog-sol37 artifacts/NEW-lab-plan.json

Plain FSI without args runs portable synthetic controls in existing CI.
Do not commit raw or derived source assets. See EXTERNAL-REFERENCE-SOURCES.md
for licence gating.

## Fable seam (optional authoring UI)

The shared F# topology and port registry now live in lego-graph-spec.fs,
without System.IO or System.Text.Json dependencies. The .NET JSON parser
and file adapter remain in lego-graph-json.fs, and file hashes, physical
evidence and render gates remain native. Type provider and FSI use both
modules and continue to use the same pure validator.
[Fable's compatibility model](https://fable.io/docs/javascript/compatibility.html)
makes the pure topology a candidate for browser reuse. The actual first
web test should transpile only the pure shared module and check one
valid graph plus reversed-port, cycles, unsupported block and material
refusals against .NET. Do not port native file inspection, source rights,
GPU execution or authorization to the browser. Do not add a Node daemon
or duplicate the physics. Fable 6 is presently beta; use a supported,
pinned release if a local prototype is justified. No Fable compiler was
installed or transpilation attempted in this refactor; .NET tests and
F#11 generated handles pass.
