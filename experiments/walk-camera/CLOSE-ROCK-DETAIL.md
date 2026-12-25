# Close rock edge detail (opt-in, illustrative proxy only)

**V1 was visually rejected.** The original Vulkan scope A/B reveals pointed triangular spikes. The v2 correction and CPU shape evidence below supersede the initial geometry design.

The current maximum-quality Jezero launch uses the Sol4-inspired fixed
ClusteredRocks patch with natural flanks and asymmetric cobble facets. It
contains 36 deterministic placed pieces and surface gravel, not a mapped
NASA reconstruction. A close-up screenshot cannot identify a particular
piece ID or establish that every unattractive rock comes from this patch.
The measured stereo/sector meshes and inferred completion are elsewhere
and are not changed by this prototype. The existing pebble LOD controls
small pebbles, not the fixed slabs; it is limited to nearby stones.

Add PLANETARY_CLOSE_ROCK_EDGES=1 to a **new** scene process using the existing
Sol4 natural-flank/faceted foreground configuration, not to the live
process. The option is off by default, refuses fixed-pebble LOD modes and
does not activate in measured-sector composition, measured-sector composition, piece-ID or rock-ray export diagnostics. It adds one
alternative detail level for each supported fixed proxy: shared edge
midpoints, bounded inward chips and a seeded coherent recessed band,
actual displaced positions and per-child geometric normals. The coarse
vertices, colors, placement, seed stream, buried footprint and collision
heightfield remain unchanged. A refinement that causes a folded triangle
is refused rather than inventing missing or degenerate material. There is
no modification to the shader, texture mip selection or lighting.

Rather than increasing all rock geometry with telescope zoom, the existing
LOD scheduler chooses the new detail at a 100-pixel projected size with
hysteresis, within a hard 40 m distance (even if the scope zooms farther).
The camera projection rejects behind-camera/outside conservative bounds,
and biases centered targets. Per-stone cap 1300 extra triangles; combined
frame budget remains the existing 3000 extra triangles, 40 refined stones,
81 draw ranges. Finer mesh store cap is 24,000 triangles; no new buffers
are created each frame. Standard far rendering draws only the exact
original vertices. There is no GPU or frame-time claim yet.

## Actual CPU witnesses

Use the same native Jezero tile as the launch:

```powershell
dotnet run --project experiments/walk-camera/WalkCameraCheck.csproj -c Release -- --close-rock-detail <jezero-landing.json>
```

- Native terrain: 13,565 coarse triangles byte-for-byte unchanged; 33 of
  36 fixed proxies refined (9/12 fractured slabs plus all 24 cobbles),
  18,596 additional stored triangles. Three slabs fail closed on geometry
  checks. Synthetic slope: 32/36, 8/12 slabs, 17,028 stored triangles.
- Every accepted piece repeats exactly; every original position and both
  horizontal/vertical bounding extrema retained. Parent face colors
  unchanged, child normals finite and unflipped, internal edges shared
  without T-junctions, buried perimeter split but geometrically identical.
  Missing ground does not create a new fine mesh.
- Both narrow telescope tests center a fixed slab and select its detail;
  reversing the camera suppresses that target. Native centered case:
  2,472 extra triangles, five draw ranges. Even a strongly magnified far
  view draws a single original coarse range.
- Full native terrain with the exact flags: coarse vertices match the stage with close detail suppressed; no LOD in the measured-sector baseline. Existing default walk-camera suite: 202 PASS checks, exit 0 (before the last additional native opt-in guard tests).
- This is a modest procedural mesh refinement, not a scientific geometry
  acquisition. It is still HOLD pending actual close/telescope A/B captures
  and temporal/performance review. Keep the old scene open until a separate
  validated demo is requested.

## V2: protect major creases, shallow supported relief

Actual Vulkan A/B of V1 (same 12× scope pose) showed artificially jagged
silhouette even though the original extrema were preserved. Footprint,
triangle orientation and watertightness alone were insufficient quality
criteria. The old implementation could shift short triangle edges by
a substantial fraction of the whole rock height.

V2 keeps open edges and major creases (incident outward normal difference
over 20°) *exactly* in their existing locations. Only a shared smooth edge
above the supported ground may recess, along an inward normal with no
positive vertical component, by at most 4 mm, 2.5% of edge length, and
4% of the smaller incident triangle altitude. A locally coherent band
and piece seed vary the tiny recess; no new independent corner peaks.
Every child must preserve its parent's orientation, stay within a 10°
normal turn, at least 80% of the parent's minimum angle and 85% of its
dimensionless mean-ratio triangle quality (1 is equilateral). Uniform
backoff or abstention preserves continuity. This compares degradation
against existing parent triangles, not a claim all existing triangles
are inherently high quality.

Independent native CPU checker on the exact same landing tile:

| Metric | V1 visually rejected | V2 |
| --- | ---: | ---: |
| Maximum shared midpoint displacement | 19.655 mm | 2.612 mm |
| Major crease midpoint displacement | 19.655 mm | 0.000 mm |
| Maximum parent-to-child normal turn | 89.35° | 9.26° |
| Minimum child/parent minimum-angle ratio | 0.2276 | 0.9834 |
| Minimum child/parent triangle-quality ratio | 0.2341 | 0.9870 |
| New needle regressions (ratio <0.80/0.85) | 809 | 0 |
| Raised midpoint / possible artificial ledge | 0 | 0 |
| Refined pieces / 36 | 33 | 36 |
| Stored fine triangles (24,000 cap) | 18,596 | 23,300 |

Synthetic slope: 19.239→2.287 mm maximum displacement, 87.80→7.86°
maximum normal turn, 692→0 needle regressions, all 36 pieces including
12 slabs. The same new checker, run against the old source, exited
nonzero at the explicit shallow-relief guard (19.239 mm >4 mm); restored
V2 exited zero in both synthetic/native runs. This is an actual RED/GREEN
regression witness, not a visual-estimated score. The original mesh
remains exactly unchanged, all accepted child edges are connected, all
buried boundaries preserved and the first selected telescope slab remains
under the same 2,472-extra-triangle / 5-draw witness budget.

V2 is HOLD for a fresh identical-camera Vulkan comparison at 12× and
normal walking range. Shape guard success does not imply photorealism,
material texture improvement, or temporal visual approval.