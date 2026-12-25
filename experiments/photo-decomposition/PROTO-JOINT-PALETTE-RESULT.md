# Joint empirical spectral palette — distribution PASS, rendering HOLD

Frozen plan 21e5de3. Exact same 16 location/family categories, calibrated
source, group counts and whole-sol split as 6567c02. Seed 43, 256 samples
per reference, all sampled 15-band vectors are exact calibration pointing
observations (checked against independent tuple sets); no generated
cross-channel combinations. On reserved observation groups, 16/16 wins
against equal-count median baseline. Macro joint standardized-log energy
distance 3.8181266 -> 0.7522659, **80.30% reduction** (gate 12/16 wins,
20% reduction). This measures reference distribution fidelity, not
NASA resemblance, intrinsic material, or visual rendering. Range of
per-family improvement 67.29% to 95.80%. Recipe stores source sol, sequence,
RSM and complete joint spectrum on every sample. Preserve association
instead of varying channels independently. Constant median remains a
useful simple comparator. Do not convert R* directly to PBR albedo.

Three actual replays with same receipt:
5198d058d72eefcb8f50a9ff2e1f260257f81315575e56ed9950179d8ed1f0c7.
Exact recipe JSON SHA
53d9146185a3940bcf81783cb4846110885128d78e8e35cffb35747823fa18b9.
Synthetic bimodal distribution improves; independent set membership rejects
cross-mixed vectors, nonpositive and nonfinite values, and seed replay passes.
`proto-joint-palette.py --csv spectra.csv --doc info.pdf --formation-receipt
<receipt.json> --out <new-dir>`.

Full pre-joint-tool baseline CI (b3b2de7): exit 0, 701 lines beginning PASS,
821 lines containing PASS, no runtime GPU evidence (network-restricted
NuGet vulnerability feed warnings NU1900, not hidden). Log SHA256
77e8c537b34623412047658ff1eb7aacba00fe08bd4f16a03120d63a1280deaf.
