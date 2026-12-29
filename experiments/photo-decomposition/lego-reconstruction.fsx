#load "lego-graph-spec.fs"
#load "lego-graph-json.fs"
#load "lego-laboratory.fs"
#load "lego-site.fs"
// CPU-only companion to the original F# Lego name@version and validation gate.
// The graph composes source-bound reconstruction constraints, never a render verdict.
open System
open System.IO
open System.Security.Cryptography
open System.Collections.Generic
open System.Text.Json

open LegoGraphSpec
open LegoGraphJson
let sha (path:string) = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes path)).ToLowerInvariant()
let graph = [ {Id="recipe";Block=id "terrain-recipe" 1;Inputs=["geometry";"scale"]}; {Id="scale";Block=id "scale-profile" 1;Inputs=[]}; {Id="geometry";Block=id "geometry" 1;Inputs=[]} ]
let fingerprint (e:JsonElement) =
    ["rad_label";"browse";"xyr_label";"xyr_image"] |> List.map(fun key -> e.GetProperty(key).GetString()) |> String.concat ":"
let source (path:string) (expected:string) (kind:PortKind) (status:string) (key:string) =
    // Read once: the bytes used by the graph must be precisely the bytes whose source is pinned.
    let bytes=File.ReadAllBytes path
    if LegoLaboratory.digestBytes bytes <> expected then failwith "receipt digest mismatch"
    use stream = new MemoryStream(bytes)
    use reader = new StreamReader(stream)
    let text=reader.ReadToEnd()
    use doc=JsonDocument.Parse(text)
    let e=doc.RootElement
    if e.GetProperty("status").GetString() <> status then failwith "receipt did not provide the declared observation"
    { Kind=kind; Capture=fingerprint(e.GetProperty(key)); Digests=[|expected|];Payload=text }
let compose (g:Value) (s:Value) =
    if g.Capture <> s.Capture then Error "incompatible capture/grid provenance"
    else
        try
            use geo=JsonDocument.Parse(g.Payload)
            use profile=JsonDocument.Parse(s.Payload)
            let support=geo.RootElement.GetProperty("survey").GetProperty("projected_support_count").GetInt32()
            if support <= 0 then failwith "missing geometry support"
            let regions=profile.RootElement.GetProperty("regions")
            let readValues (e:JsonElement) = e.EnumerateArray() |> Seq.map(fun v -> v.GetDouble()) |> Seq.toArray
            let finite (arr:float array) = arr.Length=4 && Array.forall(fun x -> Double.IsFinite x && x>=0.0) arr && arr[2]>0.0 && arr[3]>0.0
            let records =
                regions.EnumerateObject() |> Seq.map(fun r ->
                    let n=r.Value.GetProperty("complete_centers").GetInt32()
                    let attempted=r.Value.GetProperty("attempted_centers").GetInt32()
                    if n<=0 || n>attempted then failwith "missing or invalid scale support"
                    let scales = [|5;11;31|] |> Array.map(fun size ->
                        let p=r.Value.GetProperty("scales").GetProperty(string size)
                        let med,lo,hi=readValues(p.GetProperty("median")),readValues(p.GetProperty("p05")),readValues(p.GetProperty("p95"))
                        if not(finite med && finite lo && finite hi) || Array.exists2 (>) lo med || Array.exists2 (>) med hi then failwith "invalid spatial scale profile"
                        {| pixels=size; median=med; p05=lo; p95=hi |})
                    {| region=r.Name; completeCenters=n; attemptedCenters=attempted; scales=scales |}) |> Seq.toArray
            if records.Length<>4 then failwith "expected four frozen regions"
            let calibration=records |> Array.filter(fun r -> r.region.StartsWith("R1") || r.region.StartsWith("S1"))
            let heldOut=records |> Array.filter(fun r -> r.region.StartsWith("R2") || r.region.StartsWith("S2"))
            if calibration.Length<>2 || heldOut.Length<>2 then failwith "invalid calibration/holdout split"
            let result = {| schema="planetary-lego-recipe/1"; block="terrain-recipe@1"; status="HOLD"; seed=42; geometrySupport=support;
                            units="XYZ coordinate convention; not independently calibrated physical roughness"; sourceDigests=Array.append g.Digests s.Digests;
                            acquisition=g.Capture; metricOrder=[|"planeRms";"planeP95";"horizontalSpan";"verticalSpan"|]; calibrationRegions=calibration; heldOutRegions=heldOut;
                            materialStatus="NOT_MEASURED"; worldRegistration="NOT_MEASURED"; renderAllowed=false |}
            Ok {Kind=ReconstructionRecipe;Capture=g.Capture;Digests=result.sourceDigests;Payload=JsonSerializer.Serialize(result)}
        with ex -> Error ex.Message

// Same graph port for measured raster and mesh geometry; the adapter carries
// the body, native data support and frame, not a shared terrain material.
let validWorldUnits units =
    // Native units must be explicitly qualified. A future km or pixel adapter
    // must first convert to an admitted metre convention, not relabel values.
    units="m" || units="m coordinate convention" || units="m coordinate convention, not independent metrology"
let validWorldDigest (digest:string) =
    not(isNull digest) && digest.Length=64 && (digest |> Seq.forall(fun c -> (c>='0' && c<='9') || (c>='a' && c<='f')))
let validWorldObservation body frame units methodName source support scaleX scaleY =
    not(String.IsNullOrWhiteSpace body || String.IsNullOrWhiteSpace frame || String.IsNullOrWhiteSpace methodName) &&
    validWorldUnits units && validWorldDigest source && support>0 &&
    Double.IsFinite scaleX && Double.IsFinite scaleY && scaleX>0.0 && scaleY>0.0
let admitWorldPair leftValid rightValid sameBody sameFrame sameUnits sameSource sameObservation =
    leftValid && rightValid && sameBody && sameFrame && sameUnits && sameSource && sameObservation
let worldValue (body:string) (frame:string) (units:string) (methodName:string) (source:string) (support:int) scaleX scaleY =
    if not(validWorldObservation body frame units methodName source support scaleX scaleY) then failwith "invalid world observation"
    let scaleAxes = if methodName.Contains("stereo") then "raw horizontal/vertical median neighbor" else "undirected native edge median repeated; not directional"
    let supportKind = if methodName.Contains("stereo") then "projected raw pixels" else "native mesh vertices"
    let value = {| body=body; frame=frame; units=units; methodName=methodName; referenceDigest=source; supportCount=support; supportKind=supportKind; nativeScaleA=scaleX; nativeScaleB=scaleY; scaleAxes=scaleAxes |}
    {Kind=WorldGeometry;Capture=body+":"+frame+":"+source;Digests=[|source|];Payload=JsonSerializer.Serialize(value)}
