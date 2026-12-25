# Sol4 cross-view radiance result — OBSERVED, HOLD as material

Frozen protocol: CROSS-VIEW-RADIANCE-PLAN.md (commit 864de569).
The actual archived left/right spectral RAD and left XYZ raw map have
the eight camera/data hashes enforced by the adapters; no new fetch,
pixel fill, correction fit to held-out pixels, or GPU activity.
Two independent runs produce the exact same receipt SHA256
8b7d039c68a6900e596a569512a9c6a864c25affb5352d4cdf1e8b0e7ec8dfbd.
Synthetic controls detect absent bilinear radiance tap, a farther
same-right-pixel sample, and validate a known held-out gain.

| Selection stage | Centers |
|---|---:|
| Left XYZ support <=1 raw pixel | 271,488 pixels |
| Fixed grid candidate | 16,982 |
| Complete/local smooth 3x3 geometry | 11,119 |
| Right projected depth/z-buffer | 11,119 |
| Positive valid full RGB samples | 11,118 |
| Calibration / reserved | 5,548 / 5,570 |
| Distinct calibration / reserved 64px tiles | 82 / 82 |

Held-out absolute log-RGB residual, lower is more consistent
(not photorealism or calibrated material):

| Method | Median | p95 |
|---|---:|---:|
| Identity | .080424 | .418960 |
| Global scalar gain | .079450 | .417469 |
| Global per-channel gain | .079695 | .417263 |

Learned right scalar multiplier .989610, RGB .990594/.991232/.986204.
Median log-ratio residual red/green .030755, blue/green .039693
before correction; per-channel correction .030717/.039738.
More complex per-channel gain does not beat scalar gain on the
held-out median and barely changes the tail. Neither is promoted:
small differences, substantial residuals, no independent acquisition.
No evidence of a useful global material correction. Keep the simpler
identity observation as the durable baseline.

The actual right z-buffer did not reject any center after the local
geometry filter, because these are already selected smooth neighborhoods;
its synthetic negative exercises the rejection. The XYZ geometry is
left-supported only, so right-side occlusion and depth errors remain
unmeasured. Left and right exposures are 5.993 seconds apart; this is
not a controlled lighting sweep. No claims of recovered albedo, BRDF,
intrinsic color or physical truth beyond the calibrated input.

Board SHA256 3fe46626436e2f3e3153be3993a439aa0fb82491c36085fd0cfdeae92185c95e.
The radiance panels show sparse three-pixel marks on a shared display
stretch, not interpolation across unsupported pixels. Residual color
is advisory and includes both spatial splits; metrics are held-out only.
Actual receipts, images and full per-tile records in
artifacts/sol4-cross-view-radiance; not Git.
