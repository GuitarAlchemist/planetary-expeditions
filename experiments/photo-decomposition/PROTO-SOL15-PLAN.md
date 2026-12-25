# Sol15 independent capture — frozen evaluation protocol

Source: Mastcam-Z team [Stereoscopic Corner #3](https://mastcamz.asu.edu/mars-rocks-stereoscopic-corner-3/) Sol15 rock and tracks. Registry actual raw product time token 0668273255 and 213 processing tag, PDS XYR and science RAD exact capture. Verify camera model, pose, raw grid and source MD5/SHA before comparing. Use actual XYZ, never Bayer intensity as terrain. Candidate and single-band control fixed from Sol3 receipt SHA eb2d4d...; no adjustment using Sol15.

Four photo-only raw rectangles, selected before reading XYZ/residuals:
- rock slab upper x=850..1020, y=290..460; rock slab middle x=1050..1220,y=480..650.
- soil-dominant x=350..520,y=500..650; soil-dominant x=450..620,y=850..1000.

These are visually dominant patches, not validated pure class masks or blind
geological samples. Determine physical native grid spacing only from the
valid image geometry, not residual error. For each ROI, choose a fixed
integer stride from its median physical neighbor spacing to approximate
Sol3 class-specific physical spacing (bounded 1..8). Use 32 sampled
posts and require every point of the full underlying native window valid;
no holes filled. Use matched physical x/y spans of each sampled patch, same
synthetic seed43 and fixed recipe, same directional five-level Haar from
pinned IX. Report physical spacing ratios and support counts. If spans
are outside 0.75–1.25 of the calibration 31-pixel spans, count but exclude
from comparable metric. A lack of support stays NOT_MEASURED, no ROI changes.
Plane residual and Haar are separate metrics; no promotion solely from a
single new capture, no color/BRDF inference or runtime change.
