# MSAA 2x continuation: large absolute gain, geometry gate still HOLD

Exactly the cf1677e geometry, camera, previous ID masks, 2x area-reference
beauty, 256 anchor pairs and common support. 120 new native MSAA2 Vulkan
captures, runtime logs confirm the two-sample mode; A/A B/B exact. Same
23 moving transitions and 1453 paired point-transitions.

| RMS moving world-point residual | 1x | MSAA 2x |
|---|---:|---:|
| A original | 4.787231 | 2.512053 |
| B weathered | 5.066959 | 2.776504 |

B2 improves by 45.20% vs B1 and 42.00% vs A1. A2 also benefits. B2
is 10.527% above A2, so the predeclared 5% same-mode geometry gate
remains HOLD. This is not whole-frame/edge flicker proof.

Same binary, stable view, capture-free 10 runs with GPU timestamps.
2000 selected frame stamps, all raw runs included. Median-run totals:

| condition | p50 (ms) | p95 (ms) |
|---|---:|---:|
| A1 | .460864 | .464880 |
| A2 | .465984 | .470704 |
| B1 | .455376 | .464576 |
| B2 | .464784 | .470960 |

B2 vs B1 p50 +2.066%, p95 +1.374%; geometry B2 vs A2 -0.258% p50,
+0.054% p95. One A1 control run has p95 4.084288 ms vs .464160
on its immediate replicate, so the tail measurement is noisy and
cannot establish absence of rare stalls. Median costs remain informative
for this static view; no FPS or moving cost claim. No change to defaults.

Motion summary SHA256 57b3218a8af95fbe7583d2cbb30ecad490c79719779193d8d43f62598803cb7e.
Timing receipt 9d8e666ebe8c8c8b51e4b0b8d68b60c83f23a9cb6401da1be37b8cddafd31fc4.
Choose B2 for opt-in integrated demo, not automatic promotion.
