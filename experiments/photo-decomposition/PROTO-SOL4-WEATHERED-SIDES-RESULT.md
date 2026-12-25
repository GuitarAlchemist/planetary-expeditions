# Sol4 weathered slab shoulders: promising, HOLD until motion/performance

Baseline b2c4c59; use PLANETARY_ROCK_CAP_STYLE=nonradial with
PLANETARY_WEATHERED_SIDES=1 and the Sol4 patch. The twelve slab halves
receive coherent banded shoulder insets (10–18% of local radius),
crown taper (70–82%), and shoulder height (45–62% of piece height).
The buried outline is unchanged, and the twenty-four cobbles and all
gravel are unchanged. This is an illustrative eroded profile, not a
surveyed reconstruction. No new texture, normal shader or material.

CPU: 184 PASS lines in full walk-camera run, exit 0. Four new checks:
repeat, fixed identity, cobble/gravel bytes, side inclination with exact
buried perimeter, horizontal bounds, material, shell boundary and valid
triangles. 671 changed side sectors; area-weighted absolute vertical
normal component rises from .066 to .208 (includes buried faces).
Triangle count 12191 -> 12157 (-34). Mutant disabling erosion gives
zero changed sectors and fails. Restored full run passes. Release app
build 0 errors, one NuGet audit-network warning NU1900.
Logs SHA256:
- restored c0f8edb659a5f4e1f10876a1b077a5cdef62b23b1a60b5abdb1bf11fcc80216e
- mutant 5d9e25714457c04b08212c231f02a9da8a36d7ffb5f085db97288264ee0dbb13

Actual same-binary Vulkan: 14 captures, same materials/light/terrain/poses.
Previous non-radial control repeats pixel-exactly on both poses;
A/A and B/B exact. Independent diagnostic shader mask passes record the
expected silhouette change, not an invariant violation.

| View | Changed | Outside mask union | Mask difference |
|---|---:|---:|---:|
| Target slab | 25357 | 11628 | 2547 |
| Held-out overview | 4442 | 1897 | 573 |

The close-posed shadow-disabled A/B has zero changed pixels outside the
original mask union. This establishes shadow dependence of the close
outside difference, not physical shadow correctness; no shadow-disabled
repeat or fresh mask, no overview shadow control. Original strict
outside-mask evidence is retained; no tolerance relaxation.
Receipt SHA256 376fd60ca9fe67f178684bf1857ec28f22faf00c63b703e4b1687e8ac2e97de0.
Board 82c54c980ccc1a8be12fba37a546dded34a5994aa7da5a1856fa30718e99a208.
2x nearest-neighbour crop of actual target pose (rectangle 250,235,530,405)
SHA256 36c71894ca77a248f5bb985646ca2195d66a6c0317c99b06fb2a001e9272260d.

Visual review: less vertical, more weathered-looking slab flanks,
especially the leading left slab. Still synthetic, but the clearest
local improvement of these cap/side trials. Stop geometry retuning until
the candidate has temporal, GPU-cost and independent shadow/ID evidence.
Keep off by default; run an integrated scene demo rather than more
isolated colour experiments when the gates pass.
