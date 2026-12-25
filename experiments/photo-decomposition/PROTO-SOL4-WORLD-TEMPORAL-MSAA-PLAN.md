# MSAA2 continuation of cf1677e

Same 992d1ac executable, stable walk, source geometry, ID masks, and
previous 2x area-reference beauty frames. Capture native-resolution MSAA2
A and B and exact repeats (120 images). Recompute the identical paired
anchors/visibility and projected residuals. Check the previous and new
trace, point-count, per-transition ID count and eligibility exactly.
Retain the 5% sampled B-vs-A temporal gate. Also report B2 compared with
B1 and A1 independently of that gate.

Static performance: AA 1x controls, then mirrored A1,A2,B2,B1,B1,B2,A2,A1
(10 fresh runs, 10s each, no screenshot readback). Same stable view,
120 warm-up then exact timestamp frame range 120–319. Report p50/p95
median-run per condition, all outliers. A2/B2 and A1/B1 are geometry cost
comparisons; B1/B2 is added MSAA cost. A 5% within-mode geometry
regression keeps HOLD for performance. Report optional AA cost without
claiming an FPS or frame latency, and do not silently promote to default.
