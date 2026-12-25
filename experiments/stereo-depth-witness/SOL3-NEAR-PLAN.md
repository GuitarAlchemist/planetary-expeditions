# Second reference: near-ground Sol 3, not a fitted continuation of Sol 4

The [Mastcam-Z team stereo article](https://mastcamz.asu.edu/mars-rocks-stereoscopic-corner-3/)
identifies hole-filled rocks near the rover wheels on Sol 3, exact left
`ZLF_0003_0667220316_000FDR_N0010052AUT_04096_034085J01` and corresponding
right FDR. The NASA archive inventory contains corresponding left XYR,
UVS and UVW. The NASA registry resolves left scientific RAD and left
operational XYR exactly. No need to assume these are the same photograph
until source IDs, exact time, camera vectors, raw dimensions and frame
are verified from actual labels.

Reuse the existing XYR parser and projected-support audit, not a new
matcher. Optical-axis forward distance (not rectified depth) and neighbor
spatial edge lengths, all finite nonzero points reprojected <=1 raw px.
No rock/soil classification; no assumed grain size, no hole repair.
The rover may occupy part of the image. This is a second reference to
inform the next finer-scale recipe, not a candidate scene improvement.
