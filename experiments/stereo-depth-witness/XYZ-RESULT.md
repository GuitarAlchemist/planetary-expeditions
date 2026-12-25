# JPL geometry map result (Sol 4)

Official PDS identifier: `urn:nasa:pds:mars2020_mastcamz_ops_stereo:data:zlf_0004_0667301401_000xyr_n0010052aut_04096_110085j::2.0`.
[Registry metadata](https://pds.nasa.gov/api/search/1/products/urn:nasa:pds:mars2020_mastcamz_ops_stereo:data:zlf_0004_0667301401_000xyr_n0010052aut_04096_110085j::2.0)
resolves the [label](https://pds-imaging.jpl.nasa.gov/archive/m20/cumulative/mars2020_mastcamz_ops_stereo/data/sol/00004/ids/rdr/zcam/ZLF_0004_0667301401_000XYR_N0010052AUT_04096_110085J02.xml)
and same-stem IMG. Both MD5 match the NASA registry; SHA256 is enforced by the script.
The JPL raw-grid XYZ_FILTER_MAP is 3x1200x1648 big-endian float32,
offset 39552, (0,0,0) sentinel, same pose/frame and identical six CAHVOR
vectors as the separate science RAD label. Sources are both exact ECM
exposures. The generic XML array unit says DN: do not treat it alone as
metric documentation; XYZ values are geometrically consistent with the
camera center specified in meters. See [camera archive SIS](https://pds-imaging.jpl.nasa.gov/documentation/Mars2020_Camera_Bundle_SIS.pdf).

- 271,488 of 1,977,600 raw pixels are finite nonzero coordinates (13.73%).
- All those points project within one raw pixel; median residual 0.000054,
  P95 0.000126, maximum 0.000271 raw pixels. This checks internal geometry
  consistency, not independently surveyed accuracy.
- Depth 5th/median/95th percentiles 47.13/52.87/65.61 in the shared XYZ
  coordinate convention; valid 248,182 horizontal and 245,399 vertical
  neighbor edges. Median adjacent lengths 0.00596 and 0.02793 respectively.
  These include perspective, slopes, edges and actual spatial differences;
  not a physical grain diameter or a calibrated roughness estimate.
- Fixed three sparse stereo witnesses: all nearest + all 2x2 corners are
  missing in the JPL product. The direct comparison is NOT_MEASURED, not
  corroborated or refuted; no search around the holes and no invented depth.
- Independent operational pipeline on same exposures; no true independent
  ranging, material identity, intrinsic decomposition or world registration.

CPU-only synthetic fixtures test endian/BSQ, component zero vs missing
triple, fixed interpolation support, truncated data, poisoned projection and
neighbor footprint. The real receipt SHA256 is
`c259b5cc178e1f82a86749a26e4f872fb60d175519bd6f825ce155bbb327f88a`.
The coverage/depth board preserves all holes; green = supported coordinates.

Reproduce with the eight local paths (left and right RAD labels/browse,
JPL XYR label/image, existing science receipt and new output directory):

```text
python compare-jpl-xyr.py --self-test
python compare-jpl-xyr.py --left-label left.xml --left-browse left.png --right-label right.xml --right-browse right.png --xyr-label xyr.xml --xyr-image xyr.IMG --witness science-receipt.json --out new-xyr-witness
```
