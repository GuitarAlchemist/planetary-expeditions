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
  Each contributing normal must be connected by at most two **accepted triangle edges**,
  including the intermediate normal and crease check. Close disconnected islands do not blend.
- `--observed-zone-pigment` (Sol15 or Sol16): two illustrative pigments blended by
  height relative to the source-specific geometry-only fitted plane (8–25 mm transition).
  Never copy a source photo pixel into the scene. Sol15 uses only its own coefficients.

Reproduce the NumPy-only offline derivation using the matching **original** PDS signed
big-endian spectral RAD image (not the browse image):

    python experiments/observed-stereo-zone/derive-pigment.py --sol 15 --source <pinned-source-dir> --rad <original-private-RAD.IMG> --out <new-private-receipt.json>

Repeat with --sol 16 and its corresponding source. The script checks every input SHA256,
requires finite nonempty bins and a full-rank plane, and refuses to overwrite an existing receipt.
The no-data guard test is `python -O experiments/observed-stereo-zone/derive-pigment.py --selftest`.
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

Historical prototype evidence (before accepted-edge connectivity hardening) preserved the stock mesh SHA256 values above. All 8,800,923 Sol16
positions and colors match stock for smoothing; 8,800,750 normals changed (minimum
normal dot 0.8444713). Its combined pigment patch changes 2,018,744 colors with positions
and smoothed normals identical. Sol15 pigment changes 1,972,793 colors with all 7,447,926
positions and normals identical. Synthetic CI tests include crease and gap exclusion,
per-source pigment endpoints and midpoint, and incompatible-mode refusal. Real GPU and
motion validation are separate; neither recipe is enabled in the playable scene.

The connected-normal revision adds synthetic disconnected-endpoint, valid two-hop, and intermediate-crease checks. The original private Vulkan parity and normal-change counts describe the previous smoothing prototype, not this revised algorithm; rerendering the revised Sol16 variant is pending. No change to source positions, pigment-only mode, or stock mesh is intended.