// Revalidate the public Value record at its consumption boundary: neither a
// forged Capture string nor a valid-looking but unrelated digest authorizes it.
type WorldIdentity = { Body:string; Frame:string; Units:string; Source:string }
let readWorldIdentity (value:Value) : Result<WorldIdentity,string> =
    try
        use doc=JsonDocument.Parse(value.Payload)
        let obs=doc.RootElement
        let expected=set ["body";"frame";"units";"methodName";"referenceDigest";"supportCount";"supportKind";"nativeScaleA";"nativeScaleB";"scaleAxes"]
        let keys=obs.EnumerateObject() |> Seq.map(fun p->p.Name) |> Seq.toList
        if keys.Length<>expected.Count || Set.ofList keys<>expected then failwith "invalid world observation"
        let str key=obs.GetProperty(key:string).GetString()
        let body,frame,units,methodName,source = str "body",str "frame",str "units",str "methodName",str "referenceDigest"
        let support=obs.GetProperty("supportCount").GetInt32()
        let scaleX,scaleY=obs.GetProperty("nativeScaleA").GetDouble(),obs.GetProperty("nativeScaleB").GetDouble()
        if not(validWorldObservation body frame units methodName source support scaleX scaleY) then Error "invalid world observation"
        elif value.Kind<>WorldGeometry || value.Digests<>[|source|] || value.Capture<>body+":"+frame+":"+source then Error "inconsistent world provenance"
        else
            // The current adapter has only these two observation conventions.
            let stereo=methodName.Contains("stereo")
            let axes=if stereo then "raw horizontal/vertical median neighbor" else "undirected native edge median repeated; not directional"
            let kind=if stereo then "projected raw pixels" else "native mesh vertices"
            if str "scaleAxes"<>axes || str "supportKind"<>kind then Error "invalid world observation"
            else Ok {Body=body;Frame=frame;Units=units;Source=source}
    with _ -> Error "invalid world observation"
let worldCompose (items:Value list) =
    match items with
    | [] -> Error "missing world geometry"
    | first::_ ->
        let checkedItems=items |> List.map(fun v -> v,readWorldIdentity v)
        match checkedItems |> List.tryPick(function _,Error e -> Some e | _->None) with
        | Some e -> Error e
        | None ->
            let valid=checkedItems |> List.choose(function v,Ok identity -> Some(v,identity) | _->None)
            let a=snd valid.Head
            // V1 does not fuse support/scale estimates. Equal identities with
            // different observations are refused instead of dropping the tail.
            let equivalent (v,b) =
                admitWorldPair true true (a.Body=b.Body) (a.Frame=b.Frame) (a.Units=b.Units) (a.Source=b.Source) (first.Payload=v.Payload)
            if not(List.forall equivalent valid.Tail) then Error "different world/frame/units/source/observation"
            else
                use doc=JsonDocument.Parse(first.Payload)
                let obs=doc.RootElement.Clone()
                let result={| schema="planetary-world-recipe/1"; block="world-recipe@1"; status="HOLD"; geometry=obs;
                              detailBelowNativeScale="NOT_MEASURED"; material="NOT_MEASURED"; atmosphere="NOT_MEASURED"; illumination="NOT_MEASURED";
                              gravity="NOT_MEASURED"; renderAllowed=false |}
                Ok {Kind=WorldRecipe;Capture=first.Capture;Digests=first.Digests;Payload=JsonSerializer.Serialize(result)}
let worldGraph = [{Id="world";Block=id "world-recipe" 1;Inputs=["geometry"]};{Id="geometry";Block=id "world-geometry" 1;Inputs=[]}]

// A diagnostic shape map is a separate evidence type, never IntrinsicMaterial.
let hashPayload (text:string) = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes text)).ToLowerInvariant()
let composeMap (g:Value) (m:Value) =
    try
        use geo=JsonDocument.Parse(g.Payload)
        use map=JsonDocument.Parse(m.Payload)
        let e=map.RootElement
        let capture=fingerprint(e.GetProperty("source_hashes"))
        let geoCapture=fingerprint(geo.RootElement.GetProperty("hashes"))
        let digest=e.GetProperty("samples_sha256").GetString()
        let measured=e.GetProperty("grid_measured").GetInt32()
        let attempted=e.GetProperty("grid_attempted").GetInt32()
        let families=e.GetProperty("grid_family_counts")
        let smooth=families.GetProperty("smooth").GetInt32()
        let rough=families.GetProperty("rough").GetInt32()
        let unknown=families.GetProperty("unknown").GetInt32()
        let gate=e.GetProperty("diagnostic_gate").GetString()
        if g.Kind<>Geometry || m.Kind<>GeometryFamilyMap || capture<>g.Capture || capture<>m.Capture || capture<>geoCapture then
            Error "incompatible map capture"
        elif g.Digests<>[|hashPayload g.Payload|] || m.Digests.Length<>2 || not(Array.forall validWorldDigest m.Digests) ||
             m.Digests[0]<>hashPayload m.Payload || digest<>m.Digests[1] ||
             e.GetProperty("status").GetString()<>"HOLD" || (gate<>"PASS" && gate<>"FAIL") ||
             measured<=0 || attempted<measured || smooth<0 || rough<0 || unknown<0 || int64 smooth+int64 rough+int64 unknown<>int64 measured then
            Error "invalid map evidence"
        else
            let result={| schema="planetary-map-evidence/1"; block="map-observation@1"; status="HOLD"; acquisition=capture;
                          sourceDigests=Array.append g.Digests m.Digests; geometricMapGate=gate; attempted=attempted;
                          measured=measured; smooth=smooth; rough=rough; unknown=unknown;
                          materialStatus="NOT_MEASURED"; renderAllowed=false |}
            Ok {Kind=MapEvidence;Capture=capture;Digests=result.sourceDigests;Payload=JsonSerializer.Serialize(result)}
    with _ -> Error "invalid map evidence"

