# Weathered slabs: GPU timing passes, temporal proxy remains advisory

Same bf418bf-built executable, nonradial cap style, one GPU process.
Eight 30-frame deterministic Vulkan walks: 240 images, same camera/light
CSV SHA256 5ed2fbe1d048bf1a813f3ca40f47ea2bfc73d2e2f20c0c495b7c2bab55cd17f7.
A/A and B/B 30/30 exact PNGs, stationary beginning/end exact. At frame
3 the existing walking camera shifts from a provisional 1.2m eye to
nominal 2m, a ~0.8m discontinuity shared by both variants. The first
score failed loud on insufficient overlapping support. Rescoring the
same captures kept the 100-pixel requirement and explicitly marked that
transition NOT_MEASURED (85 pixels); no recapture, no threshold change.
All 30 spatial frames and all 23 continuous transitions (4–26) had
support. On common eroded predicate masks and the fixed central ROI:

| Metric (display RGB levels) | A | B | Relative |
|---|---:|---:|---:|
| Mean per-frame spatial reference RMS | 8.6191 | 8.5686 | -0.586% |
| Mean screen-space residual-change RMS, frames 4–26 | 11.2368 | 11.5171 | +2.494% |

This is **not** motion-compensated/world-space temporal validation.
The small increase is not a PASS for flicker. No independent object-ID
mask yet. Preserve the missing transition and advisory result.

GPU: AA, ABBA, BAAB (10 fresh runs, no screenshots). Each run 602–603
available rows, exact timestamp frames 120–319 selected (2000 total).
Total GPU timestamp median across per-run statistics:

| Statistic | A ms | B ms | Relative |
|---|---:|---:|---:|
| p50 | 0.454192 | 0.453912 | -0.06165% |
| p95 | 0.458304 | 0.458144 | -0.03491% |

The AA repeat p95 values .457984/.457440 differ by 0.119%, below the
predeclared 5% noise threshold. The 5% regression gate passes for this
static view; no meaningful timing difference. Keep both outlier runs
(B run 5 p95 4.040608 ms, A run 8 p95 4.114880 ms); cause unmeasured,
not selectively removed from the median. Not a full-scene FPS or motion
timing claim.

Receipts SHA256:
- walk 46705a3cdc0adef6b1d36e45aa428f8aa8c78ac18000e2e5f60cbac45941edaa
- timing e8315420998c85b1f696f703b63f5e608ef1fc9dc8184e48ee834a791339fed9
- silent comparison clip 5623f3248fc8ed073c9a5561067c4c8ef33d816c2930a90e98b6ae1c44bafc0f
  (actual 30 frames side-by-side A left/B right, 12 fps playback, 1600x600,
  duration 2.5s; decoded frame 15 verified against originals, RGB mean
  absolute encoding error ~1.63/1.62 levels, not measurement input).

HOLD for default enablement; opt-in demo candidate is usable. Next:
true object-ID / motion-reprojected witness, address camera snap, and
move to integrated visual scene demo rather than further geometry tuning.
