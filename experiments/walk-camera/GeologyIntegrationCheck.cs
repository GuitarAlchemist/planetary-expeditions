using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class GeologyIntegrationCheck
{
    internal static void Run(Action<string,bool,string> check,string path,string? neighbor)
    {
        bool Good(bool terrain=true,bool incompatible=false,bool relief=true,bool assets=true,string view="drone", bool text=true,string? look="1",bool ray=false,bool moonCapture=false) =>
            GeologyPocketMaterial.Conflict(terrain,incompatible,relief,assets,view,text,look,ray,moonCapture) is null;
        check("geology context exact live beauty mode",Good()&&Good(view:"pair")&&!Good(terrain:false)&&!Good(incompatible:true)&&!Good(relief:false)&&!Good(assets:false)&&!Good(view:"material")&&!Good(text:false)&&!Good(look:"mask")&&!Good(look:"ids")&&!Good(ray:true)&&!Good(moonCapture:true),"no other stage, material probe, missing pipeline or geometry diagnostic admitted");

        static (List<Vertex> Mesh,List<GeologyPockets.Stone> Stones) Build(Func<float,float,float?> h,int? change=null)
        {
            var m=new List<Vertex>();return(m,GeologyPockets.Append(m,h,changePocket:change,alternateSeed:918274));
        }
        static float? Flat(float x,float y)=>.03f*x-.02f*y;
        var a=Build(Flat);var b=Build(Flat);var c=Build(Flat,0);
        check("geology deterministic exact geometry",a.Mesh.SequenceEqual(b.Mesh)&&a.Stones.SequenceEqual(b.Stones),$"{a.Stones.Count} synthetic stones");
        check("geology isolated seed stream",a.Stones.Where(s=>s.Pocket!=0).All(s=>c.Stones.Any(t=>t.Pocket==s.Pocket&&t.Slot==s.Slot&&t.Center==s.Center&&a.Mesh.Skip(s.First).Take(s.Count).SequenceEqual(c.Mesh.Skip(t.First).Take(t.Count))))&&!a.Mesh.SequenceEqual(c.Mesh),"only modified pocket changes");
        var holes=Build((x,y)=>x>0?null:Flat(x,y));var steep=Build((x,y)=>x*.4f);
        check("geology support and slope exclusion",holes.Stones.Count>0&&holes.Stones.All(s=>s.Center.X+s.Radius<0)&&steep.Stones.Count==0,$"{holes.Stones.Count} known half; no .4 grade stones");
        bool Refuses(Action f){try{f();return false;}catch(InvalidDataException){return true;}}
        check("geology rejects legacy annulus overlap",Refuses(()=>GeologyPocketMaterial.CheckLegacy([new(new(33,0,0),Vector3.UnitY,Vector3.One)])),"existing whole triangle cannot cross the reserved disk");
        var sample=a.Stones[0];var tainted=a.Mesh.ToArray();tainted[sample.First]=tainted[sample.First] with {Color=PebbleLayout.GroundColor};
        check("geology rejects ground-colored stone face",Refuses(()=>GeologyPocketMaterial.CheckPocket(tainted,sample.First,sample.Count,sample.Center,sample.Radius)),"material partition exact");

        var tile=TerrainTile.Load(path);var stage=tile.GroundLevelStage();
        if(neighbor is not null){tile=tile.JoinedTo(TerrainTile.Load(neighbor));stage=tile.Extend(stage);}
        // Independent native primary HiRISE triangle oracle (all pockets are inside this tile).
        using var doc=JsonDocument.Parse(File.ReadAllText(path));var d=doc.RootElement;var f=d.GetProperty("localFrame");
        var east=f.GetProperty("firstPixelEast").GetDouble();var north=f.GetProperty("firstPixelNorth").GetDouble();
        var dx=f.GetProperty("eastPerColumn").GetDouble();var dy=f.GetProperty("northPerRow").GetDouble();
        var cols=d.GetProperty("columns").GetInt32();var rows=d.GetProperty("rows").GetInt32();
        var anchor=d.GetProperty("anchor").GetProperty("elevationMeters").GetSingle();var noData=d.GetProperty("noData").GetSingle();
        var raw=File.ReadAllBytes(Path.ChangeExtension(path,".f32"));
        float? Under(float x,float y)
        {
            var u=(x-east)/dx;var v=(y-north)/dy;var col=(int)Math.Floor(u);var row=(int)Math.Floor(v);
            if(col<0||row<0||col>=cols-1||row>=rows-1)return null;
            float S(int i,int j)=>BitConverter.ToSingle(raw,4*(j*cols+i));
            var h0=S(col,row);var h1=S(col+1,row);var h2=S(col+1,row+1);var h3=S(col,row+1);
            if(new[]{h0,h1,h2,h3}.Contains(noData))return null;
            var (s,t)=(u-col,v-row);
            return (float)(s>=t?(1-s)*(h0-anchor)+(s-t)*(h1-anchor)+t*(h2-anchor):
                (1-t)*(h0-anchor)+s*(h2-anchor)+(t-s)*(h3-anchor));
        }
        var real=Build(tile.DrawnHeight);bool support=true,spacing=true,shape=true;
        for(var i=0;i<real.Stones.Count;i++)
        {
            var s=real.Stones[i];spacing&=s.Center.Length()-s.Radius>=32&&s.Center.Length()+s.Radius<=80&&MathF.Abs(s.Center.X)-s.Radius>=3&&MathF.Abs(s.Center.Y)-s.Radius>=3&&real.Stones.Skip(i+1).All(t=>Vector2.Distance(s.Center,t.Center)>=s.Radius+t.Radius+.12f);
            shape&=s.Count==63&&s.Height>0&&s.Height<=(s.Slab?.09f:.15f);
            foreach(var vert in real.Mesh.Skip(s.First).Take(s.Count))
            {
                var en=new Vector2(vert.Position.X,-vert.Position.Z);var h=Under(en.X,en.Y);
                support&=h is {} z&&float.IsFinite(vert.Position.Y)&&Vector2.Distance(en,s.Center)<=s.Radius+.0001f&&
                    (MathF.Abs(vert.Position.Y-z+.08f)<.001f||vert.Position.Y-z>=0&&vert.Position.Y-z<=s.Height+.001f);
            }
        }
        check("native independent terrain triangle oracle",support,$"{real.Mesh.Count} vertices sampled from source bytes");
        check("native 12 pockets, corridors, shape and budget",spacing&&shape&&real.Stones.Count>=100&&real.Stones.Count<=250&&real.Mesh.Count/3<=5250&&real.Stones.Select(s=>s.Pocket).Distinct().Count()==12&&real.Stones.Any(s=>s.Slab)&&real.Stones.Any(s=>!s.Slab),$"{real.Stones.Count} stones ({real.Stones.Count(s=>s.Slab)} slabs / {real.Stones.Count(s=>!s.Slab)} cobbles), {real.Mesh.Count/3} triangles");
        var previous=Environment.GetEnvironmentVariable(GeologyPockets.Variable);
        try
        {
            var marker=new LandingMarker(0,0);
            var routePoints=Enumerable.Range(0,2000).Select(i=>Vector2.Lerp(new(-129.27336f,20.685272f),new(79f,-48.6f),i/1999f)).ToArray();
            float?[] Contacts()=>routePoints.Select(p=>stage.Ground!(p.X,p.Y)).ToArray();
            Environment.SetEnvironmentVariable(GeologyPockets.Variable,null);
            var off=stage.BuildMesh(marker);var offContacts=Contacts();
            Environment.SetEnvironmentVariable(GeologyPockets.Variable,"1");
            var on=stage.BuildMesh(marker);var onContacts=Contacts();
            Environment.SetEnvironmentVariable(GeologyPockets.Variable,null);
            var replay=stage.BuildMesh(marker);
            check("production OFF replay exact",off.Vertices.SequenceEqual(replay.Vertices),$"{off.Vertices.Length} vertices");
            // Existing actual production mesh can contain screen labels; exact removal of ONLY the insert restores all vertices.
            int pos=Array.IndexOf(on.Vertices.ToArray(),real.Mesh[0]);var delta=real.Mesh.Count;
            check("production ON is exact additive insertion",pos>=0&&on.Vertices.Length-off.Vertices.Length==delta&&on.Vertices.Skip(pos).Take(delta).SequenceEqual(real.Mesh)&&on.Vertices.Take(pos).Concat(on.Vertices.Skip(pos+delta)).SequenceEqual(off.Vertices),$"index {pos}; delta {delta}");
            var old=off.Vertices.Skip(tile.GroundVertices).Where(v=>v.Normal!=Vector3.Zero).Select(v=>new Vector2(v.Position.X,v.Position.Z).Length()).DefaultIfEmpty(0).Max();
            check("legacy all coarse and finer outside pocket annulus",old<32,$"maximum legacy non-ground radius {old:F3}m");
            if(off.Lod is {} l && on.Lod is {} m)
                check("production existing LOD semantics unchanged",m.CoarseCount==l.CoarseCount+delta&&m.FixedLevel==l.FixedLevel&&m.Stones.Length==l.Stones.Length&&m.Stones.Zip(l.Stones).All(p=>p.First.Place==p.Second.Place&&p.First.Width==p.Second.Width&&p.First.Coarse==p.Second.Coarse&&p.First.CloseProxy==p.Second.CloseProxy&&p.First.Finer.Zip(p.Second.Finer).All(q=>q.First.First==q.Second.First+delta&&q.First.Count==q.Second.Count)&&p.First.Finer.Length==p.Second.Finer.Length),$"{l.Stones.Length} original LOD stones, all fine offsets shift by insert only");
            else check("production existing optional LOD retained",off.Lod is null&&on.Lod is null,"both absent");
            check("2000 route contacts unchanged",offContacts.SequenceEqual(onContacts)&&offContacts.All(h=>h is not null),"visual-only geometry; native ground unchanged");
            string Digest(StageMesh m)=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(m.Vertices.AsSpan())));
            Console.WriteLine($"GEOMETRY SHA256 OFF {Digest(off)} ON {Digest(on)}");
        }
        finally{Environment.SetEnvironmentVariable(GeologyPockets.Variable,previous);}
    }
}
