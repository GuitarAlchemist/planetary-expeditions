# Scope angular material footprint (CPU + shader prototype, HOLD)

The scope changes the tangent of the half-FOV by 1/Power, without moving
its station eye. The former local procedural stone shader mixed the
entire detailed stone with a uniform terrain color at 4..11m **camera
depth**. The generic terrain grain likewise faded by depth at 24..90m.
These explain why an optically large stone from a distant scope could
look as smooth as an unresolved speck. Existing Blender dust/basalt
512px tiles have derivatives and mipmaps already (1.68m per tile,
3.28mm per source texel), and existing stone look includes procedural
grain down to 3.1mm. This prototype restores eligible existing detail;
it does not claim finer measured textures or introduce more noise.

Set PLANETARY_SCOPE_FOOTPRINT=1 when launching the isolated procedural
Jezero build with the usual local-soil/relief/material flags; unset to
restore exact old behavior. Shader compile-time flag, requires scene
restart or future pipeline recompile; not a live reload parameter.

The largest singular value of the 3x2 Jacobian formed by the world
position's screen derivatives is the maximum metres per pixel along
any screen direction. It accounts for angular projection and
grazing/sheared surfaces. Old thresholds remapped from nominal 43°
vertical FOV and 720px: stone 4.4..12 mm/pixel; generic grain 26..99
mm/pixel. Local soil slope and rocky grain use the same conservative
footprint metric; existing vertically stretched rock look uses
derivatives after the 1.6x stretch. The local spatial material extent
(60..150m from authored patch center) remains unchanged; this is
not a new detail system for distant mountains.

The flag is emitted only by the local soil shader configuration and
not with rock IDs/mask diagnostic variants. Observed/protected mesh
vertices use the existing non-local pipeline, so no procedural
material is added to their measured witness. Standalone NASA coupons
already refuse unrelated PLANETARY_ flags at startup. No geometry,
collision, material source, scene or camera changes.

## CPU evidence (2026-12-24)
- 159 shader controls PASS, including 15 new checks, no GPU.
- 19 existing shader variants byte-identical before/after with flag
  off, repeated with ROCK_LOOK=1 (19/19).
- Eight opt-in shader path comparisons: only the two local non-mask
  material variants change; six protected/non-local variants are exact.
- 2m wide vs 200m 100x: both project to 2.1884 mm/pixel at 720px;
  old stone fade was 0 vs 1, now both remain resolved. Wide at 30m
  still fades fully. Generic soil grain at 200m wide vs 100x remains
  unresolved vs resolved respectively.
- 160 seeded Jacobians compared to independent 4096-direction sampled
  max, maximum relative discrepancy 3.196e-7; grazing rank-one and
  stretch checks pass. 257 successive footprint levels monotonic.
- Shader ABI unchanged. Disabled shaders hash-identical.

Next promotion requires real Vulkan A/B under matched projected footprint,
motion/temporal sweep, performance and visual comparison. In particular
near-object and scope framing should have comparable texture appearance
when projection footprints and orientation match; atmospheric attenuation
must still follow real path length. Existing procedural sub-bands and
texture LOD do not become calibrated NASA detail. No GPU proof, no default
activation.
