#r "bin/Release/net11.0/LegoGraph.TypeProvider.dll"
open Planetary.Lego
type Candidate = Graph<"../graphs/sol3-map.json">
let invalid:NodeRef<IntrinsicMaterialPort> = Candidate.``candidate-map``
printfn "%s" invalid.Id
