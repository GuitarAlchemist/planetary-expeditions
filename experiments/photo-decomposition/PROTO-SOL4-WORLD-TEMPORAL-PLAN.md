# World-point temporal validation plan (992d1ac)

No renderer or material edits. Reuse stable-height Sol4 camera trace, exact
ID maps and labeled triangles from the prior independently verified witness.
Capture A/B nonradial vs eroded beauty at native resolution, exact A/A and
B/B repeats and 2x area-average reference for each physical geometry.
Require identical pose/light CSVs for every beauty and ID run.

Two frozen anchor cohorts at frames 0 and 18; up to eight common interior
pixels per visible matching ID per anchor. Intersect each ray separately
with A and B actual geometry (the same anchor pixel/ID, not the same world
point across distinct geometries). Track the resulting fixed world point
in each mode from frames 0–17 and 18–29, excluding cohort switch.
Project point through the camera, require native GPU ID equality over the
complete bilinear footprint plus one-pixel margin, and check closest
labeled triangle via CPU ray (within 2 mm of the tracked point). Exclude
both variants if either fails. Require at least 16 paired points across
3 IDs at each measured transition; missing support is NOT_MEASURED.

Compute bilinearly sampled low-minus-area-reference pixel residual at each
world point; compare temporal difference on the same visible point at
successive poses. Pool squared changes on common support, not different
pixel energies. Stationary transitions 1,2,28,29 must be exactly zero.
Mirroring the projection must break >90% of anchor round trips. Gate only
this sample: <=5% increase in pooled RMS with all moving intervals
measured. No assertion about full-scene flicker or silhouettes; no new
GPU timing claims. Keep old failure and separate advisory screen-space
proxy evidence from the world-point measurement.
