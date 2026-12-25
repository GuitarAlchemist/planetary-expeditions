# Lego declarative graph and F# 11 type provider

The JSON graph is the authoring source. It lists versioned blocks, ports,
source slot names and root, never code or data file paths. The renderer
does not execute a graph file. The CLI is the existing F# evaluator:

    dotnet fsi lego-reconstruction.fsx --graph graphs/sol3.json <geometry-receipt> <scale-receipt> <new-output>
    dotnet fsi lego-reconstruction.fsx --worlds-graph graphs/world.json <geometry-receipt> <mesh-receipt> <new-output>

The inputs still pass the original hash, frame, units and provenance
gates. JSON is bounded to 64 KiB and 32 nodes; unknown/missing/duplicate
fields, invalid identifiers and versions, missing bindings, cycles and
port mismatches fail closed. No arbitrary path comes from the graph.
The original text-based CLI remains. Actual Sol3 and multi-world JSON
outputs were byte-identical to F# authoring:
fa0e38951120c37e5323f7290f54b0ed0a37aff08a5ace6433a9420eb88a794a and
2602b243b479c5a5b85833fea54112bebbe1461b617df79a0c61602b67d193b7.
Both remain HOLD.

## Optional design-time layer

[Official FSharp.TypeProviders.SDK](https://github.com/fsprojects/FSharp.TypeProviders.SDK)
8.11.0 ([NuGet](https://www.nuget.org/packages/FSharp.TypeProviders.SDK/8.11.0),
MIT) pinned in the separate `type-provider` project and its lockfile.
.NET SDK 11.0.101, F# Interactive 15.2.102.0 for F# 11.0. The shared
`lego-graph-spec.fs` holds the one block registry, JSON parser and static
topology/port validator. Both the CLI and provider use it; actual evidence
admission and execution are still the existing evaluator. The provider
reads only the compile-time graph file and exposes typed authoring handles,
not trusted observations. No duplicate execution engine.

Example (see type-provider/positive.fsx):

    type Sol3 = Planetary.Lego.Graph<"../graphs/sol3.json">
    let geometry : Planetary.Lego.NodeRef<Planetary.Lego.GeometryPort> = Sol3.geometry
    let recipe = Sol3.recipe

The optional provider reads node names and constructs static node
properties with distinct phantom port markers. It validates topology
at compile time, not just JSON shape. A compile-time handle does not
authorize rendering or bypass the runtime checks. Dynamic graphs must
also pass the runtime validator. Rebuild after editing a graph; this
prototype does not implement a file watcher or verify Rider completion.
No change to the main SLNX, default scene or runtime dependency set.

Actual tests: locked package restore, Release build 0 warnings/errors,
F# positive consumer runs and exposes geometry/scale/recipe/world.
Wrong phantom port is refused (FS0193); an invalid connected JSON
graph is refused by the provider (FS3033, incompatible typed port).
Reproduced with Test-TypeProvider.ps1 and local package feed, package
SHA256 2a6843dd28d8a128a3fed7de667af50631c7084e5aae3164c69902557c1f74f7.
The official package was downloaded directly from NuGet; its package
hash is recorded, no additional external SDK at runtime beyond the
optional project. Existing F# CI script exercises the JSON DSL without
NuGet. Type provider is a separate opt-in test while design matures.

### Rider consumer witness (2026-12-23 Ottawa)

Open `type-provider/LegoProviderDemo.slnx` after restoring packages. The
sample is a real project reference, not only FSI. Disable reference assembly
production for the provider: its design-time executable assembly is required.
The Debug consumer built and ran in .NET SDK 11.0.101 with 0 warnings/errors;
Rider 2026.3.2 Build Solution likewise passed both projects. The Rider editor
still reports `The type 'Graph' is not defined` after reopening the solution,
while its ordinary `NodeRef` types resolve. Actual completion is therefore
NOT_MEASURED; do not infer it from the build. A direct DLL reference built
and ran but did not immediately resolve the editor diagnostic; the project
reference was retained to reproduce a clean build. No global IDE settings or
main solution files were changed.

### Geometry-family map observation, not material

`graphs/sol3-map.json` composes Geometry and GeometryFamilyMap to a separate
MapEvidence port. The CLI verifies the pinned Sol3 geometry + map receipts,
exact CSV digest, matching capture, payload digests and consistent counts:

    dotnet fsi lego-reconstruction.fsx --map-graph graphs/sol3-map.json <geometry-receipt> <map-receipt> <map-csv> <new-output>

The real Sol3 map produces `planetary-map-evidence/1`, HOLD,
`materialStatus=NOT_MEASURED`, `renderAllowed=false`. Two runs yielded
`9261a9b6415a3410cd50567524a0f94fd5c535d9d92b09bfbb82c73eb10dea80`.
Do not confuse the candidate map with intrinsic material; even diagnostic
PASS cannot promote. Capture mismatch, inconsistent counts, digest mismatch
and a modified actual CSV are rejected. F# 11 provider exposes MapEvidence
and refuses GeometryFamilyMap as IntrinsicMaterial at compile time. Prior
Sol3 and multi-world recipes remain byte-identical to the hashes above.

### Annotated spectral reference Lego block

`graphs/spectral-reference.json` composes the pinned location-conditioned
Mastcam-Z R* observation library into SpectralEvidence, separate from
IntrinsicMaterial. The source keeps the study's DOI, CC BY 4.0 license,
source and documentation SHA256, all 29 support combinations (16 observed
references), held-out calibration ranges and missing states. `--spectral-graph`
accepts receipt, actual CSV and PDF, validates all three hashes, positive
finite 15-band values, sorted quantiles, distinct formation/family pairs and
minimum counts; unclassified or unsupported location values are rejected.
No conversion to a PBR material occurs, regardless of the diagnostic values.

    dotnet fsi lego-reconstruction.fsx --spectral-graph graphs/spectral-reference.json <formation-receipt> <spectra.csv> <info.pdf> <new-output>

Two actual graph replays produce identical HOLD evidence SHA256
`6b81b18164488038c960077e78503e37865f95eac0bc92abf13fa051b6f77acb`.
F# negative tests reject inadequate counts, missing formation, unsupported
values and forged render flag; type provider also rejects wiring spectral
reference into IntrinsicMaterial. Existing Sol3, multi-world and map
recipe bytes are unchanged. No changes to default renderer.
