module LegoSite

// Look of one place on Mars, as blocks of the same graph. Sources are receipts written by the site chain; the blocks
// only join them, and refuse what does not belong together. A recipe is never a right to render: the engine draws the
// bricks only when PLANETARY_SITE_BRICKS is set by hand.
open System
open System.Text.Json
open LegoGraphSpec

let private statuses = set ["MEASURED";"PUBLISHED";"CHOSEN";"INVENTED"]
let private ports = Map.ofList ["relief",SiteRelief; "photos",SitePhotos; "palette",SitePalette; "settings",SiteSettings; "air",SiteAir]
let private hex (s:string) = not(isNull s) && System.Text.RegularExpressions.Regex.IsMatch(s,"^[0-9a-f]{64}$")

/// One receipt: what it is, for which place, in which unit and frame, from which files, and where each value comes from.
let readReceipt (text:string) : Result<string*Value,string> =
    try
        use doc=JsonDocument.Parse text
        let r=doc.RootElement
        let str (n:string) = r.GetProperty(n).GetString()
        if str "schema"<>"planetary-site-receipt/1" then failwith "unknown site receipt"
        if str "units"<>"metre" then failwith "site units do not match"
        if str "frame"<>"east-up-south-from-anchor" then failwith "site frame does not match"
        let kind=match ports.TryFind(str "kind") with Some k->k | None->failwith "unknown site receipt kind"
        let digests=r.GetProperty("digests").EnumerateObject() |> Seq.map(fun p->p.Name+"="+p.Value.GetString()) |> Seq.sort |> Seq.toArray
        if digests |> Array.exists(fun d->not(hex(d.Substring(d.IndexOf('=')+1)))) then failwith "invalid site digest"
        if not(hex(str "relief")) then failwith "site receipt is not tied to a relief"
        for v in r.GetProperty("values").EnumerateObject() do
            if not(statuses.Contains(v.Value.GetProperty("status").GetString())) then failwith ("value without a known status: "+v.Name)
            if String.IsNullOrWhiteSpace(v.Value.GetProperty("source").GetString()) then failwith ("value without a source: "+v.Name)
        Ok(str "slot",{Kind=kind;Capture=str "site";Digests=Array.append [|"relief="+str "relief"|] digests;Payload=r.GetRawText()})
    with ex -> Error ex.Message

let private relief (v:Value) = v.Digests |> Array.tryHead
let private together (deps:Value list) =
    if deps |> List.map(fun d->d.Capture) |> List.distinct |> List.length<>1 then Error "two places in one ground"
    elif deps |> List.map relief |> List.distinct |> List.length<>1 then Error "two reliefs in one ground"
    else Ok()

/// Joins the parts as they are: the payload keeps every receipt whole, in the order of the ports.
let compose (block:BlockId) (output:PortKind) (deps:Value list) : Result<Value,string> =
    match together deps with
    | Error e -> Error e
    | Ok() ->
        let parts=deps |> List.map(fun d->JsonSerializer.Deserialize<JsonElement>(d.Payload))
        let name=sprintf "%s@%d" block.Name block.Version
        let payload =
            if output=SiteRecipe then JsonSerializer.Serialize {|schema="planetary-site-recipe/1";block=name;site=deps.Head.Capture;status="HOLD";parts=parts;materialStatus="NOT_MEASURED";contact="UNCHANGED";renderAllowed=false|}
            else JsonSerializer.Serialize {|schema="planetary-site-part/1";block=name;site=deps.Head.Capture;parts=parts|}
        Ok {Kind=output;Capture=deps.Head.Capture;Digests=Array.append [|deps.Head.Digests[0]|] (deps |> List.collect(fun d->List.ofArray d.Digests[1..]) |> List.distinct |> List.sort |> List.toArray);Payload=payload}

/// Synthetic controls: the graph file of a real place, receipts made here.
let test (parse:string->Result<GraphPlan,string>) (evaluate:GraphPlan->Map<string,Value>->PortKind->Result<Value,string>) (graphs:string list) =
    let tile,other=String('a',64),String('b',64)
    let receipt slot kind site relief units status =
        sprintf """{"schema":"planetary-site-receipt/1","slot":"%s","kind":"%s","site":"%s","units":"%s","frame":"east-up-south-from-anchor","relief":"%s","digests":{"file":"%s"},"values":{"x":{"value":1,"status":"%s","source":"test"}}}""" slot kind site units relief other status
    let kinds=["relief","relief";"photos","photos";"palette","palette";"air","air";"color-settings","settings";"grain-settings","settings";"stone-settings","settings"]
    let good=kinds |> List.map(fun (s,k)->match readReceipt(receipt s k "test-place" tile "metre" "CHOSEN") with Ok x->x | Error e->failwith e) |> Map.ofList
    let refuse (expected:string) = function Error (e:string) when e.Contains expected -> () | r -> failwithf "expected %s, got %A" expected r
    for text in graphs do
        let plan=match parse text with Ok p->p | Error e->failwith e
        let run values=evaluate plan values SiteRecipe
        let once=match run good with Ok v->v | Error e->failwith e
        if (match run good with Ok v->v.Payload<>once.Payload | _->true) then failwith "site recipe is not deterministic"
        if not(once.Payload.Contains "\"renderAllowed\":false") then failwith "site recipe authorizes rendering"
        let swap slot f=good.Add(slot,f good[slot])
        refuse "two places" (run(swap "air" (fun v->{v with Capture="elsewhere"})))
        refuse "two reliefs" (run(swap "photos" (fun v->{v with Digests=[|"relief="+other|]})))
        refuse "unknown source slot" (run(good.Remove "photos"))
        refuse "missing typed source" (run(swap "air" (fun v->{v with Kind=SitePhotos})))
        refuse "unknown block version" (evaluate {plan with Nodes=plan.Nodes |> List.map(fun n->if n.Id=plan.Root then {n with Block={n.Block with Version=99}} else n)} good SiteRecipe)
        let turned={plan with Nodes=plan.Nodes |> List.map(fun n->if n.Id=plan.Root then {n with Inputs=List.rev n.Inputs} else n)}
        refuse "incompatible typed port" (evaluate turned good SiteRecipe)
    refuse "units" (readReceipt(receipt "air" "air" "p" tile "foot" "CHOSEN"))
    refuse "status" (readReceipt(receipt "air" "air" "p" tile "metre" "TRUE"))
    refuse "tied to a relief" (readReceipt(receipt "air" "air" "p" "none" "metre" "CHOSEN"))
    // A palette read by the rover is not a material: it cannot enter the material slot.
    let material={Root="sink";Nodes=[{Id="sink";Block=id "material-slot" 1;Inputs=["palette"]};{Id="palette";Block=id "site-palette" 1;Inputs=[]}];Bindings=Map.ofList ["palette","palette"]}
    refuse "incompatible typed port" (evaluate material good ReconstructionRecipe)
    printfn "PASS site bricks: %d graphs deterministic HOLD; other place, relief, unit, status, version, port and material use refused" graphs.Length
