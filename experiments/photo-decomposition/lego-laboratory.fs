module LegoLaboratory

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.Json
open LegoGraphSpec

let digestBytes (bytes:byte array) = Convert.ToHexString(SHA256.HashData bytes).ToLowerInvariant()
let digestText (text:string) = digestBytes (Encoding.UTF8.GetBytes text)
let digestFile (path:string) = use stream=File.OpenRead path in Convert.ToHexString(SHA256.HashData stream).ToLowerInvariant()
let isDigest (s:string) = not(isNull s) && s.Length=64 && (s |> Seq.forall(fun c -> (c>='0' && c<='9') || (c>='a' && c<='f')))
let get (e:JsonElement) (k:string) = e.GetProperty k
let str e k = (get e k).GetString()
let int e k = (get e k).GetInt32()
let num e k = (get e k).GetDouble()
let items e k = (get e k).EnumerateArray() |> Seq.toArray
let floats e k = items e k |> Array.map(fun v->v.GetDouble())
let finite n = Double.IsFinite n && n>=0.0
let require b msg = if not b then failwith msg
let noPromotion e =
    require ((str e "status")="HOLD" && not((get e "renderAllowed").GetBoolean()) && str e "materialStatus"="NOT_MEASURED") "unsafe render/material claim"
let capture e =
    let source=get e "source_hashes"
    let hashes=[|"rad_label";"browse";"xyr_label";"xyr_image"|] |> Array.map(str source)
    require (Array.forall isDigest hashes) "invalid source hashes"
    String.concat ":" hashes

/// Validate the observation metadata independently of the generator. The
/// adapter binds the actual coefficient files. Pixel-grid scale is not a
/// physical interval until the individual footprint has been measured.
let auditSeeds (v:Value) =
    try
        use doc=JsonDocument.Parse(v.Payload)
        let e=doc.RootElement
        require (v.Kind=GeometrySeedBank && str e "status"="ILLUSTRATIVE_HOLD" && v.Capture=capture e) "invalid seed provenance"
        match e.TryGetProperty("renderAllowed") with true,flag -> require (not(flag.GetBoolean())) "unsafe seed render claim" | _ -> ()
        let seeds=items e "seeds"
        require (seeds.Length>0 && seeds.Length<=72) "invalid seed budget"
        let seen=Collections.Generic.HashSet<int>()
        let levels=items e "seed_selection"
        require ((levels |> Array.map(fun r->int r "size") |> Array.sort)=[|32;64;128|]) "invalid scale levels"
        let digests=seeds |> Array.map(fun r -> str r "sha256")
        require (Array.forall isDigest digests && Array.distinct digests=digests && v.Digests=Array.append [|digestText v.Payload|] digests) "unbound seed coefficients"
        for row in seeds do
            let grid=int row "grid"
            let n=int row "id"
            let span=floats row "span_m"
            let raw=items row "raw_origin" |> Array.map(fun x->x.GetInt32())
            let rms=num row "height_rms_mm" / 1000.0
            let bands=floats row "band_energy_m2"
            require (seen.Add n && n>=0 && n<seeds.Length && raw.Length=2 && Array.forall(fun i->i>=0) raw &&
                     ([|32;64;128|] |> Array.contains grid)) "invalid seed identifier or grid"
            require (span.Length=2 && Array.forall(fun x->Double.IsFinite x && x>0.0) span &&
                     finite rms && bands.Length=Convert.ToInt32(Math.Log2(float grid)) && Array.forall finite bands) "invalid physical seed metadata"
            // Detrending removes DC. Orthonormal Haar energy must recover the observed RMS².
            require (abs(Array.sum bands-rms*rms)<=max 1e-15 (rms*rms*1e-7)) "Haar energy does not conserve residual"
        for row in levels do
            let grid=int row "size"
            let train=int row "train"
            let held=int row "held"
            let actual=seeds |> Array.filter(fun r->int r "grid"=grid) |> Array.length
            require (train>=0 && held>=0) "invalid support"
            match str row "status" with
            | "OBSERVED" ->
                require (train>=12 && held>=8 && actual=int row "selected" && actual>0 && actual<=train &&
                         finite(num row "single_energy_distance") && finite(num row "multi_energy_distance")) "unsupported seed level"
            | "NOT_MEASURED" -> require (actual=0) "unmeasured level carries a seed"
            | _ -> failwith "invalid seed status"
        let tile=get e "tile"
        let shape=items tile "shape" |> Array.map(fun x->x.GetInt32())
        let observed=int tile "observed_bins"
        let inferred=int tile "inferred_bins"
        let outside=int tile "outside_bins"
        require (shape.Length=2 && Array.forall(fun x->x>0) shape && observed>0 && inferred>=0 && outside>=0 &&
                 int64 observed+int64 inferred+int64 outside=int64 shape[0]*int64 shape[1] &&
                 Double.IsFinite(num tile "spacing_m") && num tile "spacing_m">0.0) "invalid provenance accounting"
        let out={|schema="planetary-geometry-seed-evidence/1";status="HOLD";renderAllowed=false;materialStatus="NOT_MEASURED";
                  acquisition=v.Capture;sourceDigests=v.Digests;levels=levels |> Array.map(fun r->r.Clone());
                  seedCount=seeds.Length;nativeObservedBins=observed;inferredBins=inferred;outsideBins=outside;
                  transferStatus="NOT_MEASURED";units="metres and square metres, local plane residual"|} 
        Ok {v with Kind=GeometrySeedEvidence;Payload=JsonSerializer.Serialize out}
    with ex -> Error("seed evidence: "+ex.Message)

