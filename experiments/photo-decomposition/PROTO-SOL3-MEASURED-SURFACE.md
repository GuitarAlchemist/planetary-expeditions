# Sol 3: directly measured surface, rather than invented rock shapes

**Experimental / HOLD**. First radical inverse-rendering tracer: retain the
native geometry and support mask of a real patch, then reconstruct the
scene from independent bricks. No runtime or user main changes.

- Source: Mastcam-Z Sol 3, NASA PDS XYR and RGB browse. Source IDs and
  checksums in [near reference](../stereo-depth-witness/SOL3-NEAR-RESULT.md).
  All four original source file hashes checked, camera time/frame/vectors
  identical; 1,512,780 valid points reproject within 1 pixel.
- Preserve coordinate scale under an orthonormal rigid camera transform.
  Triangulate native grid at 2/4/8 pixel stride only when every underlying
  native sample is valid and edges are bounded (5 mm per stride pixel;
  conservative experimental threshold, not a physical classifier).
  No missing points are interpolated into the exported mesh. Coarse
  levels are distinct subsets; do not conflate coverage with fidelity.

| Native stride | Vertices | Triangles | Supported cells | Shared held-out median / P95 (mm) |
|---|---:|---:|---:|---:|
| 2 | 377224 | 742914 | 75.35% | 0.0816 / 0.3039 |
| 4 | 94043 | 182358 | 74.20% | 0.1340 / 0.4811 |
| 8 | 23432 | 43918 | 71.89% | 0.2435 / 0.9369 |

All three errors use the *same* 87,836 withheld odd-pixel samples;
linear interpolation in the image-grid triangle and metric XYZ distance.
Global plane residual median/P95 = 5.3104 / 28.2359 mm on those samples.
This is compression fidelity to the operational stereo estimate, not
independent survey accuracy. A native midpoint check separately examines
371,457 withheld points on the fine mesh.

Synthetic controls: exact planar slope, invalid interior sample refuses
cell, raised discontinuity refuses surrounding cells. All three exported
NPZ meshes reproduced byte-identically. Shared-support receipt SHA256
b0013de3af466d0e529c4358a9cd4b7569e2f923a52f2ba21e06ebe94327ae84.

Three actual Blender Cycles previews (CPU, 824x600, 12 samples): coarse
neutral and dense neutral same camera/light; dense with changed camera
and light. The editable .blend retains both meshes. The geometry matches
the visible distribution of rocks, shapes and granular relief in the
original source image; it has conspicuous holes around occlusions. Gray
background denotes missing data, not craters. The source browse is
brightened by 2.14x solely for the comparison board. Lighting and clay
material are illustrative, no NASA albedo or calibrated sun. Approximate
pinhole camera (not CAHVOR) raw-grid median/P95 reprojection 2.65/9.77 px;
no pixel similarity assertion or registration to Jezero gameplay world.

## Reproduce

From repo root, with existing NumPy/Pillow, Blender 5.2:
    python experiments/photo-decomposition/proto-sol3-measured-surface.py --reference C:\PlanetaryLocalData\Planetary-Sol3-LegoBackup-20261224 --out artifacts/NEW-sol3
    & 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' -b -t 8 --python experiments/photo-decomposition/proto-sol3-render-blender.py -- (Resolve-Path artifacts/NEW-sol3).Path
    python experiments/photo-decomposition/proto-sol3-measured-board.py artifacts/NEW-sol3

Next: explicit inferred vs observed hole completion with blocked
holdout; then rock-population/scale statistics on held-out terrain and an
opt-in Vulkan mesh coupon. No automatic default promotion; missing
geometry, materials and absolute position remain unknown.
