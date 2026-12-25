# Transfer of Sol3 geometry-family threshold to Sol15/16 — HOLD

Frozen protocol 44b01b8. Actual independent NASA acquisitions, exact
previous source hashes/ROIs, model and scale receipt hashes. Pooled reference
footprint 0.0176223 x 0.0214562 in camera coordinate convention; midpoint
0.0396011 unchanged. Synthetic flat footprint and missing hole pass.

| Region | Attempted | Comparable | Assigned | Correct |
|---|---:|---:|---:|---:|
| R15A | 120 | 0 | 0 | N/M |
| R15B | 100 | 0 | 0 | N/M |
| S15A | 80 | 0 | 0 | N/M |
| S15B | 80 | 0 | 0 | N/M |
| R16A | 120 | 25 | 11 | 1 |
| R16B | 91 | 3 | 2 | 2 |
| S16A | 169 | 30 | 17 | 17 |
| S16B | 169 | 0 | 0 | N/M |

Sol15 NOT_MEASURED; Sol16 balanced accuracy on assigned is 61.54% (rock
3/13, soil 17/17). Coverage is below 30% for all ROIs. This rejects
universal smooth/rough threshold as a rock-vs-soil classifier. It does NOT
reject local geometric measurement or the Lego port. Different rocks can be
smooth, and the photo-region labels are not mineralogy. No refit. Next
scientific step: seek independently annotated material observations (e.g.
localized spectroscopic data) and treat geometric texture as a separate
continuous recipe input, not a class surrogate. Do not continue threshold
search without new evidence.

Actual receipt replays byte-identical: Sol15
12099823b8f2fe03a299e6d7bce4f3e1e1d0d5c0b5d1ce5680783826f1fc4aba;
Sol16 725dc652fa4ab61cc31dedffc471b514994b71903c507af47911d34d140191db.
`proto-geometry-family-transfer.py --sol 16 --reference <source-dir>
--model <sol3-geometry-map-receipt> --scale-receipt <sol3-scale-receipt>
--out <new-dir>`. No changes to rendering or main.
