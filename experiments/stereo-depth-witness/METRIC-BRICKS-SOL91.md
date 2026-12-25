# Sol91 observed metric LEGO bricks (CPU coupon, transfer HOLD)

A local-metre coupon, not a physical terrain recipe, not a NASA likeness
score. Reuses the native Navcam adapter from NATIVE-NAVCAM-COUPON.md.
The source receipt is pinned to the official-acquisition witness
4d96903e08054a960585fda341fc5aecf071a95c057eab051623b9ca3c41f919.
All eight local PDS XML/IMG files are checked against it before adaptation.
The same crop, ROVER_NAV-to-SITE transform and companion-product mask are
used; 1,060,970 of 1,105,920 native pixels support the crop. CAHVORE centres
are checked (0.424386 m baseline), not independently reprojected. Local
SITE_FRAME_4 metres are taken from the pinned XYZ product; not a global
alignment. No material or semantic rock/sand masks are fabricated.

The extractor bins exact SITE X/Y into native-scale square tiles. It
requires an expanded native pixel bounding rectangle with no missing
samples; rejects edge-on, degenerate or too-long triangles (edge <= min
75 mm, tile size/3); permits only adjacent native corners within the tile;
rejects orphan vertices; and requires >=90 of 100 fixed XY probes to fall
in the union of accepted triangles. The 100 probes are sampled support,
NOT a proof of 90% continuous area or of unseen surfaces. Native sample
spacing, slope from native triangle normals, relief and projected density
are descriptive, not uncertainty or classification. Tiles at different
scales need not be nested; this is a small independent coupon inventory.

The exported JSON stores each original XYZ float and corresponding native
pixel, indexed triangle faces, coordinates, units, receipt digest and
limitations. No filled holes, smoothing, extrapolation or invented
vertices. The independent consumer verifies SHA and reconstructs each
XYZ float directly from PDS image offsets, checks native pixel adjacency,
metric bounds, edge lengths and independently recomputes occupancy via
barycentric coordinates. This links the emitted file to an independent
implementation, not formal refinement of the camera model.

| Size | Tested | Accepted | XY probes | Vertices | Triangles | Edge median (mm) | Relief (mm) |
| --- | ---: | ---: | --- | ---: | ---: | --- | --- |
| 5 cm | 39 | 2 | 100/100 each | 1586 | 2910 | 2.20 / 2.00 | 12.19 / 5.92 |
| 10 cm | 38 | 2 | 100/100 each | 6985 | 13419 | 1.99 / 1.85 | 24.58 / 57.45 |
| 20 cm | 166 | 2 | 100/100 each | 4985 | 9490 | 5.26 / 5.20 | 13.70 / 10.88 |
| 50 cm | 84 | 0 | NOT_MEASURED | 0 | 0 | - | - |

Each level stops after 2 accepted tiles, or exhausting bounded candidates.
50 cm abstention is retained, not fixed by inventing support. Across the
six exports, 13,556 native XYZ vertices exactly match source bytes and
25,819 faces are native-adjacent. Counts can overlap across scales.
The 6 brick files plus report repeated byte-for-byte, report SHA-256
388ab7e0bf68252a0ca02d2f86ee82e75601dafa4e60a57744fb2461f442a4cc.
A +1 mm vertex mutant with a fresh brick SHA was refused by the independent
oracle (exit 2, reconstructed vertex differs from native XYZ). Synthetic
positive planar patch and missing native sample, long edge, incidence,
NaN, degenerate and containment negatives pass selftest; the original
native coupon selftest still passes. Full project .NET 11 build succeeded,
3 existing warnings, zero errors.

Reproduce before renderer initialization (no GPU):
```powershell
$exe = '.\src\PlanetaryExpeditions\bin\Release\net11.0\PlanetaryExpeditions.exe'
& $exe --native-metric-bricks-selftest
& $exe --native-coupon-selftest
& $exe --native-metric-bricks $src $freshOutput
& $exe --native-metric-bricks-verify $src $freshOutput
```

Existing Rattle LEGO admission contract requires well-defined body/frame,
units, source, observed support before composition; this coupon preserves
those fields and refuses substitution of its source receipt. Formal
Rattle was not rerun. The observer/companion geometry is not an independent
physical accuracy assessment. Independent reprojection, cross-view
occlusion confirmation, geographic transform and geologic/material masks
remain NOT_MEASURED. Recipe transfer remains HOLD. No GPU, active scene,
network or raw asset commit.
