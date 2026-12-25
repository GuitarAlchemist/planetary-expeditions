# Sol4 candidate material map: frozen first trial

The goal is a spatial **appearance-family observation** suitable for a Lego
recipe, not a semantic material, albedo, normal map or photorealism score.
Use the existing hash-bound cross-view XYZ/RAD eligibility procedure exactly.
No new images, inferred missing geometry, GPU, or training services.

Fit three anonymous appearance families (A/B/C) on left-eye chromaticity
log(R/G), log(B/G), using only existing calibration checkerboard tiles.
Scale coordinates by training median absolute deviation; deterministic
initial centers at 1/6, 1/2 and 5/6 ranks on standardized red-minus-blue.
At most 25 Lloyd iterations; empty cluster fails closed. Fixed three classes
are an exploration, not a claim of three lithologies. Evaluate the same
classifier on both eyes of reserved tiles, without refit. Reject centers
with cross-eye disagreement, max absolute log-RGB residual >0.15, or
nearest-to-second nearest squared-distance margin <0.25 in either eye.
Unknown remains unknown. Report total support, held-out class agreement,
stable coverage and per-class counts; report HOLD unless at least 80% of
held-out eligible centers agree, 25% pass stability, and every class has
at least 100 stable held-out centers. Even passing cannot promote albedo,
semantic labels, or trigger runtime changes: independent observations and
material annotations are required. Emit sparse CSV with real XYZ/raw pixels,
both labels and the disposition; map no interpolation. Verify deterministic
replay and synthetic gain invariance/mismatch/low-margin rejection.
