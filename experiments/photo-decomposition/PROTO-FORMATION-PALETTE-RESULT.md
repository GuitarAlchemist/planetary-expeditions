# Location-conditioned spectral reference library — HOLD

Frozen plan ebb90fd. Source and quality gate identical to a168e74. Actual
Mastcam-Z v4 scientist annotations provide 29 formation/family combinations,
16 with >=10 calibration and >=5 reserved pointing groups. References:
Crater Rim (3), Maaz (2), Seitah (2), Shenandoah (3), Tenby / Otis Peak (3),
margin unit (3). Neretva Vallis has dark/bright natural surfaces 15/3 and
14/3 groups respectively, insufficient reserved support; no per-location
recipe emitted. Soil was mostly explicitly unclassified by formation, so
no location-specific soil recipe. Do not fill missing formation or use
unclassified palettes as location measurement.

Example calibrated R* RGB medians (not PBR color): Maaz dark .1878/.1254/.0861,
Maaz thick dust .2616/.1445/.0870; Seitah dark .1947/.1373/.1002,
Seitah thick dust .2612/.1531/.0920. Per-class spectrum quantiles and
held-out intervals retained, no material or renderer promotion. Prefix
`planetary-spectral-reference-library/1` has source SHA, dataset DOI,
license, filter ordering, per-location support and explicit missing states.
Two deterministic replays SHA256
`276c65f25413dad7e776ce7dae7de3e5cbeaf8dca6cab2946d435a759025db01`.
Synthetic tests confirm support gate and no unclassified location recipe.
`proto-formation-palette.py --csv spectra.csv --doc info.pdf --out <new-dir>`.