/// Browse contrast is an observation of the displayed image, not radiance,
/// albedo, normal, or roughness; numerical fits do not change the type.
let auditContrast (v:Value) =
    try
        use doc=JsonDocument.Parse(v.Payload)
        let e=doc.RootElement
        require (v.Kind=PhotoContrastRecipe && not(String.IsNullOrWhiteSpace v.Capture) &&
                 v.Digests.Length=6 && v.Digests[0]=digestText v.Payload && Array.forall isDigest v.Digests) "invalid contrast provenance"
        noPromotion e
        require (str e "schema"="planetary-supercam-appearance-recipe/1" &&
                 str e "observedDomain"="ln of 8-bit browse display luminance; not radiance, not albedo") "not display contrast data"
        let pitch=num e "mm_per_pixel"
        let observation=get e "observed_calibration"
        let grain=items observation "grain"
        require (Double.IsFinite pitch && pitch>0.0 && grain.Length=7 && int observation "windows">0) "missing contrast support"
        for i in 0..grain.Length-1 do
            let row=grain[i]
            let lo=num row "window_p25"
            let mid=num row "rms_ln_display"
            let hi=num row "window_p75"
            require (finite lo && finite mid && finite hi && lo<=mid && mid<=hi &&
                     abs(num row "scale_mm"-pitch*float(1 <<< (i+1)))<=pitch*1e-6) "invalid contrast scale"
        let assumptions=items e "hypotheses"
        require (assumptions.Length>0 && assumptions.Length<=64) "missing material assumptions"
        for row in assumptions do
            let range=floats row "range"
            require (str row "status"="ASSUMED" && range.Length=2 && Array.forall finite range && range[0]<=range[1]) "unmeasured physical property claimed"
        let out={|schema="planetary-photo-contrast-evidence/1";status="HOLD";renderAllowed=false;materialStatus="NOT_MEASURED";
                  acquisition=v.Capture;sourceDigests=v.Digests;domain=str e "observedDomain";scales=grain |> Array.map(fun r->r.Clone());
                  assumptions=assumptions |> Array.map(fun r->r.Clone());transferStatus="NOT_MEASURED"|} 
        Ok {v with Kind=PhotoContrastEvidence;Payload=JsonSerializer.Serialize out}
    with ex -> Error("contrast evidence: "+ex.Message)