// Published, labelled R* reference distributions remain observations, not BRDFs.
let auditSpectralLibrary (v:Value) =
    try
        use doc=JsonDocument.Parse(v.Payload)
        let e=doc.RootElement
        let source=e.GetProperty("source_sha256").GetString()
        let documentation=e.GetProperty("documentation_sha256").GetString()
        let order=e.GetProperty("filter_order").EnumerateArray() |> Seq.map(fun x->x.GetString()) |> Seq.toArray
        let expectedOrder=[|"R0/L0_R";"R0/L0_G";"R0/L0_B";"L6";"L5";"L4";"L3";"L2";"L1";"R1";"R2";"R3";"R4";"R5";"R6"|]
        let expectedUnits="R* approximate incidence-corrected radiance factor"
        let dataset=e.GetProperty("dataset").GetString()
        if v.Kind<>SpectralReferenceLibrary || v.Capture<>dataset || v.Digests<>[|hashPayload v.Payload;source;documentation|] ||
           not(Array.forall validWorldDigest v.Digests) || order<>expectedOrder || dataset<>"https://doi.org/10.5281/zenodo.23633403" ||
           e.GetProperty("schema").GetString()<>"planetary-spectral-reference-library/1" || e.GetProperty("status").GetString()<>"HOLD" ||
           e.GetProperty("renderAllowed").GetBoolean() || e.GetProperty("materialStatus").GetString()<>"NOT_MEASURED" ||
           e.GetProperty("units").GetString()<>expectedUnits || e.GetProperty("license").GetString()<>"CC BY 4.0" then failwith "invalid spectral source"
        let seen=HashSet<string*string>()
        let rows=e.GetProperty("regions").EnumerateArray() |> Seq.toArray
        if rows.Length<1 || rows.Length>128 then failwith "invalid spectral row budget"
        let has key (row:JsonElement)=row.TryGetProperty(key:string) |> fst
        let readVector size minimum maximum (row:JsonElement) key =
            let data=row.GetProperty(key:string).EnumerateArray() |> Seq.map(fun x->x.GetDouble()) |> Seq.toArray
            if data.Length<>size || Array.exists(fun n->not(Double.IsFinite n) || n<minimum || n>maximum) data then failwith "invalid spectral vector"
            data
        for row in rows do
            let f=row.GetProperty("formation").GetString()
            let family=row.GetProperty("family").GetString()
            let tr=row.GetProperty("calibration_groups").GetInt32()
            let te=row.GetProperty("reserved_groups").GetInt32()
            if String.IsNullOrWhiteSpace f || String.IsNullOrWhiteSpace family || not(seen.Add(f,family)) || tr<0 || te<0 ||
               row.GetProperty("source_sha256").GetString()<>source then failwith "invalid spectral identity"
            match row.GetProperty("status").GetString() with
            | "OBSERVED_REFERENCE" ->
                if f="unclassified" || tr<10 || te<5 then failwith "insufficient spectral support"
                let lo=readVector 15 Double.Epsilon Double.MaxValue row "p10"
                let med=readVector 15 Double.Epsilon Double.MaxValue row "median"
                let hi=readVector 15 Double.Epsilon Double.MaxValue row "p90"
                readVector 15 Double.Epsilon Double.MaxValue row "held_out_median" |> ignore
                readVector 3 0.0 1.0 row "held_out_rgb_coverage" |> ignore
                if Array.exists2 (>) lo med || Array.exists2 (>) med hi then failwith "unordered spectral quantiles"
            | "NOT_MEASURED" ->
                if ["p10";"median";"p90";"held_out_median";"held_out_rgb_coverage"] |> List.exists(fun key->has key row) then
                    failwith "unsupported spectral values"
            | _ -> failwith "invalid spectral state"
        let output={|schema="planetary-spectral-evidence/1";block="spectral-reference-audit@1";status="HOLD";dataset=dataset;
                     license="CC BY 4.0";sourceDigests=v.Digests;filterOrder=order;units=expectedUnits;
                     observed=rows |> Array.filter(fun r->r.GetProperty("status").GetString()="OBSERVED_REFERENCE") |> Array.length;
                     references=rows |> Array.map(fun r->r.Clone());materialStatus="NOT_MEASURED";renderAllowed=false|}
        Ok {Kind=SpectralEvidence;Capture=dataset;Digests=v.Digests;Payload=JsonSerializer.Serialize(output)}
    with _ -> Error "invalid spectral library"

// One bounded execution session. Keys include implementation protocol, the registered
// block version, source slot, ordered dependency keys, and exact source content/provenance.
// An entry never leaves this process as executable evidence.
type ReplayNode = { Node:string; Block:string; Key:string; ValueSha256:string; Action:string }
type private CachedNode = { Key:string; Value:Value }
let private copyValue (v:Value) = {v with Digests=Array.copy v.Digests}
let private hashJson v = LegoLaboratory.digestText(JsonSerializer.Serialize v)
let private contentHash (v:Value) =
    hashJson {| kind=string v.Kind; capture=v.Capture; digests=v.Digests; payload=v.Payload |}

let private evaluateCore (previous:Map<string,CachedNode>) (bindings:Map<string,string>) (nodes:Node list) (values:Map<string,Value>) root =
    if nodes.Length>32 || nodes.IsEmpty then Error "invalid graph budget"
    elif (nodes |> List.map(fun n->n.Id) |> Set.ofList |> Set.count)<>nodes.Length then Error "duplicate node identifier"
    else
        let registry=nodes |> List.map(fun n->n.Id,n) |> Map.ofList
        let cache=Dictionary<string,CachedNode>()
        let visiting=HashSet<string>()
        let observations=ResizeArray<ReplayNode>()
        let rec visit nodeId =
            if cache.ContainsKey(nodeId) then Ok cache[nodeId]
            elif not(visiting.Add(nodeId)) then Error "cycle"
            else
                let resolved =
                    match registry.TryFind nodeId with
                    | None -> Error "missing node"
                    | Some n ->
                        match library.TryFind n.Block with
                        | None -> Error "unknown block version"
                        | Some spec when spec.Inputs.Length<>n.Inputs.Length -> Error "wrong arity"
                        | Some spec ->
                            let dependencies=n.Inputs |> List.map visit
                            let errors=dependencies |> List.choose(function Error x -> Some x | _ -> None)
                            if not errors.IsEmpty then Error errors.Head
                            else
                                let entries=dependencies |> List.choose(function Ok x -> Some x | _ -> None)
                                let deps=entries |> List.map(fun x->x.Value)
                                if List.map(fun x->x.Kind) deps<>spec.Inputs then Error "incompatible typed port"
                                else
                                    let input =
                                        if deps.IsEmpty then
                                            match values.TryFind nodeId with
                                            | Some v when v.Kind=spec.Output && not(isNull v.Digests) -> Ok (Some v)
                                            | _ -> Error "missing typed source"
                                        else Ok None
                                    match input with
                                    | Error e -> Error e
                                    | Ok src ->
                                        let key=hashJson {| protocol="planetary-lego-cache/1"; name=n.Block.Name; version=n.Block.Version;
                                                            node=nodeId; sourceSlot=bindings.TryFind nodeId |> Option.defaultValue "";
                                                            source=src |> Option.map contentHash |> Option.defaultValue "";
                                                            deps=entries |> List.map(fun e->e.Key) |> List.toArray |}
                                        let compute () =
                                            match src with
                                            | Some v -> Ok v
                                            | None when spec.Output=WorldRecipe -> worldCompose deps
                                            | None when n.Block.Name.StartsWith("site-",StringComparison.Ordinal) -> LegoSite.compose n.Block spec.Output deps
                                            | None when spec.Output=MapEvidence -> match deps with | [g;m] -> composeMap g m | _ -> Error "invalid map recipe"
                                            | None when spec.Output=SpectralEvidence -> match deps with | [v] -> auditSpectralLibrary v | _ -> Error "invalid spectral recipe"
                                            | None when spec.Output=GeometrySeedEvidence -> match deps with | [v] -> LegoLaboratory.auditSeeds v | _ -> Error "invalid seed recipe"
                                            | None when spec.Output=PhotoContrastEvidence -> match deps with | [v] -> LegoLaboratory.auditContrast v | _ -> Error "invalid contrast recipe"
                                            | None when spec.Output=IllustrativePlan -> match deps with | [g;c] -> LegoLaboratory.exploration g c | _ -> Error "invalid exploration"
                                            | None -> match deps with | [g;s] -> compose g s | _ -> Error "invalid recipe"
                                        let result,action =
                                            match previous.TryFind nodeId with
                                            | Some old when old.Key=key && old.Value.Kind=spec.Output -> Ok old.Value,"REUSED"
                                            | _ -> compute (),"COMPUTED"
                                        match result with
                                        | Error e -> Error e
                                        | Ok value ->
                                            let entry={Key=key;Value=copyValue value}
                                            observations.Add { Node=nodeId;Block=sprintf "%s@%d" n.Block.Name n.Block.Version;Key=key;
                                                               ValueSha256=contentHash entry.Value;Action=action }
                                            Ok entry
                visiting.Remove(nodeId) |> ignore
                match resolved with | Ok v -> cache[nodeId]<-v | _ -> ()
                resolved
        // Every declared node is validated, including components not connected to root.
        let outcomes=nodes |> List.map(fun n -> visit n.Id)
        match outcomes |> List.tryPick(function Error x -> Some x | _->None) with
        | Some e -> Error e
        | None ->
            match visit root with
            | Error e -> Error e
            | Ok rootValue ->
                Ok (copyValue rootValue.Value, cache |> Seq.map(fun kv->kv.Key,kv.Value) |> Map.ofSeq,
                    observations |> Seq.sortBy(fun x->x.Node) |> Seq.toArray)

