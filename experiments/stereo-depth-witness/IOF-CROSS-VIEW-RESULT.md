# Sol4 calibrated IOF versus RAD — observed; material HOLD

Frozen protocol fc9682e. Both public NASA PDS v3.0 registries returned exact
IOF products for both existing Sol4 exposures. Both XML and IMG MD5s match
NASA registry; all four SHA256 pinned. RAW IMAGE header scaling verified
against Mastcam-Z SIS (XML itself declares DN, no affine fields). Both IOF
camera models, RGB bands 1/2/3, UTC, acquisition and rover frame match
RAD. Left scale 9.378332997e-6 offset .01259906046; right scale
1.533484342e-5 offset .006449507499. Actual affine ratio in each channel
matches the archived RAD-to-IOF magnitude; no gain fit used.

All 11,118 previously eligible RAD centers also have complete IOF support;
5,548 calibration and 5,570 same reserved samples. On those held-out pixels:

| Metric | RAD | IOF |
|---|---:|---:|
| Median absolute log-RGB | .080424 | .085339 |
| P95 absolute log-RGB | .418960 | .424111 |
| Median absolute log(R/G) | .030755 | .031570 |
| Median absolute log(B/G) | .039693 | .041862 |
| Anonymous family cross-eye agreement | 58.49% | 60.74% |
| Stable family coverage | 44.13% | 44.58% |
| Stable family counts | 83/2097/278 | 77/2151/255 |

Both fail the frozen classification gate. IOF is a physically useful
observed radiance factor but it does not solve correspondence, geometry,
shadowing, viewing effects or semantic material identification. Do not
promote a material or infer a BRDF; retain the observed approximate
reflectance ranges as reference targets only. Medians left R/G/B
.138710/.097219/.069230, right .143709/.099936/.072695; observed value
quantiles and source metadata in receipt, not a PBR base-color recipe.

Synthetic tests: strict IMAGE field scoping (ignore unrelated RAD scale),
affine decoding, missing and duplicate rejection, signed sentinels.
Two real runs and additional RGB channel-order guard replay are identical:
`a8f52242fd1b2f275bc976cac0a951e3332047542761d42cce000f6bd2a81b4a`.
Board `900e4849a680b23939bb699aadac0835fe1094c35726ecd109e3509b5732c1f1`.

`iof-cross-view.py --pair <science-dir> --right-reference <right-dir>
--geometry <XYZ-dir> --context <left-browse-dir> --iof <IOF-source-dir>
--out <new-dir>`; actual source files and registries remain outside Git
in artifacts/sol4-iof-source. Scientific references and exact decoding
method in IOF-CROSS-VIEW-PLAN.md. No runtime activation.
