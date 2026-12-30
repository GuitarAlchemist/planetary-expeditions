module LegoGraphSpec

open System



type BlockId = { Name: string; Version: int }
type PortKind = Geometry | ScaleProfile | SolarProxy | IntrinsicMaterial | ReconstructionRecipe | WorldGeometry | WorldRecipe | GeometryFamilyMap | MapEvidence | SpectralReferenceLibrary | SpectralEvidence | GeometrySeedBank | GeometrySeedEvidence | PhotoContrastRecipe | PhotoContrastEvidence | IllustrativePlan | SiteRelief | SitePhotos | SitePalette | SiteSettings | SiteAir | SiteColor | SiteGrain | SiteStones | SiteRecipe
type Value = { Kind: PortKind; Capture: string; Digests: string array; Payload: string }
type Node = { Id: string; Block: BlockId; Inputs: string list }
type Spec = { Inputs: PortKind list; Output: PortKind }
let id name version = { Name=name; Version=version }
let library = Map.ofList [id "geometry" 1,{Inputs=[];Output=Geometry}; id "scale-profile" 1,{Inputs=[];Output=ScaleProfile}; id "geometry-family-map" 1,{Inputs=[];Output=GeometryFamilyMap}; id "spectral-reference-library" 1,{Inputs=[];Output=SpectralReferenceLibrary}; id "spectral-reference-audit" 1,{Inputs=[SpectralReferenceLibrary];Output=SpectralEvidence}; id "map-observation" 1,{Inputs=[Geometry;GeometryFamilyMap];Output=MapEvidence}; id "terrain-recipe" 1,{Inputs=[Geometry;ScaleProfile];Output=ReconstructionRecipe}; id "solar-proxy" 1,{Inputs=[];Output=SolarProxy}; id "material-slot" 1,{Inputs=[IntrinsicMaterial];Output=ReconstructionRecipe}; id "world-geometry" 1,{Inputs=[];Output=WorldGeometry}; id "world-recipe" 1,{Inputs=[WorldGeometry];Output=WorldRecipe}; id "world-pair" 1,{Inputs=[WorldGeometry;WorldGeometry];Output=WorldRecipe}; id "geometry-seed-bank" 1,{Inputs=[];Output=GeometrySeedBank}; id "seed-bank-audit" 1,{Inputs=[GeometrySeedBank];Output=GeometrySeedEvidence}; id "photo-contrast-recipe" 1,{Inputs=[];Output=PhotoContrastRecipe}; id "photo-contrast-audit" 1,{Inputs=[PhotoContrastRecipe];Output=PhotoContrastEvidence}; id "illustrative-plan" 1,{Inputs=[GeometrySeedEvidence;PhotoContrastEvidence];Output=IllustrativePlan};
                          // Look of one place: see experiments/site-bricks. A brick that changes the picture takes a new version.
                          id "site-relief" 1,{Inputs=[];Output=SiteRelief}; id "site-photos" 1,{Inputs=[];Output=SitePhotos}; id "site-palette" 1,{Inputs=[];Output=SitePalette}; id "site-settings" 1,{Inputs=[];Output=SiteSettings}; id "site-air" 1,{Inputs=[];Output=SiteAir};
                          id "site-color" 1,{Inputs=[SitePhotos;SiteSettings];Output=SiteColor}; id "site-color" 2,{Inputs=[SitePhotos;SitePalette;SiteSettings];Output=SiteColor};
                          id "site-grain" 4,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 5,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 6,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 7,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 8,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 9,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 10,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-grain" 11,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteGrain}; id "site-stones" 4,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 5,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 6,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 7,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 8,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 9,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 10,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 11,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 12,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 13,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 14,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 15,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 16,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 17,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones}; id "site-stones" 18,{Inputs=[SiteRelief;SiteColor;SiteSettings];Output=SiteStones};
                          id "site-ground" 3,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteAir];Output=SiteRecipe}; id "site-ground" 4,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 5,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 6,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 7,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 8,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 9,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 10,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}; id "site-ground" 11,{Inputs=[SiteRelief;SiteColor;SiteGrain;SiteStones;SiteAir];Output=SiteRecipe}]
/// Serializable front end only. No block implementation, arbitrary paths or
/// executable strings live in the DSL. The same evaluator remains authoritative.
type GraphPlan = { Root:string; Nodes:Node list; Bindings:Map<string,string> }
/// At design time, validate topology and port signatures without reading
/// any observation receipts. Runtime still validates data/provenance.
let validateStructure (plan:GraphPlan) =
    if plan.Nodes.Length<1 || plan.Nodes.Length>32 then Error "invalid graph budget"
    elif (plan.Nodes |> List.map(fun n->n.Id) |> Set.ofList |> Set.count)<>plan.Nodes.Length then Error "duplicate node identifier"
    else
        let registry=plan.Nodes |> List.map(fun n->n.Id,n) |> Map.ofList
        let cache=System.Collections.Generic.Dictionary<string,PortKind>()
        let visiting=System.Collections.Generic.HashSet<string>()
        let rec visit nodeId =
            if cache.ContainsKey nodeId then Ok cache[nodeId]
            elif not(visiting.Add nodeId) then Error "cycle"
            else
                let answer =
                    match registry.TryFind nodeId with
                    | None -> Error "missing node"
                    | Some n ->
                        match library.TryFind n.Block with
                        | None -> Error "unknown block version"
                        | Some spec when spec.Inputs.Length<>n.Inputs.Length -> Error "wrong arity"
                        | Some spec ->
                            let inputKinds=n.Inputs |> List.map visit
                            match inputKinds |> List.tryPick(function Error e->Some e | _->None) with
                            | Some e->Error e
                            | None ->
                                if (inputKinds |> List.choose(function Ok k->Some k | _->None))<>spec.Inputs then Error "incompatible typed port"
                                elif n.Inputs.IsEmpty<>plan.Bindings.ContainsKey n.Id then Error "missing or unexpected source binding"
                                else Ok spec.Output
                visiting.Remove nodeId |> ignore
                match answer with Ok k->cache[nodeId]<-k | _->()
                answer
        let outcomes=plan.Nodes |> List.map(fun n->visit n.Id)
        match outcomes |> List.tryPick(function Error e->Some e | _->None) with
        | Some e->Error e
        | None ->
            match visit plan.Root with
            | Error e->Error e
            | Ok _->Ok (cache |> Seq.map(fun kv->kv.Key,kv.Value) |> Map.ofSeq)

