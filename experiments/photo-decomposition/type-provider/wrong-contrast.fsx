#r "bin/Release/net11.0/LegoGraph.TypeProvider.dll"
open Planetary.Lego
type Lab = Graph<"../graphs/sol3-supercam-laboratory.json">
let material:NodeRef<IntrinsicMaterialPort> = Lab.appearance
