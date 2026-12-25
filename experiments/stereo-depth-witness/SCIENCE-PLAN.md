# Frozen science-RAD input experiment

New source evidence, not a threshold sweep: official signed big-endian
16-bit calibrated science planes, verified against both PDS XML labels
and file hashes. Read exact label offsets/axis sequence/order, apply
label scaling_factor and value_offset, mask missing/invalid special
constants before scaling. Treat signed integer ceiling/floor as
potential saturation and exclude them conservatively (not measured saturation).

Use a fixed weighted intensity proxy across three valid spectral-radiance
bands (same .299/.587/.114 coefficients used for browse convenience;
not photometric luminance). Compare per-eye physical radiance and browse
intensity statistics in corresponding rectified positions without equating
their units. The only normalization for the science matcher is a common
linear intensity affine map: pooled valid left/right science intensity
first and 99th percentiles map to 0 and 255, **without clipping**. No gain
selection using match counts. Original 11×11 NCC, same texture cutoff 4
in these normalized intensity units, original score/margin, reciprocal
within 1px, independent local y peak within 1px, disparity/ray/reprojection
gates; same exact 525 browse candidate centers (invalid science samples
are missing, not filled). This cutoff is a relative contrast criterion,
not a measured signal-to-noise threshold.

Before looking at actual matching, require synthetic signed-BSQ parser
scale/missing/axis tests and known disparity + per-eye affine exposure
synthetic tests (correct matches, occlusion and unrelated reject). No
alternate descriptor, no rescanning thresholds, no neural model. Preserve
original three browse correspondences, label all new matches as hypotheses.
Report original-point agreement and hold independently validated metric
depth, radiometry/material inference, and HiRISE registration. If science
source representation or synthetic checks fail, report NOT_MEASURED.
