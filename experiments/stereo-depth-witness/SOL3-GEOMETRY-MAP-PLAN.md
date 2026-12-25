# Sol3 spatial geometry-family map (second bounded trial)

Use the closer NASA Sol3 XR geometry (about 2.5m viewing depth) and
existing multiscale local orthogonal plane metric. No semantic classifier,
no albedo, no material promotion. Target: identify where the actual 3D
surface supports smooth-vs-rough *geometric* recipe hypotheses. Prior 4
photo-selected regions already documented, so region split below is
retrospective, not independent testing.

Full camera grid, nonoverlapping center spacing 31px, require full 31x31
support; use the existing 5/11/31-pixel plane metric (RMS, footprint). Use
31px RMS divided by geometric mean footprint as dimensionless shape score,
not optical roughness. Fit midpoint of medians R1/S1 on their original
12-pixel grid. Withhold region R2/S2 centers from the fit; report balanced
accuracy on assigned points and abstentions per region. Unknown if score
within +/-20% midpoint, or lack complete supported footprint. Do not fill
holes or render these masks in production. Diagnostic threshold for
geometric recipe portability only: at least 70% assigned balanced accuracy
and 30% assigned coverage in *both* withheld regions; no promotion even if
pass. Record score and actual coordinate/footprint for all valid cells.
Synthetic tests: invariance to scaling and planar slope; rough perturbation
and missing support. Two deterministic real runs.
