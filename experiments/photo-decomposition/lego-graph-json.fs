module LegoGraphJson

open System
open System.IO
open System.Text.Json
open LegoGraphSpec

let parseGraph (text:string) : Result<GraphPlan,string> =
    try
        if System.Text.Encoding.UTF8.GetByteCount(text)>65536 then failwith "graph exceeds 64KiB"
        use doc=JsonDocument.Parse(text)
        let exactKeys required optional (e:JsonElement) =
            let names=e.EnumerateObject() |> Seq.map(fun p -> p.Name) |> Seq.toList
            let keys=Set.ofList names
            if keys.Count<>names.Length || not(Set.isSubset required keys) || not(Set.isSubset keys (Set.union required optional)) then
                failwith "unknown, missing or duplicate graph property"
        let token (x:string) =
            if isNull x || not(System.Text.RegularExpressions.Regex.IsMatch(x,"^[a-z][a-z0-9-]{0,63}$")) then failwith "invalid DSL identifier"
            x
        let root=doc.RootElement
        exactKeys (set ["schema";"root";"nodes"]) Set.empty root
        if root.GetProperty("schema").GetString()<>"planetary-lego-graph/1" then failwith "unknown graph schema"
        let entries=root.GetProperty("nodes")
        if entries.GetArrayLength()<1 || entries.GetArrayLength()>32 then failwith "invalid graph budget"
        let parsed=entries.EnumerateArray() |> Seq.map(fun e ->
            exactKeys (set ["id";"block"]) (set ["inputs";"source"]) e
            let name=token(e.GetProperty("id").GetString())
            let block=e.GetProperty("block").GetString().Split('@')
            let version =
                if block.Length<>2 then failwith "expected block@version"
                match Int32.TryParse(block[1]) with
                | true,v when v>0 && string v=block[1] -> v
                | _ -> failwith "invalid block version"
            let inputs=match e.TryGetProperty("inputs") with true,a -> a.EnumerateArray() |> Seq.map(fun x->token(x.GetString())) |> Seq.toList | _ -> []
            let source=match e.TryGetProperty("source") with true,v -> Some(token(v.GetString())) | _ -> None
            if (inputs.IsEmpty && source.IsNone) || (not inputs.IsEmpty && source.IsSome) then failwith "each node is either a source or a connection"
            {Id=name;Block=id (token block[0]) version;Inputs=inputs},source) |> Seq.toList
        let nodes=List.map fst parsed
        if (nodes |> List.map(fun n->n.Id) |> Set.ofList |> Set.count)<>nodes.Length then failwith "duplicate node identifier"
        let bindings=parsed |> List.choose(fun (n,source)->source |> Option.map(fun slot->n.Id,slot)) |> Map.ofList
        Ok {Root=token(root.GetProperty("root").GetString()); Nodes=nodes; Bindings=bindings}
    with ex -> Error ex.Message
let readGraph path =
    if FileInfo(path).Length>65536L then failwith "graph exceeds 64KiB"
    match parseGraph(File.ReadAllText path) with Ok plan -> plan | Error e -> failwith e

