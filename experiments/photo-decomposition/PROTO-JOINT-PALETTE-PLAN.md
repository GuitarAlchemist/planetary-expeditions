# Joint empirical spectral palette versus constant median (frozen)

Use the exact v4 Mastcam-Z CSV and documentation, prior quality mask,
formation/family labels and whole-sol split. Only the 16 formation-family
references admitted by the prior support gate (>=10 calibration, >=5
reserved pointings) are eligible. Group by formation, family, sol,
sequence and RSM; retain joint 15-band vector per pointing as an indivisible
observation. Take 256 deterministic samples without replacement per cycle,
seed 43 and a per-recipe stable SHA256-derived RNG; repeat cycles as needed.
Baseline is the same count of calibration componentwise medians. No new
labels, no spectral extrapolation or independent channel mixing.

On reserved pointing vectors, compare biased energy distance in joint log
spectrum standardized by calibration median absolute deviation (floor
1e-6), same dimensions and sample count. Report per-cell distance and
relative improvement, macro average and win count. Candidate evidence
gate: >=12/16 strict wins and macro average energy-distance reduction >=20%.
Also report RGB held-out interval coverage p10-p90 and exact membership of
all candidate samples in calibration observations. Reject nonfinite/invalid,
never fabricate R* values, never turn a diagnostic pass into material or
render permission. Confirm simple synthetic multimodal distribution,
no cross-channel mixing, deterministic replay; produce two actual receipts.
R* is an approximate incidence-corrected observation, not optical albedo.
