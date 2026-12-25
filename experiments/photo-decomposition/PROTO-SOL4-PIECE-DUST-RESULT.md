# Sol4 piece identity and dust coating (HOLD)

## Fixed layout identities

The optional C# collection records a vertex range for each fixed large piece,
using the layout slot rather than mesh-buffer offset, colour or nearest centre.
IDs 1–12 are the distinct slab halves; 13–36 are cobbles. The stream is unchanged,
and the ID contract is specific to this layout version, not a universal geological
identity. Gravel and relief pebbles remain unassigned. No renderer ABI change and
no per-object GPU mask yet.

`dotnet run --project experiments/walk-camera/WalkCameraCheck.csproj -c Release --no-restore`
produced 173 PASS lines after restoring the mutant (exit 0). Five new checks:
36 unique IDs, complete triangle-aligned prefix, independent connected components,
same 35,805 vertices with/without the optional collection, and a three-vertex
buffer offset preserving IDs. Mutating the second slab half to duplicate the first
ID fails with the intended error. Restored log SHA256
7cd4a5fe1ab8506ceb5ac5c654648db3e95105ccaf3980848d52bfba1620381d;
mutant log 642a9fd204b70bb8f35ca650225170ef2293892eebbb60636817f99e3a673f32.

## Coating contrast (isolated runtime, independent of the new C# identity collection)

Existing RockLook already contains three scales of relief and a dusty term.
This coupon changes only the dust coverage: a zero-centred, footprint-filtered
9.2 cm deposit and the existing 3.1 cm patch signal, clipped to [0.05,0.78].
No additional grain or normal perturbation. These sizes/weights are illustrative,
not inferred dust measurements. The historical executable, source shader,
terrain and textures are hash-pinned. Both baseline views reproduce exactly.
Twelve real Vulkan captures, including A/A B/B and deliberately leaking ground
mutant for each pose.

| View | Changed / mask | Outside | Ground mutant outside | Mean RGB delta / max |
|---|---:|---:|---:|---:|
| Targeted slab | 23199 / 30078 | 0 | 444494 | 0.995 / 10 |
| Held-out overview | 3527 / 9433 | 0 | 439484 | 0.568 / 4 |

Both diagnostic gates pass; image replay exact, geometry statistics unchanged.
The visible difference is subtle; the faces still look quite planar and angular.
Do not claim improved NASA resemblance. Motion, cost, independent per-object
GPU masking and the earlier one-LSB shader failure remain open. The dust
candidate never modifies the engine's source shader. No default enablement.

Run `proto-sol4-dust-coating.py` with the two prior Sol4 spectral-tint artifact
directories and the original executable/cache/assets. Receipt SHA256
12e1a0b633c02f9a1baa84ae01060a16bddacc913c5208cd0979bfb199dc79e5;
board SHA256 bd1de166a056881e2dabc7900f5c696e75b1afceb2aa05d77c29c3fec917491f.

Rebuilt the application in `artifacts/sol4-piece-id-app` (0 errors, one NU1900
NuGet audit-network warning). A real Vulkan stock capture of the rebuilt
application at the targeted slab reproduced the original PNG byte-for-byte:
4708a0621e83c5544d674e508a5bfe340c3f54594a91762b7ea4f670dc759dfb.
