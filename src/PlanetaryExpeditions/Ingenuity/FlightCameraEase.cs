using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Optional display rig only. The simulated aircraft, velocity, collision and controls are read-only.
/// A mode change takes an arc around the craft rather than interpolating the eye straight through it.
/// This does not model camera optics or guarantee avoidance of unmeasured hardware geometry.</summary>
internal sealed class FlightCameraEase
{
    internal const string Variable="PLANETARY_DRONE_CAMERA_EASE";
    internal const float Duration=1.25f,MaximumTurnDegreesPerSecond=110f,MaximumEyeSpeed=9f;
    private const float DirectionResponse=7f;
    private bool? mode;
    private DroneFlight.View previous;
    private float elapsed;
    private Vector3 fromLocal;
    private float toBearing;
    private float fromFov;
    public bool Transitioning(bool requested)=>mode!=requested||elapsed<Duration;
    public static bool Enabled=>Environment.GetEnvironmentVariable(Variable)=="1";
    internal void Reset(){mode=null;elapsed=0;previous=default;}

    public DroneFlight.View Sample(DroneFlight flight,float dt)
        =>Sample(flight.Camera(dt),flight.Onboard,flight.Position,flight.Yaw,flight.Ground,dt);

    internal DroneFlight.View Sample(DroneFlight.View raw,bool onboard,Vector3 center,float yaw,Func<float,float,float?> ground,float dt)
    {
        var wantedFov=onboard?57f:49f;
        var desired=Unit(raw.Target-raw.Eye);
        var forward=new Vector3(MathF.Sin(yaw),0,-MathF.Cos(yaw));
        var right=new Vector3(-forward.Z,0,forward.X);
        Vector3 Local(Vector3 v)=>new(Vector3.Dot(v,right),v.Y,Vector3.Dot(v,forward));
        Vector3 World(Vector3 v)=>right*v.X+Vector3.UnitY*v.Y+forward*v.Z;
        if(mode is null||!Finite(previous.Eye)||!Finite(previous.Target))
        {
            mode=onboard;elapsed=Duration;
            return previous=raw with {FieldOfViewDegrees=wantedFov};
        }
        if(mode!=onboard)
        {
            // Record the displayed camera in the craft frame; retain a continuous angular branch.
            fromLocal=Local(previous.Eye-center);
            if(fromLocal.LengthSquared()<.01f)fromLocal=Local(raw.Eye-center);
            var targetLocal=Local(raw.Eye-center);
            var start=Bearing(fromLocal);
            toBearing=start+Shortest(Bearing(targetLocal)-start);
            fromFov=previous.FieldOfViewDegrees??(onboard?49:57);
            mode=onboard;elapsed=0;
        }
        dt=float.IsFinite(dt)?Math.Clamp(dt,0,.1f):0;
        elapsed=Math.Min(Duration,elapsed+dt);
        var fraction=elapsed/Duration;
        var ease=fraction*fraction*(3-2*fraction);
        var eye=raw.Eye;
        var fov=wantedFov;
        if(fraction<1)
        {
            var targetLocal=Local(raw.Eye-center);
            toBearing+=Shortest(Bearing(targetLocal)-toBearing);
            var bearing=float.Lerp(Bearing(fromLocal),toBearing,ease);
            var pitch=float.Lerp(Pitch(fromLocal),Pitch(targetLocal),ease);
            var radius=float.Lerp(fromLocal.Length(),targetLocal.Length(),ease);
            var local=new Vector3(MathF.Sin(bearing)*MathF.Cos(pitch),MathF.Sin(pitch),MathF.Cos(bearing)*MathF.Cos(pitch))*radius;
            var candidate=center+World(local);
            // Do not create a transition eye through missing ground or beneath the ground.
            // A blocked artistic path is held at the previous valid eye, not collision bypass.
            if(Supported(candidate))eye=candidate;
            else if(Supported(previous.Eye))eye=previous.Eye;
            else if(!Supported(raw.Eye))eye=previous.Eye;
            fov=float.Lerp(fromFov,wantedFov,ease);
        }
        var movement=eye-previous.Eye;
        var maximum=MaximumEyeSpeed*dt;
        if(movement.LengthSquared()>maximum*maximum)eye=previous.Eye+Vector3.Normalize(movement)*maximum;
        if(!Supported(eye)&&Supported(previous.Eye))eye=previous.Eye;
        // Damp the automatic survey/manual handover's presentation yaw, not the aircraft.
        var direction=Turn(Unit(previous.Target-previous.Eye),desired,dt);
        var distance=Math.Max(.1f,Vector3.Distance(raw.Target,raw.Eye));
        return previous=new(eye,eye+direction*distance,fov);

        bool Supported(Vector3 p)=>Finite(p)&&ground(p.X,-p.Z) is {} h&&float.IsFinite(h)&&p.Y>=h+.18f;
    }

    private static float Bearing(Vector3 v)=>MathF.Atan2(v.X,v.Z);
    private static float Pitch(Vector3 v)=>MathF.Asin(Math.Clamp(v.Y/Math.Max(.01f,v.Length()),-1,1));
    private static float Shortest(float angle)=>MathF.IEEERemainder(angle,MathF.Tau);
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private static Vector3 Unit(Vector3 v)=>!Finite(v)||v.LengthSquared()<1e-10f?-Vector3.UnitZ:Vector3.Normalize(v);
    internal static Vector3 Turn(Vector3 from,Vector3 to,float dt)
    {
        var dot=Math.Clamp(Vector3.Dot(from,to),-1,1);
        var cross=Vector3.Cross(from,to);
        var angle=MathF.Atan2(cross.Length(),dot);
        if(angle<1e-5f)return to;
        var step=Math.Min(angle*(1-MathF.Exp(-DirectionResponse*dt)),float.DegreesToRadians(MaximumTurnDegreesPerSecond)*dt);
        var axis=cross.LengthSquared()>1e-12f?Vector3.Normalize(cross):Vector3.Normalize(Vector3.Cross(from,MathF.Abs(from.Y)<.9f?Vector3.UnitY:Vector3.UnitX));
        var v=Unit(Vector3.Transform(from,Quaternion.CreateFromAxisAngle(axis,step)));
        // Keep the existing WalkCamera pole clearance: CreateLookAt must not become singular.
        var pitch=MathF.Asin(Math.Clamp(v.Y,-1,1));
        var limit=float.DegreesToRadians(85);
        if(MathF.Abs(pitch)>limit)
        {
            var h=Unit(new(v.X,0,v.Z));v=h*MathF.Cos(limit)+Vector3.UnitY*MathF.CopySign(MathF.Sin(limit),pitch);
        }
        return v;
    }
}
