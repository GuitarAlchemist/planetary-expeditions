# Independent captures Sol 15 and Sol 16 — result: HOLD

Frozen Sol3 spectral (seed43; no refit) versus frozen monoband, same plane
residual and actual pinned IX Haar routines. Native 16-bit Bayer browse
converted to 8-bit grayscale RGB only to let the camera parser consume the
unchanged pixel grid; geometry uses the independent PDS XYZ arrays. Camera
CAHVOR, UTC and raw grid match exactly; original label/data SHA256 and PDS
registry MD5 were verified. Distinct acquisitions and rover frames.

## Sol 15
1,257,738 valid reprojecting XYZ pixels. All four predeclared rectangles
had **zero fully supported native windows** after stride chosen to match
physical scale; no invented depth, no refit, no change to ROIs. This is a
NOT_MEASURED support finding, not failure or success of the model.
Receipt SHA256 82B66CAF3CA81D974DEDE674F7E2349692C09836006F0B7C9BE03CBE0756C106.

## Sol 16 (Yeehgo)
1,484,896 valid reprojecting XYZ pixels. Stride=1 each axis. At fixed gate
0.75–1.25 of the Sol3 calibration physical span, three ROIs admit windows.
No re-fit, seed43. Relative error is mean absolute relative error across
plane RMS/P95 at 5/11/31, or separately five directional Haar RMS bands.

| ROI | Comparable/full native | Plane spectral / control | Haar x spectral / control | Haar y spectral / control |
|---|---:|---:|---:|---:|
| R16A | 35/106 | 32.75% / 60.03% | 22.02% / 27.10% | 40.21% / 37.60% |
| R16B | 0/38 | NOT_MEASURED | NOT_MEASURED | NOT_MEASURED |
| S16A | 64/76 | 18.60% / 29.18% | 35.89% / 52.45% | 7.79% / 48.72% |
| S16B | 2/37 | 14.26% / 26.87% | 23.72% / 35.19% | 20.89% / 54.95% |

Independent acquisition corroborates plane score for three measurable ROIs,
but one rock direction loses independently on Haar. S16B has only two
windows, and overlapping supports are not independent realizations.
S16A gives the strongest usable soil witness. Do not claim universal
material or all-axis success. Shapes may represent different rock types,
not pure material labels. 5 of 6 Haar directions won; candidate HOLD.
No renderer, temporal or cost proof. Sol16 identical replay SHA256
FD3EE8649E40EDC52FA86000EA5C79731AD11B87856550371AC5E049DF48B745.
