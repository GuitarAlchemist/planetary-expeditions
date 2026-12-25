using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>Observed native stereo in metres. The display is a perspective diagnostic, not a CAHVORE reprojection.</summary>
internal static class NativeReferenceCoupon
{
    private static XElement E(XElement t,string n)=>t.Descendants().First(e=>e.Name.LocalName==n);
    private static string V(XElement t,string n)=>E(t,n).Value;
    private static float N(string v)=>float.Parse(v,CultureInfo.InvariantCulture);
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    internal const float MaxEdgeMetres=.075f;
    internal const float MinViewCosine=.173648f;
    private static Vector3 Vec(XElement t,string n)
    {
        var a=E(t,n).Elements().Select(e=>N(e.Value)).ToArray();
        if(a.Length!=3||a.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("PDS vector");
        return new(a[0],a[1],a[2]);
    }
    internal sealed record Observation(string Id,string Frame,Vector3 Camera,float Baseline,int Col0,int Row0,int Cols,int Rows,Vector3[] SitePoints,Vector3[] Points,bool[] Seen,int Supported);
    internal static Observation ReadObservation(string folder)
    {
        var files=new[]{"xyr.xml","xyr.IMG","xyz.xml","xyz.IMG","nlm-rad.xml","nlm-rad.IMG","nrm-rad.xml","nrm-rad.IMG"};
        using var receipt=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"receipt.json")));
        var entries=receipt.RootElement.EnumerateArray().ToDictionary(e=>e.GetProperty("file"u8).GetString()!);
        foreach(var file in files)
        {
            if(!entries.TryGetValue(file,out var entry))throw new InvalidDataException($"missing receipt {file}");
            using var input=File.OpenRead(Path.Combine(folder,file));
            if(input.Length!=entry.GetProperty("bytes"u8).GetInt64()||input.Length<=0||input.Length>65_000_000||Convert.ToHexStringLower(SHA256.HashData(input))!=entry.GetProperty("sha256"u8).GetString())throw new InvalidDataException($"digest or size {file}");
        }
        XElement Label(string k)=>XElement.Load(Path.Combine(folder,k+".xml"));
        var xl=Label("xyr");var sl=Label("xyz");var l=Label("nlm-rad");var r=Label("nrm-rad");
        foreach(var (name,label) in new[]{("xyr",xl),("xyz",sl),("nlm-rad",l),("nrm-rad",r)})
        {
            var lidvid=V(label,"logical_identifier")+"::"+V(label,"version_id");
            foreach(var suffix in new[]{".xml",".IMG"})if(entries[name+suffix].GetProperty("id"u8).GetString()!=lidvid)
                throw new InvalidDataException("receipt product identity mismatch");
        }
        string Key(XElement t)=>V(t,"logical_identifier").Split(':').Last();
        var id=Key(xl);var lid=Key(l);
        if(!id.StartsWith("nlm_",StringComparison.Ordinal)||id.Replace("xyr","xyz")!=Key(sl)||id.Replace("xyr","rad")!=lid||lid.Replace("nlm_","nrm_")!=Key(r))throw new InvalidDataException("PDS acquisition mismatch");
        if(V(E(xl,"Derived_Product_Parameters"),"coordinate_space_frame_type")!="ROVER_NAV_FRAME"||!V(E(sl,"Derived_Product_Parameters"),"local_identifier_reference").StartsWith("SITE_FRAME_"))throw new InvalidDataException("PDS frames");
        var center=Vec(E(xl,"CAHVORE_Model"),"Vector_Center");
        var baseline=Vector3.Distance(center,Vec(E(r,"CAHVORE_Model"),"Vector_Center"));
        if(baseline is <.1f or >1f||Vector3.Distance(center,Vec(E(l,"CAHVORE_Model"),"Vector_Center"))>.0001f)throw new InvalidDataException("CAHVORE centre/baseline");
        var def=xl.Descendants().Where(e=>e.Name.LocalName=="Coordinate_Space_Definition").Single(e=>V(E(e,"Coordinate_Space_Present"),"coordinate_space_frame_type")=="ROVER_NAV_FRAME");
        var q=E(def,"Quaternion_Plus_Direction");
        if(V(q,"rotation_direction")!="Forward")throw new InvalidDataException("frame transform");
        var rawRotation=new Quaternion(N(V(q,"qsin1")),N(V(q,"qsin2")),N(V(q,"qsin3")),N(V(q,"qcos")));
        if(!float.IsFinite(rawRotation.LengthSquared())||rawRotation.LengthSquared() is <.99f or >1.01f)throw new InvalidDataException("non-unit frame rotation");
        var rot=Quaternion.Normalize(rawRotation);
        var origin=Vec(def,"Vector_Origin_Offset");var camera=Vector3.Transform(center,rot)+origin;
        if(!Finite(camera))throw new InvalidDataException("non-finite camera");
        (byte[] B,int Offset,int W,int H) Read(XElement t,string filename)
        {
            var a=E(t,"Array_3D_Image");var d=a.Descendants().Where(e=>e.Name.LocalName=="elements").Select(e=>int.Parse(e.Value,CultureInfo.InvariantCulture)).ToArray();
            var axes=a.Descendants().Where(e=>e.Name.LocalName=="axis_name").Select(e=>e.Value).ToArray();
            if(d.Length!=3||d[0]!=3||d[1] is <100 or >3000||d[2] is <100 or >3000||!axes.SequenceEqual(new[]{"Band","Line","Sample"})||V(a,"data_type")!="IEEE754MSBSingle"||N(V(a,"missing_constant"))!=0)throw new InvalidDataException("XYZ array");
            var offset=int.Parse(V(a,"offset"),CultureInfo.InvariantCulture);var b=File.ReadAllBytes(Path.Combine(folder,filename));
            if(offset<0||offset+12L*d[1]*d[2]>b.Length)throw new InvalidDataException("XYZ length");
            return(b,offset,d[2],d[1]);
        }
        var x=Read(xl,"xyr.IMG");var s=Read(sl,"xyz.IMG");
        if(x.W!=s.W||x.H!=s.H)throw new InvalidDataException("XYZ dimensions");
        Vector3 Point((byte[] B,int Offset,int W,int H) a,int row,int col)
        {
            var k=row*a.W+col;float F(int j)=>BinaryPrimitives.ReadSingleBigEndian(a.B.AsSpan(a.Offset+4*(k+j*a.W*a.H),4));
            return new(F(0),F(1),F(2));
        }
        var cols=x.W/2;var rows=x.H*45/100;var c0=x.W/4;var r0=x.H*45/100;
        if((long)cols*rows>1_500_000)throw new InvalidDataException("coupon budget");
        var points=new Vector3[cols*rows];var sitePoints=new Vector3[points.Length];var seen=new bool[points.Length];int supported=0;
        for(var row=0;row<rows;row++)for(var col=0;col<cols;col++)
        {
            var i=row*cols+col;var a=Point(x,row+r0,col+c0);var b=Point(s,row+r0,col+c0);
            if(!Finite(a)||!Finite(b)||a==Vector3.Zero||b==Vector3.Zero||Vector3.Distance(Vector3.Transform(a,rot)+origin,b)>.0002f)continue;
            var p=b-camera;var w=World(p.Y,p.X,-p.Z);var range=w.Length();if(!Finite(w)||!float.IsFinite(range)||range<1||range>18)continue;
            sitePoints[i]=b;points[i]=w;seen[i]=true;supported++;
        }
        return new(id,V(E(sl,"Derived_Product_Parameters"),"local_identifier_reference"),camera,baseline,c0,r0,cols,rows,sitePoints,points,seen,supported);
    }

    public static Stage Load(string folder)
    {
        var o=ReadObservation(folder);var (cols,rows,points,seen,supported)=(o.Cols,o.Rows,o.Points,o.Seen,o.Supported);
        var sum=Vector3.Zero;for(var i=0;i<points.Length;i++)if(seen[i])sum+=points[i];
        var mesh=new List<Vertex>();var colour=new Vector3(.40f,.28f,.20f);
        for(var row=0;row<rows-1;row++)for(var col=0;col<cols-1;col++){var a=row*cols+col;var b=a+1;var d=a+cols;var c=d+1;AddObservedTriangle(mesh,points,seen,a,b,c,colour);AddObservedTriangle(mesh,points,seen,a,c,d,colour);}
        if(supported<1000||mesh.Count<3000)throw new InvalidDataException("insufficient observed support");
        var target=sum/supported;var vertices=mesh.ToArray();
        Console.WriteLine($"NATIVE COUPON {o.Id}; CAHVORE source; illustrative perspective; SITE metres; baseline={o.Baseline:F6}; samples={supported}/{points.Length}; triangles={vertices.Length/3}; no fill, no geographic registration or measured colour");
        return new Stage("Planetary Expeditions - PDS observed coupon (illustrative camera and lights)",Vector3.Zero,target,40,target,12,_=>new StageMesh([..vertices]),FieldOfView:float.DegreesToRadians(42));
    }

    private static void AddObservedTriangle(List<Vertex> mesh,Vector3[] points,bool[] seen,int ia,int ib,int ic,Vector3 colour)
    {
        // Geometry and mask are paired, and no vertex is ever created from an unsupported sample.
        if(!(seen[ia]&&seen[ib]&&seen[ic]))return;
        var a=points[ia];var b=points[ib];var c=points[ic];
        if(!Finite(a)||!Finite(b)||!Finite(c))return;
        if(MathF.Max(Vector3.Distance(a,b),MathF.Max(Vector3.Distance(b,c),Vector3.Distance(c,a)))>MaxEdgeMetres)return;
        var n=Vector3.Cross(b-a,c-a);if(n.LengthSquared()<1e-12f)return;
        n=Vector3.Normalize(n);if(Vector3.Dot(n,-a)<0){(b,c)=(c,b);n=-n;}
        if(Vector3.Dot(n,Vector3.Normalize(-a))<MinViewCosine)return;
        mesh.Add(new(a,n,colour));mesh.Add(new(b,n,colour));mesh.Add(new(c,n,colour));
    }

    public static void Check()
    {
        Vector3[] p=[new(-.02f,0,-2),new(.02f,0,-2),new(0,.03f,-2)];
        bool[] seen=[true,true,true];var mesh=new List<Vertex>();
        AddObservedTriangle(mesh,p,seen,0,1,2,Vector3.One);
        if(mesh.Count!=3||!mesh.Select(v=>v.Position).ToHashSet().SetEquals(p))throw new InvalidDataException("positive triangle witness");
        for(var i=0;i<3;i++)
        {
            mesh.Clear();seen[i]=false;AddObservedTriangle(mesh,p,seen,0,1,2,Vector3.One);seen[i]=true;
            if(mesh.Count!=0)throw new InvalidDataException("unknown vertex admitted");
        }
        p[2]=new(0,.1f,-2);AddObservedTriangle(mesh,p,seen,0,1,2,Vector3.One);
        if(mesh.Count!=0)throw new InvalidDataException("long edge admitted");
        p[2]=new(float.NaN,0,-2);AddObservedTriangle(mesh,p,seen,0,1,2,Vector3.One);
        if(mesh.Count!=0)throw new InvalidDataException("invalid vertex admitted");
        Console.WriteLine("PASS native coupon positive, 3 missing-corner masks, long edge, non-finite vertex (CPU only)");
    }
}
