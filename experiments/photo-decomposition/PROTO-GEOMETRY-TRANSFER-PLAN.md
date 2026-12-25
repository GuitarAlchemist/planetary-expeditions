# Independent geometry family transfer: frozen protocol

Use existing authenticated NASA Sol15 and Sol16 XYZ references and the
previously frozen photo-only ROIs in proto-sol15-independent.py. Keep
Sol3 score midpoint and +/-20% abstention unchanged, including the
Sol3 receipt hash. No refit or semantic label. This is a different
capture test, not independent geological ground truth. Match spatial
footprint using the mean of the two Sol3 calibration median 31px spans
(not a per-class selected span). Integer sample strides 1..8 are chosen
only from each ROI's median native adjacent point spacing. Require the
entire native window supported, with resulting 31 sampled posts' two
span ratios 0.75..1.25 of reference, then classify RMS/geometric mean
span. Step 12 native pixels, retain unknown and lack of support separately.
Report assigned accuracy and coverage vs attempted by ROI. Same gate:
at least 70% balanced accuracy on assigned R/S classes and 30% coverage
of attempted in every ROI. All results remain HOLD for materials, with
no renderer or geometric segmentation claims. A class with no assignments
is NOT_MEASURED. Reproduce twice; do not retune threshold on results.
