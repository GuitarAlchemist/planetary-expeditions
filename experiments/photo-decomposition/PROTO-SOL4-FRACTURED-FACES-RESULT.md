# Sol4 recessed cap fractures: diagnostics and visual HOLD

Baseline 8389c2b. The fixed 36 large pieces opt in using
PLANETARY_FRACTURED_FACES=1 with PLANETARY_ROCK_PATCH=sol4.
Each existing fan sector has an inner ring at 58% of its radial span.
One coherent direction per piece defines a bounded recess, at most 22%
of piece height. Three triangles replace the old cap triangle, with
the original side faces, perimeter, colour stream, gravel and placements
unchanged. Not a measured reconstruction of individual NASA rocks.

CPU: 177 PASS lines, exit 0 (walk-camera full check). Four new controls
verify deterministic replay, stable IDs, exact gravel, original side
triangles, original bounds, finite nondegenerate faces and changed cap
normal sectors. 421 changed sectors, 1678 additional triangles, 11935
to 13613 in the complete Sol4 patch. The no-recession mutant keeps the
triangle count but gives zero changed normal sectors and fails; restored
focused --rock-faces run passes all four. Actual Release app build:
0 errors, 1 NU1900 network audit warning.

CPU receipt logs SHA256:
- full 11e8e54a696b26f20e28e34fd058bfc94ad4ba09b50c1f97281cbea209bcc6b5
- mutant 748285913a6722433f2b1bbeba95bc4e26ffd8c4c866620a081c07a38527943a
- restored ef3c785c4e11f061a3b33e57ae595f4959f3ebe6e8320e9519e873b51c29ce55

Actual Vulkan same-binary A/B, two fixed views, 12 captures. Old baseline
exact, repeats exact, separate mask passes have identical silhouettes.
The deliberately strict material-style outside-mask check fails for this
geometry experiment; it is not relaxed or re-labelled:

| View | Changed pixels | Rock union | Outside union | Mask difference |
|---|---:|---:|---:|---:|
| Targeted slab | 7463 | 30078 | 1317 | 0 |
| Held-out overview | 1172 | 9433 | 312 | 0 |

A focused same-binary shadow-disabled control added six captures, preserving
both geometry masks and replay. It gives 6146 changed pixels, 0 outside the
mask, vs 7463 changes including 1317 outside with shadows. The outside
difference depends on enabling shadows; this is not proof of shadow-map
physical correctness, nor a verified overview shadow witness. No tolerance
adjustment. The prior strict FAIL is retained.

Receipts:
- Vulkan dd909772d96dceb532796f8211ca1de15f33eeac3d81c1bb6ef553f4056a1390
- shadow control ccb022d9aaded05d59ddc2febbcca22eeecb00b3efe7db95780fe64b2383c534
- board 248bfad6f8bfcc4ea20eb345b540681ac63ea47fe80ddf35ed6a2ec9da25b51a

The close-up shows conspicuous radial lines converging toward the slab
centres. Although the geometry changes and casts altered shadows, the
visual result is not convincing as a natural rock fracture. HOLD, not for
default enablement. Next experiment should replace radial fan tessellation
with non-radial constrained interior triangulation or reusable scanned
shape recipes, rather than increasing noise amplitude. Motion and cost
remain unmeasured. No integration or publication.