let evaluate nodes values root =
    evaluateCore Map.empty Map.empty nodes values root |> Result.map(fun (v,_,_)->v)

let private evaluatePlanCore previous plan (slots:Map<string,Value>) expected =
    match validateStructure plan with
    | Error e -> Error e
    | Ok kinds when kinds[plan.Root]<>expected -> Error "unexpected root port"
    | Ok _ ->
        let values=plan.Bindings |> Map.toList |> List.map(fun (node,slot)->node,slots.TryFind slot)
        if values |> List.exists(fun (_,v)->v.IsNone) then Error "unknown source slot"
        else
            let sourceValues=values |> List.choose(fun (node,v)->v |> Option.map(fun x->node,x)) |> Map.ofList
            match evaluateCore previous plan.Bindings plan.Nodes sourceValues plan.Root with
            | Ok (v,_,_) when v.Kind<>expected -> Error "unexpected root port"
            | other -> other

let evaluatePlan plan slots expected =
    evaluatePlanCore Map.empty plan slots expected |> Result.map(fun (v,_,_)->v)

/// No persistent cache, input files must pass their current adapters again. A failed
/// run publishes no partial output, discards the session snapshot and cannot return
/// the prior recipe. Only one successful graph (at most 32 nodes) is retained.
type GraphReplay() =
    let mutable previous:Map<string,CachedNode> = Map.empty
    member _.Run(plan,slots,expected) =
        try
            match evaluatePlanCore previous plan slots expected with
            | Error e -> previous<-Map.empty; Error e
            | Ok (v,next,events) -> previous<-next; Ok(v,events)
        with ex -> previous<-Map.empty; Error ("graph evaluation: "+ex.Message)

