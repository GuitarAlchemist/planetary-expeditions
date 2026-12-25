# Natural foreground rock flanks (opt-in / HOLD visual)

The scenic Sol4 patch contains artist-placed, not surveyed, rock shapes. Its 36
fixed larger pieces used a 9 cm burial, a shoulder almost directly above each
buried perimeter vertex, then a roof. This produced visibly extruded walls.

Set PLANETARY_NATURAL_ROCK_FLANKS=1 with PLANETARY_FOREGROUND_ROCKS=1 and
PLANETARY_ROCK_PATCH=sol4. It is mutually exclusive with other experimental
cap styles. No measured terrain, collision, placement, granite/gravel recipe,
or roof texture is replaced. The bottom footprint and color draw stream are
unchanged. A ground-level foot separates the buried skirt from the exposed
sloping shoulder. Existing deterministic placement coordinates seed coherent
bands of taper and height; slab and cobble profiles recede differently. This
is procedural extrapolation, not NASA reconstruction.

CPU command (native tile optional):

    dotnet run --project experiments/walk-camera -c Release -- --natural-rock-flanks <jezero-landing.json>

20 PASS on synthetic slope and pinned real Jezero. OFF geometry matches the
original commit 95cf1b1 by SHA-256, independently derived from the historical
source compiled under a temporary renamed class. Replay and unlabelled gravel
suffix exact, 36/36 fixed bounds, finite normals and buried support. Area of
terrain-relative near-vertical exposed faces (abs(normal.y)<.26; triangles
clipped by interpolated terrain-relative height) at native Jezero reduced from
2.362316 to .362892 square meters (-84.6%); total exposed area 4.714367 to
3.474867 square meters. Geometry 11935 to 13613 triangles. Area is exact for
a planar support, approximate across native terrain cell boundaries; no
self-intersection or geological authenticity claim.

For GPU use the same hero camera/scene and all environment as the established
foreground-rocks cinematic. Switch only the executable and flag, capture
OFF/ON and replay at same resolution/time. Keep HOLD until visual comparison;
small relief pebbles intentionally aren't changed, and the cap fan may still
require separate fracture topology work. No GPU launched for this receipt.

## Cobble variant

PLANETARY_NATURAL_COBBLE_FACETS=1 additionally requires natural flanks.
Only the 24 large cobbles change: their angular shoulder and crown taper vary
independently along opposing flanks, and the cap is ear-triangulated rather
than all pointing at a central pyramid apex. The 12 slab halves and gravel
remain byte-identical to variant one. 34 CPU PASS on synthetic and native
terrain. Near-vertical exposed area 0.568984 square meters on native Jezero
versus 2.362316 legacy and 0.362892 variant one: a deliberately steeper
fracture face remains. Geometry 13565 triangles. Visual comparison remains
HOLD; these are invented rock shapes on measured ground, not surveyed rock
geometry. No GPU work in this lane.
