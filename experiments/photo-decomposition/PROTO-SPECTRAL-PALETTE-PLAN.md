# Mastcam-Z annotated spectral reference palette (frozen prototype)

Dataset: Rice et al., fourth release (2026), DOI
https://doi.org/10.5281/zenodo.23633403, CC BY 4.0. 12,209 annotated spectra
from 1,410 pointings; only 8.3 MB CSV and documentation acquired. Published
metadata defines IOF and R* = IOF / cos(Incidence), where incidence is
image-center solar elevation complement, not individual facet angle.
No material identity/BRDF/PBR albedo claim from R*.

Freeze source SHA of CSV and PDF. Apply published Rice et al. 2023 quality
criteria https://doi.org/10.1029/2022JE007548: strictly 10:30<LTST<13:30,
nearfield/midfield, REL_STD_AVG<.1, MIN_COUNT>=15. Additionally require
IOF, positive finite broadband RGB both eyes, all 12 narrowband filters,
valid incidence cos>=0.3. Use five investigator labels: rock dark natural
surface, rock bright natural surface, rock thick dust, soil undisturbed
regolith, soil bedform crest/slope. Never infer grain size from these labels.
Split by whole SOL: sol divisible by 5 reserved, others calibration. Aggregate
per (sol, sequence, RSM, class) via median to avoid overweighting ROIs;
no record or observation day crosses splits. Fit class palette medians and
10/90 quantiles in R*, RGB as average of paired 3 bands, separately preserve
12 narrowband filter vectors (both 800nm filters distinct). Require at least
10 calibration and 5 held-out observation groups per class; otherwise
NOT_MEASURED. Report per-class held-out median, RGB p10/p90 coverage and
paired eye discrepancy. Compare RGB-only and all narrowband+RGB nearest
median log vectors, standardized by calibration MAD only, same holdout,
balanced class accuracy; no refit, no learned palette for unsupported classes.
Report even failing accuracy, preserve reference recipes as observation
only. Real dataset labels are surface annotations not mineral identities;
location/formation provenance must be preserved and no scene activation.
