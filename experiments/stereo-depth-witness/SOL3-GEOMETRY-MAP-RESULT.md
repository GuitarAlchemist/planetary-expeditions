# Sol3 geometry-family map — useful observation, HOLD

Protocol 903eacb frozen before new trial. The Sol3 31px full-support
nonoverlapping grid yields 1,123 / 2,014 measured patches. Among measured
patches, 702 relatively smooth, 121 relatively rough, 300 abstain. The
actual XYZ local orthogonal RMS and spatial spans are recorded for each
patch at 5/11/31px. Normalized 31px score medians from R1 / S1 were
0.0551267 and 0.0240754 respectively (midpoint 0.0396011).

Retrospective reserved regions (not independent ground truth):

| Region | Attempted | Eligible | Assigned | Correct given assigned |
|---|---:|---:|---:|---:|
| R2 rock-dominant | 110 | 11 | 8 | 8/8 |
| S2 soil-dominant | 100 | 100 | 86 | 82/86 |

Balanced accuracy on assigned patches 97.67%, but R2 has just 7.27%
assigned coverage of all attempted (target 30%). Gate FAIL; sparse shape
observations remain useful, but one cannot claim a robust classifier.
The board exposes the missing data, primarily around raised/occluding
rocks, instead of filling those holes. Color is not a material property.
Rock and soil labels are photo-region annotations only.

Synthetic checks: scale invariance, planar slope removal, rough perturbation,
missing support, abstention. Both real runs reproduced identical receipts,
CSV and board SHA256:
`93f57857e73db5bcee24d2de597032478e556abec51d3399f0b0957325a2ea72`.
The next experiment should seek independently calibrated near-ground
geometry and trustworthy additional rock support, not relax the gate.
Use `sol3-geometry-map.py --rad-label rad.xml --browse browse.png --xyr-label
xyr.xml --xyr-image xyr.IMG --out <new-dir>` or `--self-test`. No runtime
changes. Artifacts are outside Git in artifacts/sol3-geometry-map.
