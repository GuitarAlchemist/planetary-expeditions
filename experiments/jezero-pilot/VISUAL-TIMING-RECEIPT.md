# F9 timing pilot, 2026-12-23 evening

RTX 5080 driver 617.42, fixed Jezero 1280x720, MSAA 2, Sol4 rocks,
relief pebbles, static weather second 18.5, clouds/dust/shadows loaded,
no screenshot readbacks. Ubuntu stopped; other workers held heavy builds
during measurement. Default renderer remains unchanged without opt-in trace.

Each block 200 consecutive measured GPU frame IDs after 120 warmup.
AA medians 1.048992 / 1.048672 ms, absolute drift .000320 ms.
ABBA GPU medians Configured 1.049008/1.049104, Lean 1.048816/1.048832
(difference -0.000232 ms). BAAB Configured 1.049824/1.049552, Lean
1.049760/1.049952 (difference +0.000168 ms). Complementary difference
-0.000032 ms, below the A/A drift: **no measurable Lean saving in this
scene**. Picture p95 .702944–.708000 ms; total p95 1.052864–1.059776 ms.
Fast was traversed but not measured as a settled block.

Submissions 1870, 3892, 4464; each CSV missing only the final two
unread fence slots, explicitly excluded. Seven actual F9 key-handler
events mapped to matching GPU frame IDs; event-to-successful-queue-submit
14.525–16.557 ms, event-frame gap 16.617–16.720 ms, worst of next ten
16.742–17.237 ms. This is **host submission, not present/display latency**.
No observed keypress hitch in these seven events; no general worst-case
claim. Source diagnostic is opt-in; 8 parser controls including invalid
frame mapping, absent event, captured frame, 67 ms synthetic hitch,
missing tail, bad totals and insufficient contiguous blocks passed.
Artifacts evening-f9-timing/{AA,ABBA,BAAB}-{host,gpu}.csv and summary.json.

## Fast comparison (follow-up, same machine and scene)

With Measure-VisualQuality.ps1 -Compare Fast, A/A, ABBA, BAAB completed
with 1864/3888/4503 submissions, two final GPU slots unmeasured each.
No screenshots. A/A median total 1.063056/1.066336 ms, p95 ~1.23 ms.
Preplanned 120-warmup ABBA first Configured block was bimodal
(p50 .548704, p95 1.04976) compared with final block p50 1.048208.
Cause unestablished; do not hide this first control, or claim a precise
pooled delta from it. Fast medians .711328/.711488. Preplanned
complementary BAAB Configured 1.048544/1.048256 vs Fast .711264/.711808
(-.336864 ms averaged). Shadow pass drops ~.349 ms to ~.006 ms.
Eight actual key events reached queue submission, event-frame gaps
16.339–16.735ms, worst next ten <=16.960ms; no display-latency claim.

Sensitivity analysis (post hoc longer warmup, not a new hardware run):
same raw CSVs, first 600 rather than 120 frames of each segment discarded,
same contiguous 200-frame blocks. ABBA Configured 1.048528 vs Fast
.711584 ms, delta -.336944; BAAB 1.048368 vs .711608, delta -.336760.
The longer warmup makes both complementary comparisons agree;
~.337 ms less GPU work (~32% of drawn-frame GPU span) primarily by
disabling shadows, not a frame-rate promise. Keep the raw initial
anomaly and seek a fresh sufficiently warmed replication before any
performance threshold promotion. Artifacts evening-f9-fast-timing/
summary.json and sensitivity-600-warmup.json.
