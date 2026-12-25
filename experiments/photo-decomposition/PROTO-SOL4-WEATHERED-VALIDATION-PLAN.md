# Weathered slabs validation plan

Use bf418bf's exact built application, nonradial cap mode. Compare
PLANETARY_WEATHERED_SIDES=0/1 with original target pose and Jezero terrain.
No new shaders, no visual knob tuning. One GPU workload at a time.

Motion: existing hidden SHADOW_WALK with native south tile; 30 samples,
fixed camera and Sun trace identical across 8 runs (A/B each repeat,
2x reference and separate native rock predicate masks). Exact A/A B/B and
still frames required. Compare area-average reference residuals at each
pose and change of residual on intersection of eroded rock masks in a
fixed central region (screen-space, not a true world-reprojected metric).
The first native pose trace shows a ~0.8 m eye-height snap when walking
starts at frame 3; report that transition separately from frames 4–26.
No claim about absence of flicker merely from deterministic replay.

Timing: 10 fresh capture-free runs, AA then ABBA then BAAB, 10s each;
validate contiguous GPU timestamp ids/positive finite times and pass sum.
Discard frames 0–119 and take identical frame range 120–319. Report
per-run p50/p95 and median per mode for total GPU, shadow and picture.
Compare AA repeat variability; if AA total p95 differs by >5%, timing is
inconclusive. If A/B median-run total p50 or p95 grows by >5%, hold for
performance. These are static GPU stamps, not interactive FPS/latency.
Do not promote the geometry based on this alone.
