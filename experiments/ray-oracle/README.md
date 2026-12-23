# Exact CPU shadow witness

A small independent oracle for a single opaque **axis-aligned box above a flat receiver**. It answers just one question: given a ground point and a direction toward a point-like Sun at infinity, does that box occlude the direct ray? It does not trace the application, model a solar disk or decide whether an image looks realistic.

**Two different computations.** The ray path intersects the closed x/y/z intervals in parameter space using ratios compared by cross multiplication. The projection path sends each of the eight box corners down to ground along incoming sunlight. It builds a 2D convex hull, then checks each oriented edge. For a convex solid, parallel projection commutes with convex combinations: a ground point is in that footprint exactly when a line through it along the light hits the solid. Here all box heights are positive and the light points up, so an intersection on the line is on the forward ray. Edges and corners count as occluding. The projection does not call the ray code. Nine explicitly expected examples guard against shared mistakes, including a point inside the *bounding rectangle* of the shadow but outside the shadow.

**v1 domain.** Ground z=0, integer x,y from −12 through 12. Three positive-volume boxes as enumerated in `main.go`. Each light direction has x,y in −2…2 and z in 1…3; directions are not normalized because only ray direction matters. These are 75 direction triples, not necessarily 75 distinct angles. Using scaled projected coordinates avoids floating-point epsilon: absolute projected corner coordinates are at most 25, scaled query coordinates at most 36. Any orientation product difference stays below 6,100 in magnitude. Signed 64-bit arithmetic is exact here; unbounded inputs, negative heights and horizontal sunlight are not part of the contract.

From `experiments/ray-oracle`, Go 1.22+ with no downloads:
```text
go test -count=1 -v ./...
go run .
```
The second command emits JSON; exit 0 requires the complete expected count, both classes of sample, zero disagreement and an observed disagreement for each intentional defect. The checked-in [v1 baseline](receipt.v1.json) is a reproducible reference, **not** a measured Vulkan run. Source worktree base 4555e84; this new prototype is not contained in that base commit. Case count = 3 × 75 × 25². Shifting origins changes 2,126 answers, ignoring all shadows changes 4,363, reversing light x/y changes 7,774.

**What to prove later.** A small Rattle port could prove the closed interval update preserves exactly those nonnegative ray parameters satisfying the processed slab inequalities, including zero direction components; add machine-integer bounds under these stated preconditions. That is a mathematical obligation proposal, *not* a checked proof. Neither Rattle nor Lean was available on the Windows PATH used for this run. WSL inventory was inaccessible in this session, not evidence of a missing Linux installation.

**Renderer bridge, deliberately separate.** Build a future unfiltered direct-sun binary visibility diagnostic for this synthetic box and receiver, record the camera/world mapping, geometry, light direction and comparator version, then compare sampled GPU pixels against the CPU classifications. Treat exact tangencies separately when the GPU raster sample or depth-bias rule differs. This CPU receipt alone establishes nothing about Vulkan shadow-map bias, PCF, lunar terrain, temporal stability or frame time. No GPU timing, new dependencies, or game changes.
