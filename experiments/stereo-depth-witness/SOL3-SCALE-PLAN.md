# Sol 3 local geometric scale recipe (diagnostic only)

Choose four visible regions from the NASA photograph with coordinate grid
before computing geometric residuals. Rectangles are raw pixels, half-open,
image-only rock-dominant or soil-dominant candidates (not validated pure
material masks): R1=(390,120,550,260), R2=(900,720,1050,880),
S1=(780,280,930,430), S2=(1260,140,1410,290). No classification claim.
Test 5, 11, 31 pixel square neighborhoods centered every 12 px inside
those rectangles. Require full 31x31 valid projected support so every
scale uses the identical center set. Fit local 3D plane by centered SVD
per neighborhood and report orthogonal RMS/P95 absolute residual and
physical support span (mean opposite-edge coordinate widths). Plane removes
macro slope; center count and quantiles per region/scale. Use no interpolation,
mask changes, or tuning, and do not call residual physical roughness without
sensor uncertainty. Compare these empirical scale profiles only as
reference constraints for future independent procedural recipe variants.
A planar synthetic patch and a known outlier witness must pass.
