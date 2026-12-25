#r "bin/Release/net11.0/LegoGraph.TypeProvider.dll"
open Planetary.Lego

type Sol3 = Graph<"../graphs/sol3.json">
type World = Graph<"../graphs/world.json">
type Map = Graph<"../graphs/sol3-map.json">
type Spectral = Graph<"../graphs/spectral-reference.json">

let geometry:NodeRef<GeometryPort> = Sol3.geometry
let scale:NodeRef<ScaleProfilePort> = Sol3.scale
let recipe:NodeRef<ReconstructionRecipePort> = Sol3.recipe
let world:NodeRef<WorldRecipePort> = World.world
let map:NodeRef<MapEvidencePort> = Map.evidence
assert(Map.Root=map.Id)
let spectral:NodeRef<SpectralEvidencePort> = Spectral.evidence
assert(Spectral.Root=spectral.Id)
assert (Sol3.Root=recipe.Id && World.Root=world.Id)
assert (geometry.Block="geometry@1" && scale.Block="scale-profile@1")
printfn "PASS F# 11 generated typed handles: %s, %s, %s, %s" geometry.Id scale.Id recipe.Id world.Id
type Lab = Graph<"../graphs/sol3-supercam-laboratory.json">
let geoSeed:NodeRef<GeometrySeedEvidencePort> = Lab.geometry
let photoContrast:NodeRef<PhotoContrastEvidencePort> = Lab.appearance
let plan:NodeRef<IllustrativePlanPort> = Lab.plan
assert(Lab.Root=plan.Id)
printfn "PASS generated laboratory handles: %s %s %s" geoSeed.Id photoContrast.Id plan.Id
