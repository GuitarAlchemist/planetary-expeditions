using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Procedural, fictional civilian monowheel. Dimensions are illustrative, not an engineered vehicle.</summary>
internal static class MonocyclePrototype
{
    public const string EnabledVariable="PLANETARY_MONOCYCLE";
    public const string CaptureVariable="PLANETARY_MONOCYCLE_CAPTURE";
    public const float TireMajorRadius=1.245f;
    public const float TireRadialRadius=.235f;
    public const float OuterRadius=TireMajorRadius+TireRadialRadius;
    public const float TireHalfWidth=.27f;
    public const float InnerRadius=TireMajorRadius-TireRadialRadius;
    public enum Material { Tread, Ceramic, Titanium, Canopy, DarkRail, Accent, Dust }
    public readonly record struct Optical(Vector3 Base,float Roughness,float Metal,float Emission);
    public static readonly Optical[] Optics=
    [
        new(new(.045f,.041f,.035f),.84f,0,0), // dark tread composite, not a terrestrial rubber claim
        new(new(.72f,.66f,.53f),.44f,0,0),  // warm ivory ceramic-painted pressure capsule
        new(new(.59f,.61f,.62f),.29f,1,0),  // satin metal rails/gyromount
        new(new(.025f,.18f,.22f),.15f,0,0), // opaque tinted glossy canopy proxy (not transmission)
        new(new(.095f,.11f,.12f),.58f,1,0), // dark anodized structural rail
        new(new(.18f,.68f,.82f),.35f,0,.20f), // civil position/indicator lights, no real light source
        new(new(.43f,.30f,.19f),.95f,0,0)   // illustrative dust grains
    ];
    // Numeric material palette single source; GLSL contains no unrelated source assets or lookups.
    internal static string PaletteGlsl => Palette(false);
    internal static string Palette(bool detailed,bool character=false)
    {
        var optics=character?CharacterOptics:detailed?DetailedOptics:Optics;
        return (character?"#define MONO_CHARACTER 1\n":"")+"const int MonoMaterialCount = "+optics.Length+";\nconst vec4 monoBaseRough[MonoMaterialCount] = vec4[]("+
        string.Join(",",optics.Select(m=>FormattableString.Invariant($"vec4({F(m.Base.X)}, {F(m.Base.Y)}, {F(m.Base.Z)}, {F(m.Roughness)})")))+
        ");\nconst vec2 monoMetalEmission[MonoMaterialCount] = vec2[]("+
        string.Join(",",optics.Select(m=>FormattableString.Invariant($"vec2({F(m.Metal)}, {F(m.Emission)})")))+
        ");\n";
    }
    public const string BlenderDetailsVariable="PLANETARY_MONOCYCLE_BLENDER_DETAILS";
    internal static readonly Optical[] DetailedOptics =
    [..Optics.Select((o,i)=>i==(int)Material.Ceramic?new Optical(new(.075f,.085f,.095f),.51f,0,0):o),
        new(new(.42f,.21f,.095f),.42f,1,0)];
    internal static readonly Optical[] CharacterOptics =
    [..DetailedOptics.Select((o,i)=>i==(int)Material.Tread?new Optical(new(.18f,.17f,.155f),.70f,1,0):o),
        new(new(1,.69f,.32f),.30f,0,.8f), // warm-white civil light, no actual light source
        new(new(.026f,.03f,.034f),.68f,0,0), // graphite armour
        new(new(.115f,.088f,.061f),.91f,0,0), // dry tread wear
        new(new(.80f,.77f,.70f),.40f,1,0), // exposed machined alloy
        new(new(.55f,.56f,.57f),.12f,1,0), // polished chrome, small fasteners
        new(new(.56f,.57f,.58f),.36f,1,0), // brushed steel bearing covers
        new(new(.042f,.046f,.05f),.37f,0,0), // visible carbon composite woven panel proxy
        new(new(.025f,.028f,.031f),.74f,0,0)]; // illustrative matte dark composite coating, not measured graphene
    // Existing monocycle vertex shader reads neither viewport nor rock tone gain.
    // In the character colour pass only, those three floats transport local world-up;
    // shared draw/shadow layout remains unchanged, and the original frame is restored.
    internal static Vector3 LocalWorldUp(Matrix4x4 motion)=>Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY,Matrix4x4.Transpose(motion)));
    // Blender exports explicit, bounded triangle soup. The original meshes remain exactly intact.
    internal static Meshes AddBlenderDetails(Meshes baseline,string path)
    {
        using var stream=File.OpenRead(path);using var reader=new BinaryReader(stream);
        var header=reader.ReadBytes(8);
        var character=header.SequenceEqual("MONOLOD3"u8.ToArray());
        var cruiser=character||header.SequenceEqual("MONOLOD2"u8.ToArray());
        if(!cruiser&&!header.SequenceEqual("MONOLOD1"u8.ToArray()))throw new InvalidDataException("Monocycle detail asset header.");
        Vertex[] ReadPart(float radiusMin,float radiusMax,float widthMax)
        {
            var count=reader.ReadInt32();if(count<=0||count>600000||count%3!=0)throw new InvalidDataException("Monocycle detail vertex count.");
            Vector3 ReadVector()=>new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            var rows=new Vertex[count];
            for(int i=0;i<count;i++)
            {
                var p=ReadVector();var n=ReadVector();var m=reader.ReadSingle();var r=MathF.Sqrt(p.Y*p.Y+p.Z*p.Z);
                if(!float.IsFinite(p.X)||!float.IsFinite(r)||r<radiusMin||r>radiusMax||MathF.Abs(p.X)>widthMax||!float.IsFinite(n.LengthSquared())||MathF.Abs(n.LengthSquared()-1)>1e-4f||!float.IsFinite(m)||m<0||m>=(character?CharacterOptics.Length:DetailedOptics.Length)||m!=(int)m)
                    throw new InvalidDataException("Monocycle detail outside fixed geometry/material envelope.");
                rows[i]=new(p,n,new(0,0,m));
            }
            for(int i=0;i<count;i+=3)
            {
                var a=rows[i];var b=rows[i+1];var c=rows[i+2];
                if(a.Color!=b.Color||b.Color!=c.Color||Vector3.Dot(Vector3.Cross(b.Position-a.Position,c.Position-a.Position),a.Normal+b.Normal+c.Normal)<=0)
                    throw new InvalidDataException("Monocycle detail winding/material discontinuity.");
            }
            return rows;
        }
        var wheel=ReadPart(InnerRadius,OuterRadius,.29f);var cabin=ReadPart(0,.95f,.67f);
        if(stream.Position!=stream.Length)throw new InvalidDataException("Monocycle detail trailing bytes.");
        return new([..baseline.Wheel,..wheel],cruiser?cabin:[..baseline.Cabin,..cabin],baseline.Dust,character?3:cruiser?2:1);
    }
    private static string F(float x)=>x.ToString("0.000000",CultureInfo.InvariantCulture);
    public sealed record Meshes(Vertex[] Wheel,Vertex[] Cabin,Vertex[] Dust,int DetailVersion=0);
    public static Meshes Build()
    {
        var wheel=new List<Vertex>(); var cabin=new List<Vertex>(); var dust=new List<Vertex>();
        // Tire and two narrow exposed side rails. True normals follow the elliptical tube.
        Ring(wheel,0,TireMajorRadius,TireRadialRadius,TireHalfWidth,Material.Tread,96,16);
        Ring(wheel,-.18f,1.14f,.04f,.045f,Material.Titanium,96,8);
        Ring(wheel,.18f,1.14f,.04f,.045f,Material.Titanium,96,8);
        // Rim accents sit on the sides, not beyond the contact radius.
        for(int i=0;i<24;i++)
        {
            float a=MathF.Tau*i/24; var tangent=new Vector3(0,-MathF.Sin(a),MathF.Cos(a));
            var radial=new Vector3(0,MathF.Cos(a),MathF.Sin(a));
            foreach(float side in new[]{-.239f,.239f})
            {
                // Short contrasting side-wall pads, aligned in the rolling plane.
                var center=new Vector3(side,0,0)+radial*1.30f;
                Box(wheel,center,new(.042f,.12f,.075f),Matrix4x4.CreateRotationX(a),i%6==0?Material.Accent:Material.DarkRail);
            }
        }
        // Cabin sits entirely inside the annular opening instead of rotating with the tire.
        // Rounded capsule with a curved panoramic, opaque-tinted glazing proxy on the front/top.
        Ellipsoid(cabin,new(0,.02f,.04f),new(.62f,.56f,.89f),(p)=>p.Y>.12f&&p.Z>-.38f?Material.Canopy:Material.Ceramic,32,20);
        Ellipsoid(cabin,new(0,-.32f,-.04f),new(.49f,.19f,.68f),_=>Material.DarkRail,24,12);
        // Paired independent supporting inner rails surrounding the passenger pod.
        Ring(cabin,-.43f,.89f,.037f,.033f,Material.Titanium,64,8);
        Ring(cabin,.43f,.89f,.037f,.033f,Material.Titanium,64,8);
        foreach(float side in new[]{-.45f,.45f})
        {
            // Side mounts, ceramic bumper and flush marker lamps identify a civil rover, not armament.
            Ellipsoid(cabin,new(side,.02f,0),new(.15f,.22f,.22f),_=>Material.DarkRail,16,10);
            Box(cabin,new(side,-.31f,.30f),new(.12f,.10f,.48f),Matrix4x4.Identity,Material.Titanium);
            Ellipsoid(cabin,new(side*.70f,.02f,.82f),new(.11f,.052f,.035f),_=>Material.Accent,12,8);
            Ellipsoid(cabin,new(side*.70f,.02f,-.79f),new(.09f,.045f,.035f),_=>Material.Accent,12,8);
        }
        // Sparse illustrative low dust grains in the tire's wake. They are a visual near-ground cue,
        // not a dust-fluid or ballistic simulation. Sampled placement is separately guarded by terrain.
        for(int i=0;i<16;i++)
        {
            float x=((i*7)%11-5)*.052f,z=-.18f-i*.045f;
            float size=.018f+(i%3)*.005f;
            Ellipsoid(dust,new(x,.033f+(i%4)*.010f,z),new(size,size*.50f,size),_=>Material.Dust,6,4);
        }
        return new([..wheel],[..cabin],[..dust]);
    }
    private static Vertex V(Vector3 p,Vector3 n,Material m)=>new(p,Vector3.Normalize(n),new(0,0,(float)m));
    private static void Quad(List<Vertex> mesh,Vertex a,Vertex b,Vertex c,Vertex d)
    {
        // Some coordinate parametrisations have reversed winding. Keep the actual triangle facing
        // the analytic outward normals (the renderer currently has no culling, but test it anyway).
        Triangle(mesh,a,b,c);Triangle(mesh,a,c,d);
    }
    private static void Triangle(List<Vertex> mesh,Vertex a,Vertex b,Vertex c)
    {
        var cross=Vector3.Cross(b.Position-a.Position,c.Position-a.Position);
        if(cross.LengthSquared()<1e-14f)return;
        if(Vector3.Dot(cross,a.Normal+b.Normal+c.Normal)<0)(b,c)=(c,b);
        mesh.Add(a);mesh.Add(b);mesh.Add(c);
    }
    private static void Ring(List<Vertex> mesh,float x,float major,float radial,float halfWidth,Material m,int count,int tube)
    {
        Vertex At(int i,int j)
        {
            float a=MathF.Tau*(i%count)/count,b=MathF.Tau*(j%tube)/tube;
            var outward=new Vector3(0,MathF.Cos(a),MathF.Sin(a));
            var p=new Vector3(x+halfWidth*MathF.Sin(b),0,0)+outward*(major+radial*MathF.Cos(b));
            return V(p,Vector3.UnitX*(MathF.Sin(b)/halfWidth)+outward*(MathF.Cos(b)/radial),m);
        }
        for(int i=0;i<count;i++)for(int j=0;j<tube;j++)Quad(mesh,At(i,j),At(i+1,j),At(i+1,j+1),At(i,j+1));
    }
    private static void Ellipsoid(List<Vertex> mesh,Vector3 center,Vector3 axes,Func<Vector3,Material> selector,int around,int latitude)
    {
        Vector3 Unit(int i,int j)
        {
            if(j==0)return -Vector3.UnitY;if(j==latitude)return Vector3.UnitY;
            float a=MathF.Tau*(i%around)/around,b=-MathF.PI/2+MathF.PI*j/latitude;
            return new(MathF.Cos(a)*MathF.Cos(b),MathF.Sin(b),MathF.Sin(a)*MathF.Cos(b));
        }
        Vertex At(Vector3 u,Material m)=>V(center+u*axes,u/axes,m);
        for(int j=0;j<latitude;j++)for(int i=0;i<around;i++)
        {
            var a=Unit(i,j);var b=Unit(i+1,j);var c=Unit(i+1,j+1);var d=Unit(i,j+1);
            var m=selector(center+(a+b+c+d)*.25f*axes);
            Quad(mesh,At(a,m),At(b,m),At(c,m),At(d,m));
        }
    }
    private static void Box(List<Vertex> mesh,Vector3 center,Vector3 size,Matrix4x4 rotation,Material m)
    {
        ReadOnlySpan<(Vector3 N,Vector3 U,Vector3 W)> faces=[(Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ),(-Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ),(Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ),(-Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ),(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY),(-Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY)];
        foreach(var(n,u,w)in faces)
        {
            Vertex Corner(float a,float b)=>V(center+Vector3.TransformNormal((n+u*a+w*b)*size*.5f,rotation),Vector3.TransformNormal(n,rotation),m);
            Quad(mesh,Corner(-1,-1),Corner(1,-1),Corner(1,1),Corner(-1,1));
        }
    }
}
