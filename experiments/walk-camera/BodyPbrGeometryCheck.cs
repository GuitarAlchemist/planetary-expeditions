using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

internal static class BodyPbrGeometryCheck
{
    public static void Run(string assets,string payloadPath,string terrain,Action<string,bool,string> check)
    {
        var payload=RoverBodyMaterials.Load(payloadPath,assets);
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        const string visible="PLANETARY_ROVER_VISIBLE";
        var old=Environment.GetEnvironmentVariable(visible);
        try
        {
            Environment.SetEnvironmentVariable(visible,"1");
            var robots=new RobotPilot(assets,stage);
            var before=robots.RoverMesh();var body=robots.MaterialBodyMesh(payload);
            var first=RoverBodyMaterials.FirstVertex;
            var a=MemoryMarshal.Cast<Vertex,uint>(before.AsSpan(first,body.Length));
            var b=MemoryMarshal.Cast<Vertex,uint>(body.AsSpan());
            var exact=a.Length==b.Length;
            for(int i=0;i<body.Length;i++)exact&=a.Slice(i*9,6).SequenceEqual(b.Slice(i*9,6));
            check("Body's exact painted span retains all six emitted position/normal words and order",
                exact&&body.Length==8355&&first==39945&&first+body.Length<robots.RoverBodyVertexCount,"2,785 source triangles");
            check("the legacy body, wheel and shadow stream remains exact",
                Digest(before)==Digest(robots.RoverMesh()),$"whole rover SHA256 {Digest(before)}");
            Environment.SetEnvironmentVariable(visible,"0");
            var absent=new RobotPilot(assets,stage);
            check("absent rover emits no material Body",absent.MaterialBodyMesh(payload).Length==0&&absent.RoverMesh().Length==0,"empty original and material draws");
        }
        finally{Environment.SetEnvironmentVariable(visible,old);}
        // Rehashed corrupt local copies must still fail the actual geometry contract.
        foreach(var mode in new[]{"position","span","flat"})
        {
            var copy=Directory.CreateTempSubdirectory("planetary-body-pbr-");
            try
            {
                foreach(var path in Directory.GetFiles(payloadPath))File.Copy(path,Path.Combine(copy.FullName,Path.GetFileName(path)));
                var jsonPath=Path.Combine(copy.FullName,"perseverance-body-materials.json");var json=JsonNode.Parse(File.ReadAllText(jsonPath))!.AsObject();
                var pathGeo=Path.Combine(copy.FullName,"perseverance-pbr-body.f32");var bytes=File.ReadAllBytes(pathGeo);
                if(mode=="span")json["firstVertex"]=RoverBodyMaterials.FirstVertex+3;
                else
                {
                    if(mode=="position")bytes[0]^=1;
                    else BitConverter.GetBytes(BitConverter.ToSingle(bytes,32)==0?1f:0f).CopyTo(bytes,36+32);
                    File.WriteAllBytes(pathGeo,bytes);json["geometrySha256"]=Convert.ToHexStringLower(SHA256.HashData(bytes));
                }
                File.WriteAllText(jsonPath,json.ToJsonString());
                var failure="accepted";
                try{RoverBodyMaterials.Load(copy.FullName,assets);}catch(InvalidDataException e){failure=e.Message;}
                check($"Body rehashed {mode} mutation is detected",failure.Contains(mode,StringComparison.OrdinalIgnoreCase),failure);
            }
            finally{copy.Delete(recursive:true);}
        }
        static string Digest(Vertex[] vertices)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(vertices.AsSpan())));
    }
}
