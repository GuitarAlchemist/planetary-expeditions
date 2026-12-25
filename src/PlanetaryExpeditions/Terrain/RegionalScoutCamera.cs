using System.Numerics;
using System.Security.Cryptography;

namespace PlanetaryExpeditions;

/// <summary>Illustrative virtual scout on the same geographic replay, not an Ingenuity flight record.</summary>
internal sealed class RegionalScoutCamera(RegionalExpeditionStage route)
{
    internal readonly record struct Shot(ExploreView View, FlightPresentation? Scout, string Mode);
    private static float Ease(double v){var t=(float)Math.Clamp(v,0,1);return t*t*(3-2*t);}
    public Shot At(double d)
    {
        var subjective=route.TrySample(d)??throw new InvalidDataException("Unsupported scout position.");
        var along=route.TrySample(Math.Max(0,d-12))!.Value;
        var ahead=route.TrySample(Math.Min(route.Distance,d+12))!.Value;
        var axis=ahead.Eye-along.Eye;axis.Y=0;axis=Vector3.Normalize(axis);
        // Subjective bookends, close chase, and one wide contextual reveal, with smooth position/aim.
        float external=Ease((d-60)/60)*Ease((route.Distance-d-60)/60);
        float wide=Ease((d/route.Distance-.27)/.12)*Ease((.73-d/route.Distance)/.12);
        var behind=route.TrySample(Math.Max(0,d-float.Lerp(4.8f,4.6f,wide)))!.Value.Eye;
        // Wide derives context from the route's existing 24 m scenic elevation,
        // not a steep downward viewing angle or shrinking the NASA craft to a dot.
        var right=Vector3.Cross(axis,Vector3.UnitY);
        var chaseEye=new Vector3(behind.X,subjective.Eye.Y+float.Lerp(.65f,.85f,wide),behind.Z)+right*float.Lerp(1.2f,3.7f,wide);
        var eye=Vector3.Lerp(subjective.Eye,chaseEye,external);
        var subjectiveTarget=subjective.Target;
        if(d>route.Distance-60)
        {
            // The native route's endpoint lookahead collapses near its last turn.
            // Interpolate heading to the exact arrival orientation instead.
            var a=route.TrySample(route.Distance-60)!.Value;
            var b=route.TrySample(route.Distance)!.Value;
            var da=Vector3.Normalize(a.Target-a.Eye);var db=Vector3.Normalize(b.Target-b.Eye);
            var t=Ease((d-route.Distance+60)/60);
            var endingYaw=MathF.Atan2(da.X,-da.Z)+t*(float)Math.IEEERemainder(MathF.Atan2(db.X,-db.Z)-MathF.Atan2(da.X,-da.Z),Math.Tau);
            var pitch=float.Lerp(MathF.Asin(da.Y),MathF.Asin(db.Y),t);
            var length=float.Lerp(Vector3.Distance(a.Target,a.Eye),Vector3.Distance(b.Target,b.Eye),t);
            subjectiveTarget=subjective.Eye+new Vector3(MathF.Sin(endingYaw)*MathF.Cos(pitch),MathF.Sin(pitch),-MathF.Cos(endingYaw)*MathF.Cos(pitch))*length;
        }
        // Deliberate lower-third subject placement. Aim just above the horizon,
        // not at the craft, retaining landscape and atmospheric sky in the frame.
        var framing=subjective.Eye-chaseEye;framing.Y=0;framing=Vector3.Normalize(framing);
        var direction=Vector3.Normalize(framing+Vector3.UnitY*MathF.Tan(float.DegreesToRadians(float.Lerp(4,6,wide))));
        var look=Vector3.Lerp(subjectiveTarget,chaseEye+direction*10,external);
        if(route.Ground(eye.X,-eye.Z) is not {} ground || eye.Y-ground<1.5f)
            throw new InvalidDataException("Scout camera left supported terrain.");
        float yaw=MathF.Atan2(axis.X,-axis.Z);
        var visible=external>.7f && Vector3.Distance(eye,subjective.Eye)>2;
        return new(new ExploreView(eye,look),visible?new FlightPresentation(subjective.Eye,yaw,(float)(d/RegionalExpeditionStage.ScenicSpeed)):null, external<.7f?"Subjective":wide>.6f?"Wide reveal":"Exterior chase");
    }
    public void Validate()
    {
        Shot? prev=null;int exterior=0,wide=0,subjective=0;float minClear=float.MaxValue,maxStep=0,maxTurn=0;double turnAt=0;
        for(double d=0;;d=Math.Min(route.Distance,d+.5))
        {
            var s=At(d);var p=s.View.Eye;
            minClear=Math.Min(minClear,p.Y-route.Ground(p.X,-p.Z)!.Value);
            if(s.Scout is {} scout)
            {
                var original=route.TrySample(d)!.Value;
                if(scout.Position!=original.Eye)throw new InvalidDataException("Scout changed georeferenced replay.");
                if(s.Mode=="Wide reveal")wide++;else exterior++;
                var forward=Vector3.Normalize(s.View.Target-p);
                var sight=Vector3.Normalize(scout.Position-p);
                // The scout remains in the central cone of the existing perspective view.
                if(Vector3.Dot(forward,sight)<.87f)throw new InvalidDataException("Scout left the central camera field.");
                for(int i=0;i<=10;i++)
                {
                    var q=Vector3.Lerp(p,scout.Position,i/10f);
                    if(route.Ground(q.X,-q.Z) is not {} ground||q.Y-ground<1)
                        throw new InvalidDataException("Unsupported scout sightline.");
                }
            }
            else subjective++;
            if(prev is {} a){maxStep=Math.Max(maxStep,Vector3.Distance(a.View.Eye,p));var turn=MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a.View.Target-a.View.Eye),Vector3.Normalize(s.View.Target-p)),-1,1));if(turn>maxTurn){maxTurn=turn;turnAt=d;}}
            if(!float.IsFinite(Vector3.Distance(p,s.View.Target))||Vector3.Distance(p,s.View.Target)<.1f)throw new InvalidDataException("Scout camera orientation");
            prev=s;if(d==route.Distance)break;
        }
        if(exterior==0||wide==0||subjective==0||maxStep>2||maxTurn>.15f)throw new InvalidDataException(FormattableString.Invariant($"Scout shot continuity or coverage failed: {maxStep:F3} m, {float.RadiansToDegrees(maxTurn):F2} deg at {turnAt:F2}m."));
        Console.WriteLine(FormattableString.Invariant($"REGIONAL CAMERA CPU | {exterior} chase / {wide} wide / {subjective} subjective | minimum known eye clearance {minClear:F3}m | max half-metre step {maxStep:F3}m / turn {float.RadiansToDegrees(maxTurn):F2}deg; scout in view and clear native sightline"));
    }
}
internal static class RegionalScoutAsset
{
    private static readonly (string Name,string Sha)[] Sources=[
        ("body","BFE32C69C91193F2FA3F0A3082429D6156A2EA90BE0BB6664F4A96C37356E3B7"),
        ("leg_01","85D41A66386594DA272D1D07DDC96B47888623F689B0FD73FF2D722CE4BD8C22"),
        ("leg_02","002986605A7FC572C1D8FE660FCFA29037FB38216D1934F78039CD63DC0EE2BE"),
        ("leg_03","671132B0824074D6D99FB913B40B48699B7B8B0AA3C1CF1CE088941700EE9D0B"),
        ("leg_04","6F106EE457F8064AF3344A09259E97AE0D95B3E7B48A131CF1CE7C684E7529BD"),
        ("rotors_01","FC641E98C4DA4E6B9EDB0B40477BCFEA80426499BD83163B86D617F09E9BE725"),
        ("rotors_02","2991149FB3D8BC875B994BAC2E695B336089BEA4B23E6FCA26E7931578A5F460")];
    public static Vertex[][] Load(string folder)
    {
        var parts=new List<Vertex[]>();
        foreach(var (name,sha) in Sources)
        {
            var file=Path.Combine(folder,$"ingenuity-{name}.f32");
            if(new FileInfo(file).Length is <=0 or >300000 || new FileInfo(file).Length%108!=0)throw new InvalidDataException("Invalid baked NASA scout geometry.");
            var bytes=File.ReadAllBytes(file);
            if(Convert.ToHexString(SHA256.HashData(bytes))!=sha)throw new InvalidDataException("Baked NASA scout asset identity mismatch.");
            using var input=new BinaryReader(new MemoryStream(bytes));
            Vector3 Read()=>new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            var vertices=new Vertex[bytes.Length/36];
            for(int i=0;i<vertices.Length;i++)vertices[i]=new(Read()*1.08f,Read(),Read());
            for(int i=0;i<vertices.Length;i+=3)
            {
                var face=Vector3.Cross(vertices[i+1].Position-vertices[i].Position,vertices[i+2].Position-vertices[i].Position);
                for(int j=i;j<i+3;j++)if(vertices[j].Normal.LengthSquared()<=1e-12f)vertices[j]=vertices[j] with {Normal=face.LengthSquared()>1e-12f?Vector3.Normalize(face):Vector3.UnitY};
            }
            parts.Add(vertices);
        }
        return [parts.Take(5).SelectMany(x=>x).ToArray(),parts[5],parts[6]];
    }
}
