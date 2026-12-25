# Actual Sol 4 solar direction and apparent material proxy

[Exact UVS registry](https://pds.nasa.gov/api/search/1/products/urn:nasa:pds:mars2020_mastcamz_ops_stereo:data:zlf_0004_0667301401_000uvs_n0010052aut_04096_110085j::2.0)
resolves official SITE_FRAME/1 normal map J02. Registry MD5/SHA256 verified;
exact raw pixel grid, camera, source exposures. Science RAD and UVS labels
both identify SITE_FRAME/1 SPICE solar azimuth 237.429 deg and elevation
63.2925 deg. Under the documented M2020 azimuth-clockwise/elevation-up
(negative Z) convention ([Camera SIS label dictionary](https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_mission/document_camera/Mars2020_Camera_SIS_Labels_sort_vicar.html)),
the unit vector is (-0.24195128,-0.37875089,-0.89331256). No rover-to-site
quaternion guessed; direct dot product with same-frame NASA normals.

- 271,488 valid unit SITE normals (not the smaller 81,031 rover UVW product).
- 271,479 have positive radiance RGB; 270,297 pass fixed cosine >=0.30.
- Cosine p05/median/p95=.79987/.82677/.84347. This is incidence only;
  no cast-shadow visibility, diffuse sky, atmospheric or BRDF correction.
- Raw RGB radiance median=.02762/.01957/.01281; divided by cosine
  .03351/.02376/.01556. Relative variation (CV) raw .18969/.20850/.24272;
  proxy .19364/.21229/.24618. Variation did not shrink: the direct-only
  correction is not sufficient to isolate material, as expected.
- No fitted Sun, no threshold tuning, same mask and joint RGB display
  stretching; the data support geometry and direction of light separately,
  not true recovered intrinsic reflectance. Keep material and world
  registration NOT_MEASURED. A second registered illumination is needed.

CPU fixtures cover cardinal and zenith vectors, facing/away geometry,
zero normal, and missing radiance refusal. Actual receipt SHA256:
`7b3d94dcf7b1c4b350c881365d148175bf6f6ce308b89db5f7a98b0d68ab7de7`.
Reference board is radiance, direct incidence, and apparent proxy.
