# Mastcam-Z annotated spectral palette — reference useful, classifier HOLD

Frozen plan 2a070c4. Rice et al. (2026), DOI
https://doi.org/10.5281/zenodo.23633403, CC BY 4.0. Imported CSV and
metadata PDF verified against record MD5, then pinned SHA256. Exactly
12,209 rows read; 3,895 passed quality/category/finite input criteria.
Aggregated to 2,146 unique class/pointing groups, with entire days split
447 calibration sols / 103 reserved sols. No shared day across split.
Five reference families are supported (calibration/reserved): dark rock
514/100, bright rock 413/79, thick dusty rock 357/66, undisturbed regolith
440/85, bedform 78/14. The source provides scientist ROI annotations,
not mineral chemistry or optical roughness. R* adjusts image-center solar
incidence only, not local slopes or shading.

RGB-only nearest median classifier balanced accuracy 51.07%; 15-band
broadband + narrowband 50.72%. Full spectrum does not help this simple
five-class classifier. Dust class improves (45.45% ->65.15%) but bright
rock degrades (75.95% ->50.63%). Do not infer spatial material labels.
The measured distributions can be used as reference constraints for
independently authored procedural materials, with provenance and
uncertainty; no runtime material promotion. Full per-family quantiles,
reserved medians, RGB interval coverage and confusion matrices retained.

Synthetic grouped aggregation/day split/known classifier tests passed.
Two replays produced the identical receipt SHA256
`ad77ae0812ddc537432fc4a5e7792d3de5472e3a0989822ee58129add48bc3a9`.
`proto-spectral-palette.py --csv spectra.csv --doc info.pdf --out <new-dir>`.
Original CSV/PDF and generated board are excluded from Git. Board swatches
are illustrative broadband display colors, not exact CIE or PBR albedo.
