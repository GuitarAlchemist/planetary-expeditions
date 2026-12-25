# Lego Sol3 directional IX Haar witness (HOLD)

Question: does a genuinely separate mathematical operator corroborate the
held-out profile improvement, without tuning the original generator?
This small adapter compiles exactly `crates/ix-signal/src/wavelet.rs` at
IX `d7c22fdd6a62becb66b9d7246ea85850e7c55854` using local rustc, not a
reimplemented wavelet or pretend MCP. No modifications to IX. Exported
source SHA256 `13f50cdaa06730104876ec620c0ae45c9ae85c51ddff855b80ed66de554de656`.
The adapter requires exactly 32 finite samples (the existing IX Haar
function truncates odd lengths), checks roundtrip <=1e-10 for every input,
known alternating sequence finest-band-only and zero sequence.

Run: `python experiments/photo-decomposition/proto-sol3-ix-wavelet.py
--ix <IX checkout> --reference <pinned Sol3 directory> --receipt
<lego-sol3-spectrum-tile/receipt.json> --out <new directory>`.
NumPy/Pillow and rustc, no network, no runtime change.

Geometry: exact labels/XYZ input hashes, camera frame match, complete
32x32 support. Orthogonal signed plane distance on each patch, x/y row and
column profiles. Synthetic spectra replay original seed43, original frozen
amplitudes, no refit. Each synthetic window samples approximate individual
XYZ horizontal/vertical spans; actual camera pixels are irregular and this
is approximate physical scale matching, not uniform metrology. Median Haar
coefficient RMS over 5 levels, aggregate across lines. 10/100 windows R2/S2
and 320/3200 lines per direction. Adjacent windows overlap and synthetic
centers repeat; counts are not independent sample sizes. Same reserved
regions previously observed; independent operator, not independent new
NASA acquisition. Equal source/support, no material or texture inference.

| Reserved region / axis | Spectral mean relative error | Single-band control |
|---|---:|---:|
| R2 rock-dominant x | 13.82% | 34.47% |
| R2 rock-dominant y | 17.97% | 39.76% |
| S2 soil-dominant x | 16.41% | 44.48% |
| S2 soil-dominant y | 14.90% | 41.44% |

Two executions produce identical receipt SHA256
`9538501a390d24d78d4bd44e17a8e4cc9336eca84e15cdfa5e6011d9aa1c2524`.
Orthogonal plane score and directional wavelet score now favor the same
spectrum on these data. This is not a renderer test, photometric match or
proof of universal fractal parameters. Next: independent new calibrated
capture, native runtime competitor, visual and temporal QA. Keep HOLD.

## Haar phase sensitivity audit

A decimated Haar transform is phase-sensitive (adjacent pair origin). An
odd-length profile also loses its last sample in the pinned IX operator;
our adapter always requires exactly 32 finite samples and verifies full
inverse reconstruction. To test whether the result is a lucky origin,
`--phase-audit` uses four diagonal raw crop offsets 0..3 on the same
complete 35x35 support, no wrap/fill, no refit, approximate matched
synthetic physical offsets. R2 now has 9 windows and S2 100. Candidate
wins all 16 region/direction/offset comparisons: errors 7.95?16.41% vs
31.61?45.02% monoband. This checks a limited four diagonal phases, not all
possible crop phases, not a new acquisition. The original default receipt
remains byte-identical; phase receipt SHA256
`e5ed4f45645e059c66c91f3fe476acfe4a646eed0f6be6c8497670ea2a6c219d`.
HOLD unchanged; independent unseen capture still needed.
