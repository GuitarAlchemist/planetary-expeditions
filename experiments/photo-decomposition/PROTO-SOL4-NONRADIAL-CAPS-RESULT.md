# Sol4 non-radial cap prototype: HOLD

Baseline 0659636. The radial recess coupon showed star-like lines. Compare
two new opt-in caps using PLANETARY_ROCK_CAP_STYLE=fan or nonradial.
Both write unchanged side triangles and one uniform original rock colour
on the cap (rather than the legacy per-wedge colour). The legacy path
remains unchanged. The non-radial candidate uses quality-ranked ear
clipping in horizontal projection, preserving every perimeter vertex;
only sizeable triangles get an internal centroid recess bounded by
16% of piece height. No central fan and no additional random draws.
Not a reconstruction of measured fractures.

CPU: 180 PASS lines after restoring a mutant (full walk-camera run).
Three new checks: same IDs/gravel, repeat exact, plus independent edge
incidence, cap boundary, projected area, thickness bound, per-cap colour
and side vertices. 396 triangles acquire a normal not within the
0.99-dot neighbourhood of any old cap normal of their piece.
Only 256 net additional triangles (11935 -> 12191), versus 1678 in the
prior radial coupon. Omitting the first ear intentionally fails with
"Cap boundary mismatch". Build 0 errors; NU1900 audit network warning.
Restored log SHA256 9e3d3c64b57f54a690032781ab207e13ccc6d185404e7fc34933278c5b181768;
mutant log 4be88f3bc86cc24b5f671c41e6b89ae586638410e7462bff48b7e675db33d89b.

Same-binary real Vulkan: 16 captures; legacy matches the original on
both selected views, and matched fan and non-radial repeats exact.
Separate shader mask renders show 4 and 1 differing silhouette pixels,
respectively; the projected cap boundary is nevertheless identical on CPU.

| View | Changed | Outside union | Mask difference |
|---|---:|---:|---:|
| Targeted slab | 12929 | 4511 | 4 |
| Held-out overview | 2070 | 761 | 1 |

Two additional shadow-disabled captures of the close pose give zero
changed pixels outside the original mask union. This supports an
illumination-dependent effect rather than material bleed; those two
captures were not repeated and no new no-shadow mask was rendered.
No physical shadow correctness or overview shadow-control claim;
strict outside-mask gate remains open. No timing or motion evidence.

Receipt SHA256 ca2f5dabcb69ca84d0a2f760471a7318f4949061c36bb3c3adeef5310777697f;
board SHA256 844a2d2cfdd78eccfb744cab563866541723047b1e3dde8ac478fe2647f998d9.
Artifact script proto-sol4-nonradial-caps.py uses the prior target and
overview inputs, identical shaders, terrain, assets, camera and sun.

Advisory visual review: fewer centre-convergent lines than the radial
coupon; local planar facets read more naturally, but some long diagonal
lines persist and the large slab walls remain artificially vertical.
Keep opt-in only. A more valuable next visual change is a new exterior
silhouette/shoulder family, based on calibrated reference geometry,
with independent geometry and shadow masks and actual motion/cost.
