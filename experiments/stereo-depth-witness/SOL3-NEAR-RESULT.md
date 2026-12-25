# Sol 3 near-ground geometry and scale recipe

The [Mastcam-Z stereo article](https://mastcamz.asu.edu/mars-rocks-stereoscopic-corner-3/)
identifies the frame as close rocks near Perseverance's wheels. Exact
[XYR registry](https://pds.nasa.gov/api/search/1/products/urn:nasa:pds:mars2020_mastcamz_ops_stereo:data:zlf_0003_0667220316_000xyr_n0010052aut_04096_034085j::2.0)
and [RAD registry](https://pds.nasa.gov/api/search/1/products/urn:nasa:pds:mars2020_mastcamz_sci_calibrated:data:zl0_0003_0667220316_000rad_n0010052aut_04096_034085a::3.0).
All source hashes bound, registry MD5 checked where available, camera
vectors/time/frame match exactly (2021-02-21 23:00:08.379Z, site1 drive52
pose16). Same XYR parser and >=0 finite nonzero / <=1px projection gate.

1,512,780 / 1,977,600 (76.50%) nonzero finite points, all project within
1 raw pixel (median 0.000115 px, max 0.000352). Optical-axis depth p05/p50/p95
2.28/2.52/2.77 in shared XYZ coordinate convention. Median adjacent
horizontal/vertical distance 0.000578/0.000707, much better spatial
sampling than the Sol 4 distant scene. These coordinates are geometric
consistency, not independent metrology, grain diameter or accuracy.
Receipt SHA256 `5574dfc58f5ab00b7cb4970e4bcfe651911e4c3d15712faea38a6741a86a9914`.

## Frozen local plane profile (scale recipe, diagnostic only)

Four photograph-selected rectangles, 5/11/31 px support, same centers at
all scales, full 31px projected support required. The profile values below
are **median orthogonal plane RMS in approximate mm** (not optical
roughness), and 31px horizontal/vertical support approximately mm, assuming
the camera metric XYZ coordinate convention. Source stereo uncertainty
remains unmeasured. No class masks, no scene fit, no thresholds tuned.

| Region | Complete/attempted centers | 5px RMS | 11px RMS | 31px RMS | 31px span h/v |
|---|---:|---:|---:|---:|---:|
| R1 rock-dominant | 18/110 | .143 | .347 | 1.079 | 18.23/19.83 |
| R2 rock-dominant | 11/110 | .101 | .310 | .814 | 15.52/16.59 |
| S1 soil-dominant | 91/100 | .088 | .196 | .480 | 17.02/23.08 |
| S2 soil-dominant | 100/100 | .082 | .197 | .458 | 17.72/24.96 |

At larger support, measured rock-dominant patches have greater residuals;
coverage differs strongly, so do not treat these four regions as a
population estimate or acceptance threshold. The actual 3D residual,
physical span and support counts are separable scene-recipe inputs, but
must be validated on additional independent regions/captures before use.
Receipt SHA256 `73e89ee57768b9f336aeae5ef0214b47f36e9ed39617bf5162d5b26aa37ecc10`.
The plane synthetic test verifies slope removal and a known outlier.
