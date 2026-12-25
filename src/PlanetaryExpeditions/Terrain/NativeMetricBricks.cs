using System.Numerics;
using System.Buffers.Binary;
using System.Xml.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>Local-metre observed-surface coupons. NOT physical material or absolute registration.</summary>
internal static class NativeMetricBricks
{
    private const string ReceiptSha = "4d96903e08054a960585fda341fc5aecf071a95c057eab051623b9ca3c41f919";
    private const string Frame = "SITE_FRAME_4";
    private const int Grid = 10;
    private static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static readonly JsonSerializerOptions Json = new() { WriteIndented=true };
    private static void Save(string path,object data) => File.WriteAllText(path,JsonSerializer.Serialize(data,Json));
    private static bool Finite(Vector3 p) => float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    private static (int X,int Y) Cell(Vector3 p,float size) => ((int)Math.Floor(p.X/(double)size),(int)Math.Floor(p.Y/(double)size));
    private static bool SafeTriangle(Vector3 a,Vector3 b,Vector3 c,Vector3 camera,float edge)
    {
        if(!Finite(a)||!Finite(b)||!Finite(c)||Vector3.Distance(a,b)>edge||Vector3.Distance(b,c)>edge||Vector3.Distance(c,a)>edge)return false;
        var n=Vector3.Cross(b-a,c-a);
        if(n.LengthSquared()<1e-12f)return false;
        return MathF.Abs(Vector3.Dot(Vector3.Normalize(n),Vector3.Normalize(camera-a)))>=NativeReferenceCoupon.MinViewCosine;
    }
    private static bool Contains(Vector3 a,Vector3 b,Vector3 c,double x,double y)
    {
        static double Cross(Vector3 p,Vector3 q,double x,double y)=>(q.X-p.X)*(y-p.Y)-(q.Y-p.Y)*(x-p.X);
        var area=Cross(a,b,c.X,c.Y);
        if(Math.Abs(area)<1e-12)return false;
        var q=Cross(a,b,x,y);var r=Cross(b,c,x,y);var s=Cross(c,a,x,y);
        return area>0?q>=0&&r>=0&&s>=0:q<=0&&r<=0&&s<=0;
    }
    private sealed record Patch(int X,int Y,float Size,int Samples,int Faces,double Coverage,double MedianEdgeM,double MaxEdgeM,double SlopeMedianDeg,double ReliefM,double PointsPerM2, int[] NativeRect, int[] Indices,int[][] FacesLocal);
    private static Patch? Build(NativeReferenceCoupon.Observation o,(int X,int Y) key,float size,List<int> ids)
    {
        if(ids.Count<16)return null;
        var minX=ids.Min(i=>i%o.Cols);var maxX=ids.Max(i=>i%o.Cols);
        var minY=ids.Min(i=>i/o.Cols);var maxY=ids.Max(i=>i/o.Cols);
        if(minX==0||minY==0||maxX==o.Cols-1||maxY==o.Rows-1||maxX-minX<2||maxY-minY<2||(long)(maxX-minX+1)*(maxY-minY+1)>200000)return null;
        // Conservative: refuse every missing native observation in expanded bounding
        // rectangle, even if some might be unrelated to the actual tile.
        for(var row=minY-1;row<=maxY+1;row++)for(var col=minX-1;col<=maxX+1;col++)
            if(!o.Seen[row*o.Cols+col])return null;
        var map=new Dictionary<int,int>();for(var i=0;i<ids.Count;i++)map.Add(ids[i],i);
        var faces=new List<int[]>();var edges=new List<double>();var slopes=new List<double>();
        var occupied=new bool[Grid*Grid];var used=new HashSet<int>();
        var x0=key.X*(double)size;var y0=key.Y*(double)size;
        var limit=Math.Min(NativeReferenceCoupon.MaxEdgeMetres,size/3);
        void Add(int ia,int ib,int ic)
        {
            if(!map.TryGetValue(ia,out var a)||!map.TryGetValue(ib,out var b)||!map.TryGetValue(ic,out var c))return;
            var pa=o.SitePoints[ia];var pb=o.SitePoints[ib];var pc=o.SitePoints[ic];
            if(!SafeTriangle(pa,pb,pc,o.Camera,limit))return;
            faces.Add([a,b,c]);used.Add(a);used.Add(b);used.Add(c);
            edges.Add(Vector3.Distance(pa,pb));edges.Add(Vector3.Distance(pb,pc));edges.Add(Vector3.Distance(pc,pa));
            var n=Vector3.Normalize(Vector3.Cross(pb-pa,pc-pa));
            slopes.Add(Math.Acos(Math.Clamp(Math.Abs(n.Z),0,1))*180/Math.PI);
            for(var y=0;y<Grid;y++)for(var x=0;x<Grid;x++)
                if(!occupied[y*Grid+x]&&Contains(pa,pb,pc,x0+(x+.5)*size/Grid,y0+(y+.5)*size/Grid))occupied[y*Grid+x]=true;
        }
        for(var row=minY;row<maxY;row++)for(var col=minX;col<maxX;col++)
        {
            var a=row*o.Cols+col;var b=a+1;var d=a+o.Cols;var c=d+1;
            Add(a,b,c);Add(a,c,d);
        }
        // No isolated points and no unsupported raster probes can be promoted.
        var occupancy=occupied.Count(v=>v)/(double)occupied.Length;
        if(occupancy<.90||used.Count!=ids.Count||faces.Count==0)return null;
        var min=ids.Min(i=>o.SitePoints[i].Z);var max=ids.Max(i=>o.SitePoints[i].Z);
        edges.Sort();slopes.Sort();
        return new(key.X,key.Y,size,ids.Count,faces.Count,occupancy,edges[edges.Count/2],edges[^1],slopes[slopes.Count/2],max-min,ids.Count/(double)(size*size),
            [o.Col0+minX,o.Row0+minY,maxX-minX+1,maxY-minY+1],ids.ToArray(),faces.ToArray());
    }
    public static void Export(string source,string output)
    {
        if(Directory.Exists(output)||File.Exists(output))throw new InvalidDataException("new output directory required");
        if(Digest(Path.Combine(source,"receipt.json"))!=ReceiptSha)throw new InvalidDataException("untrusted source receipt");
        var o=NativeReferenceCoupon.ReadObservation(source);
        if(o.Frame!=Frame||o.Id!="nlm_0091_0675027409_621xyr_n0040136trav12014_0a01llj")throw new InvalidDataException("frame/acquisition mismatch");
        Directory.CreateDirectory(output);
        var inventory=new List<object>();
        foreach(var size in new[]{.05f,.10f,.20f,.50f})
        {
            var groups=new Dictionary<(int X,int Y),List<int>>();
            for(var i=0;i<o.Seen.Length;i++)if(o.Seen[i])
            {
                var k=Cell(o.SitePoints[i],size);
                if(!groups.TryGetValue(k,out var list))groups[k]=list=[];
                list.Add(i);
            }
            var accepted=0;var tested=0;var entries=new List<object>();
            // Deterministic nearest-first from camera, then exact tile order.
            foreach(var row in groups.OrderBy(k=>Math.Pow((k.Key.X+.5)*size-o.Camera.X,2)+Math.Pow((k.Key.Y+.5)*size-o.Camera.Y,2)).ThenBy(k=>k.Key.X).ThenBy(k=>k.Key.Y))
            {
                if(accepted>=2||tested>=3000)break;
                tested++;
                var p=Build(o,row.Key,size,row.Value);
                if(p is null)continue;
                var name=$"metric-{(int)Math.Round(size*100):D2}cm-{accepted}.json";
                var path=Path.Combine(output,name);
                var positions=p.Indices.Select(i=>new[]{o.SitePoints[i].X,o.SitePoints[i].Y,o.SitePoints[i].Z}).ToArray();
                var pixels=p.Indices.Select(i=>new[]{o.Col0+i%o.Cols,o.Row0+i/o.Cols}).ToArray();
                Save(path,new { schema=1, source_receipt_sha256=ReceiptSha, body="Mars", frame=Frame, units="m", xyz_basis="site North East Down", acquisition=o.Id, p.Size, p.X,p.Y,p.Samples,p.Faces,p.Coverage,p.MedianEdgeM,p.MaxEdgeM,p.SlopeMedianDeg,p.ReliefM,p.PointsPerM2,p.NativeRect, native_pixels=pixels, positions, faces=p.FacesLocal,
                    qualification="LOCAL_OBSERVED_GEOMETRY_ONLY", absolute_registration="NOT_MEASURED", material="NOT_MEASURED", transfer="HOLD", source_mask="native companion XYZ/XYR support", coverage_method="100 fixed XY centre probes in union of accepted native triangles (sampled occupancy, not exact continuous area)" });
                entries.Add(new {file=name,sha256=Digest(path),p.Samples,p.Faces,p.Coverage,p.MedianEdgeM,p.MaxEdgeM,p.ReliefM,p.SlopeMedianDeg,p.PointsPerM2,p.NativeRect});
                accepted++;
            }
            inventory.Add(new {size_m=size,groups=groups.Count,tested,accepted,bricks=entries});
        }
        Save(Path.Combine(output,"metric-bricks-report.json"),new {schema=1,source_receipt_sha256=ReceiptSha,body="Mars",frame=Frame,units="m",source_acquisition=o.Id,camera_site_m=new[]{o.Camera.X,o.Camera.Y,o.Camera.Z},baseline_m=o.Baseline,support_samples=o.Supported,crop_pixels=o.Seen.Length,levels=inventory,physical_transfer="HOLD",stereo="native companion products, independent reprojection NOT_MEASURED",coverage="sampled local tile support; mission coverage UNKNOWN"});
        Console.WriteLine("Local observed metric brick witness, transfer remains HOLD; see metric-bricks-report.json");
    }
    // Independent consumer: rebuild vertex positions straight from the source
    // IMG byte offsets; no dependency on ReadObservation or Build.
    public static void Verify(string source,string output)
    {
        if(Digest(Path.Combine(source,"receipt.json"))!=ReceiptSha)throw new InvalidDataException("untrusted source receipt");
        using var receipt=JsonDocument.Parse(File.ReadAllText(Path.Combine(source,"receipt.json")));
        foreach(var row in receipt.RootElement.EnumerateArray())
        {
            var file=row.GetProperty("file"u8).GetString()!;
            if(Digest(Path.Combine(source,file))!=row.GetProperty("sha256"u8).GetString())throw new InvalidDataException("source tamper");
        }
        var label=XElement.Load(Path.Combine(source,"xyz.xml"));
        var array=label.Descendants().Single(e=>e.Name.LocalName=="Array_3D_Image");
        var offset=int.Parse(array.Descendants().First(e=>e.Name.LocalName=="offset").Value,System.Globalization.CultureInfo.InvariantCulture);
        var shape=array.Descendants().Where(e=>e.Name.LocalName=="elements").Select(e=>int.Parse(e.Value)).ToArray();
        var image=File.ReadAllBytes(Path.Combine(source,"xyz.IMG"));
        var width=shape[2];var height=shape[1];
        using var report=JsonDocument.Parse(File.ReadAllText(Path.Combine(output,"metric-bricks-report.json")));
        var total=0;var vertexCount=0;var faceCount=0;
        foreach(var level in report.RootElement.GetProperty("levels"u8).EnumerateArray())
        foreach(var entry in level.GetProperty("bricks"u8).EnumerateArray())
        {
            var file=entry.GetProperty("file"u8).GetString()!;
            if(Path.GetFileName(file)!=file||Digest(Path.Combine(output,file))!=entry.GetProperty("sha256"u8).GetString())throw new InvalidDataException("brick digest");
            using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(output,file)));
            var p=doc.RootElement;
            if(p.GetProperty("source_receipt_sha256"u8).GetString()!=ReceiptSha||p.GetProperty("frame"u8).GetString()!=Frame||p.GetProperty("units"u8).GetString()!="m")throw new InvalidDataException("brick provenance");
            var size=p.GetProperty("Size"u8).GetSingle();
            if(size!=level.GetProperty("size_m"u8).GetSingle())throw new InvalidDataException("brick scale");
            var x0=p.GetProperty("X"u8).GetInt32()*(double)size;var y0=p.GetProperty("Y"u8).GetInt32()*(double)size;
            var pixels=p.GetProperty("native_pixels"u8).EnumerateArray().Select(a=>a.EnumerateArray().Select(v=>v.GetInt32()).ToArray()).ToArray();
            var positions=p.GetProperty("positions"u8).EnumerateArray().Select(a=>a.EnumerateArray().Select(v=>v.GetSingle()).ToArray()).ToArray();
            if(pixels.Length!=positions.Length||pixels.Length!=p.GetProperty("Samples"u8).GetInt32())throw new InvalidDataException("vertex count");
            var seen=new HashSet<int>();
            for(var i=0;i<pixels.Length;i++)
            {
                var px=pixels[i];var v=positions[i];
                if(px.Length!=2||v.Length!=3||px[0]<0||px[0]>=width||px[1]<0||px[1]>=height)throw new InvalidDataException("pixel bounds");
                var k=px[1]*width+px[0];
                if(!seen.Add(k)||v.All(c=>c==0)||v.Any(c=>!float.IsFinite(c)))throw new InvalidDataException("invalid observed vertex");
                for(var channel=0;channel<3;channel++)
                {
                    var raw=BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(offset+4*(channel*height*width+k),4));
                    if(raw!=BitConverter.SingleToInt32Bits(v[channel]))throw new InvalidDataException("reconstructed vertex differs from native XYZ");
                }
                if(v[0]<x0||v[0]>=x0+size||v[1]<y0||v[1]>=y0+size)throw new InvalidDataException("metric tile bounds");
            }
            var faces=p.GetProperty("faces"u8).EnumerateArray().Select(a=>a.EnumerateArray().Select(v=>v.GetInt32()).ToArray()).ToArray();
            if(faces.Length!=p.GetProperty("Faces"u8).GetInt32())throw new InvalidDataException("face count");
            foreach(var f in faces)
            {
                if(f.Length!=3||f.Distinct().Count()!=3||f.Any(i=>i<0||i>=positions.Length))throw new InvalidDataException("face index");
                for(var i=0;i<3;i++)
                {
                    var j=(i+1)%3;var a=pixels[f[i]];var b=pixels[f[j]];
                    if(Math.Abs(a[0]-b[0])>1||Math.Abs(a[1]-b[1])>1)throw new InvalidDataException("non-native adjacency");
                    var va=positions[f[i]];var vb=positions[f[j]];
                    var d2=Enumerable.Range(0,3).Sum(k=>Math.Pow((double)va[k]-vb[k],2));
                    if(Math.Sqrt(d2)>Math.Min(.075,size/3)+1e-7)throw new InvalidDataException("long edge");
                }
            }
            // Independent barycentric solver and raster-probe union.
            var count=0;
            for(var y=0;y<Grid;y++)for(var x=0;x<Grid;x++)
            {
                var u=x0+(x+.5)*size/Grid;var v=y0+(y+.5)*size/Grid;
                if(faces.Any(f=>{
                    var a=positions[f[0]];var b=positions[f[1]];var c=positions[f[2]];
                    var bx=(double)b[0]-a[0];var by=(double)b[1]-a[1];var cx=(double)c[0]-a[0];var cy=(double)c[1]-a[1];
                    var det=bx*cy-by*cx;if(Math.Abs(det)<1e-12)return false;
                    var q=((u-a[0])*cy-(v-a[1])*cx)/det;var r=(bx*(v-a[1])-by*(u-a[0]))/det;
                    return q>=0&&r>=0&&q+r<=1;
                }))count++;
            }
            if(count<90||count/(double)(Grid*Grid)!=p.GetProperty("Coverage"u8).GetDouble())throw new InvalidDataException("coverage differs from independent oracle");
            total++;vertexCount+=positions.Length;faceCount+=faces.Length;
        }
        if(total==0)throw new InvalidDataException("no bricks to verify");
        Console.WriteLine($"PASS independent export reconstruction: {total} bricks, {vertexCount} exact native XYZ vertices, {faceCount} native adjacent faces, independent occupancy");
    }
    public static void Check()
    {
        // Independent elementary triangle/coverage oracles; no-data and long edge rejection.
        var a=new Vector3(0,0,0);var b=new Vector3(.01f,0,0);var c=new Vector3(0,.01f,0);
        var camera=new Vector3(0,0,-2);
        if(!SafeTriangle(a,b,c,camera,.02f)||SafeTriangle(a,b,new(0,.1f,0),camera,.02f)||SafeTriangle(a,b,c,new(2,0,0),.02f)||SafeTriangle(a,b,new(float.NaN,0,0),camera,.02f))throw new InvalidDataException("triangle safety");
        if(!Contains(a,b,c,.002,.002)||Contains(a,b,c,.009,.009)||Contains(a,b,new Vector3(.02f,0,0),.002,0))throw new InvalidDataException("triangle coverage");
        // 15x15 native regular surface, tile occupies central ten by ten pixels.
        const int width=18;var pts=new Vector3[width*width];var seen=new bool[pts.Length];
        for(var y=0;y<width;y++)for(var x=0;x<width;x++){pts[y*width+x]=new((x-3.6f)*.004f,(y-3.6f)*.004f,0);seen[y*width+x]=true;}
        var obs=new NativeReferenceCoupon.Observation("synthetic",Frame,camera,.4f,0,0,width,width,pts,pts,seen,pts.Length);
        var ids=Enumerable.Range(0,pts.Length).Where(i=>Cell(pts[i],.05f)==(0,0)).ToList();
        var patch=Build(obs,(0,0),.05f,ids);
        if(patch is null||patch.Coverage<.9||patch.Samples!=ids.Count)throw new InvalidDataException("positive patch");
        seen[ids[ids.Count/2]]=false;
        if(Build(obs,(0,0),.05f,ids)!=null)throw new InvalidDataException("no-data mutation admitted");
        seen[ids[ids.Count/2]]=true;
        pts[ids[ids.Count/2]].Z=.10f;
        if(Build(obs,(0,0),.05f,ids)!=null)throw new InvalidDataException("discontinuity mutation admitted");
        Console.WriteLine("PASS metric patch: observed support, triangle/incidence, coverage, no-data and long-edge controls");
    }
}
