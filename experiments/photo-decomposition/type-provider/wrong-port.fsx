#r "bin/Release/net11.0/LegoGraph.TypeProvider.dll"
open Planetary.Lego
type Sol3 = Graph<"../graphs/sol3.json">
let invalid:NodeRef<WorldGeometryPort> = Sol3.geometry
printfn "%s" invalid.Id
