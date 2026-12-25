using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

/// <summary>Optional chart-only hillshade from the original pinned USGS CTX DTM,
/// not the blended/curvature-corrected distant scene mesh or a navigation surface.</summary>
internal sealed class MarsTopography
{
    public const string Variable="PLANETARY_LOCATION_TOPOGRAPHY";
    public const string SourceSha="16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b";
    public const string SourceDoi="10.5066/P906QQT8";
    // One verified GeoTIFF release: north-west pixel-area tie, uncompressed little-endian
    // float32 rows contiguous from byte 9779. The complete-file hash guards this layout.
    private const int Columns=1596,Rows=1512,RasterOffset=9779,FileSize=9662387;
    private const double PixelMetres=20,CornerE=4573663.250853,CornerN=1109693.140188;
    internal const float NoData=-3.40282265508890445e+38f;
    private readonly float[] elevations;
    private MarsReferenceMap.Projection? cachedProjection;
    private Vertex[] cachedMesh=[];
    internal int ContourInterval { get; private set; }
    internal bool HasContours=>ContourInterval>0;
    private MarsTopography(float[] values)=>elevations=values;
    internal (int Count,int Missing,float Min,float Max) Statistics()
    {
        int missing=0;float min=float.PositiveInfinity,max=float.NegativeInfinity;
        foreach(var z in elevations)
        {
            if(!float.IsFinite(z)||z==NoData){missing++;continue;}
            min=Math.Min(min,z);max=Math.Max(max,z);
        }
        return (elevations.Length,missing,min,max);
    }

