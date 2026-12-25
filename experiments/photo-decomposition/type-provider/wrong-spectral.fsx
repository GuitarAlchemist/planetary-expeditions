#r "bin/Release/net11.0/LegoGraph.TypeProvider.dll"
open Planetary.Lego
type Candidate = Graph<"../graphs/spectral-reference.json">
let invalid:NodeRef<IntrinsicMaterialPort> = Candidate.library
printfn "%s" invalid.Id
