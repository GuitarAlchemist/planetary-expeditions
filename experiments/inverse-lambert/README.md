# Light inversion on a matte surface (diagnostic, synthetic only)

Question: can the albedo `rho` and slopes `p`, `q` of a matte surface be
recovered from its brightness under known lights, and does the code say so when
they cannot?

Answer: yes for synthetic readings under three independent lights that all
reach the surface. Otherwise it answers `UNIDENTIFIABLE`.

**This does not work on NASA RGB pictures.** Their exposure, processing and
skylight are unknown, and the soil is not matte. Nothing here uses NASA data or
supports a PBR or Mars albedo claim.

## Run

    cd experiments/inverse-lambert
    go run .
    go test -count=1 -v ./...

Go standard library only; no GPU, window or network.

## Method

`y = rho * max(0, n.l)` with `n = normalize(p, q, 1)` and unit lights `l`.

1. Dark readings are set aside. A clamped zero only says `n.l <= 0`; it does not
   count towards the rank. With noise `sigma`, dark means `y <= 3 sigma`.
2. The singular values of the lit light matrix give its rank. A value under 0.02
   of the largest does not count. Rank below 3 is refused before any fit, so a
   zero residual cannot turn a repeated Sun into a success.
3. A damped least-squares fit runs from seven distant starts. If they fit
   equally well with different answers, the result is `UNIDENTIFIABLE`.
4. The diagnostic reports `INCONSISTENT` if no acceptable fit was found, or a
   dark reading where the fitted surface should be lit. Numerical failure is not a formal proof of infeasibility. Unusable input is an error.

The 0.02 threshold measures conditioning of lights, not parameter uncertainty. Near-grazing normals and low albedo can amplify noise separately. This threshold is a choice, not a law. Exact readings can be
solved below it, but noise of 0.001 then gives slope errors near 0.1 or more.

## Checks

- The three-light answer is compared with a closed form that shares no code with
  the solver, on the reference case and on random surfaces.
- A held-out light separates the recovered surface from the flat one that
  matches the zenith reading; the flat one is 17.65 % too bright.
- Two mutants are kept in the tests, and both must fail the refusal check. One
  trusts a zero residual; the other counts dark readings in the rank.
- Noise is run over 2000 fixed seeds per level and compared with linear theory.
  Each level scales the same draws, so the levels are not independent samples.

## Limits

- Light directions and strengths are assumed exact, and `sigma` must be given.
- Three independent lit equations determine an unconstrained scaled normal. If physically admissible, no residual degrees of freedom remain to test
  whether the surface is matte. That needs a fourth independent held-out lit reading.
- No skylight, cast shadow, gloss or light bouncing between surfaces.
- `rho` is only an albedo if brightness is calibrated; the code does not check
  that it stays below 1.
