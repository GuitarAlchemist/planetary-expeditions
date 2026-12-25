# Sol3 multiscale Lego seeds and conservative completion

HOLD. Goal: replace a random procedural seed with a source-bound geometric
observation, its physical footprint, and signed multiscale coefficients,
then render a plausible illustrative composition without falsely labeling
unknown geometry/material as observed.

## 1. Conservative small-hole completion

Fixed 32x32 nonoverlapping test windows, 3px complete ring, affine XYZ fit.
Reject missing ring, discontinuities, residual RMS >0.45 mm, P95 >0.9 mm,
and out-of-range predictions. Test synthetic plane, step, missing ring,
Haar constant/checkerboard/Parseval. All pass.

| Withheld square | Accepted / eligible | P95 affine / nearest (mm) | Verdict |
|---|---:|---:|---|
| 5 | 409/441 | 0.606 / 1.711 | PASS |
| 9 | 305/441 | 0.807 / 2.699 | PASS |
| 17 | 132/441 | 1.055 / 4.652 | HOLD |

Same-capture heldout; not independent stereo truth. Wavelet 2D orthonormal
Haar on local plane-normal displacement, 2/4/8/16/32 native samples.
Full-window pooled detail ratios at size17 drop to 0.646 at 32 samples;
at size9 min 0.942. Large smooth fill rejected. Ratios include observed
unchanged area; do not confuse them with energy inside the hidden hole.
Actual 240 small components admitted, 862 inferred raw pixels,
1,512,780 measured unchanged, 463,958 unknown. Native fine triangles
742,914->744,664, with old triangle cells preserved. No propagation from
inferred pixels. Completion receipt SHA256
43d3edd3ed849aaaa4475a7a1d39479d0998b8563737a7f05aa26a81dc0ef993.

## 2. Geometric seeds

Use full-support, nonoverlapping windows with a fixed left/right spatial
split. Detrend by local plane; retain metric footprint, signed orthonormal
2D Haar coefficients, RMS and original source pixel region. Exact
recomposition (absolute numerical error <1e-12 m). Select 12 diverse train
seeds per level via farthest-point normalized log-energy distance, no
held-out adaptation. Energy distance on held-out distribution, lower better:

| Native window | Train / held | Single / diverse |
|---|---:|---:|
| 32 | 361/623 | 1.224975 / 0.664562 |
| 64 | 40/99 | 1.536641 / 0.528832 |
| 128 | 0/6 | NOT_MEASURED |

24 serialized seed hashes are identical between both terrain variants.
This is same-acquisition coverage-limited distribution evidence, not
validation of a universal rock/soil classifier or a realism score.
Complete windows overrepresent smooth exposed surfaces. All sizes retain
their measured per-axis spans; the raw sample scale is not a universal
ground distance. The larger rock inventory is not represented faithfully
by these small seeds alone.

## 3. Illustrative quilt and actual Blender rendering

Rasterize native camera-local XYZ to a robust approximate ground-plane
chart, keep max observed height per bin. No shift to the gameplay world.
Missing bins inside the convex hull are *hypotheses*: a nearest-height
transition decays with distance to measured support, blended with observed
seed residuals using deterministic seed=37, 50% overlap; reflected boundary
samples and rotations are illustration, not physically inferred hidden
surfaces. Outside hull stays unknown. Dense variant uses all valid native
points and 1 mm grid; older variant uses stride2 at 1.5 mm. No original
mesh or observed bin is altered. The grid is an approximation, not a
survey preserving exact point locations.

Dense physical extent approximately 0.85 x 0.91 m; 585,321 observed bins
and 65,140 inferred bins in hull (89.99% observed). 125,651 exterior bins
excluded. Actual Blender Cycles 1,297,400 triangles with neutral
physically-inspired dust/stone colors, illustrative sunlight and small
procedural bump. Dark/bright lighting renders show actual geometry, not
a baked photo. Camera differs from NASA image, and material/light are
not calibrated; the real source has sharper grain and richer rock
appearance. The comparison board is qualitative and the source image is
brightened 2.14x for visualization. Map green=observed bins, amber=inferred.
No promotion, no claim of photorealism. Dense receipt SHA256
2443bea3f17ce8e97828e73326dcb50cad1cf22e35f70f5282175630d258df0d.
No ESA/CNES or NASA original assets or derivative seed files committed.

## Reproduction

Existing Python NumPy/SciPy/Pillow, Blender 5.2. Run from repo root with
the original verified local Sol3 reference and prior measured surface:
    python experiments/photo-decomposition/proto-sol3-conservative-completion.py --reference C:\PlanetaryLocalData\Planetary-Sol3-LegoBackup-20261224 --prior artifacts/sol3-measured-surface-radical-repeat --out artifacts/NEW-completion
    python experiments/photo-decomposition/proto-sol3-lego-seeds.py --reference C:\PlanetaryLocalData\Planetary-Sol3-LegoBackup-20261224 --prior artifacts/sol3-measured-surface-radical-repeat --out artifacts/NEW-seeds --dense
    & 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' -b -t 8 --python experiments/photo-decomposition/proto-sol3-lego-garden-blender.py -- (Resolve-Path artifacts/NEW-seeds).Path
    & 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' -b artifacts/NEW-seeds/lego-garden.blend -t 8 --python experiments/photo-decomposition/proto-sol3-lego-balanced-light.py -- (Resolve-Path artifacts/NEW-seeds).Path
    python experiments/photo-decomposition/proto-sol3-lego-lab-board.py artifacts/NEW-seeds artifacts/sol3-measured-surface-radical/nasa-source.png

Next: independent geological seed transfer; compact macro geometry and
fine normal/displacement, localized rock populations and SuperCam material
coupons. Integrate only after matched temporal/performance evidence;
one dense 1.3M triangle specimen is not a scalable production terrain.
