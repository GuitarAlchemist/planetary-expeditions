using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

internal static class MetalPbrGeometryCheck
{
    public static void Run(string assets,string payloadPath,string terrain,Action<string,bool,string> check)
    {
        var payload=RoverMetalMaterials.Load(payloadPath,assets);
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        const string visible="PLANETARY_ROVER_VISIBLE";var old=Environment.GetEnvironmentVariable(visible);
        try
        {
            Environment.SetEnvironmentVariable(visible,"1");var robots=new RobotPilot(assets,stage);var before=robots.RoverMesh();var metal=robots.MaterialMetalMesh(payload);
            var b=MemoryMarshal.Cast<Vertex,uint>(metal.AsSpan());var a=MemoryMarshal.Cast<Vertex,uint>(before.AsSpan());var exact=true;int cursor=0,materialCursor=0;
            foreach(var span in payload.MaterialSpans)
            {
                exact &= span.FirstVertex>=cursor&&span.MaterialOffset==materialCursor&&(span.FirstVertex+span.Vertices<=RoverBodyMaterials.FirstVertex||span.FirstVertex>=RoverBodyMaterials.FirstVertex+RoverBodyMaterials.BodyVertices)&&span.FirstVertex+span.Vertices<=robots.RoverBodyVertexCount;
                for(int i=0;i<span.Vertices;i++)exact &= a.Slice((span.FirstVertex+i)*9,6).SequenceEqual(b.Slice((span.MaterialOffset+i)*9,6));
                cursor=span.FirstVertex+span.Vertices;materialCursor+=span.Vertices;
            }
            check("All source metal spans retain the actual parked rover geometry and do not overlap panel/wheels",exact&&materialCursor==metal.Length&&metal.Length==payload.Geometry.Length,$"{metal.Length/3:N0} triangles, {payload.MaterialSpans.Length} explicit spans, exact six position/normal words");
            check("Legacy full rover mesh stays bit identical",before.SequenceEqual(robots.RoverMesh()),"material stream is separate");
            var panelStart=RoverBodyMaterials.FirstVertex;var panelEnd=panelStart+RoverBodyMaterials.BodyVertices;
            var expected=Enumerable.Repeat(-1,before.Length/3).ToArray();
            foreach(var span in payload.MaterialSpans)
                for(var j=0;j<span.Vertices;j+=3)expected[(span.FirstVertex+j)/3]=(span.MaterialOffset+j)/3;
            foreach(var end in new[]{robots.RoverBodyVertexCount,before.Length})
            {
                foreach(var (first,last) in new[]{(0,end),(0,panelStart),(panelEnd,end)})
                {
                    var plan=RoverMetalMaterials.BuildDrawPlan(payload.MaterialSpans,first,last);
                    var position=first;var covers=true;
                    foreach(var draw in plan)
                    {
                        covers &= draw.FirstVertex==position&&draw.Vertices>0&&draw.Vertices%3==0;
                        for(var j=0;j<draw.Vertices;j+=3)
                            covers &= expected[(draw.FirstVertex+j)/3]==(draw.MaterialOffset is {} offset?(offset+j)/3:-1);
                        position+=draw.Vertices;
                    }
                    check($"Metal draw plan {first}..{last} exact source partition",covers&&position==last,$"{plan.Length} ordered draws, original and selected triangles emitted once");
                }
            }
            // Expanded payload can only add source materials; the prior 49,668-triangle result stays the same.
            var containsLegacy=true;
            foreach(var span in RoverMetalMaterials.Spans)
                for(var j=0;j<span.Vertices;j+=3)
                {
                    var index=expected[(span.FirstVertex+j)/3];
                    containsLegacy &= index>=0&&payload.Geometry[index*3].Color.Z==span.Layer;
                }
            check("Existing constant metal assignments preserved",containsLegacy,"same first 12 source layer IDs and all legacy triangles");
            if(payload.HasFoil)
            {
                var original=robots.CinemaAnchor!.Value;
                var counts=payload.MaterialSpans.Where(p=>p.Layer>=RoverMetalMaterials.FoilStart).GroupBy(p=>p.Layer).Select(g=>g.Sum(p=>p.Vertices)/3).ToArray();
                check("Selected foil and dielectric krinkle exact source counts",counts.Order().SequenceEqual(new[]{141,690,1464}),"2295 original source triangles, five spans");
                int mapped=0,degenerate=0;
                foreach(var span in payload.MaterialSpans.Where(s=>s.Layer>=RoverMetalMaterials.FoilStart))
                for(var j=0;j<span.Vertices;j+=3)
                {
                    var uv0=payload.Geometry[span.MaterialOffset+j].Color;
                    var du=payload.Geometry[span.MaterialOffset+j+1].Color-uv0;
                    var dv=payload.Geometry[span.MaterialOffset+j+2].Color-uv0;
                    if(Math.Abs((double)du.X*dv.Y-(double)du.Y*dv.X)>1e-10)mapped++;else degenerate++;
                }
                check("Source UV0 degeneracies retained, never invented tangents",mapped==2213&&degenerate==82,$"{mapped} nondegenerate, {degenerate} exact geometric fallback candidates");
                var foilShots=TelescopeReplay.FoilShots(stage.Ground!,original);
                check("Foil replay poses deterministic",foilShots.Count==6&&foilShots.SequenceEqual(TelescopeReplay.FoilShots(stage.Ground!,original)),"three fixed source witnesses at two zooms");
                foreach(var shot in foilShots)
                {
                    var hit=TelescopeReplay.FirstHit(shot.Eye,shot.Direction,[],0,before);
                    var span=hit is {} found?payload.MaterialSpans.FirstOrDefault(x=>found.Vertex>=x.FirstVertex&&found.Vertex<x.FirstVertex+x.Vertices):null;
                    var layer=shot.Name.Contains("orange")?15:shot.Name.Contains("gray")?16:17;
                    bool usable=false;
                    if(hit is {} h&&span is not null)
                    {
                        var k=span.MaterialOffset+h.Vertex-span.FirstVertex;
                        var uv0=payload.Geometry[k].Color;var du=payload.Geometry[k+1].Color-uv0;var dv=payload.Geometry[k+2].Color-uv0;
                        usable=Math.Abs((double)du.X*dv.Y-(double)du.Y*dv.X)>1e-10;
                    }
                    check($"Foil telescope {shot.Name} hits usable source UV0",hit is {Surface:TelescopeReplay.Surface.Rover}&&span?.Layer==layer&&usable,$"{span?.Group}, layer {span?.Layer}, vertex {hit?.Vertex}, {hit?.Distance:F3} m");
                }
            }
            if(payload.MaterialNames.Length>RoverMetalMaterials.Layers)
            {
                var shots=TelescopeReplay.MetalShots(stage.Ground!,robots.CinemaAnchor!.Value);
                check("Metal telescope poses deterministic",shots.Count==4&&shots.SequenceEqual(TelescopeReplay.MetalShots(stage.Ground!,robots.CinemaAnchor.Value)),"two fixed aims, two zooms each");
                foreach(var shot in shots)
                {
                    var hit=TelescopeReplay.FirstHit(shot.Eye,shot.Direction,[],0,before);
                    var span=hit is {} found?payload.MaterialSpans.FirstOrDefault(s=>found.Vertex>=s.FirstVertex&&found.Vertex<s.FirstVertex+s.Vertices):null;
                    var added=hit is {} h&&!RoverMetalMaterials.Spans.Any(s=>h.Vertex>=s.FirstVertex&&h.Vertex<s.FirstVertex+s.Vertices);
                    check($"Metal telescope {shot.Name} hits added source",hit is {Surface:TelescopeReplay.Surface.Rover}&&span is not null&&added&&span.Group==(shot.Name.Contains("mast")?"top":"arm"),$"{span?.Group??"unselected"}, layer {span?.Layer}, vertex {hit?.Vertex}, range {hit?.Distance:F3} m");
                }
            }
            bool boundaryRejected=false;
            try{RoverMetalMaterials.BuildDrawPlan([new(0,6,0,0,"mutant")],0,3);}catch(InvalidDataException){boundaryRejected=true;}
            check("Draw straddling panel boundary rejected",boundaryRejected,"negative partition control");
            Environment.SetEnvironmentVariable(visible,"0");var absent=new RobotPilot(assets,stage);check("Absent rover emits no source metal",absent.MaterialMetalMesh(payload).Length==0&&absent.RoverMesh().Length==0,"empty meshes");
        }
        finally{Environment.SetEnvironmentVariable(visible,old);}
        foreach(var mode in payload.HasFoil?new[]{"position","span","layer","metallic","base","uv","normal"}:new[]{"position","span","layer","metallic","base"})
        {
            // Small local copies in a newly created temp folder. Rehash the corrupted bytes to test the source contract.
            var copy=Directory.CreateTempSubdirectory("planetary-metal-pbr-");
            try
            {
                foreach(var path in Directory.GetFiles(payloadPath))File.Copy(path,Path.Combine(copy.FullName,Path.GetFileName(path)));
                var pathJson=Path.Combine(copy.FullName,"perseverance-metal-materials.json");var json=JsonNode.Parse(File.ReadAllText(pathJson))!.AsObject();
                if(mode=="span")json["spans"]![0]!["firstVertex"]=payload.MaterialSpans[0].FirstVertex+3;
                else
                {
                    var filename=mode is "metallic"?"perseverance-metal-mr.rgba":mode is "base"?"perseverance-metal-base.rgba":mode is "normal"?"perseverance-metal-normal.rgba":"perseverance-metal.f32";
                    var path=Path.Combine(copy.FullName,filename);var data=File.ReadAllBytes(path);data[mode=="layer"?32:mode=="metallic"?2:mode=="uv"?payload.MaterialSpans.First(s=>s.Layer>=RoverMetalMaterials.FoilStart).MaterialOffset*36+24:0]^=1;File.WriteAllBytes(path,data);
                    var digest=Convert.ToHexStringLower(SHA256.HashData(data));
                    if(mode is "metallic" or "base" or "normal")json["files"]![filename]=digest;else json["geometrySha256"]=digest;
                }
                File.WriteAllText(pathJson,json.ToJsonString());bool rejected=false;try{RoverMetalMaterials.Load(copy.FullName,assets);}catch(InvalidDataException){rejected=true;}
                check($"Pinned source rejects rehashed {mode} mutation",rejected,"source span, geometry or constant-factor guard");
            }
            finally{copy.Delete(recursive:true);}
        }
    }
}
