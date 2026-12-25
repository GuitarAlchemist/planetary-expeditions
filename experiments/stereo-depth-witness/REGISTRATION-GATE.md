# Sol4 stereo-to-HiRISE registration gate

**NOT_MEASURED: no verified ROVER_NAV_FRAME → native Jezero ENU transform.**
The three sparse stereo points in ACTUAL-SOL4.md are local metric estimates
in ROVER_NAV_FRAME, site 1, drive 52, pose 16. They are not yet registered
to the renderer. In particular, a height above the native terrain at a
hypothesized world coordinate would not be a measured residual.

## Actual existing evidence inspected (2026-12-24)

In the pre-existing Planetary-Jezero-Photo-Reference-20261220 cache:
REGISTRATION.md, reference.json, register.go, camera-candidate.json,
best_interp.csv, best_tactical.csv and terrain-metadata.json.

- Archived camera labels share pose16/site1/drive52. Right original PDS
  telemetry gives forward rover-to-site quaternion [0.415617, -0.00408664,
  -0.00947025, 0.909481], zero translation in that reference, and quality
  Unknown. This is not a surveyed scene pose or a covariance.
- Existing PLACES interpolated SITE=1 anchor: 18.444627146° planetocentric,
  77.450885729° E, −2569.910 m. Its ROVER site1/drive52 row is pose −1,
  sol0, SCLK 666958220 (not exposure pose16). Its identity quaternion
  must not replace the PDS camera telemetry. The tactical table has the
  SITE row but no matching ROVER site1/drive52 row in this cache.
- PLACES tactical site: 18.444571297°, 77.450910771° E, −2569.721 m.
  Site anchor cross-product spread is 3.593 m horizontally, +0.189 m
  vertically; neither is a confidence interval.
- Scene native HiRISE DTM anchor: 18.4447°, 77.4508° E, −2569.8335 m;
  product JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40,
  DOI 10.5066/P9REJ9JN; 512×512 native posts and source SHA match.
- Existing register.go interprets Site axes as N/E/D, maps to E/N/U
  by swapping and sign, rotates camera telemetry once, approximates local
  horizontal tangent using the PLACES radius, and subtracts elevations.
  The convention and common vertical datum are explicitly unverified in
  REGISTRATION.md. This gives candidate center (4.991, −5.155, 1.920) m,
  bearing 228.200°, elevation +1.077°, in the native tile. It is not an
  authoritative transform: reference.json has siteToSceneTransform=null,
  camera-candidate.json says terrain_skyline_validated=false.
- The earlier Planetary-Sol4-Skyline-20261221-013710/pose-fit.json is an
  independent warning against fitting the same points: original training
  RMS 86.33 px, held-out 77.86 px; pitch-only fit 8.81 px training but
  163.95 px held-out; yaw/pitch/roll fit 2.37 px training but 170.09 px
  held-out. Do not reuse these fitted orientation corrections as truth.

No numeric terrain residual has been produced here. The stereo points
remain preserved in their measured common camera frame, along with
disparity ±1px-only ranges and exact raw image coordinates.

## Concrete next acceptance gate (independent of these three points)

1. Recover authoritative coordinate conventions and localization
   provenance from the [Mars 2020 PLACES archive](https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_rover_places/)
   and [PDS camera documentation](https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_mission/document_camera/).
   Look for a localization corresponding to exposure site1/drive52/pose16
   and observation epoch, or an explicit frame-link transform. Verify
   rotation direction/order, reference frame indices, axis handedness,
   geodetic vs planetocentric latitude, ellipsoid/areoid/datum and units.
   Preserve source IDs/hashes and uncertainty, not merely a quaternion.
2. Convert the verified global anchor through the native HiRISE metadata
   projection and vertical datum, then compose the rigid transform from
   rover to site to scene ENU. No arbitrary scale or translation fit to
   the three stereo observations. Record matrix rotation and translation,
   reference frame/time, independent provenance and uncertainty; test
   round trips and positive orientation using known axis/position witnesses.
3. Independently establish visible surveyed control landmarks, for example
   stable terrain/rim intersections or distinctive relief identifiable
   in the orthorectified HiRISE/CTX and photo. Prefer distributed controls,
   varied depth/range, and a different image from the stereo pair; hold out
   additional landmarks before choosing any correction. A 1m DTM cannot
   resolve small rock tops. For distant skyline, use co-registered farther
   terrain and an independently identified crest; do not calibrate with
   a ridge cropped by the native 512×512-post tile.
4. If telemetry alone does not suffice, permit only a clearly labeled
   calibration against independent controls, physically bounded by their
   measured uncertainty. Keep the three stereo points out of that fit.
   Predeclare accepted reprojection residual relative to manually measured
   control-pixel uncertainty and DTM resolution; require held-out controls,
   in addition to training, to meet it. Report unresolved degeneracy
   (e.g. shape without scale, pitch/datum ambiguity) as NOT_MEASURED.
5. Once independently validated, transform each stereo point and its
   uncertainty into the native coordinates. Reject missing terrain and
   points outside tile. For valid XY, interpolate **the actual native
   rendered triangle** (not walking bilinear sampler) and compute
   U_stereo−U_terrain. Propagate disparity, calibration/pose, anchor, datum,
   and DTM uncertainties, including XY-induced slope variation. A positive
   residual can be a real rock above the DTM, not necessarily a terrain
   error; a negative residual is suspicious only outside the combined
   error budget. A result inside uncertainty is inconclusive, not proof.

The separate PDS stereo XYZ check for camera-frame metric depth remains
unavailable; it is complementary to, not interchangeable with, the
registration gate. HOLD both scene-shape fitting and material inference.