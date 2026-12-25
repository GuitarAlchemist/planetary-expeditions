# Rattle proof: exact Lego photo decomposition arithmetic

**Checked theorem and MIR typing**, for a standalone pure Rattle model of
the existing RGB8 channel arithmetic in ../photo-decomposition/main.go.
This is not a proof of Go, PNG parsing, Vulkan rendering, intrinsic
materials, or the correctness of a photograph. No full executable verdict.
The compiler itself remains trusted (bootstrap stages 4/5 equal, not
verified). Official pinned revision and binary hash are enforced by the
shared ../rattle-contact-proof/try-proof.sh runner.

Two total functions are proved without std/core dependencies, axioms,
--unproved, trial, or unchecked goals:

1. `blur_sample(a,b,c,d,e)` for every RGB8 tap:
   `result = floor((a+4b+6c+4d+e+8)/16)`.
   The widened u16 sum/cast to u8 do not overflow. This is the exact
   rounded binomial stencil repeated horizontally and vertically; edge
   handling and dilation are outside the scalar proof.
2. `split_recombine(src,a,b,c)` for every four RGB8 codes
   (source and three blurred values). The signed coefficients
   `c, b-c, a-b, src-a` are each stored as unsigned 16-bit
   `value+32768`, then decoded and summed as i32. All conversions
   and arithmetic are safe; result equals src, including all 0/255
   extremes. Thus the numeric signed band representation is exactly
   reversible under the stated input domain. The theorem says nothing
   about arbitrary external band provenance or PNG library correctness.

The first scalar contract spans 256^5 combinations, the second 256^4,
not by enumerating them. Rattle's typed theorem outputs were accepted.
Each deliberately altered implementation was refused with unchanged
contracts/proofs:

| Mutant | Rattle exit | Actual counterexample |
|---|---:|---|
| Remove fine band in reconstruction | 1 | source=2, returned=3 |
| Remove +8 rounding bias | 1 | taps=(8,0,0,0,0), expected=1, returned=0 |

Neither mutant produced a theorem file. The independent actual Go witness
in rattle_contract_test.go checks 42,165 channel outputs on four varied
sizes and patterns, independently computes clamped separable convolution,
verifies exact signed PNG coefficient storage and pixel reconstruction.
The full local photo-decomposition package passed 9 tests. This links the
implementation to the scalar model by finite tests, not formal refinement.
Existing real NASA decomposition had exact decoded RGB8 round trip.

Reproduction in Ubuntu WSL (one fresh scratch directory per invocation):

    bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/lego-proof-new correct lego
    bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/lego-proof-missing-band mutant lego
    bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/lego-proof-no-rounding mutant-blur lego

First accepted theorem SHA256
f8f8b0dfd0f4de3d4e87899a3119899cfc62a0ddd983e9081c98c1a59ea43bfd;
typing b9e87e4fb764e305015d8631b444d6b282c3a0637d69d1295b1557a5d7388eda;
41-library logic list 594b7a278027d0b69d339ed250c1ccbd0c09dc88aaf6ab6019e3d89fc8e5963f.
Binary evidence, logic list, and both mutant sources in ignored
artifacts/rattle-lego-proof. Theorem provenance includes scratch path,
so byte identity across directory names is not an acceptance criterion.

Next independent seam: bind body/frame/units, valid support and admissible
evidence before Lego composition; separately measure shape/material
fidelity and temporal GPU cost. Arithmetic equality never proves that
the inferred layer is rock, light, or a real geological feature.
Replayed with the final compiler-pinned runner: exit 0, theorem f37d8a670cf61319d8dc83bf0832d94ca53715fd5e9e4652ba028ce528c3ee4c, typing 1bab6c4946b45959df767e43f78ea9a42bae2df609d76bf34982d8462b0fe0d5.