/// An exploration may reference independent acquisitions but cannot treat
/// them as a registered surface. It is not a renderer-ready material.
let exploration (geometry:Value) (contrast:Value) =
    try
        use g=JsonDocument.Parse geometry.Payload
        use c=JsonDocument.Parse contrast.Payload
        require (geometry.Kind=GeometrySeedEvidence && contrast.Kind=PhotoContrastEvidence) "wrong evidence port"
        noPromotion g.RootElement;noPromotion c.RootElement
        require (str g.RootElement "acquisition"=geometry.Capture && str c.RootElement "acquisition"=contrast.Capture) "unbound acquisition"
        let output={|schema="planetary-lego-exploration/1";status="HOLD";renderAllowed=false;materialStatus="NOT_MEASURED";
                     registration="NOT_MEASURED";transfer="NOT_MEASURED";geometry=g.RootElement.Clone();photoContrast=c.RootElement.Clone();
                     nextGates=[|"independent physical-footprint transfer";"calibrated multi-angle material";"world registration";"GPU motion and timing";"product rights"|]|}
        Ok {Kind=IllustrativePlan;Capture=geometry.Capture+"|"+contrast.Capture;Digests=Array.append geometry.Digests contrast.Digests;Payload=JsonSerializer.Serialize output}
    with ex -> Error("exploration: "+ex.Message)

// Decode the same snapshot that is hashed. Never key a recipe on one file read
// and then feed a later read of the same path into the graph.
let private snapshotText (bytes:byte array) =
    use stream=new MemoryStream(bytes)
    use reader=new StreamReader(stream)
    reader.ReadToEnd()
let private pinnedText path hash missing =
    let bytes=File.ReadAllBytes path
    require (digestBytes bytes=hash) missing
    snapshotText bytes
/// File adapter: exact pinned receipts, actual payload bytes and all input
/// artifacts. These local paths are CLI arguments, never executable graph data.
let loadSeeds receipt seedDirectory sourceDirectory =
    let pinned="2443bea3f17ce8e97828e73326dcb50cad1cf22e35f70f5282175630d258df0d"
    let payload=pinnedText receipt pinned "unknown or modified seed receipt"
    use doc=JsonDocument.Parse payload
    let e=doc.RootElement
    let source=get e "source_hashes"
    for k,name in ["rad_label","rad.xml";"browse","browse.png";"xyr_label","xyr.xml";"xyr_image","xyr.IMG"] do
        require (digestFile(Path.Combine(sourceDirectory,name))=str source k) "seed input digest mismatch"
    let files=items e "seeds" |> Array.map(fun row->
        let name=sprintf "seed-%02d.npz" (int row "id")
        let hash=digestFile(Path.Combine(seedDirectory,name))
        require (hash=str row "sha256") "seed coefficient digest mismatch"
        hash)
    {Kind=GeometrySeedBank;Capture=capture e;Digests=Array.append [|pinned|] files;Payload=payload}

let loadContrast receipt recipe sourceDirectory =
    let pinned="4e5e2335ad785b8375bd39b3ca6ee6c7f813262a5732fdc48f6c80b0abec1358"
    use doc=JsonDocument.Parse(pinnedText receipt pinned "unknown or modified contrast receipt")
    let e=doc.RootElement
    require (str e "status"="HOLD" && str e "mandate"="MARS-LEGO-SUPERCAM-01") "invalid contrast receipt"
    let bytes=File.ReadAllBytes recipe
    let hash=digestBytes bytes
    require (hash=str (get e "outputs_sha256") "recipe.json") "contrast recipe digest mismatch"
    let sources=items e "inputs" |> Array.map(fun row ->
        let name=str row "file"
        require (name=Path.GetFileName name) "invalid local source filename"
        let actual=digestFile(Path.Combine(sourceDirectory,name))
        require (actual=str row "sha256") "contrast input digest mismatch"
        actual)
    let acquisition=items e "product_lids" |> Array.map(fun x->x.GetString()) |> String.concat ":"
    {Kind=PhotoContrastRecipe;Capture=acquisition;Digests=Array.concat [|[|hash;pinned|];sources|];Payload=snapshotText bytes}




