# Actual Jezero Sol 4 sparse stereo witness

**Observed geometric correspondences, not independent metric validation.**
The previously missing left eye was located in the official JPL directory.
The four exact files are bound by SHA-256 in the script; originals are not
committed, and no scene geometry or runtime renderer is changed.

## Pair provenance

- PDS right: ZR0_0004_0667301401_000RAD_N0010052AUT_04096_110085A03.
- PDS left: ZL0_0004_0667301401_000RAD_N0010052AUT_04096_110085A03.
- Both camera product ID 183, aut_04096, ROVER_NAV_FRAME SITE=1 DRIVE=52
  POSE=16; left 21:31:34.019Z, right 21:31:40.012Z on 2021-02-22.
  Same filename command/capture token, **not simultaneous UTC exposures**:
  5.993 s apart. Actual paired geometry supports static rock correspondence.
- Both XML dimensions 1648×1200 RGB; both actual browse PNGs match exactly,
  no guessed rescaling. Baseline from calibrated camera centers:
  0.243650943 m; optical axis separation 1.780415°.
- Left [label](https://planetarydata.jpl.nasa.gov/img/data/mars2020/mars2020_mastcamz_sci_calibrated/data/0004/rad/ZL0_0004_0667301401_000RAD_N0010052AUT_04096_110085A03.xml)
  and [browse](https://planetarydata.jpl.nasa.gov/img/data/mars2020/mars2020_mastcamz_sci_calibrated/browse/0004/rad/ZL0_0004_0667301401_000RAD_N0010052AUT_04096_110085A03.png).
  Right links and hashes in earlier README; all four hashes in receipt.
- CAHVOR formulation: [NASA technical record, equations 1–6](https://ntrs.nasa.gov/api/citations/20120012537/downloads/20120012537.pdf).
  Forward radial projection from the six archived vectors, inverse by
  narrow-field monotone radial inversion, common rectified plane from
  actual baseline and relative axes. The 7,500 px output sampling is an
  explicit rectified-plane choice, not nominal camera focal calibration.

## Reproduction (installed NumPy/Pillow, CPU only)

```powershell
$ref='C:\PlanetaryLocalData\Planetary-Jezero-Photo-Reference-20261220'
python experiments/stereo-depth-witness/test-actual-cahvor-witness.py
python experiments/stereo-depth-witness/actual-cahvor-witness.py --left-label artifacts/sol4-stereo-pair/left.xml --left-image artifacts/sol4-stereo-pair/left.png --right-label "$ref/Sol4-RAD.xml" --right-image "$ref/Sol4-RAD.png" --out artifacts/sol4-stereo-witness-new
python experiments/stereo-depth-witness/make-paired-board.py artifacts/sol4-stereo-witness-new
```

Four CPU unit checks pass: analytic pinhole forward/inverse, independently
computed nonzero radial mapping, ideal known 6m triangulated world point,
and rejection of wrong provenance hash. Prior Go synthetic tests stay
unchanged. The two actual CAHVOR roundtrip checks at 12 pixels across both
images have max 6.37e-13 raw px; this is mathematical self-consistency,
not an external accuracy measurement.

## Actual result

Common 820×600 rectified plane, 276302 overlapping pixels (56.16%).
Deterministic 25-pixel grid tests 525 candidate centers. 3 survive
strict normalized 11×11 patch correlation ≥0.92, uniqueness margin ≥0.035,
reciprocal horizontal match within 1px, independent local unconstrained
±4 row search agreeing within 1px, positive ray depths and reprojection.
No low-confidence interpolation; 522 candidates have no returned depth.

| Left rectified pixel | Right rectified pixel | Disparity px | Approx depth m | ±1 px quantization-only bracket m | Corr | Free local peak dx,dy |
|---|---|---:|---:|---|---:|---|
| 235,205 | 211,205 | 24 | 76.14 | 73.10–79.45 | .946 | −1,+1 |
| 310,205 | 283,205 | 27 | 67.68 | 65.26–70.28 | .956 | 0,+1 |
| 435,505 | 405,505 | 30 | 60.91 | 58.95–63.01 | .974 | 0,0 |

All three markers were visually inspected on the two actual rectified
browse images and lie on corresponding rock areas. The closest-ray
intersection and raw reprojection are consistent (gap <5e-14 m,
reprojection <3e-12 px), but these near-zero residuals are expected from
forcing the epipolar search and **do not independently validate depth**.
The local free-y search is a separate texture check. The depth interval
only accounts for ±1 rectified pixel, not pointing errors, lens/model
calibration uncertainty, changes between exposures or false matches.
The images are browse display products, not calibrated numerical radiance.

Artifacts: artifacts/sol4-stereo-witness-final/receipt.json with the raw
left/right pixel coordinates, ROVER_NAV_FRAME XYZ, disparity, independent
confidence and 4 SHA-256 hashes; paired-board.png shows the three markers
and quantization-only brackets. No images or binaries committed.

Next acceptance gate: independent PDS stereo XYZ at those raw pixel
coordinates or equivalent ground truth; calibration uncertainty and richer
coverage before any reconstruction or fitting of scene shape. No ENU
registration, no photometric material inference, no GPU claim. HOLD.
