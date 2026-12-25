# Contact shadows: hold a sharper filter until stability is demonstrated

2026-12-23, branch `proto/contact-shadow-20261223`, base `6ccd03a`. CPU-only diagnostic; no rendering, no GPU kernels, no edits to the running demo. Candidate **HOLD**, not a renderer fix.

## What's already there

- The Jezero shadow pass is orthographic, radius 60 m; 2,048 samples span 120 m, or **5.859 cm per texel measured on the light plane**, not on the receiver. A shallow Sun enlarges this spacing on the ground along its projection. The `PLANETARY_FINE_SHADOW_MAP` option already selects 4,096. `shadowSampler` uses linear comparison filtering; `jezero-look.frag` and `ingenuity.frag` sum 3x3 taps with equal weights. Both cast shadows from the real geometry. The shadow rasterization uses constant and slope bias (2.0, 2.5); these are not straightforward physical distances in all cases.
- `local-soil.glsl` already evaluates a world-anchored, LOD-faded procedural contact approximation for relief pebbles (`reliefContact`, 3x3 cells). It multiplies both direct visibility and the ambient sky term separately. It does not recover all contacts from the larger Sol4 meshes or rover support points. Do not add global SSAO just to duplicate this effect.
- Prior real GPU shadow-only results (existing `Planetary-ShadowMap-AB-20261222/analysis-wide.log`) show 10-degree Sun, identical controls, large adjacent changes >.15: 97 baseline / 525 naive 4K / 141 wide 4K of 45,269 comparisons. At 30 degrees: 30/184/25 of 22,330. Candidate wide 4K therefore did not consistently beat baseline.

## Numerical contact-filter model

Run from `experiments/ray-oracle`:

```text
go test -count=1 -v -run TestContactFilterModel ./...
```

For synthetic axis-aligned opaque boxes above a flat receiver, each sample first cross-checks the independent exact integer ray/closed-halfspace projected hull oracle. Width 0.5, 1, 2, 3 texels (nominal; oblique projected width differs); vertical and 36.87-degree light (4:3:5); 16 subtexel grid origin phases. Compare exact point visibility to a model of bilinear interpolation of four binary comparison texels, then compare nine equally weighted taps against separable binomial 1:2:1 x 1:2:1. Both filters use nine sample invocations.

| Nominal width, vertical | Mean absolute visibility error, equal -> binomial | Worst phase span, equal -> binomial | Interior leak, equal -> binomial |
|---|---:|---:|---:|
| 0.5 texel | .05998 -> .05723 | .11111 -> .25000 | .93750 -> .88184 (1 interior witness only) |
| 1 texel | .07328 -> .06657 | .33333 -> .46484 | .82639 -> .72873 |
| 2 texels | .06455 -> .05664 | .55556 -> .46875 | .52324 -> .43750 |
| 3 texels | .05287 -> .04591 | .43750 -> .44531 | .35514 -> .29287 |

Eight of eight fixtures gain static accuracy; six of eight regress in worst phase span. The half-texel fixture more than doubles worst sensitivity. **Static improvement is not enough to ship.** The passing CPU test explicitly detects this trade-off and prints `HOLD`; there is no inserted shader, flag or added work in the scene. No assertion about image quality, GPU time or actual motion: phase shift is a robustness proxy for unresolved geometry, not a camera-motion capture. The model does not include depth quantization, bias, triangle raster coverage, slope, GPU interpolation implementation, physical solar angular size or material occlusion.

## Next bounded GPU gate (when GPU is free)

1. Reuse the earlier synthetic calibration stage concept, but fix the shadow radius to 60 m to match Jezero. Create surveyed axis-aligned boxes with 3, 6, 12, 18 cm widths, heights of each same order, including a near-ground tread-size box, plus two larger boxes representing control blockers. Use explicit camera pose and 0.5°/10°/30°/vertical Sun cases as supported by valid geometry; keep exact CPU ray oracle vertical and selected rational oblique lights as initial controls. Do not copy prior candidate bias settings.
2. For each test, record actual matrix and map size, label each sampled world point by exact ray/hull agreement at the true raster sample point. Separate tangent and near-boundary points; avoid interpreting mixed hardware-filter pixels as strict binary comparisons. First run unfiltered diagnostic to check blocker/receiver ordering and map projection, with direct-sun probe and receiver height as already used by walking replay. Explicitly mark missing/occluded samples as NOT_MEASURED, never zero. Control with blocker removed, sun reversed, receiver-only, and common sample mask. For shadows after filtering, measure leak in required interior samples, false darkness outside, and kernel profile width; use exact oracle as geometric witness, not as a calibrated soft shadow image.
3. Do not modify the renderer before establishing those failures. If **subtexel visibility is the problem**, test a contact-local candidate instead of multiplying all shadow taps. Use only the existing small-pebble analytic contacts, retune only if a measured defect exists. A distinct future rover ambient-contact candidate could derive six wheel anchors from `RobotPilot.Grounded` actual support vertices, gate to measured ground near anchors and stop at a small world/screen footprint. This would attenuate ambient light only, not invent directional shadows, and cannot be evaluated from photos alone. For any added contact, require parked/absent/flying robot witnesses and no modification outside the defined relief/receiver mask; no contact on the moons or labels. Do not introduce a runtime AO pass with no demonstrated need.
4. Compare fixed-geometry surface trajectories with the same world sample masks and record `p95` temporal span, counts of adjacent visibility jumps >.15, thresholds and explicit shadow-contact leak. Keep baseline unless static contact leak improves **and** no material regression in temporal stability, false darkness, unchanged witness bytes and measured p95 GPU cost on 720p/1440p. Retain raw values rather than invent a composite score. Current candidate is held based on CPU evidence; GPU acceptance and renderer performance remain NOT_MEASURED.
