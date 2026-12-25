# Sol3 blind-hole benchmark (preregistered)

Research only. Fix before inspecting scores. Compare a local collar plane (A),
linear interpolation (C, secondary and stronger baseline) and a quilt candidate
(B) using the existing 2D Haar seed decomposition/recomposition and quilt
from proto-sol3-lego-seeds.py. B is a local-plane-adapted variant, not the
production scene or a claim of independent stereo truth.

Pin Sol3 XYR/RAD/browse hashes, exact matching CAHVOR and RMC 1/52/16.
Chart origin/normal and axes derived only from native image left half
(training), use metre units. Rasterize max observed height separately on a
fixed 1 mm grid; reject overlaps between left/right source halves. No use
of test data in training; train physical grid seeds 32x32 complete support
from left-only bins, selecting 12 farthest diverse log Haar RMS spectra.
Exclude training from held windows even if the native projection overlaps.
Test disjoint 32x32 grid windows, no cherry picking: all with full held-only
support. Hide the central 24x24 including 4mm guard collar around 16x16 scoring
interior; predictors see only the outer 4mm ring ("support collar").
Fit a plane on the ring, compute A, C via linear triangulation, B via a
seed-37 quilt of complete training 32x32 residuals and the existing
nearest residual decay exp(-(d/.013)^2) and Gaussian sigma=1.15 grid pixels.
No held truth in fit, seed selection, normalization or amplitude adjustment.
Score every withheld central point, report per-window MAE and p90 of abs
errors. Primary median-of-window MAE, aggregate secondary median-of-window
p90; >=12 disjoint windows and >=3 each in at least two predeclared
chart quadrants, common coverage of A >=95%, observed outside mask exact.
B must improve primary median >=15% vs A, degrade p90 <=10%, and also
clear same thresholds vs C. Report other outcomes but never promote if
stereo uncertainty is unknown, or comparable independent view absent.
Independent raw camera pose cannot establish XYZ physical accuracy.
Never treat random residual phase as recovery of an unobserved rock.
All source and receipts remain private, no raw/derived NASA assets in Git.

## First fixed-protocol result (2026-12-24)

Ran twice against the exact pinned Sol3 native science image labels and XYR
in the private local backup. Both full receipts have SHA256
c0d7941e7afe61b5feebeaeb0ac3493e196fe734a22d351fede130f217428dc7.
The Sol3 geological placement adapter (separate branch) already identifies
RMC 1/52/16 in Jezero's landing-tile frame; this benchmark does not move
that geometry or assert its world registration accuracy.

1,512,780 valid support samples: 612,959 native-left training and 899,821
native-right held. Composed chart from training only. 405 overlapping
chart bins removed from held support; no points clipped by fixed chart.
53 complete training seeds, 12 selected. 68 disjoint held windows, 256
scored points each (17,408 total, 100% common support). Three chart
quadrants have 59/6/3 windows. Quadrant labels refer to chart coordinates,
not geographic north. Every prediction keeps its observed ring bitwise
unchanged; there is no full-scene mesh modification.

| Candidate | Median per-hole MAE (mm) | Median per-hole p90 (mm) | Verdict |
|---|---:|---:|---|
| Local plane | .536898 | 1.010735 | Reference A |
| Linear collar interpolation | .489659 | .971827 | Reference C |
| Local-plane LEGO quilt | .538578 | 1.089877 | HOLD |

B loses 0.313% median MAE vs A and 9.990% vs C; p90 gets 7.830% and
12.147% worse respectively. B beats A on 39/68 holes and beats C on
28/68, not enough for the predeclared promotion threshold. Support and
coverage pass, but both quality gates fail. Neither the actual source
error nor the independent third view is measured; no surveyed truth claim.

Conclusion: preserve the recipe/tree distinction between structural geometry
and illustrative appearance. Use a simple conservative interpolation as
the benchmark for predicting hidden height. Random phase of wavelet seeds
may still be useful for material-looking variation or optional illustrative
microrelief; a matching band histogram does not establish the phase or height
of a hidden rock. Full-support target squares favor well-observed surfaces;
large occlusions, cliffs, other sites and other phases remain unmeasured.
No actual scene changes.

Reproduce using the existing NumPy/SciPy runtime and private Sol3 backup:

    python experiments/photo-decomposition/proto-sol3-blind-holes.py --reference <private Sol3 backup> --out artifacts/<fresh folder>

The script executes synthetic checks for an affine plane, immutable collar,
rejection of an unmasked hole, and a hidden-value mutation that changes
the error by 1 m without changing the visible input. The receipt records
all held-window metrics, seed hashes, chart and source hashes, base scene SHA and normalized LF recipe code digests.

