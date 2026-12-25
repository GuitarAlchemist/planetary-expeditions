# Sol4 cross-view radiance plan (frozen before running)

Existing source: exact official RAD pair, documented CAHVOR camera
metadata, left XYR JPL raw map (same source IDs and frame). The camera
exposures differ by 5.993 s, not a controlled change of Sun. Radiance is
not albedo. This is one new Lego observation, not a material-recovery
method or a stereo matcher. No extra downloads.

Use the current audited left XYZ support (reprojection <=1 raw pixel,
positive forward depth). For a center, require full 3x3 left geometry
support with local optical depths within 1% of center; project its 3x3
actual XYZ positions to the right camera. Require positive forward
right depth and in-bounds bilinear support, all 3x3 calibrated left and
all four right taps per sample finite, positive. Form a nearest-pixel
right z-buffer from all supported XYZ points; refuse a projected point
if a known front point is >1% closer. Right-only occlusion remains
unknown: do not claim perfect visibility. No data filling, adjustment of
thresholds using color, or search for a different match.

Evaluate one 3x3 mean per fixed 4-pixel grid center. Split the left image
into 64x64 spatial tiles, train/test by parity of tile row+column
(fixed before sampling). On calibration tiles learn only median log
right/left overall scalar exposure, and median per-channel log gain.
Evaluate both plus identity on held-out tiles: identical median and
p95 absolute log-RGB residual; also report per-channel gains, raw and
corrected median log(R/G), log(B/G) discrepancies. No per-patch refit.
Spatial tiles are not independent acquisitions. Report per-region
support, abstain if any side has <100 supported centers; no promotion
even if scores improve. Show original left, geometric warp of right,
and geometric support/residual. Stable color proxy does not establish
intrinsic material and cannot be wired to the IntrinsicMaterial port.