let testGraph () =
    let fixtureGeometry = {Kind=Geometry;Capture="a";Digests=[|"g"|];Payload="{\"survey\":{\"projected_support_count\":1}}"}
    let scale = "{\"median\":[1,2,3,4],\"p05\":[0,1,2,3],\"p95\":[2,3,4,5]}"
    let region = "{\"complete_centers\":1,\"attempted_centers\":2,\"scales\":{\"5\":"+scale+",\"11\":"+scale+",\"31\":"+scale+"}}"
    let fixtureScale={Kind=ScaleProfile;Capture="a";Digests=[|"s"|];Payload="{\"regions\":{\"R1\":"+region+",\"R2\":"+region+",\"S1\":"+region+",\"S2\":"+region+"}}"}
    let vals=Map.ofList ["geometry",fixtureGeometry;"scale",fixtureScale]
    let run n v=evaluate n v "recipe"
    let pass = function Ok x->x | Error x->failwith x
    let reject expected = function Error x when x=expected -> () | other -> failwithf "expected %s, got %A" expected other
    let r=run graph vals |> pass
    let reversed=run (List.rev graph) vals |> pass
    if r.Payload<>reversed.Payload || not(r.Payload.Contains("\"renderAllowed\":false")) then failwith "non-deterministic or unsafe output"
    reject "incompatible typed port" (run ({graph.Head with Inputs=["scale";"geometry"]}::graph.Tail) vals)
    reject "cycle" (run ({graph.Head with Inputs=["recipe";"scale"]}::graph.Tail) vals)
    reject "unknown block version" (run ({graph.Head with Block=id "terrain-recipe" 2}::graph.Tail) vals)
    reject "missing typed source" (run graph (vals.Remove "scale"))
    reject "incompatible capture/grid provenance" (run graph (vals.Add("scale",{fixtureScale with Capture="b"})))
    reject "duplicate node identifier" (run (graph.Head::graph) vals)
    let proxy={fixtureScale with Kind=SolarProxy}
    let materialGraph=[{Id="sink";Block=id "material-slot" 1;Inputs=["proxy"]};{Id="proxy";Block=id "solar-proxy" 1;Inputs=[]}]
    reject "incompatible typed port" (evaluate materialGraph (Map.ofList [("proxy",proxy)]) "sink")
    reject "missing node" (run ({graph.Head with Inputs=["absent";"scale"]}::graph.Tail) vals)
    let mapGraph=readGraph(Path.Combine(__SOURCE_DIRECTORY__,"graphs","sol3-map.json"))
    let h=String.replicate 64 "a"
    let hashFields=JsonSerializer.Serialize(Map.ofList ["rad_label",h;"browse",h;"xyr_label",h;"xyr_image",h])
    let cap=String.concat ":" [h;h;h;h]
    let mapGeoPayload="{\"hashes\":"+hashFields+"}"
    let mapGeo={fixtureGeometry with Capture=cap;Payload=mapGeoPayload;Digests=[|hashPayload mapGeoPayload|]}
    let mapPayload="{\"status\":\"HOLD\",\"source_hashes\":"+hashFields+",\"samples_sha256\":\""+h+"\",\"grid_measured\":3,\"grid_attempted\":4,\"grid_family_counts\":{\"smooth\":1,\"rough\":1,\"unknown\":1},\"diagnostic_gate\":\"FAIL\"}"
    let mapValue={Kind=GeometryFamilyMap;Capture=cap;Digests=[|hashPayload mapPayload;h|];Payload=mapPayload}
    let rebind payload={mapValue with Payload=payload;Digests=[|hashPayload payload;h|]}
    let mapSlots=Map.ofList ["geometry",mapGeo;"candidate-map",mapValue]
    let recipeMap=evaluatePlan mapGraph mapSlots MapEvidence |> pass
    if not(recipeMap.Payload.Contains("\"renderAllowed\":false")) || not(recipeMap.Payload.Contains("\"materialStatus\":\"NOT_MEASURED\"")) then failwith "unsafe map"
    reject "incompatible map capture" (evaluatePlan mapGraph (mapSlots.Add("candidate-map",{mapValue with Capture="wrong"})) MapEvidence)
    reject "invalid map evidence" (evaluatePlan mapGraph (mapSlots.Add("candidate-map",rebind (mapPayload.Replace("\"rough\":1","\"rough\":2")))) MapEvidence)
    reject "invalid map evidence" (evaluatePlan mapGraph (mapSlots.Add("candidate-map",{mapValue with Digests=[|hashPayload mapPayload;String.replicate 64 "b"|]})) MapEvidence)
    let materialMapGraph=[materialGraph.Head;{materialGraph.Tail.Head with Block=id "geometry-family-map" 1}]
    reject "incompatible typed port" (evaluate materialMapGraph (Map.ofList [("proxy",mapValue)]) "sink")
    // A PASS on a diagnostic map is likewise not a material or render authorization.
    let mapPass=evaluatePlan mapGraph (mapSlots.Add("candidate-map",rebind (mapPayload.Replace("\"FAIL\"","\"PASS\"")))) MapEvidence |> pass
    if not(mapPass.Payload.Contains("\"renderAllowed\":false")) then failwith "diagnostic PASS promoted"
    printfn "PASS geometry-map evidence: capture/count/digest gates, no intrinsic material or rendering even on diagnostic PASS"
    let spectralOrder=[|"R0/L0_R";"R0/L0_G";"R0/L0_B";"L6";"L5";"L4";"L3";"L2";"L1";"R1";"R2";"R3";"R4";"R5";"R6"|]
    let row={|formation="Maaz";family="rock: dark natural surface";calibration_groups=10;reserved_groups=5;source_sha256=h;
              status="OBSERVED_REFERENCE";p10=Array.create 15 0.1;median=Array.create 15 0.2;p90=Array.create 15 0.3;
              held_out_median=Array.create 15 0.2;held_out_rgb_coverage=Array.create 3 0.8|}
    let spectralPayload=JsonSerializer.Serialize({|schema="planetary-spectral-reference-library/1";status="HOLD";renderAllowed=false;
          dataset="https://doi.org/10.5281/zenodo.23633403";license="CC BY 4.0";source_sha256=h;documentation_sha256=h;
          filter_order=spectralOrder;units="R* approximate incidence-corrected radiance factor";regions=[|row|];materialStatus="NOT_MEASURED"|})
    let spectralValue text={Kind=SpectralReferenceLibrary;Capture="https://doi.org/10.5281/zenodo.23633403";Digests=[|hashPayload text;h;h|];Payload=text}
    let spectrum=spectralValue spectralPayload |> auditSpectralLibrary |> pass
    if not(spectrum.Payload.Contains("\"renderAllowed\":false")) then failwith "unsafe spectral evidence"
    let rejectChange (oldValue:string) (newValue:string)=reject "invalid spectral library" (auditSpectralLibrary (spectralValue (spectralPayload.Replace(oldValue,newValue))))
    rejectChange "\"reserved_groups\":5" "\"reserved_groups\":4"
    rejectChange "\"formation\":\"Maaz\"" "\"formation\":\"unclassified\""
    rejectChange "\"renderAllowed\":false" "\"renderAllowed\":true"
    rejectChange "\"status\":\"OBSERVED_REFERENCE\"" "\"status\":\"NOT_MEASURED\""
    let spectralMaterialGraph=[materialGraph.Head;{materialGraph.Tail.Head with Block=id "spectral-reference-library" 1}]
    reject "incompatible typed port" (evaluate spectralMaterialGraph (Map.ofList [("proxy",spectralValue spectralPayload)]) "sink")
    printfn "PASS spectral reference support, provenance, no unsupported values, no intrinsic material or render authorization"
    let mars=worldValue "Mars" "ROVER_NAV_FRAME" "m coordinate convention" "stereo grid" (String.replicate 64 "a") 4 0.001 0.001
    let moon=worldValue "Phobos" "IAU_PHOBOS" "m" "native mesh" (String.replicate 64 "b") 8 100.0 100.0
    let wm=evaluate worldGraph (Map.ofList [("geometry",mars)]) "world" |> pass
    let wp=evaluate worldGraph (Map.ofList [("geometry",moon)]) "world" |> pass
    if wm.Payload=wp.Payload || wm.Kind<>WorldRecipe || not(wp.Payload.Contains("\"renderAllowed\":false")) then failwith "world recipe invalid"
    let mix=[{Id="mix";Block=id "world-pair" 1;Inputs=["mars";"moon"]};{Id="mars";Block=id "world-geometry" 1;Inputs=[]};{Id="moon";Block=id "world-geometry" 1;Inputs=[]}]
    reject "different world/frame/units/source/observation" (evaluate mix (Map.ofList [("mars",mars);("moon",moon)]) "mix")
    // Exhaust the normalized admission input cube independently of Rattle.
    for bits in 0..127 do
        let on i=(bits &&& (1 <<< i))<>0
        let admitted=admitWorldPair (on 0) (on 1) (on 2) (on 3) (on 4) (on 5) (on 6)
        if admitted<>(bits=127) then failwithf "admission truth table mismatch: %d" bits
    let sameBodyOtherUnits=worldValue "Mars" "ROVER_NAV_FRAME" "m" "stereo grid" (String.replicate 64 "a") 4 0.001 0.001
    reject "different world/frame/units/source/observation" (worldCompose [mars;sameBodyOtherUnits])
    let otherFrame=worldValue "Mars" "OTHER_FRAME" "m coordinate convention" "stereo grid" (String.replicate 64 "a") 4 0.001 0.001
    reject "different world/frame/units/source/observation" (worldCompose [mars;otherFrame])
    let otherSource=worldValue "Mars" "ROVER_NAV_FRAME" "m coordinate convention" "stereo grid" (String.replicate 64 "c") 4 0.001 0.001
    reject "different world/frame/units/source/observation" (worldCompose [mars;otherSource])
    let otherScale=worldValue "Mars" "ROVER_NAV_FRAME" "m coordinate convention" "stereo grid" (String.replicate 64 "a") 4 0.002 0.001
    reject "different world/frame/units/source/observation" (worldCompose [mars;otherScale])
    reject "inconsistent world provenance" (worldCompose [mars;{moon with Capture=mars.Capture}])
    reject "inconsistent world provenance" (worldCompose [mars;{mars with Digests=moon.Digests}])
    reject "invalid world observation" (worldCompose [mars;{mars with Payload=mars.Payload.Replace("m coordinate convention","px")}])
    reject "invalid world observation" (worldCompose [{mars with Payload=mars.Payload.Replace("0.001","0")}])
    reject "invalid world observation" (worldCompose [{mars with Payload="{}"}])
    reject "invalid world observation" (worldCompose [{mars with Payload=mars.Payload.Insert(1,""" "body":"Deimos", """)}])
    reject "invalid world observation" (worldCompose [{mars with Payload=mars.Payload.Insert(1,""" "renderAllowed":true, """)}])
    let duplicate=worldCompose [mars;mars] |> pass
    if duplicate.Payload<>wm.Payload then failwith "valid pair was not deterministic"
    printfn "PASS 128 admission combinations; units/frame/source/scale/forged capture/digest/unsupported samples refused"
    let graphDir=Path.Combine(__SOURCE_DIRECTORY__,"graphs")
    let text=File.ReadAllText(Path.Combine(graphDir,"sol3.json"))
    let parsed=readGraph(Path.Combine(graphDir,"sol3.json"))
    let replay=GraphReplay()
    let play slots=replay.Run(parsed,slots,ReconstructionRecipe) |> pass
    let check test msg=if not test then failwith msg else printfn "PASS incremental: %s" msg
    let byName (events:ReplayNode array) node=events |> Array.find(fun e->e.Node=node)
    let computed (events:ReplayNode array)=events |> Array.filter(fun e->e.Action="COMPUTED") |> Array.map(fun e->e.Node) |> Set.ofArray
    let cold,firstEvents=play vals
    let warm,warmEvents=play vals
    check (cold.Payload=warm.Payload && cold.Digests=warm.Digests && (computed firstEvents).Count=3 &&
        (computed warmEvents).IsEmpty && Array.forall2(fun (a:ReplayNode) (b:ReplayNode)->a.Key=b.Key && a.ValueSha256=b.ValueSha256) firstEvents warmEvents) "unchanged graph reuses all nodes, exact keys and output"
    // Same declared digest on purpose: a cache keyed only by upstream digest would miss this payload mutant.
    let changedValues=vals.Add("geometry",{fixtureGeometry with Payload=fixtureGeometry.Payload.Replace(":1",":2")})
    let changed,changedEvents=play changedValues
    check (computed changedEvents=set ["geometry";"recipe"] && changed.Payload<>cold.Payload &&
        (byName changedEvents "scale").ValueSha256=(byName firstEvents "scale").ValueSha256 &&
        (byName changedEvents "scale").Key=(byName firstEvents "scale").Key) "payload mutation invalidates only descendants and changes result"
    let digestOnly=changedValues.Add("geometry",{changedValues["geometry"] with Digests=[|"g2"|]})
    let _,digestEvents=play digestOnly
    check (computed digestEvents=set ["geometry";"recipe"] && (byName digestEvents "scale").Key=(byName changedEvents "scale").Key) "provenance-only edit invalidates descendants"
    reject "incompatible capture/grid provenance" (replay.Run(parsed,vals.Add("geometry",{fixtureGeometry with Capture="foreign"}),ReconstructionRecipe))
    let _,recovered=play vals
    check ((computed recovered).Count=3) "capture mismatch clears the session, not a cached prior recipe"
    let exposed,_=play vals
    exposed.Digests[0]<-"caller-mutation"
    let afterMutation,_=play vals
    check (afterMutation.Digests=cold.Digests) "returned digest mutation cannot poison the retained cache"
    reject "unknown source slot" (replay.Run(parsed,vals.Remove "geometry",ReconstructionRecipe))
    let _,afterMissing=play vals
    check ((computed afterMissing).Count=3) "missing evidence rejects and clears all entries"
    let wrongVersion={parsed with Nodes=parsed.Nodes |> List.map(fun n->if n.Id="recipe" then {n with Block=id "terrain-recipe" 2} else n)}
    reject "unknown block version" (replay.Run(wrongVersion,vals,ReconstructionRecipe))
    let _,afterVersion=play vals
    check ((computed afterVersion).Count=3) "unregistered block version cannot reuse previous output"
    let jsonRecipe=evaluatePlan parsed vals ReconstructionRecipe |> pass
    if jsonRecipe.Payload<>r.Payload then failwith "JSON recipe differs from F# recipe"
    let jsonWorld=readGraph(Path.Combine(graphDir,"world.json"))
    let worldRecipe=evaluatePlan jsonWorld (Map.ofList [("geometry",mars)]) WorldRecipe |> pass
    if worldRecipe.Payload<>wm.Payload then failwith "JSON world differs from F# world"
    let parseMutant text expected =
        match parseGraph text with Error e -> failwithf "valid JSON mutation failed to parse: %s" e | Ok plan -> reject expected (evaluatePlan plan vals ReconstructionRecipe)
    let q (v:string)=JsonSerializer.Serialize(v)
    let prop key value=q key+": "+q value
    let pair a b=sprintf "[%s, %s]" (q a) (q b)
    parseMutant (text.Replace("terrain-recipe@1","terrain-recipe@2")) "unknown block version"
    parseMutant (text.Replace(pair "geometry" "scale",pair "scale" "geometry")) "incompatible typed port"
    parseMutant (text.Replace(pair "geometry" "scale",pair "recipe" "scale")) "cycle"
    parseMutant (text.Replace(prop "source" "geometry",prop "source" "unknown")) "unknown source slot"
    parseMutant (text.Replace(prop "root" "recipe",prop "root" "geometry")) "unexpected root port"
    match parseGraph (text.Replace(prop "root" "recipe",prop "root" "recipe"+", "+prop "root" "geometry")) with Error _->() | Ok _->failwith "duplicate JSON root accepted"
    match parseGraph (text.Replace(prop "source" "geometry",prop "source" "geometry"+", "+prop "path" "arbitrary")) with Error _->() | Ok _->failwith "arbitrary data path accepted"
    printfn "PASS JSON DSL matches typed F# recipes, invalid ports, versions, cycles, source slots, root and duplicate fields refused"
    printfn "PASS same world DAG over raster and mesh; cross-world composition refused"
    printfn "PASS Lego graph deterministic HOLD, typed mismatch, cycle, version, missing source/node, capture mismatch, duplicate, solar proxy rejected as intrinsic material"
    let siteGraphs=Directory.GetFiles(Path.Combine(__SOURCE_DIRECTORY__,"..","site-bricks","graphs"),"*.json") |> Array.sort |> Array.map File.ReadAllText |> List.ofArray
    if siteGraphs.IsEmpty then failwith "no site graph to check"
    LegoSite.test parseGraph evaluatePlan siteGraphs

