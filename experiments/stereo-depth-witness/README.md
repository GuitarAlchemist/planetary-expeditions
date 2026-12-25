# Stereo depth witness (inverse-rendering preparation)

**NASA independent metric validation: NOT_MEASURED.** The original synthetic proof of concept triangulates
synthetic, already-rectified, calibrated grayscale scanlines. It does not
reconstruct Mars, infer rock materials, or turn one photograph into geometry.

The subsequent exact paired Sol4 labels and browse images were found and
three sparse calibrated correspondence estimates obtained; see [actual receipt](ACTUAL-SOL4.md).

## Existing verified right-eye data (historical first pass)

The local reference cache in Planetary-Jezero-Photo-Reference-20261220 contains
`Sol4-RAD.xml`, `Sol4-RAD.png`, and `reference.json` with:

- right ID `ZR0_0004_0667301401_000RAD_N0010052AUT_04096_110085A03`;
- UTC 2021-02-22T21:31:40.012Z, sequence aut_04096, site 1 / drive 52;
- full CAHVOR, camera center [0.683766, 0.562397, -1.98545] metres in
  ROVER_NAV_FRAME, axis [-0.127386, 0.99186, 0.0017176].
- label SHA256 31604c84374141a97dc1f91cb7a43397748dd290f4375b405faee71718ffbdbb;
  PNG SHA256 4122a32feac104b043a2273d1c57c756de43c4ff45b9c7c2d8c2a6fd67a377cc.

The candidate world camera manifest is explicitly provisional; the
site-to-scene registration is null, so no quantitative comparison to
rendered terrain follows from the verified right-eye label.

During the first pass, no matching left-eye label or image was found in the known Sol4 reference
caches. NASA's [right raw image page](https://mars.nasa.gov/mars2020/multimedia/raw-images/ZRF_0004_0667301401_000FDR_N0010052AUT_04096_110085J)
is a preview, not stereo evidence. The [official Sol4 RAD directory](https://planetarydata.jpl.nasa.gov/img/data/mars2020/mars2020_mastcamz_sci_calibrated/data/0004/rad/)
was inaccessible via web lookup; direct HTTPS returned DNS failure.
Do not infer a left ID by swapping ZR0 for ZL0 or picking another Sol4 image.

## Acquisition path: one verified pair before any reconstruction

1. Use PDS [Mars 2020 Mastcam-Z archive DOIs](https://pds-geosciences.wustl.edu/missions/mars2020/mars2020_dois.htm):
   [calibrated products](https://doi.org/10.17189/q3ts-c749) and
   [operations stereo products](https://doi.org/10.17189/wshk-t786).
   Locate the right product / source ID, then look for an explicit stereo
   partner link in corresponding operations stereo labels; the [PDS camera
   label dictionary](https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_mission/document_camera/Mars2020_Camera_SIS_Labels_sort_pds.html)
   documents Stereo_Product_Parameters and partner references.
2. If the operations product has no explicit link, shortlist left products
   from Sol4/aut_04096/site1/drive52 and compare acquisition time, camera
   command identifier, zoom/focus/filter, pointing and overlap. Same Sol
   or even same sequence is NOT sufficient; acquisition clocks may differ
   slightly between eyes. Record both original product IDs and hashes,
   both CAHVOR calibrations and the verified transform to a common frame.
   If identity or calibration is uncertain, stop: NOT_MEASURED.
3. Fetch a bounded browse pair for initial *geometric* matching only after
   identity is established. Browse images cannot substitute for calibrated
   science radiometry. Derive rectification from both full CAHVOR models
   (including optical distortion, pixel centers and common rectified
   intrinsics), never nominal zoom/focal length. Derive metric baseline
   from both camera centers in the same frame. Validate positive
   disparities, left-right consistency, uniqueness, reprojection,
   occlusion handling and coverage. Compare trustworthy depths against
   independent PDS stereo XYZ or reference measurements, not a rendered
   scene fitted using these same correspondences.
4. Only then register the stereo geometry to Planetary's ENU/HiRISE
   coordinates using independently held control points. Separate geometry
   loss from lighting/material loss; keep a withheld camera pair and
   explicitly report missing evidence. Two exposures alone do not identify
   albedo, roughness, illumination and shadows uniquely.

Alternate confirmed stereo imagery: ASU Mastcam-Z instrument team's
[Sol 415 Kodiak long-baseline stereo, part 1](https://mastcamz.asu.edu/galleries/sol-0415-kodiak-long-baseline-stereo-part1-01-mastcam-z-mosaic/)
provides paired left/right natural-color panorama previews (1/10 scale)
and full-resolution PNG links. Useful for a future nonmetric registration
demo, **not** metric depth until original individual frames, poses and
calibration are verified. It is a different scene and cannot validate Sol4
rock geometry. No full-resolution image was downloaded for this prototype.

## Synthetic test (CPU, no dependencies)

```powershell
cd experiments/stereo-depth-witness
$env:GOPROXY='off'
$env:GOSUMDB='off'
go test -count=1 -v ./...
```

Synthetic parallel pinhole cameras: f=100 pixels, b=.24 m, depth Z=f*b/d.
Two deterministic textured scanlines have disparities 4 and 8 pixels.
Six selected correspondences reconstruct 6 and 3 m (three per depth) and
reproject correctly using the independent known world point.

The conservative matcher requires one unique exact 5-sample patch in each
direction, then reverse correspondence and positive disparity. It refuses
an occluded patch, ambiguous patch, reverse mismatch, malformed search
range or border, wrong acquisition, unrelated eye, untrusted baseline or
focal scale, and nonfinite baseline. This is intentionally strict and is
not a robust natural-image matcher. Noise, non-Lambertian materials,
exposure and disocclusion remain unmeasured. Metric scale cannot be
recovered from disparity alone; the metadata gate binds it to independently
verified calibration, not a user-set number chosen to fit the image.

Observed: Go 1.27.1, all four test groups and five negative subcases pass,
exit 0. No NASA metric depth, real CAHVOR rectification, material estimate,
GPU or scene code changes. **HOLD.**