    internal static MarsTopography Load(string path)
    {
        if(new FileInfo(path).Length!=FileSize || !BitConverter.IsLittleEndian)
            throw new InvalidDataException("Not the pinned CTX mosaic layout.");
        var bytes=File.ReadAllBytes(path);
        if(Convert.ToHexStringLower(SHA256.HashData(bytes))!=SourceSha)
            throw new InvalidDataException("CTX mosaic hash mismatch.");
        var values=new float[Columns*Rows];
        for(int i=0;i<values.Length;i++)
            values[i]=BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(RasterOffset+4*i,4));
        return new(values);
    }

    internal static MarsTopography? FromEnvironment()
    {
        var path=Environment.GetEnvironmentVariable(Variable);
        if(string.IsNullOrWhiteSpace(path))return null;
        try
        {
            var relief=Load(path);
            Console.WriteLine($"LOCATION TOPOGRAPHY: USGS CTX DOI {SourceDoi}; chart only, SHA256 {SourceSha}.");
            return relief;
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.WriteLine($"LOCATION TOPOGRAPHY: rejected ({ex.Message}); schematic reference chart retained.");
            return null;
        }
    }

    public float? Elevation(MarsLocation location)
    {
        if(!double.IsFinite(location.Latitude)||!double.IsFinite(location.Longitude)||Math.Abs(location.Latitude)>90)return null;
        // Equatorial spherical projection of this source (not Earth metres / local terrain EN).
        var e=location.Longitude*Math.PI/180*MarsLocation.Radius;
        var n=location.Latitude*Math.PI/180*MarsLocation.Radius;
        return Bilinear(elevations,Columns,Rows,(e-CornerE)/PixelMetres-.5,(CornerN-n)/PixelMetres-.5);
    }

    internal static float? Bilinear(float[] values,int columns,int rows,double column,double row)
    {
        if(!double.IsFinite(column)||!double.IsFinite(row)||column<0||row<0||column>=columns-1||row>=rows-1)return null;
        var i=(int)Math.Floor(column);var j=(int)Math.Floor(row);
        var k=j*columns+i;
        float a=values[k],b=values[k+1],c=values[k+columns],d=values[k+columns+1];
        if(!Valid(a)||!Valid(b)||!Valid(c)||!Valid(d))return null;
        var u=column-i;var v=row-j;
        return (float)((1-v)*((1-u)*a+u*b)+v*((1-u)*c+u*d));
        static bool Valid(float z)=>float.IsFinite(z)&&z!=NoData;
    }

    private Vector3? Color(MarsLocation point,float h)
    {
        var e=Elevation(point.Offset(PixelMetres,0));var w=Elevation(point.Offset(-PixelMetres,0));
        var n=Elevation(point.Offset(0,PixelMetres));var s=Elevation(point.Offset(0,-PixelMetres));
        if(e is not {} east||w is not {} west||n is not {} north||s is not {} south)return null;
        var normal=Vector3.Normalize(new((west-east)/40,(south-north)/40,1));
        // Cartographic northwest illumination, not claimed NASA exposure or scene sun.
        var light=Vector3.Normalize(new(-.75f,.65f,.40f));
        var shade=.30f+1.15f*Math.Clamp(Vector3.Dot(normal,light),0,1);
        var height=Math.Clamp((h+2600)/650,0,1);
        var baseColor=Vector3.Lerp(new(.10f,.067f,.042f),new(.35f,.24f,.134f),height);
        return baseColor*shade;
    }

    private readonly record struct Node(Vertex Vertex,float Height);
    internal Vertex[] Mesh(MarsReferenceMap.Projection chart)
    {
        if(cachedProjection==chart)return cachedMesh;
        // Fixed bounded triangulation of the measured grid, independent of viewport/DPI.
        // Vertex colours are interpolated for a softer map background than raster blocks.
        const int cellsX=72,cellsY=34;
        var nodes=new Node?[(cellsX+1)*(cellsY+1)];
        var map=chart.Map;
        for(int j=0;j<=cellsY;j++)
            for(int i=0;i<=cellsX;i++)
            {
                Vector2 p=new(map.X+map.Width*i/(float)cellsX,map.Y+map.Height*j/(float)cellsY);
                var location=chart.LocationAt(p);
                if(Elevation(location) is {} z&&Color(location,z) is {} color)
                    nodes[j*(cellsX+1)+i]=new(new Vertex(new(p,0),Vector3.Zero,color),z);
            }
        var mesh=new List<Vertex>(cellsX*cellsY*6);
        var contours=new List<Vertex>();
        for(int j=0;j<cellsY;j++)
            for(int i=0;i<cellsX;i++)
            {
                var k=j*(cellsX+1)+i;
                // Never bridge unknown corners. The underlying solid field shows any absent support.
                if(nodes[k] is {} a&&nodes[k+1] is {} b&&nodes[k+cellsX+1] is {} d&&nodes[k+cellsX+2] is {} c)
                {
                    Geometry.AddQuad(mesh,a.Vertex,b.Vertex,c.Vertex,d.Vertex);

                }
            }
        // At most 3,000 vertices for contours. Increase the whole interval
        // rather than cutting some curves at arbitrary points.
        ContourInterval=0;
        foreach(var interval in new[]{100,200,400})
        {
            contours.Clear();
            for(int j=0;j<cellsY;j++)
                for(int i=0;i<cellsX;i++)
                {
                    var k=j*(cellsX+1)+i;
                    if(nodes[k] is {} a&&nodes[k+1] is {} b&&nodes[k+cellsX+1] is {} d&&nodes[k+cellsX+2] is {} c)
                    {Contour(a,b,c,interval);Contour(a,c,d,interval);}
                }
            if(contours.Count is >0 and <=3000)
            {
                ContourInterval=interval;
                mesh.InsertRange(0,contours);
                break;
            }
        }
        cachedProjection=chart;
        return cachedMesh=[..mesh];

        void Contour(Node a,Node b,Node c,int interval)
        {
            // Metres of actual CTX elevation, not depth or latitude.
            float min=Math.Min(a.Height,Math.Min(b.Height,c.Height)),max=Math.Max(a.Height,Math.Max(b.Height,c.Height));
            for(float level=MathF.Ceiling(min/interval)*interval;level<=max;level+=interval)
            {
                Vector2? first=null,second=null;
                Edge(a,b);Edge(b,c);Edge(c,a);
                if(first is not {} p||second is not {} q||Vector2.DistanceSquared(p,q)<.01f)continue;
                var d=Vector2.Normalize(q-p);var n=new Vector2(-d.Y,d.X)*.62f;
                Vector2 Clip(Vector2 v)=>Vector2.Clamp(v,new(map.X,map.Y),new(map.X+map.Width,map.Y+map.Height));
                Vertex V(Vector2 v)=>new(new(Clip(v),0),Vector3.Zero,new(.055f,.034f,.018f));
                Geometry.AddQuad(contours,V(p+n),V(q+n),V(q-n),V(p-n));

                void Edge(Node u,Node v)
                {
                    if((u.Height<level)==(v.Height<level))return;
                    var pos=Vector3.Lerp(u.Vertex.Position,v.Vertex.Position,(level-u.Height)/(v.Height-u.Height));
                    var xy=new Vector2(pos.X,pos.Y);
                    if(first is null)first=xy;else second=xy;
                }
            }
        }
    }
}