let rawArgs=fsi.CommandLineArgs |> Array.skip 1
let plan,args =
    if rawArgs.Length=5 && rawArgs[0]="--graph" then
        Some(readGraph(rawArgs[1])),rawArgs[2..]
    elif rawArgs.Length=5 && rawArgs[0]="--worlds-graph" then
        Some(readGraph(rawArgs[1])),Array.append [|"--worlds"|] rawArgs[2..]
    else None,rawArgs
testGraph()
LegoLaboratory.selfTest()
if rawArgs.Length=5 && rawArgs[0]="--incremental-graph" then
    if FileInfo(rawArgs[1]).Length>65536L then failwith "graph exceeds 64KiB"
    let graphBytes=File.ReadAllBytes rawArgs[1]
    if graphBytes.Length>65536 then failwith "graph exceeds 64KiB"
    use stream=new MemoryStream(graphBytes)
    use reader=new StreamReader(stream)
    let replayPlan=match parseGraph (reader.ReadToEnd()) with Ok p->p | Error e->failwith e
    let load () =
        let g=source rawArgs[2] "5574dfc58f5ab00b7cb4970e4bcfe651911e4c3d15712faea38a6741a86a9914" Geometry "OBSERVED_NEAR_GEOMETRY" "hashes"
        let s=source rawArgs[3] "73e89ee57768b9f336aeae5ef0214b47f36e9ed39617bf5162d5b26aa37ecc10" ScaleProfile "OBSERVED_SCALE_GEOMETRY" "frozen_input_hashes"
        Map.ofList ["geometry",g;"scale",s]
    let session=GraphReplay()
    let run slots=match session.Run(replayPlan,slots,ReconstructionRecipe) with Ok x->x | Error e->failwith e
    let cold,coldEvents=run (load())
    // Fresh hash validation by the actual source adapter, even when node execution is reused.
    let warm,warmEvents=run (load())
    if cold.Payload<>warm.Payload || cold.Digests<>warm.Digests || (warmEvents |> Array.exists(fun e->e.Action<>"REUSED")) then
        failwith "warm replay differs"
    let rejected=
        match session.Run(replayPlan,(load()).Remove "scale",ReconstructionRecipe) with
        | Error "unknown source slot" -> "REFUSED"
        | _ -> failwith "missing evidence was accepted"
    let restored,restoredEvents=run (load())
    if restored.Payload<>cold.Payload || (restoredEvents |> Array.exists(fun e->e.Action<>"COMPUTED")) then failwith "failed replay retained cache"
    let receipt={|schema="planetary-lego-incremental-replay/1"; status="HOLD"; renderAllowed=false; materialStatus="NOT_MEASURED";
                  scope="in-process cache proof; no frame or material measurement"; graphSha256=LegoLaboratory.digestBytes graphBytes;
                  sourceDigests=cold.Digests; recipeSha256=LegoLaboratory.digestText cold.Payload;
                  cold=coldEvents; warm=warmEvents; missingSource=rejected; afterRefusal=restoredEvents|}
    if File.Exists rawArgs[4] then failwith "output exists"
    File.WriteAllText(rawArgs[4],JsonSerializer.Serialize receipt)
    printfn "PASS real incremental graph: %d nodes, exact warm replay and cold recovery after missing source; HOLD" warmEvents.Length
