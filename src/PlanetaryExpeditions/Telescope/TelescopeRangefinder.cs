using System.Globalization;
using System.Numerics;
namespace PlanetaryExpeditions;

/// <summary>Virtual terrain observation aid. No optical hardware, no physical measurement or combat functionality.
/// Ground returns an estimate from loaded virtual height samples, not a complete scene intersection.</summary>
internal static class TelescopeRangefinder
{
    public const string Variable="PLANETARY_TELESCOPE_RANGE";
    public const float MaximumDistance=20_000;
    public static bool Enabled(string? value)=>value=="1";
    internal enum Source { NoReturn, OutOfRange, LocalTerrain, DistantTerrain, VirtualRover, VirtualIngenuity }
    internal readonly record struct Reading(Source Kind,float Metres=0,float KnownThrough=0)
    {
        public bool Hit=>Kind is Source.LocalTerrain or Source.DistantTerrain or Source.VirtualRover or Source.VirtualIngenuity;
        public string Text
        {
            get
            {
                if(!Hit)return Kind==Source.OutOfRange?"Out of range":"No return";
                var d=Metres>=1000?(Metres/1000).ToString("F2",CultureInfo.InvariantCulture)+" km":
                    Metres.ToString("F0",CultureInfo.InvariantCulture)+" m";
                return Kind is Source.VirtualRover or Source.VirtualIngenuity?d:"~ "+d;
            }
        }
        public string Detail=>Kind switch
        {
            Source.LocalTerrain=>"Est. local terrain",
            Source.DistantTerrain=>"Est. orbital terrain",
            Source.VirtualRover=>"Virtual rover surface",
            Source.VirtualIngenuity=>"Virtual Ingenuity surface",
            Source.OutOfRange=>"Virtual scope limit",
            _=>"Unknown / sky"
        };
    }
    private readonly record struct GroundSample(float Clearance,Source Kind);
    public static Reading Observe(Vector3 eye,Vector3 opticalDirection,
        Func<float,float,float?>? near,Func<float,float,float?>? distant,
        VirtualMeshSurface? rover=null,Matrix4x4? roverMotion=null,float limit=MaximumDistance,VirtualMeshSurface? ingenuity=null)
    {
        if(!float.IsFinite(eye.LengthSquared())||!float.IsFinite(opticalDirection.LengthSquared())||
           opticalDirection.LengthSquared()<1e-8f||!float.IsFinite(limit)||limit<=0||limit>MaximumDistance)
            return new(Source.NoReturn);
        var ray=Vector3.Normalize(opticalDirection);
        GroundSample? At(float t)
        {
            var p=eye+ray*t;
            if(near?.Invoke(p.X,-p.Z) is { } h && float.IsFinite(h))return new(p.Y-h,Source.LocalTerrain);
            if(distant?.Invoke(p.X,-p.Z) is { } far && float.IsFinite(far))return new(p.Y-far,Source.DistantTerrain);
            return null;
        }
        Reading Ground()
        {
            var previous=At(0);
            if(previous is null||previous.Value.Clearance<=0)return new(Source.NoReturn);
            var horizontal=MathF.Max(.02f,MathF.Sqrt(ray.X*ray.X+ray.Z*ray.Z));
            float before=0;
            // Bounded march: 25 cm horizontal near and 5 m horizontal distant, followed by bracket refinement.
            // A missing sample or crossing at a source seam is an unknown result, never a bridge.
            for(var i=0;i<8192&&before<limit;i++)
            {
                var step=Math.Clamp((previous.Value.Kind==Source.LocalTerrain?.25f:5f)/horizontal,.05f,25f);
                var after=MathF.Min(limit,before+step);var current=At(after);
                if(current is null)return new(Source.NoReturn,KnownThrough:before);
                if(current.Value.Clearance<=0)
                {
                    if(current.Value.Kind!=previous.Value.Kind)return new(Source.NoReturn,KnownThrough:before);
                    var lo=before;var hi=after;var kind=current.Value.Kind;
                    for(var j=0;j<12;j++)
                    {
                        var mid=(lo+hi)/2;var sample=At(mid);
                        if(sample is null||sample.Value.Kind!=kind)return new(Source.NoReturn,KnownThrough:lo);
                        if(sample.Value.Clearance>0)lo=mid;else hi=mid;
                    }
                    return new(kind,(lo+hi)/2,hi);
                }
                before=after;previous=current;
            }
            return before>=limit?new(Source.OutOfRange,KnownThrough:limit):new(Source.NoReturn,KnownThrough:before);
        }
        var ground=Ground();
        // The rover is the existing virtual rendered model only. A closer unknown ground interval
        // prevents a positive rover return; this does not claim visibility through missing terrain.
        var observed=ground;
        if(rover?.Range(eye,ray,roverMotion,Math.Min(limit,ground.KnownThrough)) is { } metres &&
            (!observed.Hit||metres<observed.Metres))
            observed=new(Source.VirtualRover,metres,metres);
        if(ingenuity?.Range(eye,ray,null,Math.Min(limit,observed.KnownThrough)) is { } heliMetres &&
            (!observed.Hit||heliMetres<observed.Metres))
            observed=new(Source.VirtualIngenuity,heliMetres,heliMetres);
        return observed;
    }

