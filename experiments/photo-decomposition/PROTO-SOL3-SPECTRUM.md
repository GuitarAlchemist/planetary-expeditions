# Sol3 spectrum tile — experimental, HOLD

Question: does a multi-scale stochastic geometry recipe calibrated only on
R1/S1 predict the reserved R2/S2 plane-residual profiles better than a
single-band stochastic control? The F# Lego recipe SHA256 is bound; its
geometry/material separation remains intact. Run `python
experiments/photo-decomposition/proto-sol3-spectrum-tile.py --recipe <Lego JSON>
--out <new directory>` from the repository. NumPy/Pillow only, CPU, no
shader, scene or dependency changes.

The candidate is a fixed-seed band-limited isotropic power-law spectrum with
15 declared slopes (1.5 to 5.0 in .25 increments)
and three amplitude factors, 42 calibration seed, 43 reserved evaluation.
Both candidate and control fit only R1/S1, with the same six plane residual
metrics (median orthogonal RMS and p95 at 5/11/31 samples). The control has
one frequency band; it is not the current Vulkan shader. The plane is a
zero-geometry control. Each comparison samples the same approximate
physical horizontal/vertical spans from the reference profile. Those
spans include local 3D geometry and are not exact projected XY dimensions;
no additional calibration or measurement accuracy is claimed.

| Source -> reserved | Selected spectral beta | Spectral relative error | Single band | Plane |
|---|---:|---:|---:|---:|
| R1 -> R2, rock-dominant | 4.25 | 17.21% | 25.53% | 100% |
| S1 -> S2, soil-dominant | 4.00 | 8.53% | 31.97% | 100% |

Two independent executions gave identical receipt SHA256
`eb2d4d158e59657a379d0c976d74954a2e27b0be4118cd39ef6c79229c106364`
and preview PNG SHA `b6be354471dc96b074f64668b0e177ff89171880fa1c4d4e287356724ac53542`.
Replay seed equality, alternate seed inequality, zero plane, and frozen
recipe source hash passed. R2/S2 were observed by earlier reference work
and are not a blinded external experiment. The four regions are manually
selected dominant classes, not pure material masks; rock support 18/110
and 11/110 complete, respectively. Do not claim a geological roughness
model, validated photometry, independent material extraction, or actual
scene fidelity. No Vulkan performance or temporal proof. Candidate HOLD.

## Reuse IX instead of rebuilding mathematics

Local IX at d7c22fdd contains `ix-signal/src/wavelet.rs` (Haar forward,
inverse, DWT and IDWT), `ix-chaos/src/fractal.rs` (box-counting, correlation
and Hurst), `ix-fractal` (Takagi, de Rham, IFS) and `ix-duck/src/fractal.rs`
(SQL ix_takagi and ix_hurst). Hurst is order-sensitive and should not be
applied to arbitrary flattened raster rows or treated as a geological
measurement. A next independently checked metric should compare directional
profiles on valid support, wavelet band energy and spatial physical scale;
IX should own reusable operators, Planetary owns data provenance and Vulkan.

Ramanujan sums/subspaces can detect hidden integer periods; source:
[Vaidyanathan and Tenneti, 2020](https://authors.library.caltech.edu/records/tmkjx-tfg64).
A bounded ripple experiment could compare Ramanujan period selection to a
well-tuned FFT/autocorrelation and reject noninteger/aperiodic/missing
support. No reason to apply it to all irregular rocks. Wavelets, marked
point processes and morphology are the next natural Lego operators, each
with independent evidence; no new service or runtime framework.
