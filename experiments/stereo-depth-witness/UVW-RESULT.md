# NASA/JPL rover-frame normal map (Sol 4)

[Exact registry](https://pds.nasa.gov/api/search/1/products/urn:nasa:pds:mars2020_mastcamz_ops_stereo:data:zlf_0004_0667301401_000uvw_n0010052aut_04096_110085j::2.0)
J02 label and IMG downloaded from official file refs; both registry MD5
and source SHA256 bound. Raw pixel grid and ROVER_NAV_FRAME SITE=1 DRIVE=52
POSE=16, exact science camera vectors, same two exposures. Product references
XYZ site product for normals; local central tangents use rover-frame XYR.

81,031 finite nonzero normals, all unit within 1e-3 (max error 4.26e-8).
All 81,031 overlap projected XYR support. 64,616 have all four neighboring
geometry pixels; none degenerate. Central cross-product oriented toward
camera vs unchanged published UVW: median 4.06 degrees, P95 26.31 degrees,
58.05% within 5 degrees, 88.87% within 15 degrees. The maximum 172.26
reflects disagreement in the two estimators, not silently flipped away.
The published data are not an independent surveyed reference or BRDF.

Receipt SHA256 `a8b7b4c9accee0a411b753c2284cb87a02755974cbce3a943d6581f9542c0bbd`.
Geometry-only figure shows two illustrative directions, no material, no
shadow casting, no real solar position. All panels have the same crop;
missing samples are black. Python CLI self-test checks planar orientation,
reversed normals, missing neighbor and nonunit refusal.
