# Reconstruction graph: keep Lego's scene tree, add typed dependencies

The [existing Lego demo](https://spareilleux.github.io/learn/demos/#lego)
uses the original F# library at [GA commit 644e25d](https://github.com/GuitarAlchemist/ga/tree/644e25db913a53f43b1464677fd130fe79c75090/Experiments/Brutal/Lego).
Model.fs defines versioned name/parameter blocks; Generate.fs expands a
bounded tree deterministically; Validate.fs prevents refused geometry from
reaching the renderer; Api.fs supplies scene/errors JSON. Preserve the tree
for nested scene placement. A ComfyUI-style DAG is a *different relation*:
it describes the typed evidence and computation producing parameters for
those existing Lego blocks. The two must not be conflated.

The first executable prototype `lego-reconstruction.fsx` intentionally
borrows the name@version, typed input, bounded and validated architecture
rather than importing the entire box-only Polis library. It runs in F#
Interactive within the current .NET SDK, no extra engine, service, or NuGet
package. It binds the two actual Sol3 receipt hashes and same raw-grid
source fingerprint, rejects unknown versions, incompatible types, cycles,
missing sources, duplicates and cross-capture composition. Each node is
memoized within one evaluation; the opt-in incremental witness below also retains one prior successful graph in-process. An illustrative `material-slot`
rejects a solar/radiance proxy as intrinsic material; there is no material
generator. A refused graph never emits a recipe. Real profile output
is deterministic and HOLD (renderAllowed=false, material/world unknown).

```text
geometry@1 (Sol3 XYZ receipt) ---- Geometry ----+
                                                 terrain-recipe@1 --> parameters/HOLD
scale-profile@1 (Sol3 5/11/31) -- ScaleProfile --+

Sol4 solar-proxy@1 --X--> material-slot@1 (requires IntrinsicMaterial)
```

Output separates calibration regions R1/S1 from reserved R2/S2; actual
synthesis has not started, and the pilot previously observed all profiles,
so the split is for the next experiment, not a blind independent test.
Source bytes and fixed output recipe are checked twice. `dotnet fsi
lego-reconstruction.fsx` runs the synthetic gate. With geometry receipt,
scale receipt, and output path, it emits the actual recipe with seed 42.
Actual recipe SHA256 `fa0e38951120c37e5323f7290f54b0ed0a37aff08a5ace6433a9420eb88a794a`.

## Astra review and next gate

Astra 6.2 recommends keeping the original scene tree and typed DAG
separate. The next real slice is a **synthetic procedural tile** from a
fixed seed and calibration profile, not a claim of reconstruction at the
actual NASA location. Compare that tile to a plane and the existing terrain
algorithm on the same measured footprint and plane-residual protocol at
5/11/31 pixels; use R2/S2 only in evaluation, and reserve a genuinely unseen
capture for later external confirmation. Measure lighting, masks and cost
separately. If support is insufficient or a source frame/units differ,
return NOT_MEASURED; do not replace an unknown with a convenient default.

A persistent cache can follow if warranted: key = block version, canonical
parameters and input hashes; seed changes only invalidate synthesis and
descendants, while calibration changes invalidate profile/synthesis. No
new runtime/graph editor, database extension or on-demand model until the
CLI graph proves useful. Rune can display the graph and evidence later;
IX remains the orchestrator, Vulkan remains the renderer. No promotion
from an executable recipe alone.

[World portability](WORLD-PORTABILITY.md) records an actual native OBJ
adapter witness for Phobos and Deimos with source-specific scale and no
invented material. The graph stays common; each observation adapter must
emit a body/frame/unit/resolution-qualified typed port rather than rely on
Mars-specific raw pixels. The prototype evaluator remains Sol3-bound.

The graph evaluator now also executes the same `world-recipe@1` over
three body-qualified geometry values (Mars raw-grid, Phobos/Deimos mesh).
A cross-world merge is a tested refusal. This is a multi-world recipe
prototype, not a runtime scene or material template. See WORLD-PORTABILITY.

## Experimental integration

The spectral synthesis, IX Haar witnesses and independent Sol15/Sol16
results are checked into the same experimental harness. The portable
CI entry point runs four synthetic controls of the actual tile functions
(seed, normalization, DFT frequency support, distinct single-band control,
sampling and planar residual). It does not require NASA data, IX source
checkout or a Vulkan device. The NASA/IX and GPU witnesses are explicitly
local, with their transcripts and limitations in PROTO-INDEPENDENT-RESULT.md,
PROTO-IX-HAAR-WITNESS.md and PROTO-VULKAN-COUPON.md.
Sol15 has no comparable full windows and one Sol16 rock direction loses
against the comparator. The render candidate therefore remains HOLD;
the geometry and shader of the normal scene are unchanged.
The independent full DFT gate also rejected an in-memory mutant that ignored the single-band control flag (90.84% energy outside its required band).

## ComfyUI-style incremental replay (CPU witness)

The typed `planetary-lego-graph/1` JSON and the existing evaluator remain
authoritative. No second execution engine, graph schema, service, model, or
persistent artifact cache is introduced. `GraphReplay` is a serial,
single-process session retaining at most the previous successful graph's
32 nodes. On every run, structure, version, ports, slot presence, and exact
source payload/provenance participate in evaluation. The normal stateless
CLI still uses the same evaluator from an empty cache.

Key per node: SHA-256 over the serialized cache protocol, block name/version,
node id, source slot, source value's kind/capture/digests/exact payload, and
the ordered dependency **keys**. An unchanged ancestor does not need to be
executed again; a changed ancestor invalidates all descendants even when its
new output happens to have equal bytes. Unrelated branches retain key and
value hashes. The actual source adapters must still read and verify their
current files on each run; REUSED is not a claim that a source could be
skipped. The receipt and payload bytes in the local file adapters are read
once and hashed before decoding. Cache entries copy mutable digest arrays.

Missing evidence, incompatible capture, wrong version, an invalid graph or
evaluation exception emits no cached/partial recipe and drops session state.
No on-disk cache is trusted from JSON; these receipts cannot be used as
executable cache entries, a render verdict or a source authorization.

```text
dotnet fsi experiments/photo-decomposition/lego-reconstruction.fsx
dotnet fsi experiments/photo-decomposition/lego-reconstruction.fsx --incremental-graph experiments/photo-decomposition/graphs/sol3.json <near-receipt.json> <scale-receipt.json> <new-output.json>
dotnet fsi experiments/photo-decomposition/lego-reconstruction.fsx --incremental-lab experiments/photo-decomposition/graphs/sol3-supercam-laboratory.json <seed-receipt> <seed-dir> <stereo-source-dir> <contrast-receipt> <contrast-recipe> <contrast-source-dir> <new-output.json>
```

The real Sol 3 receipt has 3 computed nodes cold, 3 reused warm, a missing
source refusal and 3 computed on recovery. It preserves the original recipe
SHA-256 fa0e38951120c37e5323f7290f54b0ed0a37aff08a5ace6433a9420eb88a794a.
The actual five-node Sol3/SuperCam lab exercises a longer dependency chain:
after warm replay, an alias of the same seed source slot (no byte changes)
recomputes seeds, geometry and plan; contrast and appearance keep their exact
key/value hashes. The output plan is byte-identical. A synthetic payload
mutation holding its declared digest fixed still invalidates descendants;
a provenance-only mutation also invalidates. This is deliberately an
in-process scheduling proof, not measured performance or a new material.

All outcomes remain HOLD / NOT_MEASURED for rendering, photometric admission,
geometry transfer or GPU performance. The next independent science nodes
(e.g. disjoint photometric calibration/holdout ports as proposed by Fable)
can use the same typed registry. Do not admit them merely because a cached
node returns consistent bytes.
