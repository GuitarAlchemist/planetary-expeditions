using System.Numerics;
using PlanetaryExpeditions;

internal static class FlightPresentationCheck
{
    public static void Run()
    {
        var enabled=0;
        foreach(var request in new[]{false,true})
        foreach(var instances in new[]{false,true})
        foreach(var view in new[]{"drone","pair"})
        foreach(var materials in new[]{"scene-env","0"})
        {
            var use=FlightPresentation.UseMaterials(request,instances,view,materials);
            if(use != (request&&instances&&view=="drone"&&materials=="scene-env"))
                throw new InvalidOperationException("Flight material opt-in changed a disabled path.");
            if(use) enabled++;
        }
        if(enabled!=1) throw new InvalidOperationException("Expected exactly one enabled flight PBR path.");
        Console.WriteLine("PASS flight PBR policy: 15 OFF combinations, 1 explicitly enabled.");
        // Compare independent old two-matrix geometry formula against GLSL's fused Y rotation.
        var random = new Random(1721);
        float max = 0;
        for (int i = 0; i < 1000; i++)
        {
            var position = new Vector3(3f, .8f, -4f);
            float yaw = (float)(random.NextDouble() * Math.Tau - Math.PI);
            float seconds = (float)(10 * random.NextDouble());
            var pose = new FlightPresentation(position, yaw, seconds);
            var scaledLocal = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()) * 1.08f;
            var localNormal = Vector3.Normalize(scaledLocal);
            for (int part = 0; part < FlightPresentation.PartCount; part++)
            {
                var oldRotor = Matrix4x4.CreateRotationY(part == 0 ? 0 : (part == 1 ? 1 : -1) * seconds * 5f);
                var oldBody = Matrix4x4.CreateRotationY(MathF.PI - yaw);
                Vector3 Old(Vector3 p) => Vector3.TransformNormal(Vector3.TransformNormal(p, oldRotor), oldBody);
                var packed = pose.Part(part, 5f); // legacy angular-rate witness
                var p = Rotate(scaledLocal, packed.W) + new Vector3(packed.X, packed.Y, packed.Z);
                var n = Rotate(localNormal, packed.W);
                max = Math.Max(max, Math.Max(Vector3.Distance(p, position + Old(scaledLocal)), Vector3.Distance(n, Old(localNormal))));
                if (Vector3.Distance(n, localNormal) > 2.001f || Math.Abs(n.Length() - 1f) > 1e-5f) throw new Exception("Normal did not stay unit length.");
            }
        }
        if (max > 3e-5f) throw new Exception($"Pose parity drift {max}");
        Console.WriteLine($"PASS flight pose geometry and normals: 3000 transforms, legacy-rate max error {max:G6}m");
        // Opposite rotation, real nominal visual rate, bounded phase and one immutable sample per part.
        var one = new FlightPresentation(new Vector3(10,20,30),.4f, .25f);
        var body = one.Part(0).W;
        var a = one.Part(1).W;
        var b = one.Part(2).W;
        if (Math.Abs(Math.IEEERemainder(a+b-2*body, Math.Tau)) > 1e-5) throw new Exception("Rotor directions disagree.");
        var quarter = FlightPresentation.VisualRpm / 60.0 * .25 * Math.Tau;
        if (Math.Abs(Math.IEEERemainder(a-body-quarter,Math.Tau))>1e-5) throw new Exception("Unexpected visual rate.");
        var flight = new DroneFlight(Vector3.Zero, new Vector3(25,0,0),(_,_)=>0f);
        if (!flight.Launch()) throw new Exception("Launch failed.");
        var observed = FlightPresentation.From(flight);
        if (observed.Position != flight.Position) throw new Exception("Stale pose.");
        for (int tick = 0; tick < 600; tick++)
        {
            flight.Update(1f/60f, new DroneFlight.Stick(.4f,.2f,0f,.3f));
            observed = FlightPresentation.From(flight);
            for (int part = 0; part < 3; part++)
            {
                var p = observed.Part(part);
                if (new Vector3(p.X,p.Y,p.Z) != flight.Position || Math.Abs(p.W)>Math.PI+1e-6)
                    throw new Exception("Stale or unbounded pose.");
            }
        }
        Console.WriteLine("PASS every-frame flight sampling (600 ticks), shared translation, bounded counter-rotation at nominal 2537 rpm; no GPU performance claim");
        if(FlightPresentation.UseLean(null,true)||FlightPresentation.UseLean("1",false)||!FlightPresentation.UseLean("1",true))
            throw new Exception("Lean not exact instanced opt-in.");
        var tracker=new FlightLeanTracker();
        var aFlight=new DroneFlight(new(0,.2f,0),new(25,0,0),(_,_)=>0f);
        var bFlight=new DroneFlight(new(0,.2f,0),new(25,0,0),(_,_)=>0f);
        if(!aFlight.Launch()||!bFlight.Launch())throw new Exception("virtual launch");
        for(int i=0;i<120;i++)
        {
            aFlight.Update(1f/120,default);bFlight.Update(1f/120,default);
            if(tracker.Sample(aFlight.Position,aFlight.RotorTime,aFlight.Active)!=Quaternion.Identity)throw new Exception("vertical-only start is not exactly neutral.");
        }
        float maxLean=0,poseError=0;bool tilted=false;
        for(int i=0;i<360;i++)
        {
            var stick=new DroneFlight.Stick(.8f,.3f,0,.4f);
            aFlight.Update(1f/120,stick);bFlight.Update(1f/120,stick);
            var q=tracker.Sample(aFlight.Position,aFlight.RotorTime,aFlight.Active);
            var old=FlightPresentation.From(aFlight);var leanPose=old with {Tilt=q};
            if(aFlight.Position!=bFlight.Position||aFlight.Yaw!=bFlight.Yaw||aFlight.Mode!=bFlight.Mode||aFlight.RotorTime!=bFlight.RotorTime)throw new Exception("render tracker altered controller.");
            var up=Vector3.Transform(Vector3.UnitY,q);
            float angle=float.RadiansToDegrees(MathF.Acos(Math.Clamp(up.Y,-1,1)));maxLean=Math.Max(maxLean,angle);tilted|=angle>.1f;
            if(angle>FlightLeanTracker.MaximumDegrees+.01f||Math.Abs(q.Length()-1)>1e-5f)throw new Exception("unbounded tilt");
            for(int part=0;part<3;part++)
            {
                var packed=leanPose.Part(part);
                if(packed!=old.Part(part))throw new Exception("tilt changed rotor phase or origin");
                var v=Rotate(new(.3f,.4f,.5f),packed.W);
                var xyz=new Vector3(q.X,q.Y,q.Z);
                var shader=v+2*Vector3.Cross(xyz,Vector3.Cross(xyz,v)+q.W*v);
                poseError=Math.Max(poseError,Vector3.Distance(shader,Vector3.Transform(v,q)));
                if(Math.Abs(shader.Length()-v.Length())>1e-5f)throw new Exception("lean altered normal length.");
            }
        }
        if(!tilted||poseError>1e-5f)throw new Exception("no meaningful tilt or GPU oracle disagreement");
        var rest=aFlight.Position;float time=aFlight.RotorTime;
        for(int i=0;i<480;i++)tracker.Sample(rest,time+=(1f/120),true);
        if(tracker.Sample(rest,time,true)!=Quaternion.Identity||tracker.Sample(rest,time,false)!=Quaternion.Identity)throw new Exception("hover/parked not exactly neutral");
        Console.WriteLine($"PASS opt-in render lean: max {maxLean:F2} deg, quaternion shader oracle {poseError:G5}; identical 480 physics ticks, exact neutral hover/parked, rotor phase unchanged.");
    }
    private static Vector3 Rotate(Vector3 p, float angle)
    {
        float c = MathF.Cos(angle), s = MathF.Sin(angle);
        return new Vector3(c*p.X+s*p.Z,p.Y,-s*p.X+c*p.Z);
    }
}
