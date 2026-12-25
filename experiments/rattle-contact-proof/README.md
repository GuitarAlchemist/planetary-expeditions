# Rattle: contact visibility never brightens

**Checked Rattle theorem and MIR typing**, not merely a finite test and not
a verified executable verdict. Bootstrapped Rattle commit
3237c1496bb7566637d2bacf51c67d8c984d4e56, compiler executable SHA256
f33002fbf311d44a0c1d4df229dbcbed5bdb06e401a992fb12f615fdc35747e0.
The bootstrap finished stages 4/5 equal; no theorem covers the compiler
itself. This tiny pure crate needs no standard library or foreign code.
The 41 logical libraries come from the local, official Bazel rules and
generated call table; their exact hash list is checked by Rattle.
No Bazel build, downloads, axioms, unproved mode, or trial mode.

The existing independent integer/rational visibility specification is in
../lean-contact-contract. For any two u64 numerators over a common positive
denominator, the contract proves that contact_min never returns a value
larger than either numerator; #[total] also specifies termination/no
panic subject to Rattle's documented limits. It does not establish equality
to the mathematical minimum (a constant zero satisfies these two bounds),
nor prove the preceding cubic fade, ray traversal, Vulkan float refinement,
or actual image quality.

Run in Ubuntu WSL with the official bootstrapped checkout:

    bash try-proof.sh /absolute/path/to/experiments/rattle-contact-proof /root/source/new-proof-dir correct
    bash try-proof.sh /absolute/path/to/experiments/rattle-contact-proof /root/source/new-mutant-dir mutant

Actual correct run: interface, theorem and typing exit 0. The Rattle proof
explicitly splits on the branch; grind_qf discharges both inequalities.
The mutant reverses the two return values, preserving the exact contract
and its proof. It reaches theorem checking and is rejected (exit 1):
raster=0, fade=1 and returned value=1 violate result <= raster. No theorem
or typing output was produced for the mutant. No CPU test could replace
this universal contract check merely by passing sampled input pairs.

Artifact SHA256s from the successful result:

- theorem: cfdee8f19c607a6df3d8baedf1d55997d4419ee52676d27c484dfbb618636032
- typing: 25a7f87625df2f29ddb279428f214a5a05140fbeb8fa32f3c62656cdc3154376
- logic hashes: 594b7a278027d0b69d339ed250c1ccbd0c09dc88aaf6ab6019e3d89fc8e5963f
- mutant source: 28f4d1ddab3aed450b6ce8d7ec53990e9f10c0cf4af4959e52f36cdb1861bd78

Binary witnesses are preserved in artifacts/rattle-contact-proof (ignored).
Proof files include machine-specific path provenance: do not require identical
theorem hashes for different scratch paths. No renderer change; no production
promotion. No full dependency or backend verdict checked.

For the Lego inverse-rendering work, similarly narrowly defined contracts
can prove exact integer band recomposition, nonnegative geometric bounds,
and fail-closed composition of typed recipe inputs. They cannot infer a
material from a single photo or establish perceptual fidelity. The next
useful candidate is a real signed-band telescoping recomposition contract
with explicit integer bounds, alongside the existing exact RGB8 Go oracle.
