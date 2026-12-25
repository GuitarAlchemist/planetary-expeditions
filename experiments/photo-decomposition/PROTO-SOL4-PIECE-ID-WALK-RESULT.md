# Fixed piece-ID mask and stable walk: diagnostic PASS

Baseline 1af3d7f. PLANETARY_ROCK_LOOK=ids is a hidden, single-sample,
Sol4 local-soil/relief/foreground capture only; ray contact and MSAA
are refused before opening a window. The fixed-range CPU identity list
supplies a sentinel in the existing vertex colour lane, with no change
to positions, normals, vertex ABI or other rocks. The fragment emits
an unlit sRGB code (R=B=255, G=6*ID), black elsewhere. The raw PNG is
an RGB diagnostic, not an integer MRT or a beauty material. A separate
optional binary export contains actual triangle positions and IDs.
There are 36 fixed IDs; gravel and pebbles are deliberately unassigned.

186 CPU PASS lines; two new checks compare all tagged/untagged ranges
and reject a duplicate before changing any colour. 124 ShaderCheck PASS
lines with the ID variant selected. Release build 0 errors, NU1900
audit-network warning. MSAA=2 negative returns exit 2 with the explicit
diagnostic-context error. Normal beauty at the historical target is
byte-for-byte unchanged.

The original diagnostic view was at 1.2m above soil, so the first
walking step snapped to nominal 2m. The new provisional view starts
0.8m higher and re-aims at the same fixed slab target, without changing
WalkCamera. Three hidden 30-frame Vulkan ID walks (A,B,B-repeat) share
identical camera/light trace SHA256
ffb244f4ae0a2990b9f152f9e89a4d10c998152dd8f69058f09bfc143fc6cdf9.
B/B exact PNGs. First vertical step 0.0014534m. The initial attempted
view failed the existing provisional-camera label gate; retained in
artifacts/sol4-piece-id-walk and corrected by keeping that label.

At frames 0,3,10,18,26,29 in each A/B, select up to twelve pixels in
each visible ID's 3x3 interior. CPU ray independently intersects the
exported triangle positions at each pixel center, using the captured
camera and vertical FOV. A: 1028; B: 1004. All 2032 nearest labeled
triangle IDs match; swapping ID 1 into ID 2 on frame 10 causes six
mismatches, deliberately rejected. Interior-positive sample agreement
does not prove recall/edge coverage or resolve unlabeled occluders,
nor is it world-space temporal reprojection yet. The stabilized pose
and object IDs are reusable prerequisites for that test.

Receipt SHA256 14196104c7b91df269199bc748c9f18e58a80ab046903f5fdf766d039b8b053e.
ID swap negative 39d64c84ecf2c942c5fe59c02a17c508951ddff09561b2b3aceb6fa591c38484.
False-colour visualization (derived from raw IDs, not rendered beauty)
69cb70fd4e8cbe9f4c2b4e84f239f6cf0d6951b32e2e40007cdc750dcdbbfc2e.
Actual inputs, frames, hashes and mesh exports in artifacts/sol4-piece-id-walk-v2.

HOLD for default enablement of visual prototypes; this is a separate
QA capability. Next use matched world points across stable poses for
temporal residual, then show the integrated opt-in scene rather than
retuning local colour/geometry again.
