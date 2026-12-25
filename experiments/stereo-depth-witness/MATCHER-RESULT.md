# Sol4 matcher diagnostic result: retain original NCC

**REJECT alternate Census.** Frozen plan: MATCHER-PLAN.md. One descriptor
change only, no threshold tuning. CPU-only, one numerical-library thread.

## Independent synthetic control gate

Exact known disparity 8 px, deterministic random texture, both normal
and nonlinear monotonic exposure (gamma 1.5), and four negative cases.
The original NCC passes all six; center Census passes the four negatives
but rejects both positive matches at reverse uniqueness. The descriptor
cannot keep the original known-positive behavior, so it is refused
before any real-image Census evaluation. We do not remove uniqueness
or lower the margin to obtain more candidates.

| Control | NCC | Census |
|---|---|---|
| Exact disparity | Pass | False negative, reverse uniqueness |
| Monotonic exposure | Pass | False negative, reverse uniqueness |
| Occluded patch | Correct reject | Correct reject |
| Unrelated image | Correct reject | Correct reject |
| Ambiguous right match | Correct reject | Correct reject |
| Ambiguous reverse match | Correct reject | Correct reject |

## Actual baseline first-rejection evidence

Exact same official images, hash-bound labels, CAHVOR rectification,
11×11 NCC, criteria and 525 candidate centers as earlier ACTUAL-SOL4.
The baseline's three accepted pairs are **identical** to prior recorded
coordinates. Each remaining point is counted once at its first failure,
not a cumulative tally.

| First outcome | Count |
|---|---:|
| Reference patch low texture | 363 (69.1%) |
| Forward NCC score | 137 (26.1%) |
| No valid target texture in search | 14 |
| Forward uniqueness | 4 |
| Reference boundary | 3 |
| Reverse offset | 1 |
| Accepted | 3 (0.57%) |
| Total | 525 |

The major observed rejection reason is weak local texture in the actual
browse exposure, followed by insufficient match score. Six-second exposure
separation and illumination changes may influence matches, but these
counts do not establish their cause or prove a calibration error. The
6m+ terrain and distant ridge may also have below-resolution texture.
More permissive thresholds would weaken evidence. A future independent
PDS XYZ witness or science-image pair with verified calibration could
support a different design; do not present rejected Census as a gain.

## Reproduce

```powershell
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
$env:MKL_NUM_THREADS='1'
$ref='C:\PlanetaryLocalData\Planetary-Jezero-Photo-Reference-20261220'
python experiments/stereo-depth-witness/compare-matcher.py --left-label artifacts/sol4-stereo-pair/left.xml --left-image artifacts/sol4-stereo-pair/left.png --right-label "$ref/Sol4-RAD.xml" --right-image "$ref/Sol4-RAD.png" --prior artifacts/sol4-stereo-witness-final/receipt.json --out artifacts/sol4-stereo-matcher-new
```

Outputs: synthetic.json and receipt.json; final local evidence stored in
artifacts/sol4-stereo-matcher-final/. Alternate_evaluated=false, not zero
observed Census matches. No alterations to prior receipt, geometry,
renderer, GPU, source images or scene integration. HOLD independent
metric validation and registration as before.
