#r "bin/Release/net11.0/LegoGraph.TypeProvider.dll"
open Planetary.Lego
type Invalid = Graph<"fixtures/bad-port.json">
let recipe=Invalid.recipe
