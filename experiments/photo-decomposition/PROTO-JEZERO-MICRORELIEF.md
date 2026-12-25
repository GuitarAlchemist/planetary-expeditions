# Physical-scale Lego slope coupon in Jezero — HOLD

This experiment uses the frozen Sol3 S1 synthetic spectral tile (seed 43),
not a NASA texture or a reconstructed location. The recipe's sample spacings
are 0.283615 mm east and 0.384679 mm south; its period is 7.26 x 9.85 cm,
RMS height 0.754 mm. The periodic central-difference slope has RMS magnitude
0.247, maximum absolute component 0.778. No geometric height extrapolation,
change to terrain/collision, displacement, or new material albedo.

Run with the already built app and original existing caches. It copies the
runtime and robot assets to a new ignored artifact directory, never edits
the original caches or shaders. It writes metric slopes into the unused
G/B bytes of the dust surface layer (the existing Vulkan material loader
and R/A channels are unchanged, as is the entire basalt layer). The
512 texture repeats the 256 tile twice; ten slope mips average floating
point derivatives before signed quantization. Last mip zero exactly.
The replacement is local to a 1.5 m radius with a smooth fade and dusty
soil weight. No global feature flag, engine code, or asset publication.

    python experiments/photo-decomposition/proto-jezero-microrelief.py --receipt artifacts/lego-sol3-spectrum-tile/receipt.json --exe <Release.exe> --assets <existing-cache> --terrain <existing-cache> --out <new-artifact-dir> --phase-mix

First variant visibly repeats and its slope perturbs painted pebbles.
The second phase-mixed variant blends four translated periodic slope
fields over a continuous 7.5 cm phase grid and leaves fully covered
painted stones unchanged. Each sample retains physical travel scale.
Blending attenuates and decorrelates the slopes; it is NOT an exact
gradient of the original height tile or proven to preserve its statistics.
A future scientific comparison must separately measure the final slopes.
The original finest procedural band is replaced locally, rather than
stacking two fine-relief sources.

Actual local RTX 5080 Vulkan A/B (Sun azimuth 280°, elevation 20°,
960 x 720, actual terrain/Jezero look, provisional down-looking cameras).
Same binary, view, mesh and lighting. Both candidate variants repeated
exactly for both poses; their corresponding original frames also match
exactly. No GPU timing with Rattle active.

| Pose | Original -> periodic mean abs RGB code delta | Original -> phase-mixed | Phase-mixed changed / total pixels |
|---|---:|---:|---:|
| 0.32m | 12.429 | 9.222 | 639697 / 691200 |
| 1.70m | 6.838 | 4.977 | 573637 / 691200 |

This is magnitude of change, NOT a NASA similarity metric. The phase mix
makes the texture visually less repetitive and leaves the painted stone
surfaces more intact. The image still lacks true rock geometry/material
fidelity. Two actual GPU negative controls:
* Candidate payload with original shader: exactly the original near PNG.
* Camera looking down eight metres east, outside the patch: OFF == ON
  SHA256 27d3d374c78bf9a5ab409960b030f03652821b7f101d75759273b14688629287.
These sampled negatives are not an independent full-frame mask.
Portable test-spectrum-tile.py now runs six tests including independent
analytic sinusoid slope, unchanged channels and refusal of invalid payloads.

Phase-mixed receipt SHA256 04279de257c5a1af8c4725ff88327c5a95a75f17c082c661dc72fcde81ec5def.
Presentation board SHA256 52c64b07491ac639f29e3ae831261776012df449304a40513ae2da283f51e6e5.
Raw PNGs, logs, receipt and candidate runtime/assets live in
artifacts/lego-jezero-microrelief-phase, excluded from Git.
No support for temporal stability, GPU cost, all views, or exact NASA
material. Remains HOLD. Production shader and source tree unchanged.