    /// <summary>Only an existing rendered virtual robot triangle soup. Read-only, stationary or exact rigid model motion.
    /// A bounding box avoids any triangle traversal on non-rover views.</summary>
    internal sealed class VirtualMeshSurface
    {
        private readonly Vertex[] mesh;
        private readonly Vector3 low,high;
        public VirtualMeshSurface(Vertex[] vertices)
        {
            if(vertices.Length==0||vertices.Length%3!=0)throw new ArgumentException("Virtual mesh must contain triangles.");
            mesh=vertices;
            low=new(float.PositiveInfinity);high=new(float.NegativeInfinity);
            foreach(var v in vertices){low=Vector3.Min(low,v.Position);high=Vector3.Max(high,v.Position);}
            if(!float.IsFinite(low.LengthSquared())||!float.IsFinite(high.LengthSquared()))throw new ArgumentException("Nonfinite virtual mesh.");
        }
        public float? Range(Vector3 eye,Vector3 unit,Matrix4x4? model,float limit)
        {
            if(limit<=0)return null;
            if(model is { } m)
            {
                var x=new Vector3(m.M11,m.M12,m.M13);var y=new Vector3(m.M21,m.M22,m.M23);var z=new Vector3(m.M31,m.M32,m.M33);
                const float eps=1e-4f;
                if(m.M14!=0||m.M24!=0||m.M34!=0||m.M44!=1||
                   Math.Abs(x.LengthSquared()-1)>eps||Math.Abs(y.LengthSquared()-1)>eps||Math.Abs(z.LengthSquared()-1)>eps||
                   Math.Abs(Vector3.Dot(x,y))>eps||Math.Abs(Vector3.Dot(x,z))>eps||Math.Abs(Vector3.Dot(y,z))>eps||
                   !Matrix4x4.Invert(m,out var inverse))return null;
                eye=Vector3.Transform(eye,inverse);unit=Vector3.TransformNormal(unit,inverse);
                // Renderer rover motion is rigid. Refuse a scaled/skewed transform instead of inventing distance.
                if(Math.Abs(unit.LengthSquared()-1)>1e-4f)return null;
            }
            var start=0f;var end=limit;
            if(!Slab(eye.X,unit.X,low.X,high.X,ref start,ref end)||
               !Slab(eye.Y,unit.Y,low.Y,high.Y,ref start,ref end)||
               !Slab(eye.Z,unit.Z,low.Z,high.Z,ref start,ref end))return null;
            float closest=limit;bool found=false;
            for(var i=0;i<mesh.Length;i+=3)
            {
                var a=mesh[i].Position;var e1=mesh[i+1].Position-a;var e2=mesh[i+2].Position-a;
                var p=Vector3.Cross(unit,e2);var det=Vector3.Dot(e1,p);
                if(Math.Abs(det)<1e-9f)continue;
                var inv=1/det;var s=eye-a;var u=Vector3.Dot(s,p)*inv;
                if(u<0||u>1)continue;
                var q=Vector3.Cross(s,e1);var v=Vector3.Dot(unit,q)*inv;
                if(v<0||u+v>1)continue;
                var t=Vector3.Dot(e2,q)*inv;
                if(t>0&&t<=closest){closest=t;found=true;}
            }
            return found?closest:null;
        }
        private static bool Slab(float origin,float direction,float low,float high,ref float near,ref float far)
        {
            if(Math.Abs(direction)<1e-8f)return origin>=low&&origin<=high;
            var a=(low-origin)/direction;var b=(high-origin)/direction;
            near=Math.Max(near,Math.Min(a,b));far=Math.Min(far,Math.Max(a,b));return near<=far;
        }
    }

