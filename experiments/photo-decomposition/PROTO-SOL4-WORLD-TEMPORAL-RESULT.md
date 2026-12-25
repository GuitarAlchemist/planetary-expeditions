# World-point residual: measured regression, HOLD

Stable-height walk from 992d1ac, same exact executable/terrain/scene.
180 new beauty captures (A/B native and repeats, each 2x reference).
All native A/A B/B frames exact, every beauty and previous GPU ID pose
trace exact ffb244f4ae0a2990b9f152f9e89a4d10c998152dd8f69058f09bfc143fc6cdf9.
Fixed anchor cohorts at frames 0,18: 256 paired interior ID pixels,
zero anchor rejection. Actual ray intersections define one fixed point
in each geometry per anchor (not the same world position across
distinct geometries). Projection round-trip max 3.9e-13 pixels; mirrored
horizontal projection 512/512 round trips rejected. 4336 subsequent
nearest labeled-surface visibility checks including both variants;
GPU ID footprint gate and independent CPU distance check. Exclusion
counters record the first failing mode, not comparable occlusion rates.

After inspecting the unchanged pose trace, frame 27 is stationary too.
Preserve original receipt then rescore the same captures using actual
pose equality: transitions 1,2,27,28,29 exactly zero in both variants.
No change to support, geometry, frames or 5% acceptance threshold.
All 23 moving transitions measured, 1453 paired point-transitions total,
minimum 44 points and 9 distinct IDs per transition (required 16 and 3).

Pooled world-tracked area-reference residual-change RMS in display RGB:
A 4.787231 -> B 5.066959 = +5.8432%. This breaches the predeclared 5%
sample gate. HOLD, no default enablement, no relaxed thresholds.
The prior screen-space proxy found +2.5%; this stronger test finds
more temporal variation on the paired visible samples. It is not
full-scene flicker/per-pixel optical flow or independently confirmed
silhouette quality. Static GPU timing from the previous task remains
unchanged and does not establish temporal visual quality.

Original receipt SHA256
6d0f6df7001a28e2d7e09ad338a5b0e5ad4ee802e58e071b4696d9b0dd68406e;
stationary-classified rescore
fae78c45b476cd18caba5610002a4183a38254372ae9bbfc1f1ac6da448f8322.
All source captures are in artifacts/sol4-world-temporal. No production
code or shaders modified. Next: test MSAA2x on both geometries with
the same 2x references and same tracks, measure total GPU cost
separately, and keep the existing default if the candidate still fails.