/// CI controls need no external data. These use the exact runtime audit.
let selfTest () =
    let h=String.replicate 64 "a"
    let another=String.replicate 64 "b"
    let source={|rad_label=h;browse=h;xyr_label=h;xyr_image=h|}
    let cap=String.concat ":" [h;h;h;h]
    let seedPayload=JsonSerializer.Serialize({|
        status="ILLUSTRATIVE_HOLD";source_hashes=source
        seeds=[|{|id=0;grid=32;raw_origin=[|0;0|];span_m=[|0.020;0.021|];height_rms_mm=1.0;band_energy_m2=[|1e-6;0.;0.;0.;0.|];sha256=h|}|]
        seed_selection=[|
            {|size=32;train=12;held=8;selected=1;status="OBSERVED";single_energy_distance=1.0;multi_energy_distance=0.5|}
            {|size=64;train=0;held=1;selected=0;status="NOT_MEASURED";single_energy_distance=0.0;multi_energy_distance=0.0|}
            {|size=128;train=0;held=0;selected=0;status="NOT_MEASURED";single_energy_distance=0.0;multi_energy_distance=0.0|}|]
        tile={|shape=[|2;2|];observed_bins=2;inferred_bins=1;outside_bins=1;spacing_m=0.001|}|})
    let seed text={Kind=GeometrySeedBank;Capture=cap;Digests=[|digestText text;h|];Payload=text}
    let contrastPayload=JsonSerializer.Serialize({|
        schema="planetary-supercam-appearance-recipe/1";status="HOLD";renderAllowed=false;materialStatus="NOT_MEASURED"
        observedDomain="ln of 8-bit browse display luminance; not radiance, not albedo";mm_per_pixel=0.025
        observed_calibration={|windows=18;grain=[|for i in 1..7 -> {|scale_mm=0.025*float(1 <<< i);rms_ln_display=0.02;window_p25=0.01;window_p75=0.03|}|]|}
        hypotheses=[|{|status="ASSUMED";range=[|0.;0.2|]|}|]|})
    let contrast text={Kind=PhotoContrastRecipe;Capture="Hedgehog-synthetic";Digests=Array.append [|digestText text;another|] (Array.create 4 h);Payload=text}
    let ok = function Ok a -> a | Error msg -> failwith msg
    let reject = function Error _ -> () | Ok _ -> failwith "unsafe evidence admitted"
    let g=auditSeeds(seed seedPayload) |> ok
    let c=auditContrast(contrast contrastPayload) |> ok
    let result=exploration g c |> ok
    require (result.Payload.Contains("\"renderAllowed\":false") && result.Payload.Contains("\"registration\":\"NOT_MEASURED\"")) "unsafe exploration"
    reject(auditSeeds(seed(seedPayload.Replace("\"height_rms_mm\":1","\"height_rms_mm\":2"))))
    reject(auditSeeds(seed(seedPayload.Replace("\"inferred_bins\":1","\"inferred_bins\":2"))))
    reject(auditSeeds(seed(seedPayload.Replace("\"status\":\"OBSERVED\"","\"status\":\"NOT_MEASURED\""))))
    reject(auditSeeds(seed(seedPayload.Replace("\"status\":\"ILLUSTRATIVE_HOLD\"","\"status\":\"ILLUSTRATIVE_HOLD\",\"renderAllowed\":true"))))
    reject(auditSeeds({seed seedPayload with Digests=[|digestText seedPayload;another|]}))
    reject(auditContrast(contrast(contrastPayload.Replace("\"ASSUMED\"","\"MEASURED\""))))
    reject(auditContrast(contrast(contrastPayload.Replace("\"renderAllowed\":false","\"renderAllowed\":true"))))
    reject(auditContrast(contrast(contrastPayload.Replace("\"scale_mm\":0.05","\"scale_mm\":0.06"))))
    reject(exploration c g)
    // Independently ensure observation ports cannot connect to intrinsic material.
    let invalid={Root="material";Nodes=[{Id="source";Block=id "photo-contrast-recipe" 1;Inputs=[]};{Id="material";Block=id "material-slot" 1;Inputs=["source"]}];Bindings=Map.ofList [("source","source")]}
    reject(validateStructure invalid)
    printfn "PASS Lego laboratory: 10 negative gates, typed observation vs material, energy and support conservation, HOLD composition"