elif rawArgs.Length=9 && rawArgs[0]="--incremental-lab" then
    if FileInfo(rawArgs[1]).Length>65536L then failwith "graph exceeds 64KiB"
    let graphBytes=File.ReadAllBytes rawArgs[1]
    if graphBytes.Length>65536 then failwith "graph exceeds 64KiB"
    use stream=new MemoryStream(graphBytes)
    use reader=new StreamReader(stream)
    let p=match parseGraph (reader.ReadToEnd()) with Ok v->v | Error e->failwith e
    let load () =
        let seed=LegoLaboratory.loadSeeds rawArgs[2] rawArgs[3] rawArgs[4]
        let contrast=LegoLaboratory.loadContrast rawArgs[5] rawArgs[6] rawArgs[7]
        Map.ofList ["seed-bank",seed;"photo-contrast",contrast]
    let session=GraphReplay()
    let run plan values=match session.Run(plan,values,IllustrativePlan) with Ok x->x | Error e->failwith e
    let original,cold=run p (load())
    let warm,warmEvents=run p (load())
    if original.Payload<>warm.Payload || (warmEvents |> Array.exists(fun e->e.Action<>"REUSED")) then failwith "lab warm replay differs"
    // Alias one input slot without changing its actual pinned receipt. The dependency chain
    // must be recomputed despite equal physical content; the untouched photo branch must not.
    let renamed={p with Bindings=p.Bindings |> Map.map(fun _ slot->if slot="seed-bank" then "seed-bank-alias" else slot)}
    let loaded=load()
    let aliased=loaded.Remove("seed-bank").Add("seed-bank-alias",loaded["seed-bank"])
    let result,events=run renamed aliased
    let computed=events |> Array.filter(fun e->e.Action="COMPUTED") |> Array.map(fun e->e.Node) |> Set.ofArray
    let reused=events |> Array.filter(fun e->e.Action="REUSED")
    if computed<>set ["seeds";"geometry";"plan"] || reused.Length<>2 || result.Payload<>original.Payload ||
       (reused |> Array.exists(fun e->not(warmEvents |> Array.exists(fun w->w.Node=e.Node && w.Key=e.Key && w.ValueSha256=e.ValueSha256))))
       then failwith "lab dependency invalidation differs"
    let receipt={|schema="planetary-lego-incremental-lab/1";status="HOLD";renderAllowed=false;materialStatus="NOT_MEASURED";
                  graphSha256=LegoLaboratory.digestBytes graphBytes;recipeSha256=LegoLaboratory.digestText original.Payload;
                  sourceDigests=original.Digests; cold=cold;warm=warmEvents;aliasChange=events;
                  experiment="source-slot alias only, same pinned source bytes; no measured change"|}
    if File.Exists rawArgs[8] then failwith "output exists"
    File.WriteAllText(rawArgs[8],JsonSerializer.Serialize receipt)
    printfn "PASS real laboratory: 5 reused warm; source alias invalidates 3 descendants/self; 2 independent nodes keep exact hash; HOLD"
elif rawArgs.Length=9 && rawArgs[0]="--lab-graph" then
    let lab=readGraph rawArgs[1]
    let seed=LegoLaboratory.loadSeeds rawArgs[2] rawArgs[3] rawArgs[4]
    let contrast=LegoLaboratory.loadContrast rawArgs[5] rawArgs[6] rawArgs[7]
    match evaluatePlan lab (Map.ofList ["seed-bank",seed;"photo-contrast",contrast]) IllustrativePlan with
    | Error e -> failwith e
    | Ok result ->
        if File.Exists rawArgs[8] then failwith "output exists"
        File.WriteAllText(rawArgs[8],result.Payload)
        printfn "Laboratory plan HOLD: geometric and photo evidence separate"
