# Sol4 calibrated science source check — no extra matches

**Same three geometric hypotheses corroborated by higher-bit-depth input;
independent metric ground truth still NOT_MEASURED.** This uses newly
retrieved official PDS RAD source arrays, not a confidence threshold sweep.
Frozen plan: SCIENCE-PLAN.md. Prior rejected Census remains rejected.

## Source format and tests

Exact official JPL Sol4 pair from ACTUAL-SOL4.md. Both original IMG arrays
are 11,905,152 bytes including a 39,552-byte header; PDS label order is
Band(3), Line(1200), Sample(1648), Last Index Fastest, SignedMSB2.
Raw bytes decoded as big-endian int16 BSQ; apply label affine scale after
masking raw missing/invalid code 0. The single signed integer extreme
in each eye is conservatively excluded, not claimed to be known saturation.

| Eye | Scale | Offset | Missing/invalid samples | Extreme samples | Fully valid RGB pixels |
|---|---:|---:|---:|---:|---:|
| Left | 1.860439284e-6 | .002329270355 | 174375 | 1 | 1919474 |
| Right | 2.962664894e-6 | .001154248021 | 174273 | 1 | 1919508 |

IMG SHA256: left 126d0d164f9e5ad7649bda8a6546af68a14cbb01757f974e99171424032d3009;
right 270c80e53507b7ed132fe781cb5b30ffdd411695e85f5f58521adc6016d95290.
Source IMG/label/PNG digests all enforced by decoder. Both XML radiometric
labels identify spectral radiance; band-weighted .299/.587/.114 intensity
proxy is a matching feature, not calibrated photometric luminance.

Five CPU controls pass: synthetic signed-BSQ byte offset/scale/special
constants, wrong axis order refused, known 8px disparity with per-eye
affine radiance transformation, occluded patch rejected and unrelated
patch rejected. No new model or runtime dependency.

## Comparison at corresponding calibrated image positions

Shared fixed affine normalization based on pooled valid science pixels:
p01 .00884513445, p99 .03777983595, common gain 8812.9473, no clipping.
This scale maps the physical proxy range to relative intensity codes; it
does not imply a calibrated noise threshold or adjust gain for more matches.

| Eye | Common valid rectified pixels | Browse / science proxy Pearson r | Valid candidate patches | Median std, browse codes | Median std, normalized science codes | Median std, physical proxy |
|---|---:|---:|---:|---:|---:|---:|
| Left | 346596 | .9999599 | 502 | 2.337 | 9.783 | .0011100 |
| Right | 366550 | .9999032 | 409 | 2.165 | 14.439 | .0016384 |

For the common valid patches on the left, 158 browse patches vs 392
normalized science patches meet the relative std≥4 screen; on the
right, 114 vs 342. These are units-dependent contrast counts, not
radiometric accuracy or signal-to-noise measurements.

### Matching: same 525 points and original NCC

| First outcome | Browse | Science |
|---|---:|---:|
| Reference low texture | 363 | 110 |
| Forward score | 137 | 360 |
| No valid target texture | 14 | 24 |
| Reference boundary/missing | 3 | 23 |
| Uniqueness | 4 | 4 |
| Reverse offset | 1 | 1 |
| Accepted | 3 | 3 |

The science arrays provide finer radiance precision, but the browse
intensity is already almost linearly correlated with the science proxy.
Relative contrast normalization passes many more initial texture screens
and **does not improve final qualified coverage**; more candidates instead
fail the original correlation gate. All three previous points match
exactly again: (235,205) disparity 24, (310,205) disparity 27,
(435,505) disparity 30. Corresponding estimated forward depths remain
76.14, 67.68, 60.91 m. There are no new hypotheses to promote.

Agreement is a useful cross-representation repeatability check on the
same exposures, not independent stereo triangulation ground truth,
accuracy or recovered materials. Missing physical samples are not filled.
Continue with independent PDS XYZ or validated alternate camera geometry
and uncertainty, not threshold relaxation; registration remains HOLD.

## Reproduce (CPU, no downloads)

```powershell
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
$env:MKL_NUM_THREADS='1'
$ref='C:\PlanetaryLocalData\Planetary-Jezero-Photo-Reference-20261220'
python experiments/stereo-depth-witness/science-rad-diagnostic.py --left-label artifacts/sol4-stereo-pair/left.xml --left-image artifacts/sol4-stereo-pair/left.png --left-science artifacts/sol4-stereo-pair/left.IMG --right-label "$ref/Sol4-RAD.xml" --right-image "$ref/Sol4-RAD.png" --right-science artifacts/sol4-stereo-pair/right.IMG --prior artifacts/sol4-stereo-witness-final/receipt.json --out artifacts/sol4-science-diagnostic-new
```

Observed exit0, evidence artifacts/sol4-science-diagnostic/receipt.json.
All original science/browse files and prior matcher results preserved.
No renderer, GPU, material optimization, or publication.
