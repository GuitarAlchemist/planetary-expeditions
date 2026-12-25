module LegoDemo

open Planetary.Lego

type Sol3 = Graph<"../../graphs/sol3.json">
type World = Graph<"../../graphs/world.json">

let geometry: NodeRef<GeometryPort> = Sol3.geometry
let profile: NodeRef<ScaleProfilePort> = Sol3.scale
let recipe: NodeRef<ReconstructionRecipePort> = Sol3.recipe
let world: NodeRef<WorldRecipePort> = World.world

[<EntryPoint>]
let main _ =
    printfn "Lego recipe: %s (%s)" recipe.Id recipe.Block
    printfn "World recipe: %s (%s)" world.Id world.Block
    0
