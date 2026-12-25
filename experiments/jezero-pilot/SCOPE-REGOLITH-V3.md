# Scope regolith V3: reject the knitted carpet (HOLD)

V2's real Vulkan 1858 replay restored the fine-frequency contrast but gave
the 71.5x surface a regular knitted pattern and the 1000x close-up broad
parallel stripes. That is a failed appearance candidate, despite correct
pixel filtering. The previous implementation remains in commit 13f1334.

V3 keeps the same opt-in PLANETARY_SCOPE_REGOLITH=1 and all previous
branch/provenance protections, but replaces global phase carriers with
three independent populations of locally hashed centers, random enabled
cells, radii and signed amplitudes. Cell scales .32, .95, 2.40mm; compact
radial (1-r^2)^3 kernels have continuous first and second derivatives at
the support boundary. 3x3 neighborhood covers every possible contribution
even with quadrature offsets under the active footprint bound.
Signed symmetric independent amplitude draws mean no systematic tone or
height bias in the ensemble. Gaussian 2x2 quadrature over the projected
pixel transitions smoothly from center sampling at tiny footprints, with
fade to zero before footprint spans a whole grain. The kernels have
Fourier tails; this is conservative filtered stochastic shading, not
a claim of ideal mathematical bandlimiting. Tone and slope softly
saturate rare overlaps; geology-looking dust/gravel support still controls
density and strength. No measured or physically extrapolated height or
albedo, no new asset or service.

## CPU anti-pattern witness

Run scope-regolith-spectrum.py against the two shader constants.
Four spatially disjoint patches per scale and the real Vulkan replay's
71.5x and 1000x projected fields, same nominal grazing footprint:
primary gate is >=50% reduction in high-field top-10 FFT power fraction
and 5..15mm normalized autocorrelation peak. High-field results:

- Top 10 FFT energy fraction .371448 -> .014405 (96.1% reduction).
- Long-lag normalized autocorrelation .762807 -> .041039 (94.6% reduction).
- Max 12-direction albedo spectral concentration .265362 -> .106643.
- Extreme diagnostic peak fraction .515080 -> .348699; direction
  .276603 -> .225167. Its 4.28mm field cannot measure 5..15mm autocorrelation.

Primary gate PASS. Actual shader appearance still HOLD for GPU. This CPU
proxy is illustrative, not NASA similarity or image quality. V3 is quieter
than V2 (high shade RMS approximately .014 vs .06), so validate visible
grain delta before claiming success. No threshold retuning after outcomes.

ShaderC/analytic checks: C2 support and finite-difference derivative
error <=4.815e-4, projected 2x2 quadrature vs 48x48 midpoint max normalized
vector error .02707, 1000 coverage steps monotone and unresolved exact
zero. Same six protected paths compile byte-identically with flag on.
The optional exact previous shader folder comparison recompiles 16
combinations with flag off. Compare actual GPU motion and closeups before
promotion; cost is unknown.
