# Rattle: no production admission on incomplete or leaked LEGO evidence

The typed LEGO laboratory already keeps its cross-capture display recipe on
HOLD, renderAllowed=false, materialStatus=NOT_MEASURED. The existing
rattle-lego-admission theorem covers seven world-pair consistency inputs.
This separate proof concerns a **proposed promotion-boundary predicate** for
a future candidate, not the currently non-renderable plan.

It is a closed proof in the existing pinned Rattle compiler and Antt logic.
The mathematical interface is intentionally small and total: eleven
normalized evidence flags. Each evidence-stage flag is true **only** after
independent validation returns PASS. Missing, unknown, failed, malformed or
unauthenticated evidence must become false at that normalization boundary.
A render candidate, independent disjoint split, frozen recipe and unseen
holdout must also be true. The theorem states:

    may_promote = true  iff  ALL eleven flags are true

This excludes accepting a candidate merely because its visible score is
favorable. It also excludes admission if an input is a display-only plan,
if fitting and holdout overlap, or if held-out information has already been
used to pick or tune the candidate. Passing this gate is not a command to
publish, and no production caller imports the experiment.

## Observed real proof, December 24

Executed in fresh WSL directories with the existing compiler, **no build,
install, restart, network, or GPU**. Compiler Git revision
3237c1496bb7566637d2bacf51c67d8c984d4e56; SHA-256
f33002fbf311d44a0c1d4df229dbcbed5bdb06e401a992fb12f615fdc35747e0.
The proof runner checked 41 logic libraries. Real Rattle theorem & typing
exited 0:

    theorem  32fd22ca14e1e10d8509360b6363264308e038e5ab56b8ecbfa6c3ef347e8f04
    typing   ef59312c8912177d38c72e6794274b426e48d61c7387ad162b8c6a459155e85a

All three single-omission mutants exited 1 with genuine counterexamples.
The proof goal "flag is true" failed exactly on:

| Mutant | Counterexample shown by Rattle |
| --- | --- |
| mutant-source | source_pass=false, all ten other flags true |
| mutant-holdout | unseen_holdout=false, all ten other flags true |
| mutant-split | disjoint_split=false, all ten other flags true |

The original theorem remains necessary and sufficient, not merely a
safety implication that could be satisfied by never admitting any candidate.

Reproduce from this experiment's directory under WSL with new scratch
directory names and the already pinned compiler:

```bash
bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/holdout-new-correct correct holdoutadmission
bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/holdout-new-source mutant-source holdoutadmission
bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/holdout-new-holdout mutant-holdout holdoutadmission
bash ../rattle-contact-proof/try-proof.sh "$PWD" /root/source/holdout-new-split mutant-split holdoutadmission
```

## Limits

The Boolean Rattle theorem is an actual formal proof, but only of the
normalized predicate. It does **not** prove the F# graph/parser, hashing,
correctness or authenticity of independent evidence, the historical use of
holdout data, mathematical/geological fidelity, rights clearance or the
actual Vulkan path. Those facts are separate obligations; never forge a
PASS or map an unknown fact to true. In particular, an overlap or holdout
timestamp cannot be inferred from this theorem alone. Actual recipe
noninterference needs a separate source-linked witness.

The existing SuperCam experiment explicitly records that its holdout score
had already been viewed when the number of grain bands was selected. That
historical partition therefore cannot satisfy unseen_holdout, even if a
future deterministic test proves that changing its pixels leaves a frozen
recipe identical. A fresh independent target reserved before fitting is
needed; the predicate rejects a retrospective holdout.
