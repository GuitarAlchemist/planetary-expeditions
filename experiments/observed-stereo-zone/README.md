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
