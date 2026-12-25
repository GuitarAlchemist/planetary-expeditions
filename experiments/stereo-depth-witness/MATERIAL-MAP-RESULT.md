# Sol4 candidate material map — rejected as classifier, evidence retained

Frozen protocol: 4eaebe2 (`MATERIAL-MAP-PLAN.md`). Actual left/right Sol4
calibrated spectral RAD and rover-frame XYZ products, same exact admitted
samples as the cross-view observation. No semantic or albedo labels.

- 11,118 eligible centers, 5,548 calibration and 5,570 reserved.
- Cross-eye reserved classification agreement: **58.49%** (target 80%).
- Stable reserved coverage: **44.13%**, 2,458 centers (target 25%).
- Stable family A/B/C counts: 83 / 2,097 / 278 (minimum 100 each).
- Overall gate FAIL; material promotion HOLD. The dominant family and the
  disagreements show chromaticity alone is not a dependable material map.
  Do not change the thresholds just to promote the candidate.
- Synthetic controls: gain-invariant chromaticity, disagreement, residual,
  margin gates, deterministic fit. Two real runs have identical receipts,
  including CSV and board hashes:
  `865cd3458815ccfbc6a44bdc5614437fc6b4e1a39acf9730910e9b398a7ef84f`.
- Refactored shared source loader, prior cross-view radiance receipt reproduced
  byte-for-byte: `8b7d039c68a6900e596a569512a9c6a864c25affb5352d4cdf1e8b0e7ec8dfbd`.

Sparse CSV contains raw pixel, rover-frame XYZ (the archive's coordinate
convention, consistent with calibrated camera center in metres), spatial
split, both family assignments, margins and residual. Gray marks uncertain
centers, black marks unsupported/evaluation-excluded pixels, colored marks
stable anonymous appearance hypotheses. This is intentionally not a filled
texture. No right-only occlusion test, independent material annotations,
independent acquisitions, or render promotion. The next separate experiment
should combine physically sized geometric structure/roughness and observed
appearance; it must not infer rock composition on appearance alone.

Reproduce on existing archived files with `material-candidates.py --pair
<science-dir> --right-reference <right-dir> --geometry <XYZ-dir> --context
<left-browse-dir> --out <new-dir>`; `--self-test` is standalone. Actual images
and per-center CSV kept outside Git, under artifacts/sol4-material-map.
