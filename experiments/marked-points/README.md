# Marked points: placing stones from the ground they lie on

A diagnostic prototype in Go, standard library only, CPU only. It learns how
stones are spread over some regions of a ground, places **hypothetical** stones
elsewhere, and is judged on regions it never saw.

```sh
go test -count=1 -v ./...
go run . -ground 2 -out ../../artifacts/MARS-POINT-01/run   # synthetic ground
go run . -mask path/to/mask.bin                             # measured patch, read only
```

## Model

A Gibbs point process. The conditional density of a stone at a place is
`exp(base[class] + a*slope + b*height + log(gamma)*neighbours)`, and zero when
its disc comes closer than a minimum gap to another. Height is taken against the mean
of the surroundings. Neighbours are the stones within a fitted reach, so a gamma above 1
clusters and one below 1 spaces out. Log size is normal around a line in height. The long axis
is a wrapped normal, on the doubled angle, around the uphill direction.

A stone is an ellipse, but **overlap is tested on discs** whose radius is the
long half axis. The disc encloses the ellipse, so stones never intersect; very
long stones that lie close side by side cannot be represented, and calibration
answers UNKNOWN if it meets them.

Calibration is a logistic regression of real stones against dummy points. It
does not use the sampler, so recovering the known process also tests the
sampler. Generation is a birth and death chain of fixed length: it always ends.
If a requested count does not fit, `Short` says how many are missing.

## Judgement

- Pair correlation with a translation-type edge correction: pairs are divided
  by the set covariance of the known ground, averaged over directions.
- Nearest neighbour distances have no edge correction; all draws use
  the same window, so they share the same bias.
- Also: count, sizes, orientations (axial), relief under the stones, and the link between
  marks and relief.
- Each statistic is ranked among 399 draws with fixed seeds. The level is
  5 % shared by 2 regions and 7 statistics.
- Baselines: Poisson (the model's expected count, relief ignored, overlaps allowed) and
  shuffled (the very same stones, moved to uniform legal places without overlap).
- The held-out region must be at least the largest distance used away from
  every calibration region, or the judge refuses.

## Limits

- The known process belongs to the same family as the model. This shows that
  the method works when the family is right, not that real stones follow it.
- Draws share one fit and one observed pattern, and the two held-out regions
  share the fit and the ground. They are not independent evidence.
- The envelopes ignore the uncertainty of the fit, so the test is a little too strict
  on the model. "Not rejected" is not proof that the model is right.
- The sampler sees no stones outside its region; real edges have some.
- The leakage check trusts the coordinates: it cannot see a copy of held-out
  stones that was moved to another place before calibration.
- Same seed, same bytes was checked on one machine. Another processor type may round differently.

## What was seen (synthetic data)

Ground 1 was used while writing the code. It showed that sizes came out about 5 % too
small, because large stones find room less often; the fit now corrects for that. No
threshold was changed. Ground 2, used by the tests, and grounds 3 to 22 were first
judged after that change.

Over the 40 held-out regions of grounds 3 to 22, at least one statistic rejected
the model in 1 region, and at least one spatial statistic rejected Poisson
placement in 34 and shuffled placement in 40. About 1 false rejection is
expected in these 280 model tests. At the plain 5 % level the model was
rejected in 21 of the 280, where 14 are expected: the envelopes are a little too narrow.

The measured patch gives UNKNOWN: too few stones to calibrate.
