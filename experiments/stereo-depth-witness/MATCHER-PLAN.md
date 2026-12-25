# Frozen Sol4 matcher comparison plan

One alternate only: center Census transform (120 comparisons in the same
11×11 neighborhood), robust to strictly monotone radiometric remapping.
Keep the existing CAHVOR, rectification, grid of 525 observed candidate
centers, search disparities, minimum texture standard deviation 4, native
source provenance, reverse search within 1px, independent unconstrained
local ±4 row NCC check within 1px, positive disparity ≥5 and original
ray/reprojection gates. Existing NCC unchanged; record first rejection
reason per point. Do not tune or rerun with altered thresholds.

Alternate must achieve ≥90% equal Census comparisons and ≥6 percentage
point margin over any candidate more than 3px from best, in both
directions. Independent local 2D ZNCC peak must be ≥0.90 and horizontal
offset ≤1px as additional safeguards (original already requires vertical
≤1). No further alternate or threshold sweep.

Before reading real results, require synthetic exact translated textured
patches and nonlinear monotonic exposure change recover the known disparity;
occluded, unrelated, ambiguous and reverse-mismatch synthetic cases reject.
Do not accept alternate if it regresses the original three real witnesses
or claims fewer/more matches solely on the basis of coverage. Additional
matches are sparse hypotheses, never independent truth. If no additional
qualified matches, or any synthetic/old-witness failure, REJECT alternate.
