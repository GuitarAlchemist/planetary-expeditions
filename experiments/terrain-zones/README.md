# Location-sensitive detail: first measured-topography envelope

This is a CPU-only tracer bullet, **not a material classifier or a renderer
change**. Terrain amplitude, scattering and collision remain unchanged.

## Existing seam and reference evidence

- The 1m HiRISE TRN DTM (USGS DOI 10.5066/P9REJ9JN, see
  docs/terrain-source.md) provides elevations, not material or sediment.
  East-west spacing is cos(latitude) m; north-south spacing is 1 m.
- In shaders/pilot/local-soil.glsl, the existing four world-space noise bands
  and baked material rise vary gravel; related PebbleLayout/reliefContact
  logic keeps painted vs actual stones consistent. The local detail has a
  60m full-detail core, fading at 150m, regardless of location. Preserve
  these contracts. Do not independently modify gravel distribution in this
  experiment: doing so could invalidate mesh/shader parity.
- WindRipples experiment uses dustOnly = (1-stones.cover) times existing
  mesh-color ground eligibility, plus the windRipples slope, gravel, roughness
  and footprint rule. This is the prospective **one** consumer of the
  envelope. It already owns material eligibility and antialiasing.
- Sol 4 NASA/JPL PIA23727 (local NASA-color receipt, six soil and six rock
  samples) informs the *illustrative* rocky/dusty foreground. The Sol 4
  CAHVOR camera's site-to-scene transform remains null in reference.json.
- Neretva NASA/JPL/ASU/MSSS PIA26816, sol 1155 (local Neretva pilot
  README), is attached to site52 drive2644, 18.490711126 N, 77.313596989 E.
  Its nearby HiRISE terrain is measured; the camera/lighting and
  repositioned photo crop were not calibrated and cannot produce a
  surveyed sediment map. Neither photo justifies labeling particular
  map posts as sand, gravel, bedding or exposed stratum.

## A small contract

Fit a plane to all 81 native samples in a 9x9 post neighborhood; report
dimensionless grade and detrended RMS in metres. Work in the measured
horizontal scale, not image-pixel units. A missing post, unsupported tile
edge or invalid float makes the entire window unknown. No extrapolation.
The map of soft ripple suitability is the product of two smooth tapers:
grade .05-.20, residual .10-.45 m. They are conservative trial values
selected for this illustrative suppression, not calibrated soil properties.
The PNG stores a grayscale 0..255 envelope, alpha0=unknown (distinct from
known zero). The receipt includes native grid indices, anchor, local frame,
source and sample SHA.

The existing effect weight lies in [0,1]; the proposed envelope can only
multiply it by [0,1], including zero on unknown. No mask widening, no
new strata, no modifications to the pebble mesh or collision. High
suitability means "locally gentle/coherent enough to permit this illustrative
effect IF material rules permit it", not "sand exists here". A steep slope
is not automatically exposed rock either.

## Observed distributions

One pinned native landing tile (18.4447 N, 77.4508 E), one pinned Neretva
tile. 512x512 each; 254016 fully supported native windows, 8128 unknown edge
posts per tile. Identical outputs on two independent runs.

| Metric | Landing | Neretva |
| --- | ---: | ---: |
| Median grade | .03734 | .13539 |
| Median detrended RMS m | .03893 | .07046 |
| Whole tile suitability >.8 | 224725/254016 (88.5%) | 72166/254016 (28.4%) |
| Full-detail core >.8 | 11376/11915 (95.5%) | 129/11922 (1.08%) |
| Core >.8 with both thresholds 20% tighter | 11121 (93.3%) | 69 (0.58%) |
| Core >.8 with both thresholds 20% looser | 11619 (97.5%) | 186 (1.56%) |

This is a robust difference *for these two native topographies* over the
declared sensitivity range, not a confidence interval or proof of sediment
coverage. In particular, gentle bedrock would be equally eligible: material
evidence remains necessary. The measured grids resolve broad landforms,
not centimeter ripples or gravel.

## Replay (no external dependencies)

From experiments/terrain-zones:

```powershell
go test -count=1 -v ./...
go vet ./...
go build -o ../../artifacts/terrain-zones/probe.exe .
& ../../artifacts/terrain-zones/probe.exe <native-landing-json> <fresh-output-dir>
& ../../artifacts/terrain-zones/probe.exe <native-neretva-json> <fresh-output-dir>
```

The command checks source product, native spacing, visualOnly refusal,
sample SHA/size. It reports NOT_MEASURED when no complete neighborhood can
be evaluated. Six synthetic tests passed: metric plane and altitude
offset, NoData and unsupported edges, bowl vs plane, bounds/monotonicity/
no mask promotion over 10,201 combinations, map replay/unknown alpha,
metadata/sample refusal. Actual receipts are tracked in this folder.
Generated PNGs remain in artifacts/terrain-zones/{landing,neretva};
SHA256 landing PNG 0cadba2979bd5294f65fbfcf34786c097ef206301b88265d0d2ab347a7a2134f,
Neretva PNG d9aeda1cc331a8f7451ba4f93096fb48345465743c1e9ca941a8f3fb0be5405d.

## Smallest next *real* test (HOLD until Vulkan validation)

Use a single opt-in world-space texture or terrain attribute for the
envelope, with pixel-center and native-frame conversion; treat invalid
support as zero. Do not interpolate across invalid posts or blend an
unknown edge into a false known value. For joined tiles, compute the
9x9 neighborhood from the agreed native overlap before producing the
map (this single-tile tracer leaves its 4-post boundary unknown).
Multiply the existing windRipples value after its existing independent
dust/stone/gravel mask, not its noise seed or the geometry. If no safe
resource-binding seam exists, do not integrate yet.

Run each of the two sites at fixed pose and Sun, using no-effect,
existing-effect, location-envelope-effect, and independent envelope
diagnostic captures. Reproject pixels to native map coordinates; compare
where the existing dust-only diagnostic and independent valid map support
both permit change. No sky/rock leaks, no newly activated pixels beyond
the original effect, no changed heights or geometry; unknown is
NOT_MEASURED or effect disabled. Include high/low envelope camera views,
a native tile-edge negative, same replay motion/shimmer and GPU cost.
NASA photos inform separate visual preferences, never override these
checks or establish registration. The first falsifying result (e.g.
continuity breaks at tile joins or the mask does not match actual gravel
ownership) stops promotion. Only after this one consumer demonstrates
value consider analogous explicitly sourced gravel/strata contracts.