    // Actual local instanced meshes and the same sampled angles as the virtual renderer. Telescope
    // is closed in flight; update after landing, when the displayed pose changes.
    internal static VirtualMeshSurface FromFlightParts(Vertex[][] parts,FlightPresentation pose)
    {
        if(parts.Length!=FlightPresentation.PartCount)throw new InvalidDataException("Invalid virtual flight parts.");
        var mesh=new List<Vertex>();
        for(var i=0;i<parts.Length;i++)
        {
            var part=pose.Part(i);var (sin,cos)=MathF.SinCos(part.W);
            foreach(var v in parts[i])
            {
                var p=v.Position;
                if(pose.LeanQuaternion==Quaternion.Identity)
                    mesh.Add(v with {Position=new Vector3(part.X+cos*p.X+sin*p.Z,part.Y+p.Y,part.Z-sin*p.X+cos*p.Z)});
                else
                {
                    var yawed=new Vector3(cos*p.X+sin*p.Z,p.Y,-sin*p.X+cos*p.Z);
                    mesh.Add(v with {Position=new Vector3(part.X,part.Y,part.Z)+Vector3.Transform(yawed,pose.LeanQuaternion)});
                }
            }
        }
        return new(mesh.ToArray());
    }

    internal static void Check()
    {
        static void Pass(bool yes,string test){if(!yes)throw new InvalidDataException(test);Console.WriteLine($"PASS: {test}");}
        float? Flat(float x,float y)=>0;
        var eye=new Vector3(0,2,0);
        var down=Observe(eye,-Vector3.UnitY,Flat,null,limit:100);
        Pass(down.Kind==Source.LocalTerrain&&Math.Abs(down.Metres-2)<.005f,"virtual flat plane slant range");
        var slope=Observe(eye,new(0,-1,-1),Flat,null,limit:100);
        Pass(Math.Abs(slope.Metres-MathF.Sqrt(8))<.001f,"oblique Euclidean range");
        var far=Observe(eye,new(0,-.001f,-1),null,Flat,limit:4000);
        Pass(far.Kind==Source.DistantTerrain&&Math.Abs(far.Metres-2000)<.1f&&far.Text.Contains("km"),"orbital terrain approximate kilometres");
        Pass(Observe(eye,Vector3.UnitY,Flat,null,limit:100).Kind==Source.OutOfRange,"upwards view no fabricated distance");
        float? Gap(float x,float y)=>y<1||y>5?0:null;
        Pass(Observe(eye,new(0,-.2f,-1),Gap,null,limit:100).Kind==Source.NoReturn,"missing ground not bridged");
        Pass(Observe(eye,Vector3.Zero,Flat,null).Kind==Source.NoReturn,"invalid optical direction no return");
        var rover=new VirtualMeshSurface([
            new(new(-1,1,-3),Vector3.UnitZ,Vector3.One),new(new(1,1,-3),Vector3.UnitZ,Vector3.One),
            new(new(0,3,-3),Vector3.UnitZ,Vector3.One)]);
        var hit=Observe(eye,-Vector3.UnitZ,Flat,null,rover,limit:20);
        Pass(hit.Kind==Source.VirtualRover&&Math.Abs(hit.Metres-3)<1e-5f,"virtual rover rendered surface");
        hit=Observe(eye,-Vector3.UnitZ,Flat,null,rover,Matrix4x4.CreateTranslation(0,0,-2),20);
        Pass(hit.Kind==Source.VirtualRover&&Math.Abs(hit.Metres-5)<1e-5f,"virtual rover rigid transform");
        Pass(Observe(eye,Vector3.UnitX,Flat,null,rover,limit:20).Kind==Source.OutOfRange,"off-model no false rover return");
        var heli=new VirtualMeshSurface([
            new(new(-1,1,-2),Vector3.UnitZ,Vector3.One),new(new(1,1,-2),Vector3.UnitZ,Vector3.One),
            new(new(0,3,-2),Vector3.UnitZ,Vector3.One)]);
        var front=Observe(eye,-Vector3.UnitZ,Flat,null,rover,limit:20,ingenuity:heli);
        Pass(front.Kind==Source.VirtualIngenuity&&Math.Abs(front.Metres-2)<1e-5f,"visible virtual Ingenuity is nearer than rover/terrain");
        Pass(Observe(eye,Vector3.UnitX,Flat,null,rover,limit:20,ingenuity:heli).Kind==Source.OutOfRange,"off-ray Ingenuity does not suppress");
        Pass(!Enabled(null)&&!Enabled("0")&&Enabled("1"),"explicit opt-in");
        Pass(Observe(eye,-Vector3.UnitZ,Flat,null,rover,Matrix4x4.CreateScale(2),20).Kind!=Source.VirtualRover,
            "nonrigid model is refused");
        var telescope=new TelescopePilot();
        telescope.Open(eye,eye+new Vector3(0,-1,-1),MathF.PI/4,Flat);
        var view=telescope.Update(.05f);var direction=telescope.OpticalDirection;var power=telescope.EffectivePower;
        _=Observe(view.Eye,direction,Flat,null,limit:100);
        Pass(telescope.OpticalDirection==direction&&telescope.EffectivePower==power,"observation does not alter telescope optical state");
        var sample=ScopeRangeSample.Create(1280,720,far,true);
        Pass(ScopeRangeReadout.Build(sample).Length==0,"no font, no pixel-letter substitution");
        using var font=RealText.Open(RealText.DefaultFont,french:false);
        var glyphs=ScopeRangeReadout.Build(sample);
        var muted=ScopeRangeReadout.Build(sample with {Pulse=false});
        Pass(glyphs.Length>0&&glyphs.Length<32768&&glyphs.Length==muted.Length&&
            glyphs.All(v=>v.Position.X>=0&&v.Position.X<1280&&v.Position.Y>=0&&v.Position.Y<720&&v.Normal==Vector3.Zero),
            "real Segoe/FreeType readout bounded in aperture");
        Pass(!glyphs.SequenceEqual(muted),"subtle amber pulse changes only HUD color");
        Pass(ScopeRangeReadout.Build(ScopeRangeSample.Create(540,200,far,false)).Length==0,
            "tiny viewport safely omits crowded range panel");
    }
    internal static void CheckNative(string nearPath,string distantPath)
    {
        var near=TerrainTile.Load(nearPath);var far=TerrainTile.Load(distantPath);
        var stage=near.GroundLevelStage();var eye=stage.Eye;
        var h=near.DrawnHeight(eye.X,-eye.Z)??throw new InvalidDataException("No native ground under virtual scope.");
        var direct=Observe(eye,-Vector3.UnitY,near.DrawnHeight,null,limit:100);
        if(direct.Kind!=Source.LocalTerrain||Math.Abs(direct.Metres-(eye.Y-h))>.005f)
            throw new InvalidDataException("Native near vertical range discrepancy.");
        Console.WriteLine(FormattableString.Invariant($"PASS: actual near tile range {direct.Metres:R} m; expected {eye.Y-h:R} m"));
        int local=0,orbital=0,unknown=0,noHit=0;float longest=0;
        var start=System.Diagnostics.Stopwatch.StartNew();
        for(var az=0;az<360;az+=15)foreach(var elevation in new[]{-.03f,0f,.02f,.05f})
        {
            var radians=float.DegreesToRadians(az);var dir=new Vector3(MathF.Sin(radians),elevation,-MathF.Cos(radians));
            var read=Observe(eye,dir,near.DrawnHeight,(e,n)=>far.OpticalRangeHeight(e,n,2));
            switch(read.Kind)
            {
                case Source.LocalTerrain:local++;break;
                case Source.DistantTerrain:orbital++;break;
                case Source.NoReturn:unknown++;break;
                default:noHit++;break;
            }
            if(read.Hit)longest=Math.Max(longest,read.Metres);
        }
        Console.WriteLine(FormattableString.Invariant($"ACTUAL Jezero native virtual directions=96; local={local}; orbital={orbital}; unknown={unknown}; out_of_range={noHit}; max_estimate_m={longest:R}; CPU_ms={start.Elapsed.TotalMilliseconds:F2}; no GPU"));
        if(local+orbital+unknown+noHit!=96||local==0)throw new InvalidDataException("Native range classification failed.");
    }
}
