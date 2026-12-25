# Rattle and the Lego world admission boundary

Two real false acceptances were reproduced on the previous F# evaluator:
a same-capture record with incompatible units and a different body's
record with a forged matching Capture string. Both now fail closed.
The live F# world constructor validates known metre conventions, lowercase
64-character SHA-256 identity format, finite positive native scales and
positive support. The consumption boundary revalidates the structured
fields, exact field schema (rejects duplicate or unknown fields), kind,
source digest, capture identity, and the scale/support convention. It
compares body, frame, units, source and identical observation JSON. The
V1 world-pair operation does not fuse different estimates; returning
the first and discarding a different valid estimate is forbidden.

The actual source adapters already pin the NASA receipt digests; a string
that merely resembles a digest is NOT proof of physical provenance. This
gate validates internal consistency and equality, not authenticity of an
arbitrary external Value. The separate Sol3 raw-pixel graph is unchanged.
The Rattle pure boolean model corresponds to the F# admitWorldPair
predicate AFTER parsing, validation and comparison.

The Rattle theorem and MIR typing were accepted (exit 0) with the same
pinned real compiler. The contract is bidirectional: admission is true
if and only if BOTH values are valid and ALL five identity/observation
comparisons agree. None of the seven flags can be skipped. Removing the
units gate or the source gate causes Rattle exit 1, counterexample with
the omitted flag false and all other flags true, admission true. No
mutant theorem was emitted. The actual F# normalized predicate also
passes all 128 cases; removing its units check fails at bit mask 111
(exit 1). Additional graph tests check malformed and spoofed records,
different frames, units, data hashes and observations, and same same
valid values. The actual Mars, Phobos and Deimos output is byte-identical
to the prior three-world recipe; the Sol3 output is also unchanged.

  world 2602b243b479c5a5b85833fea54112bebbe1461b617df79a0c61602b67d193b7
  Sol3  fa0e38951120c37e5323f7290f54b0ed0a37aff08a5ace6433a9420eb88a794a

Run in WSL from this folder with fresh directories:

    bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/admission-new correct admission
    bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/admission-units mutant admission
    bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/admission-source mutant-source admission

Accepted theorem SHA256 045b82e9e1b117259d2314de967f2ea2eae1cfb0609907898820b6dfbacdafbb;
typing 7df0c6d2541722c957f10369717d6117e305587646be0ca586302688d4fcd948.
Both retained in artifacts/rattle-lego-admission along with exact
41-library logic hashes and rejected mutant sources.

Scope: formal Rattle result covers the boolean model, while the F# tests
exhaust that predicate and exercise the real adapters. It does not prove
the F# parser, SHA256 computation, graph traversal, registration, units
conversion or physical accuracy. Recipe remains HOLD, renderAllowed=false.
No runtime rendering changes and no full backend verdict.
