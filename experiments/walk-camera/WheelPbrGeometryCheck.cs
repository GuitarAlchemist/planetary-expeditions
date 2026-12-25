using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

internal static class WheelPbrGeometryCheck
{
    public static void Run(string assets,string payloadPath,string terrain,Action<string,bool,string> check)
    {
        var payload=RoverWheelMaterials.Load(payloadPath,assets);
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        const string visible="PLANETARY_ROVER_VISIBLE";
        var old=Environment.GetEnvironmentVariable(visible);
        try
        {
            Environment.SetEnvironmentVariable(visible,"1");
            var robots=new RobotPilot(assets,stage);
            var before=robots.RoverMesh();
            var wheels=robots.MaterialWheelsMesh(payload);
            var wheelsBefore=before.AsSpan(robots.RoverBodyVertexCount);
            var a=MemoryMarshal.Cast<Vertex,uint>(wheelsBefore);var b=MemoryMarshal.Cast<Vertex,uint>(wheels.AsSpan());
            check("the actual renderer's parked wheel positions, normals and order are bit-exact",
                a.Length==b.Length&&Enumerable.Range(0,wheels.Length).All(i=>
                    // compare six words in the same emitted world-space stream
                    before[robots.RoverBodyVertexCount+i].Position==wheels[i].Position&&
                    before[robots.RoverBodyVertexCount+i].Normal==wheels[i].Normal),
                $"{wheels.Length} wheel vertices");
            var exact=true;
            for(int i=0;i<wheels.Length;i++)exact&=a.Slice(i*9,6).SequenceEqual(b.Slice(i*9,6));
            check("word-by-word packed positions and normals unchanged",exact,"all six words of every vertex");
            var same=Digest(before)==Digest(robots.RoverMesh());
            check("existing geometry and shadow mesh remain unchanged",same,
                $"body {robots.RoverBodyVertexCount/3} triangles; whole rover SHA256 {Digest(before)}");
            Environment.SetEnvironmentVariable(visible,"0");
            var absent=new RobotPilot(assets,stage);
            check("hidden rover emits neither ordinary nor material wheels",!absent.RoverVisible&&absent.RoverMesh().Length==0&&
                absent.MaterialWheelsMesh(payload).Length==0,"empty draw");
        }
        finally{Environment.SetEnvironmentVariable(visible,old);}

        // Copies only; confirm the geometry contract catches self-consistently re-hashed bad data.
        Negative("moving one wheel vertex",bytes=>bytes[0]^=1,"positions");
        Negative("nonflat material ID",bytes=>BitConverter.GetBytes(1f).CopyTo(bytes,36+32),"flat");
        void Negative(string reason,Action<byte[]> mutate,string reasonSubstring)
        {
            var copy=Directory.CreateTempSubdirectory("planetary-wheel-pbr-");
            try
            {
                foreach(var path in Directory.GetFiles(payloadPath))File.Copy(path,Path.Combine(copy.FullName,Path.GetFileName(path)));
                var geo=Path.Combine(copy.FullName,"perseverance-pbr-wheels.f32");
                var bytes=File.ReadAllBytes(geo);
                // The first wheel material can be layer 0 or 1; force a different
                // adjacent vertex layer for the flat-ID mutant.
                if(reasonSubstring=="flat")BitConverter.GetBytes(BitConverter.ToSingle(bytes,32)==0?1f:0f).CopyTo(bytes,36+32);
                else mutate(bytes);
                File.WriteAllBytes(geo,bytes);
                var jsonPath=Path.Combine(copy.FullName,"perseverance-wheel-materials.json");
                var json=JsonNode.Parse(File.ReadAllText(jsonPath))!.AsObject();
                json["geometrySha256"]=Convert.ToHexStringLower(SHA256.HashData(bytes));
                File.WriteAllText(jsonPath,json.ToJsonString());
                string failure="accepted";
                try{RoverWheelMaterials.Load(copy.FullName,assets);}catch(InvalidDataException e){failure=e.Message;}
                check($"wheel material negative {reason}",failure.Contains(reasonSubstring,StringComparison.OrdinalIgnoreCase),failure);
            }
            finally{copy.Delete(recursive:true);}
        }
        static string Digest(Vertex[] vertices)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(vertices.AsSpan())));
    }
}