elif rawArgs.Length>=4 && rawArgs[0]="--site-graph" then
    // --site-graph GRAPH NEW-OUTPUT RECEIPT...
    let slots=rawArgs[3..] |> Array.map(fun path->match LegoSite.readReceipt(File.ReadAllText path) with Ok x->x | Error e->failwithf "%s: %s" (Path.GetFileName path) e)
    if (slots |> Array.map fst |> Array.distinct |> Array.length)<>slots.Length then failwith "duplicate site receipt"
    match evaluatePlan (readGraph rawArgs[1]) (Map.ofArray slots) SiteRecipe with
    | Error e -> failwith e
    | Ok recipe ->
        if File.Exists rawArgs[2] then failwith "output exists"
        File.WriteAllText(rawArgs[2],recipe.Payload)
        printfn "Site recipe HOLD: %s %s" recipe.Capture (LegoLaboratory.digestText recipe.Payload)
elif rawArgs.Length=6 && rawArgs[0]="--spectral-graph" then
    let spectralPlan=readGraph rawArgs[1]
    let observedHash="276c65f25413dad7e776ce7dae7de3e5cbeaf8dca6cab2946d435a759025db01"
    if sha rawArgs[2]<>observedHash then failwith "spectral receipt digest mismatch"
    let text=File.ReadAllText rawArgs[2]
    use doc=JsonDocument.Parse text
    let e=doc.RootElement
    let data,documentation=sha rawArgs[3],sha rawArgs[4]
    if data<>e.GetProperty("source_sha256").GetString() || documentation<>e.GetProperty("documentation_sha256").GetString() then
        failwith "spectral source digest mismatch"
    let observation={Kind=SpectralReferenceLibrary;Capture=e.GetProperty("dataset").GetString();Digests=[|observedHash;data;documentation|];Payload=text}
    match evaluatePlan spectralPlan (Map.ofList [("library",observation)]) SpectralEvidence with
    | Error e -> failwith e
    | Ok result ->
        if File.Exists rawArgs[5] then failwith "output exists"
        File.WriteAllText(rawArgs[5],result.Payload)
        printfn "Spectral reference library admitted as HOLD, not intrinsic material"
elif rawArgs.Length=6 && rawArgs[0]="--map-graph" then
    let mapPlan=readGraph rawArgs[1]
    let g=source rawArgs[2] "5574dfc58f5ab00b7cb4970e4bcfe651911e4c3d15712faea38a6741a86a9914" Geometry "OBSERVED_NEAR_GEOMETRY" "hashes"
    let m=source rawArgs[3] "93f57857e73db5bcee24d2de597032478e556abec51d3399f0b0957325a2ea72" GeometryFamilyMap "HOLD" "source_hashes"
    use map=JsonDocument.Parse(m.Payload)
    let tableHash=sha rawArgs[4]
    if tableHash<>map.RootElement.GetProperty("samples_sha256").GetString() then failwith "map CSV digest mismatch"
    let value={m with Digests=Array.append m.Digests [|tableHash|]}
    let slots=Map.ofList ["geometry",g;"candidate-map",value]
    match evaluatePlan mapPlan slots MapEvidence with
    | Error e -> failwith e
    | Ok result ->
        if File.Exists rawArgs[5] then failwith "output exists"
        File.WriteAllText(rawArgs[5],result.Payload)
        printfn "Geometry map admitted as HOLD evidence, not material"
elif args.Length=4 && args[0]="--worlds" then
    let marsHash="5574dfc58f5ab00b7cb4970e4bcfe651911e4c3d15712faea38a6741a86a9914"
    let moonHash="113b04b36d5d5ceae337d56d84e77757fcccb80dedeeb37817fb4bcf4d4a5a69"
    if sha args[1]<>marsHash || sha args[2]<>moonHash then failwith "world reference hash mismatch"
    use marsDoc=JsonDocument.Parse(File.ReadAllText args[1])
    use moonDoc=JsonDocument.Parse(File.ReadAllText args[2])
    let mars=marsDoc.RootElement
    let survey=mars.GetProperty("survey")
    let marsValue=worldValue "Mars" "ROVER_NAV_FRAME SITE1 DRIVE52 POSE16" "m coordinate convention, not independent metrology" "stereo raw grid" marsHash (survey.GetProperty("projected_support_count").GetInt32()) (survey.GetProperty("horizontal_edge_length_quantiles").GetProperty("50").GetDouble()) (survey.GetProperty("vertical_edge_length_quantiles").GetProperty("50").GetDouble())
    let moonValues=moonDoc.RootElement.GetProperty("bodies").EnumerateArray() |> Seq.map(fun body ->
        let median=body.GetProperty("edge_m_p05_med_p95").EnumerateArray() |> Seq.item 1 |> fun v->v.GetDouble()
        worldValue (body.GetProperty("body").GetString()) (body.GetProperty("frame").GetString()) "m" "native unstructured OBJ edge" (body.GetProperty("source_sha256").GetString()) (body.GetProperty("vertices").GetInt32()) median median) |> Seq.toList
    let values=marsValue::moonValues
    if values.Length<>3 then failwith "expected three bodies"
    let recipes=values |> List.map(fun v->
        match (match plan with Some p -> evaluatePlan p (Map.ofList [("geometry",v)]) WorldRecipe | None -> evaluate worldGraph (Map.ofList [("geometry",v)]) "world") with
        | Error e->failwith e
        | Ok out->use doc=JsonDocument.Parse(out.Payload) in doc.RootElement.Clone()) |> List.toArray
    let result={| schema="planetary-multi-world/1"; sourceReceiptHashes=[|marsHash;moonHash|]; recipes=recipes |}
    if File.Exists args[3] then failwith "output exists"
    File.WriteAllText(args[3],JsonSerializer.Serialize(result)); printfn "Three distinct world recipes: HOLD"
elif args.Length=3 then
    let g=source args[0] "5574dfc58f5ab00b7cb4970e4bcfe651911e4c3d15712faea38a6741a86a9914" Geometry "OBSERVED_NEAR_GEOMETRY" "hashes"
    let s=source args[1] "73e89ee57768b9f336aeae5ef0214b47f36e9ed39617bf5162d5b26aa37ecc10" ScaleProfile "OBSERVED_SCALE_GEOMETRY" "frozen_input_hashes"
    match (match plan with Some p -> evaluatePlan p (Map.ofList ["geometry",g;"scale",s]) ReconstructionRecipe | None -> evaluate graph (Map.ofList ["geometry",g;"scale",s]) "recipe") with
    | Error e -> failwith e
    | Ok recipe -> if File.Exists args[2] then failwith "output exists" else File.WriteAllText(args[2],recipe.Payload); printfn "Observed recipe HOLD: %s" args[2]
elif args.Length<>0 then failwith "usage: dotnet fsi lego-reconstruction.fsx [--graph recipe.json] geometry-receipt scale-receipt output-json | --worlds[-graph graph.json] near-receipt mesh-receipt output-json"




