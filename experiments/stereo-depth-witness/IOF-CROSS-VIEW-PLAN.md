# Sol4 IOF vs RAD (frozen protocol)

ASU Mastcam-Z documentation explains IOF radiance factor approximates
reflectance, corrected using calibration target observations:
https://mastcamz.asu.edu/mastcam-z-data-for-all/
The exact Sol4 pair is available as NASA PDS IOF v3.0. Registry MD5s match
both labels and IMG files. IOF XML lacks affine scaling fields (unit DN);
use pinned embedded ODL OBJECT=IMAGE SCALING_FACTOR and OFFSET, following
Mastcam-Z derived product SIS:
https://planetarydata.jpl.nasa.gov/img/data/mars2020/mars2020_mastcamz_sci_calibrated/document/mastcamz_derived_product_sis_v1.4.pdf#page=28
Reject missing/duplicate fields, wrong shape/axis/bytes, zero sentinel and
signed storage extremes; no bitmask truncation. Verify exact same camera
vectors/time/frame/sequence and source identity as RAD. Use existing
hash-bound Sol4 cross-view XYZ/RAD loader without changing eligibility;
for each accepted center project the same 3x3 actual positions, require
all positive finite IOF left samples and right bilinear taps. Compare on
common support only, same checkerboard split. Report raw held-out
absolute log RGB and chromaticity discrepancy, and same anonymous
three-family algorithm fit separately on calibration left RAD and IOF.
Same prior stability/cross-eye gate and no refit; no semantic label or
material/BRDF promotion even if IOF improves. Record calibrated observed
per-eye quantiles and median RAD->IOF ratios (diagnostic, not a correction
fit). Reproduce two runs, synthetic affine/missing/duplicate failure tests.
