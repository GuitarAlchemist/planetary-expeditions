# Scope regolith: illustrative millimetric lobes (HOLD)

Real Vulkan replay prior to this candidate (same 9 cameras, 2026-12-24)
showed only 5 changed pixels at 71.5x terrain and none at 1000x after
fixing the depth fade. The local-soil pipeline really runs, but its
finest existing gradient is a 17mm cell and its 512px baked dust/basalt
tile is 1.68m wide (3.28mm/source texel). A 1000x view's 4.281mm
vertical field sees only a few source texels, so the albedo interpolates
smoothly. Fixing projection footprint alone cannot create missing
spatial frequencies. Terrain at 71.5x spans 59.853mm; the camera looks
down approximately 23 degrees, so its grazing surface footprint is
larger than the vertical field/pixels.

Opt-in PLANETARY_SCOPE_REGOLITH=1 in the existing local soil shader.
Ten fixed non-commensurate Fourier lobes at .53..4.30mm, world metric
coordinates, bounded small albedo and tangent slope. Use each
projected directional pixel Jacobian (not camera depth), average
the sinusoid analytically over a pixel by sinc(du)*sinc(dv), with a
smooth taper from .20 to .45 cycles/pixel so no Nyquist-edge lobe
can shimmer at full strength. World precision gate fades after 28m
to 64m in the local chart, independent of camera. Existing geological
gravel score modifies strength; fully covered painted stones receive
zero new detail; actual rocks return before this branch; measured
NASA and far terrain use their distinct pipeline. No asset recreation,
geometry, material textures, collision, renderer API or viewport change.
The fine scales are illustrative, not measured sand grain diameters
or physical heights; the earlier Sol3 synthetic scale witness suggests
why sub-centimetric detail matters but this is not its fitted recipe.

CPU oracle reads the actual shader's constants. Independent 96x96
midpoint quadrature over 64 affine footprints: maximum absolute filter
error 1.385e-5. 1001 frequency checks prove a bounded monotonic attenuation
for the one-axis sweep. The 10 lobes have worst-case relative albedo
bound .1178 and unfiltered tangent slope magnitude bound .4290; actual
combined representative RMS values are substantially lower:

| Actual replay field | Relative albedo RMS | Tangent slope RMS |
|---|---:|---:|
| 356.75mm (12x) | .0135 | .0356 |
| 59.85mm (71.5x) | .0220 | .0742 |
| 4.281mm (1000x) | .0233 | .0815 |

These are **CPU analytic samples of the illustrative field**, not Vulkan
pixels or NASA similarity. 177 shader checks normal, incl 15 new
regolith checks; six protected/non-local shader configurations remain
byte-identical even when enabled. The optional exact baseline shader
folder check recompiles the pre-change local-soil.glsl with the flag OFF
for the 16 scope/rock/soil combinations, using the same compiler and
remaining source. Application compiled without error.

Next: real 9-pose Vulkan A/B as before, only this feature changed.
Use the same camera receipt and PNG masks; ground visual difference
must exist, outside eligible surfaces must remain exact. Then sweep
camera motion and zoom, compare residual frequency and frame-to-frame
coherence against the previous ground detail stability gate. No promotion
just because RMS changes. Ten extra sinusoids can cost GPU time when
fully resolved; actual cost not measured here.
